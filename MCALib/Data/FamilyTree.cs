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
    /// 作った後は変わらないので、ほかのスレッドから読んでもよい。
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
