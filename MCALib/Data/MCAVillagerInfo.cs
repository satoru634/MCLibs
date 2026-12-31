using fNbt;
using System.IO;
using System.Text.Json.Serialization;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;
using MCALib.Resources;
using MCALib.Utils.Format;

namespace MCALib.Data
{
    /// <summary>
    /// MCA村人情報クラス
    /// </summary>
    /// <remarks>
    /// NBT は読み込み時に C 形式（MCA 7.7.x の形式）へ変換し（<see cref="McaEntityNormalizer"/>）、C 形式のキーだけを読む。
    /// MCA のキーが無いときは MCA の既定値を使い、例外にしない。
    /// 中間キャッシュ（JSON）に保存されるため、項目を変えたら <see cref="Utils.VillagerInfoGenerator.CacheSchemaVersion"/> を上げる。
    /// インベントリは <see cref="Inventory"/>・<see cref="Equipment"/> に入れ、基底クラスの <see cref="EntityInfoBase.ItemInfo"/> は使わない（空のまま）。
    /// </remarks>
    public class MCAVillagerInfo : EntityInfoBase
    {
        /// <summary>
        /// 性別（"male" / "female"）
        /// </summary>
        public string Gender { get; set; }

        /// <summary>
        /// プレイヤーごとのあだ名（プレイヤーの UUID → あだ名。C 形式のみ）
        /// </summary>
        public Dictionary<string, string> Nicknames { get; set; }

        /// <summary>
        /// 好感度
        /// </summary>
        public Dictionary<string, int> Hearts { get; set; }

        /// <summary>
        /// 気分
        /// </summary>
        public int Mood { get; set; }

        /// <summary>
        /// 年齢
        /// </summary>
        public CommonDefine.AgeState Age { get; set; }

        /// <summary>
        /// 赤ちゃんを持っているかどうか（妊娠中か）
        /// </summary>
        public bool HasBaby { get; set; }

        /// <summary>
        /// 赤ちゃんが男の子かどうか
        /// </summary>
        public bool IsBabyMale { get; set; }

        /// <summary>
        /// ゾンビ化の進行度（0 は感染していない）
        /// </summary>
        public float InfectionProgress { get; set; }

        /// <summary>
        /// 職業 ID（例: "mca:guard"。読み取れなかった場合は空文字）
        /// </summary>
        public string ProfessionId { get; set; }

        /// <summary>
        /// 職業の表示名（<see cref="MCAStrings.Culture"/> の言語。知らない職業は「未知の職業」）
        /// </summary>
        /// <remarks>
        /// 表示言語で変わるため、中間キャッシュ（JSON）には保存しない。CSV には出力する。
        /// </remarks>
        [JsonIgnore]
        public string Profession => MCAStrings.GetProfessionName(ProfessionId);

        /// <summary>
        /// 職業のレベル（1〜5。読み取れなかった場合は 0）
        /// </summary>
        public int ProfessionLevel { get; set; }

        /// <summary>
        /// 村人と交易済みかどうか
        /// </summary>
        public bool Traded { get; set; }

        /// <summary>
        /// 住んでいる村の ID（HomeVillage。どの村にも属していない場合は <see cref="CommonDefine.NoVillageId"/>）
        /// </summary>
        /// <remarks>
        /// 村人自身が持っている値をそのまま使う。村の住民リスト（mca_villages.dat の residentNames）から求めた
        /// <see cref="ResidenceVillageName"/> とは出どころが違うので、セーブデータの中で両者が食い違っていれば、ここも食い違う。
        /// </remarks>
        public int VillageId { get; set; }

        /// <summary>
        /// 住んでいる村の名前
        /// </summary>
        /// <remarks>
        /// VillagerInfoGenerator は、村の住民リスト（mca_villages.dat の residentNames）から設定する（住民でなければ "-"）。
        /// 村ごとの住民の選択（SelectVillagers）と同じ出どころで、<see cref="VillageId"/>（村人自身の HomeVillage）とは別に求める。
        /// </remarks>
        public string ResidenceVillageName { get; set; }

        /// <summary>
        /// 村人が覚えている家（ベッド）の位置（<c>Brain.memories</c> の <c>minecraft:home</c>。覚えていなければ null）
        /// </summary>
        public VillagerMemoryPosition? HomePosition { get; set; }

        /// <summary>
        /// 村人が覚えている職場（職業ブロック）の位置（<c>Brain.memories</c> の <c>minecraft:job_site</c>。覚えていなければ null）
        /// </summary>
        public VillagerMemoryPosition? JobSitePosition { get; set; }

