using System.IO;
using fNbt;
using MCToolsCommonLib.Common;

namespace MCALib.Data
{
    /// <summary>
    /// 家系図（data/MCA-FamilyTree.dat）。村人・プレイヤーの親・配偶者・子どもを UUID で引く
    /// </summary>
    /// <remarks>
    /// 家系図の形式は MCA 7.6.12 と 7.7.x で同じ（docs は MCACivilRegistryTool の save-data-format.md の 8.1）。
    /// 関係の相手が家系図に無いときは、MCA の家系図の画面と同じく、その相手を除く。
    /// 作った後は変わらないので、ほかのスレッドから読んでもよい（世代は初めて求めたときに覚えておくが、求める処理は1回だけ行う）。
    /// </remarks>
    public sealed class FamilyTree
    {
        /// <summary>
        /// 家系図のファイル名（ワールドの data フォルダの中）
        /// </summary>
        public const string FileName = "MCA-FamilyTree.dat";

        /// <summary>
        /// 空の家系図
        /// </summary>
        public static FamilyTree Empty { get; } = new FamilyTree(Array.Empty<FamilyTreeMember>());

        /// <summary>
        /// UUID → 家系図の1人分
        /// </summary>
        private readonly Dictionary<string, FamilyTreeMember> _members;

        /// <summary>
        /// UUID → 世代（初めて使うときにまとめて求める）
        /// </summary>
        private readonly Lazy<Dictionary<string, int>> _generations;

        /// <summary>
        /// 人数
        /// </summary>
        public int Count => _members.Count;

        /// <summary>
        /// 家系図の全員（順は決まっていない）
        /// </summary>
        public IEnumerable<FamilyTreeMember> Members => _members.Values;

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="members">家系図の全員（同じ UUID が重なれば、先の人にする）</param>
        public FamilyTree(IEnumerable<FamilyTreeMember> members)
        {
            _members = new Dictionary<string, FamilyTreeMember>();
            foreach (FamilyTreeMember member in members)
            {
                if (member.Uuid.Length > 0)
                {
                    _members.TryAdd(member.Uuid, member);
                }
            }

            _generations = new Lazy<Dictionary<string, int>>(ComputeGenerations, LazyThreadSafetyMode.ExecutionAndPublication);
        }

        /// <summary>
        /// 家系図のファイルを読む。
        /// </summary>
        /// <param name="path">MCA-FamilyTree.dat のパス</param>
        /// <remarks>
        /// ファイルが無いかどうかは、開いてみて決める（<see cref="File.Exists"/> はアクセスを拒否されたときも false を返すため、
        /// 開けないファイルを「無い」と取り違えないようにする）。
        /// </remarks>
        /// <returns>家系図（ファイル・フォルダが無いときは空の家系図）</returns>
        /// <exception cref="InvalidDataException">NBT として読めないとき</exception>
        /// <exception cref="IOException">ファイルを読めないとき（ほかのプロセスが開いているなど）</exception>
        /// <exception cref="UnauthorizedAccessException">アクセスを拒否されたとき（パスがフォルダのときも）</exception>
        public static FamilyTree Load(string path)
        {
            NbtFile nbt = new NbtFile();
            try
            {
                nbt.LoadFromFile(path);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return Empty;
            }
            catch (Exception ex) when (ex is NbtFormatException or EndOfStreamException or InvalidCastException)
            {
                throw new InvalidDataException($"家系図を読めません: {path}", ex);
            }

            return FromNbt(nbt.RootTag);
        }

        /// <summary>
        /// 家系図のファイルの NBT（ルート）から作る。data の中の compound でない要素は読み飛ばす。
        /// </summary>
        /// <param name="root">ルートの NBT（compound でないときは空の家系図）</param>
        /// <returns>家系図</returns>
        public static FamilyTree FromNbt(NbtTag? root)
        {
            List<FamilyTreeMember> members = new List<FamilyTreeMember>();
            foreach (NbtTag tag in NbtValueReader.GetCompound(root, "data") ?? new NbtCompound())
            {
                if ((tag is NbtCompound compound) && !string.IsNullOrEmpty(tag.Name))
                {
                    members.Add(FamilyTreeMember.FromNbt(tag.Name, compound));
                }
            }

            return new FamilyTree(members);
        }

        /// <summary>
        /// UUID で家系図の1人分を探す（大文字・小文字は区別しない）。
        /// </summary>
        /// <param name="uuid">UUID</param>
        /// <returns>家系図の1人分（無ければ null）</returns>
        public FamilyTreeMember? Find(string? uuid)
        {
            string key = FamilyTreeMember.NormalizeUuid(uuid);
            return (key.Length > 0) && _members.TryGetValue(key, out FamilyTreeMember? member) ? member : null;
        }

