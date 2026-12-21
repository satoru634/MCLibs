namespace MCALib.Data
{
    /// <summary>
    /// 家系図の結婚の状態（MCA の RelationshipState。値は家系図の marriageState と同じ）
    /// </summary>
    /// <remarks>
    /// 範囲外の値は、MCA の <c>RelationshipState.byId</c> と同じく <see cref="Single"/> として扱う。
    /// </remarks>
    public enum McaRelationshipState
    {
        /// <summary>
        /// 未婚（生まれたときの状態）
        /// </summary>
        Single = 0,

        /// <summary>
        /// 約束済み
        /// </summary>
        Promised = 1,

        /// <summary>
        /// 婚約中（spouse に相手が入る）
        /// </summary>
        Engaged = 2,

        /// <summary>
        /// 村人と結婚
        /// </summary>
        MarriedToVillager = 3,

        /// <summary>
        /// プレイヤーと結婚
        /// </summary>
        MarriedToPlayer = 4,

        /// <summary>
        /// 配偶者と死別
        /// </summary>
        Widow = 5,
    }
}
