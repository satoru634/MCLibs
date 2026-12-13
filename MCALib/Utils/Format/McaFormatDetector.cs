using fNbt;
using MCALib.Data;
using MCToolsCommonLib.Common;

namespace MCALib.Utils.Format
{
    /// <summary>
    /// MCA Reborn の村人の NBT から、データの形式（<see cref="McaDataFormat"/>）を判定する。
    /// </summary>
    /// <remarks>
    /// 判定の規則は docs/mca-version-differences.md（利用側ツール）の 2.2 のとおり。
    /// <code>
    /// MCADataVersion（数値）がある
    ///     値が 1         → C 形式（V1）
    ///     値が 2 以上    → 未知の新しい形式（Unknown）
    /// MCADataVersion が無い（または 0 以下）
    ///     HairColor・HairStyle・Skin のどれかがある → B 形式（Transitional）
    ///     どれも無い                               → A 形式（Legacy）
    /// </code>
    /// MCA 自身（McaDataFixers.getVersion）と同じく、数値でない MCADataVersion は無いものとして扱う。
    /// </remarks>
    public static class McaFormatDetector
    {
        /// <summary>
        /// データの形式のバージョンを持つキー
        /// </summary>
        public const string DataVersionKey = "MCADataVersion";

        /// <summary>
        /// C 形式の MCADataVersion の値（MCA 7.7.x の McaDataFixers.CURRENT_VERSION）
        /// </summary>
        public const int CurrentDataVersion = 1;

        /// <summary>
        /// B 形式で増えたキー。どれかがあれば B 形式と判定する
        /// </summary>
        private static readonly string[] TransitionalKeys = ["HairColor", "HairStyle", "Skin"];

        /// <summary>
        /// NBT からデータの形式を判定する。
        /// </summary>
        /// <param name="entity">村人のエンティティの NBT（compound）</param>
        /// <returns>データの形式</returns>
        static public McaDataFormat Detect(NbtCompound entity)
        {
            int version = GetDataVersion(entity);
            if (version > CurrentDataVersion)
            {
                return McaDataFormat.Unknown;
            }

            if (version == CurrentDataVersion)
            {
                return McaDataFormat.V1;
            }

            return TransitionalKeys.Any(entity.Contains) ? McaDataFormat.Transitional : McaDataFormat.Legacy;
        }

        /// <summary>
        /// MCADataVersion の値を取得する。
        /// </summary>
        /// <param name="entity">村人のエンティティの NBT（compound）</param>
        /// <returns>MCADataVersion の値。無いとき・数値でないときは 0</returns>
        static public int GetDataVersion(NbtCompound entity)
        {
            return NbtValueReader.GetInt(entity, DataVersionKey, 0);
        }
    }
}
