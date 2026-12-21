using fNbt;
using MCToolsCommonLib.Common;

namespace MCALib.Data
{
    /// <summary>
    /// 家系図（data/MCA-FamilyTree.dat）の1人分（村人・プレイヤー。死亡した村人も残る）
    /// </summary>
    /// <remarks>
    /// UUID はすべて小文字のハイフン区切りの文字列にそろえる。相手がいない（UUID が 0 または読めない）ときは空文字。
    /// </remarks>
    public sealed class FamilyTreeMember
    {
        /// <summary>
        /// MCA の性別の値（gender）：未設定。範囲外の値もこれにする（MCA の <c>Gender.byId</c> と同じ）
        /// </summary>
        public const int GenderUnassigned = 0;

        /// <summary>
        /// MCA の性別の値（gender）：中性
        /// </summary>
        public const int GenderNeutral = 3;

        /// <summary>
        /// UUID
        /// </summary>
        public string Uuid { get; }

        /// <summary>
        /// 名前（家系図に記録された名前。空のこともある）
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// MCA の性別の値（0 = 未設定、<see cref="CommonDefine.GenderMale"/> = 男性、<see cref="CommonDefine.GenderFemale"/> = 女性、3 = 中性）
        /// </summary>
        public int Gender { get; }

        /// <summary>
        /// プレイヤーか
        /// </summary>
        public bool IsPlayer { get; }

        /// <summary>
        /// 死亡しているか
        /// </summary>
        public bool IsDeceased { get; }

        /// <summary>
        /// 父の UUID（いなければ空文字）
        /// </summary>
        public string FatherUuid { get; }

        /// <summary>
        /// 母の UUID（いなければ空文字）
        /// </summary>
        public string MotherUuid { get; }

        /// <summary>
        /// 配偶者（婚約中・約束済みの相手、死別した相手を含む）の UUID（いなければ空文字）
        /// </summary>
        public string SpouseUuid { get; }

        /// <summary>
        /// 結婚の状態
        /// </summary>
        public McaRelationshipState RelationshipState { get; }

        /// <summary>
        /// 子どもの UUID（家系図に記録された順。重なりと空の UUID は除く。変更できない）
        /// </summary>
        public IReadOnlyList<string> ChildUuids { get; }

        /// <summary>
        /// 既婚か（MCA の <c>isMarried()</c> と同じく、村人と結婚・プレイヤーと結婚のとき）
        /// </summary>
        public bool IsMarried => (RelationshipState == McaRelationshipState.MarriedToVillager) || (RelationshipState == McaRelationshipState.MarriedToPlayer);

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="uuid">UUID</param>
        /// <param name="name">名前</param>
        /// <param name="gender">MCA の性別の値（範囲外は未設定にする）</param>
        /// <param name="isPlayer">プレイヤーか</param>
        /// <param name="isDeceased">死亡しているか</param>
        /// <param name="fatherUuid">父の UUID（いなければ空文字）</param>
        /// <param name="motherUuid">母の UUID（いなければ空文字）</param>
        /// <param name="spouseUuid">配偶者の UUID（いなければ空文字）</param>
        /// <param name="relationshipState">結婚の状態</param>
        /// <param name="childUuids">子どもの UUID</param>
        public FamilyTreeMember(string uuid, string name, int gender, bool isPlayer, bool isDeceased,
            string fatherUuid, string motherUuid, string spouseUuid, McaRelationshipState relationshipState, IEnumerable<string> childUuids)
        {
            Uuid = NormalizeUuid(uuid);
            Name = name;
            Gender = (gender >= GenderUnassigned) && (gender <= GenderNeutral) ? gender : GenderUnassigned;
            IsPlayer = isPlayer;
            IsDeceased = isDeceased;
            FatherUuid = NormalizeUuid(fatherUuid);
            MotherUuid = NormalizeUuid(motherUuid);
            SpouseUuid = NormalizeUuid(spouseUuid);
            RelationshipState = Enum.IsDefined(relationshipState) ? relationshipState : McaRelationshipState.Single;
            ChildUuids = childUuids.Select(NormalizeUuid).Where(child => child.Length > 0).Distinct().ToList().AsReadOnly();
        }

        /// <summary>
        /// 家系図の1人分の NBT から作る（キーが無い・型が違うときは、MCA の既定値にする）。
        /// </summary>
        /// <param name="uuid">UUID（家系図の data の中のキー）</param>
        /// <param name="nbt">1人分の NBT</param>
        /// <returns>家系図の1人分</returns>
        public static FamilyTreeMember FromNbt(string uuid, NbtCompound nbt)
        {
            List<string> children = new List<string>();
            foreach (NbtTag child in NbtValueReader.GetList(nbt, "children") ?? new NbtList())
            {
                children.Add(ReadUuid(child, "uuid"));
            }

            int state = NbtValueReader.GetInt(nbt, "marriageState");
            return new FamilyTreeMember(
                uuid,
                NbtValueReader.GetString(nbt, "name"),
                NbtValueReader.GetInt(nbt, "gender"),
                NbtValueReader.GetBool(nbt, "isPlayer"),
                NbtValueReader.GetBool(nbt, "isDeceased"),
                ReadUuid(nbt, "father"),
                ReadUuid(nbt, "mother"),
                ReadUuid(nbt, "spouse"),
                (McaRelationshipState)state,
                children);
        }

        /// <summary>
        /// UUID（int 4つ）を読む。
        /// </summary>
        /// <param name="tag">読む NBT</param>
        /// <param name="key">キー</param>
        /// <returns>UUID（無い・読めない・0 のときは空文字）</returns>
        private static string ReadUuid(NbtTag tag, string key)
        {
            int[] uuid = NbtValueReader.GetIntArray(tag, key);
            return (uuid.Length == 4) && uuid.Any(part => part != 0) ? CommonLib.ConvertUUID(uuid) : "";
        }

        /// <summary>
        /// UUID の文字列を小文字にそろえる（0 の UUID は空文字にする）。
        /// </summary>
        /// <param name="uuid">UUID</param>
        /// <returns>そろえた UUID</returns>
        internal static string NormalizeUuid(string? uuid)
        {
            string normalized = (uuid ?? "").Trim().ToLowerInvariant();
            return normalized == "00000000-0000-0000-0000-000000000000" ? "" : normalized;
        }
    }
}
