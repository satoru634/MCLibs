namespace MCALib.Data
{
    /// <summary>
    /// 村人が覚えている位置（家・職場・集会所）
    /// </summary>
    /// <remarks>
    /// 中間キャッシュ（JSON）に保存されるため、項目を変えたら <see cref="Utils.VillagerInfoGenerator.CacheSchemaVersion"/> を上げる。
    /// </remarks>
    /// <param name="X">ブロックの X 座標</param>
    /// <param name="Y">ブロックの Y 座標</param>
    /// <param name="Z">ブロックの Z 座標</param>
    /// <param name="Dimension">ディメンションの ID（例: minecraft:overworld。セーブデータに無ければ空文字）</param>
    public sealed record VillagerMemoryPosition(int X, int Y, int Z, string Dimension);
}