        /// <summary>
        /// 村人が覚えている集会所（鐘）の位置（<c>Brain.memories</c> の <c>minecraft:meeting_point</c>。覚えていなければ null）
        /// </summary>
        public VillagerMemoryPosition? MeetingPointPosition { get; set; }

        /// <summary>
        /// 村人自身が家（ベッド）を覚えているか
        /// </summary>
        /// <remarks>
        /// 村の側の家の記録（<see cref="VillageInfo.ResidentHomeUuids"/>）も合わせて調べるときは、<see cref="Utils.VillagerInfoGenerator.HasHome"/> を使う。
        /// </remarks>
        [JsonIgnore]
        public bool HasHomeMemory => HomePosition != null;

        /// <summary>
        /// 性格の ID（例: "mca:friendly"）
        /// </summary>
        public string PersonalityId { get; set; }

        /// <summary>
        /// 変換前の性格の名前（A・B 形式の性格の名前。例: "witty"）。C 形式では空文字
        /// </summary>
        /// <remarks>
        /// 古い jar では、性格の表示名をこの名前で引く（変換で ID が変わる性格があるため）。
        /// </remarks>
        public string PersonalitySourceName { get; set; }

        /// <summary>
        /// 特性の ID の一覧（例: "mca:albinism"）
        /// </summary>
        public List<string> TraitIds { get; set; }

        /// <summary>
        /// 見た目（スキン生成に使う値）
        /// </summary>
        public VillagerAppearance Appearance { get; set; }

        /// <summary>
        /// 装備（手に持っているもの・身に着けているもの）
        /// </summary>
        public VillagerEquipment Equipment { get; set; }

        /// <summary>
        /// インベントリのアイテム（入っている順。空のスロットは含まない）
        /// </summary>
        public List<ItemStackInfo> Inventory { get; set; }

        /// <summary>
        /// 読み込んだときのデータの形式
        /// </summary>
        public McaDataFormat DataFormat { get; set; }

        /// <summary>
        /// アルビノかどうか（特性 <see cref="CommonDefine.AlbinismTraitId"/> を持つか）
        /// </summary>
        [JsonIgnore]
        public bool IsAlbino => HasTrait(CommonDefine.AlbinismTraitId);

        /// <summary>
        /// オッドアイかどうか（特性 <see cref="CommonDefine.HeterochromiaTraitId"/> を持つか）
        /// </summary>
        [JsonIgnore]
        public bool IsHeterochromia => HasTrait(CommonDefine.HeterochromiaTraitId);

        /// <summary>
        /// 検索用キー
        /// </summary>
        public string SearchKey { get; set; }

        /// <summary>
        /// デフォルトコンストラクタ
        /// </summary>
        public MCAVillagerInfo() : base()
        {
            Gender = "";
            Nicknames = new Dictionary<string, string>();
            Hearts = new Dictionary<string, int>();
            Mood = 15;
            Age = CommonDefine.AgeState.Adult;
            HasBaby = false;
            IsBabyMale = false;
            InfectionProgress = 0.0F;
            ProfessionId = "";
            ProfessionLevel = 0;
            Traded = false;
            VillageId = CommonDefine.NoVillageId;
            HomePosition = null;
            JobSitePosition = null;
            MeetingPointPosition = null;
            ResidenceVillageName = "-";
            PersonalityId = CommonDefine.UnassignedPersonalityId;
            PersonalitySourceName = "";
            TraitIds = new List<string>();
            Appearance = new VillagerAppearance();
            Equipment = new VillagerEquipment();
            Inventory = new List<ItemStackInfo>();
            DataFormat = McaDataFormat.V1;
            SearchKey = "";
        }

