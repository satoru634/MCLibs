namespace MCToolsCommonLib.BaseData
{
    /// <summary>
    /// チャンクの1列（X・Z の1マス）の、上から見たときのブロック
    /// </summary>
    /// <param name="Block">いちばん上のブロック（水面なら minecraft:water）</param>
    /// <param name="Y">ブロックの Y 座標</param>
    /// <param name="Biome">バイオームの ID（分からなければ空文字）</param>
    /// <param name="WaterDepth">水面から水底までの深さ（水のブロックの数。水面でなければ 0）</param>
    public sealed record SurfaceColumn(BlockState Block, int Y, string Biome, int WaterDepth);

    /// <summary>
    /// 1つのチャンクの、上から見たときのブロック（16×16 列。<see cref="Utils.ChunkSurfaceReader"/> で読む）
    /// </summary>
    public sealed class ChunkSurface
    {
        /// <summary>
        /// チャンクの1辺の長さ（ブロック）
        /// </summary>
        public const int Size = 16;

        /// <summary>
        /// 列（z * 16 + x の順。ブロックが無い列は null）
        /// </summary>
        private readonly SurfaceColumn?[] _columns;

        /// <summary>
        /// チャンクの X 座標（ワールド全体での番号。ブロックの X 座標 ÷ 16）
        /// </summary>
        public int ChunkX { get; }

        /// <summary>
        /// チャンクの Z 座標（ワールド全体での番号。ブロックの Z 座標 ÷ 16）
        /// </summary>
        public int ChunkZ { get; }

        /// <summary>
        /// 列を取得する。
        /// </summary>
        /// <param name="x">チャンクの中の X（0～15）</param>
        /// <param name="z">チャンクの中の Z（0～15）</param>
        /// <returns>列（奈落まで空気など、出すブロックが無ければ null）</returns>
        public SurfaceColumn? this[int x, int z]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(x);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Size);
                ArgumentOutOfRangeException.ThrowIfNegative(z);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(z, Size);
                return _columns[(z * Size) + x];
            }
        }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="chunkX">チャンクの X 座標</param>
        /// <param name="chunkZ">チャンクの Z 座標</param>
        /// <param name="columns">列（z * 16 + x の順に 256 個）</param>
        internal ChunkSurface(int chunkX, int chunkZ, SurfaceColumn?[] columns)
        {
            ChunkX = chunkX;
            ChunkZ = chunkZ;
            _columns = columns;
        }
    }
}
