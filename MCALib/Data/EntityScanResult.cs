namespace MCALib.Data
{
    /// <summary>
    /// <see cref="Utils.EntityScanner"/> の結果
    /// </summary>
    /// <param name="Entities">範囲内のエンティティ（リージョンファイルの名前順・チャンクの順・チャンクの中の順。乗り物の後にその乗客が続く）</param>
    /// <param name="SkippedEntityCount">座標（<c>Pos</c>）が読めず、範囲の内外を決められなかったエンティティの数（乗客はその後もたどる）</param>
    /// <param name="FailedRegionFiles">開けなかったリージョンファイルのパス（ほかのファイルは読む）</param>
    public sealed record EntityScanResult(IReadOnlyList<ScannedEntity> Entities, int SkippedEntityCount, IReadOnlyList<string> FailedRegionFiles);
}