        /// <summary>
        /// コピーコンストラクタ
        /// </summary>
        /// <param name="info"></param>
        public MCAVillagerInfo(MCAVillagerInfo info)
        {
            Gender = info.Gender;
            Nicknames = new Dictionary<string, string>(info.Nicknames);
            Hearts = new Dictionary<string, int>(info.Hearts);
            Mood = info.Mood;
            Age = info.Age;
            HasBaby = info.HasBaby;
            IsBabyMale = info.IsBabyMale;
            InfectionProgress = info.InfectionProgress;
            ProfessionId = info.ProfessionId;
            ProfessionLevel = info.ProfessionLevel;
            Traded = info.Traded;
            VillageId = info.VillageId;
            HomePosition = info.HomePosition;
            JobSitePosition = info.JobSitePosition;
            MeetingPointPosition = info.MeetingPointPosition;
            ResidenceVillageName = info.ResidenceVillageName;
            PersonalityId = info.PersonalityId;
            PersonalitySourceName = info.PersonalitySourceName;
            TraitIds = new List<string>(info.TraitIds);
            Appearance = new VillagerAppearance(info.Appearance);
            Equipment = new VillagerEquipment(info.Equipment);
            Inventory = info.Inventory.Select(item => new ItemStackInfo(item)).ToList();
            DataFormat = info.DataFormat;
            SearchKey = info.SearchKey;
            UUID = info.UUID;
            Name = info.Name;
            CoordinatePos = new Point3D(info.CoordinatePos);
            RegionPos = new PointXZ(info.RegionPos);
            ChunkPos = new PointXZ(info.ChunkPos);
            WorldChunkPos = new PointXZ(info.WorldChunkPos);
        }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="entity">エンティティデータ(NBTフォーマット。A・B・C のどの形式でもよい。変更しない)</param>
        /// <param name="playerUUID">プレイヤーのUUID</param>
        /// <param name="regionPos">リージョン座標</param>
        /// <param name="chunkPos">チャンク座標</param>
        /// <param name="worldChunkPos">ワールドチャンク座標</param>
        /// <param name="itemReader">アイテムの読み取り（ワールドの Minecraft のバージョンに合うもの。省略時は 1.20.4 までの形式）</param>
        /// <exception cref="InvalidDataException">エンティティが compound でないとき、座標（Pos）または UUID が読めないとき</exception>
        public MCAVillagerInfo(in NbtTag entity, string playerUUID, PointXZ regionPos, PointXZ chunkPos, PointXZ worldChunkPos, IItemStackReader? itemReader = null) : this()
        {
            if (entity is not NbtCompound compound)
            {
                throw new InvalidDataException("村人のエンティティが compound ではありません。");
            }

            // C 形式に変換してから読む
            McaNormalizationResult normalized = McaEntityNormalizer.Normalize(compound);
            NbtCompound data = normalized.Data;
            DataFormat = normalized.SourceFormat;
            PersonalitySourceName = normalized.SourcePersonalityName;

            // 村人の座標を初期化
            CoordinatePos = ReadPosition(data);

            // リージョン、チャンク、ワールドチャンクの座標を初期化
            RegionPos = regionPos;
            ChunkPos = chunkPos;
            WorldChunkPos = worldChunkPos;

            // 村人情報を初期化
            InitVillagerData(data, playerUUID);

            // 村人の装備とインベントリーを取得
            IItemStackReader reader = itemReader ?? TagItemStackReader.Instance;
            Equipment = new VillagerEquipment(data, reader);
            Inventory = ReadInventory(NbtValueReader.GetList(data, "Inventory"), reader);

            // 検索キーを生成
            GenerateSearchKey();
        }

        /// <summary>
        /// 住んでいる村の名前を登録する。
        /// </summary>
        /// <param name="regidentList">住民リスト</param>
        public void RecordResidenceVillageName(Dictionary<string, string> regidentList)
        {
            // 住んでいる村の名前を登録する
            if (regidentList.ContainsKey(UUID))
            {
                ResidenceVillageName = regidentList[UUID];
            }

            return;
        }

        /// <summary>
        /// 指定したプレイヤーに対する好感度を取得する。
        /// </summary>
        /// <param name="playerUUID">プレイヤーのUUID</param>
        /// <returns>好感度(記録がない場合は0)</returns>
        public int GetHearts(string playerUUID)
        {
            return Hearts.TryGetValue(playerUUID, out int hearts) ? hearts : 0;
        }

        /// <summary>
        /// 指定したプレイヤーが付けたあだ名を取得する。
        /// </summary>
        /// <param name="playerUUID">プレイヤーのUUID</param>
        /// <returns>あだ名(付けていない場合は空文字)</returns>
        public string GetNickname(string playerUUID)
        {
            return Nicknames.TryGetValue(playerUUID, out string? nickname) ? nickname : "";
        }

        /// <summary>
        /// 特性を持っているかどうかを返す。
        /// </summary>
        /// <param name="traitId">特性の ID（C 形式。例: "mca:albinism"）</param>
        /// <returns>持っていれば true</returns>
        public bool HasTrait(string traitId)
        {
            return TraitIds.Contains(traitId);
        }

