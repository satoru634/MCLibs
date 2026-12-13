namespace MCALib.Data
{
    /// <summary>
    /// MCA Reborn の村人のデータの形式（1.20.1 版）
    /// </summary>
    /// <remarks>
    /// 形式は村人1人ごとに判定する（1つのワールドに新旧の形式が混ざることがあるため）。
    /// 判定は <see cref="Utils.Format.McaFormatDetector"/>、新形式への変換は <see cref="Utils.Format.McaEntityNormalizer"/> で行う。
    /// </remarks>
    public enum McaDataFormat
    {
        /// <summary>
        /// A 形式（旧形式。7.6.12〜7.6.27）。キーは camelCase・snake_case
        /// </summary>
        Legacy,

        /// <summary>
        /// B 形式（中間形式。7.6.28-beta.1〜beta.10）。見た目のキー（HairColor・HairStyle・Skin など）だけ新しい名前で、そのほかは A 形式と同じ
        /// </summary>
        Transitional,

        /// <summary>
        /// C 形式（新形式。7.7.0-beta.1 以降）。MCADataVersion が 1
        /// </summary>
        V1,

        /// <summary>
        /// 未知の新しい形式（MCADataVersion が 2 以上）。変換せず、C 形式として読む
        /// </summary>
        Unknown,
    }
}
