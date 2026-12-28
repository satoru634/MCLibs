namespace MCALib.Data
{
    /// <summary>
    /// 村人が結婚できない理由（MCA が村人どうしを結婚させるときの条件のうち、当てはまらないもの）
    /// </summary>
    /// <remarks>
    /// 並びは MCA が条件を確かめる順。複数当てはまるときは、先のものを理由とする。
    /// </remarks>
    public enum MarriageObstacle
    {
        /// <summary>
        /// 結婚できない理由は無い
        /// </summary>
        None = 0,

        /// <summary>
        /// 大人ではない
        /// </summary>
        NotAdult,

        /// <summary>
        /// 結婚している
        /// </summary>
        Married,

        /// <summary>
        /// 婚約している
        /// </summary>
        Engaged,

        /// <summary>
        /// 約束している
        /// </summary>
        Promised,

        /// <summary>
        /// 性別と好み（特性）が合わない
        /// </summary>
        NotAttracted,

        /// <summary>
        /// 親族である（本人どうしのときも）
        /// </summary>
        Relative,
    }
}