        /// <summary>
        /// 村人の要約情報を取得する。
        /// </summary>
        /// <param name="playerUUID">プレイヤーのUUID</param>
        /// <returns>村人の要約情報</returns>
        public Dictionary<string, string> GetSummary(string playerUUID)
        {
            Dictionary<string, string> summary = new Dictionary<string, string>
            {
                { "VillagerName", Name },
                { "Gender", MCAStrings.GetGenderName(Gender) },
                { "UUID", UUID },
                { "Hearts", GetHearts(playerUUID).ToString() },
                { "Mood", Mood.ToString() },
                { "Profession", Profession },
                { "ResidenceVillageName", ResidenceVillageName },
                { "Position", GeneratePositionString() },
            };

            return summary;
        }

        /// <summary>
        /// 座標（Pos）を読む。
        /// </summary>
        /// <param name="data">村人の NBT</param>
        /// <returns>座標（四捨五入した整数）</returns>
        /// <exception cref="InvalidDataException">Pos が無い・要素が 3 つでない・座標が有限の整数の範囲に無いとき</exception>
        private static Point3D ReadPosition(NbtCompound data)
        {
            NbtList? pos = NbtValueReader.GetList(data, "Pos");
            if ((pos == null) || (pos.Count < 3) || !pos.All(NbtValueReader.IsNumeric))
            {
                throw new InvalidDataException("村人の座標（Pos）を読めません。");
            }

            NbtValueReader.TryGetNumber(pos[0], out double x);
            NbtValueReader.TryGetNumber(pos[1], out double y);
            NbtValueReader.TryGetNumber(pos[2], out double z);
            if (!IsValidCoordinate(x) || !IsValidCoordinate(y) || !IsValidCoordinate(z))
            {
                throw new InvalidDataException("村人の座標（Pos）が範囲外です。");
            }

            return new Point3D((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(z));
        }

        /// <summary>
        /// 座標の値を整数に丸められるかどうかを返す（NaN・無限大・int の範囲外は不可）。
        /// </summary>
        /// <param name="value">座標の値</param>
        /// <returns>丸められるなら true</returns>
        private static bool IsValidCoordinate(double value)
        {
            return double.IsFinite(value) && (Math.Round(value) >= int.MinValue) && (Math.Round(value) <= int.MaxValue);
        }

        /// <summary>
        /// 村人のデータを初期化する。
        /// </summary>
        /// <param name="data">C 形式の村人の NBT</param>
        /// <param name="playerUUID">プレイヤーのUUID</param>
        /// <exception cref="InvalidDataException">UUID が 4 要素の整数配列でないとき</exception>
        private void InitVillagerData(NbtCompound data, string playerUUID)
        {
            // UUID は村人を見分ける必須の情報（スキン画像のファイル名にも使う）なので、読めなければ無効なデータとする
            int[] uuid = NbtValueReader.GetIntArray(data, "UUID");
            if (uuid.Length != 4)
            {
                throw new InvalidDataException("村人の UUID を読めません。");
            }

            // 村人の基本情報を取得
            UUID = CommonLib.ConvertUUID(uuid);
            Name = NbtValueReader.GetString(data, "villagerName");
            Gender = ReadGender(data);

            // プレイヤーとの記憶(好感度)がある場合だけ登録する
            NbtCompound? memory = NbtValueReader.GetCompound(NbtValueReader.GetCompound(data, "Memories"), playerUUID);
            if ((memory != null) && memory.Contains("hearts"))
            {
                Hearts[playerUUID] = NbtValueReader.GetInt(memory, "hearts");
            }

            // プレイヤーごとのあだ名（文字列の値だけ）
            NbtCompound? nicknames = NbtValueReader.GetCompound(data, "nicknames");
            if (nicknames != null)
            {
                foreach (NbtTag tag in nicknames.Tags)
                {
                    if ((tag is NbtString nickname) && !string.IsNullOrEmpty(tag.Name))
                    {
                        Nicknames[tag.Name] = nickname.Value ?? "";
                    }
                }
            }

            Mood = NbtValueReader.GetInt(data, "Mood");
            Age = (CommonDefine.AgeState)NbtValueReader.GetInt(data, "AgeState");
            HasBaby = NbtValueReader.GetBool(data, "HasBaby");
            IsBabyMale = NbtValueReader.GetBool(data, "IsBabyMale");
            InfectionProgress = NbtValueReader.GetFloat(data, "InfectionProgress");
            Traded = NbtValueReader.GetInt(data, "Xp") > 0;
            VillageId = NbtValueReader.GetInt(data, "HomeVillage", CommonDefine.NoVillageId);

            // 家・職場・集会所の位置（村人の記憶）
            NbtCompound? brainMemories = NbtValueReader.GetCompound(NbtValueReader.GetCompound(data, "Brain"), "memories");
            HomePosition = ReadMemoryPosition(brainMemories, "minecraft:home");
            JobSitePosition = ReadMemoryPosition(brainMemories, "minecraft:job_site");
            MeetingPointPosition = ReadMemoryPosition(brainMemories, "minecraft:meeting_point");

            // 村人の職業 ID とレベルを取得（表示名は Profession で表示言語に合わせて求める）
            NbtCompound? villagerData = NbtValueReader.GetCompound(data, "VillagerData");
            ProfessionId = NbtValueReader.GetString(villagerData, "profession");
            ProfessionLevel = NbtValueReader.GetInt(villagerData, "level");

            // 性格と特性
            PersonalityId = NbtValueReader.GetString(data, "Personality", CommonDefine.UnassignedPersonalityId);
            NbtCompound? traits = NbtValueReader.GetCompound(data, "Traits");
            if (traits != null)
            {
                TraitIds = traits.Names.Where(name => !string.IsNullOrEmpty(name)).ToList();
            }

            // 村人のスキンに関する情報を取得
            Appearance = new VillagerAppearance(data);
            return;
        }

        /// <summary>
        /// 位置の記憶を読む（<c>Brain.memories.&lt;キー&gt;.value</c> の <c>pos</c> と <c>dimension</c>）。
        /// </summary>
        /// <param name="memories">村人の記憶（<c>Brain.memories</c>。無ければ null）</param>
        /// <param name="key">記憶のキー（例: minecraft:home）</param>
        /// <returns>位置（記憶が無い・<c>pos</c> が 3 要素の整数配列でなければ null）</returns>
        private static VillagerMemoryPosition? ReadMemoryPosition(NbtCompound? memories, string key)
        {
            NbtCompound? value = NbtValueReader.GetCompound(NbtValueReader.GetCompound(memories, key), "value");
            int[] pos = NbtValueReader.GetIntArray(value, "pos");
            return (pos.Length == 3) ? new VillagerMemoryPosition(pos[0], pos[1], pos[2], NbtValueReader.GetString(value, "dimension")) : null;
        }

        /// <summary>
        /// 性別を読む。Gender が男性（1）・女性（2）ならその値を使い、
        /// 未設定（0）・中性（3）・無い・読めないときはエンティティ ID（mca:male_villager / mca:female_villager）から求める。
        /// </summary>
        /// <param name="data">C 形式の村人の NBT</param>
        /// <returns>"male" または "female"</returns>
        private static string ReadGender(NbtCompound data)
        {
            return NbtValueReader.GetInt(data, "Gender") switch
            {
                CommonDefine.GenderMale => "male",
                CommonDefine.GenderFemale => "female",
                _ => NbtValueReader.GetString(data, "id") == CommonDefine.MaleVillagerEntityId ? "male" : "female",
            };
        }

        /// <summary>
        /// 村人のインベントリーを読む。空のスロット（{}）は読み飛ばす。
        /// </summary>
        /// <param name="inventory">インベントリー(NBTフォーマット。無いときは null)</param>
        /// <param name="itemReader">アイテムの読み取り</param>
        /// <returns>インベントリーのアイテム</returns>
        private static List<ItemStackInfo> ReadInventory(NbtList? inventory, IItemStackReader itemReader)
        {
            List<ItemStackInfo> items = new List<ItemStackInfo>();
            if (inventory == null)
            {
                return items;
            }

            foreach (NbtTag tag in inventory)
            {
                ItemStackInfo? item = itemReader.Read(tag);
                if (item != null)
                {
                    items.Add(item);
                }
            }

            return items;
        }

        /// <summary>
        /// 村人の検索キーを生成する。
        /// </summary>
        /// <remarks>
        /// 中間キャッシュに保存されるため、表示言語に依存しない値（年齢の段階の名前、職業 ID）で作る。
        /// </remarks>
        private void GenerateSearchKey()
        {
            SearchKey = $"<Gender:{Gender}>";
            SearchKey += $"<Age:{Age}>";
            SearchKey += $"<HasBaby:{HasBaby}>";
            SearchKey += $"<Traded:{Traded}>";
            SearchKey += $"<Profession:{ProfessionId}>";
            return;
        }

        /// <summary>
        /// 村人の位置情報を文字列として生成する。
        /// </summary>
        /// <returns>位置情報</returns>
        private string GeneratePositionString()
        {
            string pos = $"R({RegionPos.ToString()}), ";
            pos += $"C({WorldChunkPos.ToString()}), ";
            pos += $"B({CoordinatePos.ToString()})";
            return pos;
        }
    }
}
