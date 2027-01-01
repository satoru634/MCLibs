namespace MCALib.Data
{
    /// <summary>
    /// 墓石1つ（<c>data/mca_graveyard.dat</c> と、墓石のブロックのデータから作る）
    /// </summary>
    /// <param name="X">ブロックの X 座標</param>
    /// <param name="Y">ブロックの Y 座標</param>
    /// <param name="Z">ブロックの Z 座標</param>
    /// <param name="IsFilled">村人が眠っているか（false なら空いている墓石）</param>
    public sealed record Tombstone(int X, int Y, int Z, bool IsFilled)
    {
        /// <summary>
        /// 眠っている人の UUID（小文字。空いている墓石・墓石のブロックを読めないときは空文字）
        /// </summary>
        public string Uuid { get; init; } = "";

        /// <summary>
        /// 眠っている人の名前（空いている墓石・墓石のブロックを読めないときは空文字）
        /// </summary>
        public string Name { get; init; } = "";
    }
}