        /// <summary>
        /// 父を取得する。
        /// </summary>
        /// <param name="uuid">本人の UUID</param>
        /// <returns>父（いない・家系図に無いときは null）</returns>
        public FamilyTreeMember? GetFather(string? uuid)
        {
            FamilyTreeMember? self = Find(uuid);
            return self == null ? null : FindOther(self, self.FatherUuid);
        }

        /// <summary>
        /// 母を取得する。
        /// </summary>
        /// <param name="uuid">本人の UUID</param>
        /// <returns>母（いない・家系図に無いときは null）</returns>
        public FamilyTreeMember? GetMother(string? uuid)
        {
            FamilyTreeMember? self = Find(uuid);
            return self == null ? null : FindOther(self, self.MotherUuid);
        }

        /// <summary>
        /// 配偶者（婚約中・約束済みの相手、死別した相手を含む）を取得する。
        /// </summary>
        /// <param name="uuid">本人の UUID</param>
        /// <returns>配偶者（いない・家系図に無いときは null）</returns>
        public FamilyTreeMember? GetSpouse(string? uuid)
        {
            FamilyTreeMember? self = Find(uuid);
            return self == null ? null : FindOther(self, self.SpouseUuid);
        }

        /// <summary>
        /// 子どもを取得する（家系図に記録された順）。
        /// </summary>
        /// <param name="uuid">本人の UUID</param>
        /// <returns>子ども（家系図に無い子どもは除く）</returns>
        public IReadOnlyList<FamilyTreeMember> GetChildren(string? uuid)
        {
            FamilyTreeMember? self = Find(uuid);
            if (self == null)
            {
                return Array.Empty<FamilyTreeMember>();
            }

            return self.ChildUuids
                .Select(child => FindOther(self, child))
                .OfType<FamilyTreeMember>()
                .ToList();
        }

        /// <summary>
        /// 兄弟姉妹（父か母の少なくとも一方が同じ人。MCA の <c>siblings()</c> と同じ）を取得する。
        /// </summary>
        /// <remarks>
        /// 父の子ども、母の子どもの順に並べ、重なりと本人を除く。
        /// </remarks>
        /// <param name="uuid">本人の UUID</param>
        /// <returns>兄弟姉妹</returns>
        public IReadOnlyList<FamilyTreeMember> GetSiblings(string? uuid)
        {
            FamilyTreeMember? self = Find(uuid);
            if (self == null)
            {
                return Array.Empty<FamilyTreeMember>();
            }

            return new[] { GetFather(self.Uuid), GetMother(self.Uuid) }
                .OfType<FamilyTreeMember>()
                .SelectMany(parent => GetChildren(parent.Uuid))
                .Where(sibling => sibling.Uuid != self.Uuid)
                .DistinctBy(sibling => sibling.Uuid)
                .ToList();
        }

        /// <summary>
        /// 孫（子どもの子ども）を取得する。
        /// </summary>
        /// <remarks>
        /// 子どもの順に、その子どもを並べ、重なりと本人を除く。
        /// </remarks>
        /// <param name="uuid">本人の UUID</param>
        /// <returns>孫</returns>
        public IReadOnlyList<FamilyTreeMember> GetGrandchildren(string? uuid)
        {
            FamilyTreeMember? self = Find(uuid);
            if (self == null)
            {
                return Array.Empty<FamilyTreeMember>();
            }

            return GetChildren(self.Uuid)
                .SelectMany(child => GetChildren(child.Uuid))
                .Where(grandchild => grandchild.Uuid != self.Uuid)
                .DistinctBy(grandchild => grandchild.Uuid)
                .ToList();
        }

        /// <summary>
        /// MCA が村人を生み出したときに作った架空の親かを判定する。
        /// </summary>
        /// <remarks>
        /// 次のすべてに当てはまる人を架空の親とする：死亡している、プレイヤーではない、親が家系図にいない、配偶者がいない、子どもが1人だけ。
        /// テストワールドと 5 万人規模のワールドの家系図では、条件に当てはまる人はすべて、もう一方の親も条件に当てはまる「子ども1人だけの2人の故人」だった。
        /// 配偶者の条件は、夫婦だった実在の故人（古いデータで、架空の親を持たずに湧いた村人など）を取り違えないために入れている。
        /// </remarks>
        /// <param name="member">判定する人</param>
        /// <returns>架空の親なら true</returns>
        public bool IsGeneratedParent(FamilyTreeMember member)
        {
            return member.IsDeceased
                && !member.IsPlayer
                && (FindOther(member, member.FatherUuid) == null)
                && (FindOther(member, member.MotherUuid) == null)
                && (member.SpouseUuid.Length == 0)
                && (member.ChildUuids.Count == 1);
        }

        /// <summary>
        /// 世代を取得する。
        /// </summary>
        /// <remarks>
        /// <para>数える親（家系図にいて、架空の親ではない父・母。故人も含む）がいなければ第1世代、いれば親の世代の大きいほう＋1。
        /// プレイヤーも、親がいなければ第1世代になる。</para>
        /// <para>全員の世代は、初めて呼ばれたときにまとめて求めて覚えておく（ほかのスレッドから同時に呼んでもよい）。
        /// 親子が輪になっている壊れた家系図では、輪を閉じる親を数えない。</para>
        /// </remarks>
        /// <param name="uuid">本人の UUID</param>
        /// <returns>世代（1 以上。家系図にいないときは null）</returns>
        public int? GetGeneration(string? uuid)
        {
            FamilyTreeMember? self = Find(uuid);
            return self == null ? null : _generations.Value[self.Uuid];
        }

        /// <summary>
        /// 全員の世代を求める。
        /// </summary>
        /// <remarks>
        /// 深い家系でもスタックが溢れないように、再帰ではなく自前のスタックで親をたどる。
        /// 親を先に求め、親の世代がそろってから本人の世代を決める。たどっている途中の人に着いたら（輪になっているとき）、その親は数えない。
        /// </remarks>
        /// <returns>UUID → 世代</returns>
        private Dictionary<string, int> ComputeGenerations()
        {
            Dictionary<string, int> generations = new Dictionary<string, int>(_members.Count);
            HashSet<string> visiting = new HashSet<string>();
            Stack<(FamilyTreeMember Member, bool ParentsDone)> stack = new Stack<(FamilyTreeMember, bool)>();

            foreach (FamilyTreeMember root in _members.Values)
            {
                stack.Push((root, false));
                while (stack.Count > 0)
                {
                    (FamilyTreeMember member, bool parentsDone) = stack.Pop();
                    if (parentsDone)
                    {
                        // 親の世代がそろったので、本人の世代を決める（たどっている途中の親は、輪を閉じる親なので数えない）
                        int generation = 1;
                        foreach (FamilyTreeMember parent in GetCountedParents(member))
                        {
                            if (generations.TryGetValue(parent.Uuid, out int parentGeneration))
                            {
                                generation = Math.Max(generation, parentGeneration + 1);
                            }
                        }

                        generations[member.Uuid] = generation;
                        visiting.Remove(member.Uuid);
                        continue;
                    }

                    if (generations.ContainsKey(member.Uuid) || !visiting.Add(member.Uuid))
                    {
                        // 求め済み、またはたどっている途中（後で本人の世代を決めるときに扱う）
                        continue;
                    }

                    stack.Push((member, true));
                    foreach (FamilyTreeMember parent in GetCountedParents(member))
                    {
                        if (!generations.ContainsKey(parent.Uuid) && !visiting.Contains(parent.Uuid))
                        {
                            stack.Push((parent, false));
                        }
                    }
                }
            }

            return generations;
        }

        /// <summary>
        /// 世代を数えるときの親（家系図にいて、架空の親ではない父・母）を取得する。
        /// </summary>
        /// <param name="member">本人</param>
        /// <returns>数える親（0〜2人）</returns>
        private IEnumerable<FamilyTreeMember> GetCountedParents(FamilyTreeMember member)
        {
            foreach (string parentUuid in new[] { member.FatherUuid, member.MotherUuid })
            {
                FamilyTreeMember? parent = FindOther(member, parentUuid);
                if ((parent != null) && !IsGeneratedParent(parent))
                {
                    yield return parent;
                }
            }
        }

        /// <summary>
        /// 本人以外の人を UUID で探す（データの誤りで本人を指しているときは、いないものとする）。
        /// </summary>
        /// <param name="self">本人</param>
        /// <param name="uuid">探す UUID</param>
        /// <returns>見つかった人（いない・本人のときは null）</returns>
        private FamilyTreeMember? FindOther(FamilyTreeMember self, string uuid)
        {
            return uuid == self.Uuid ? null : Find(uuid);
        }
    }
}
