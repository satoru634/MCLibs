using System.Globalization;
using System.IO;
using System.Text.Json;
using fNbt;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Utils;
using OpenCvSharp;

namespace MCModelRenderer.Utils
{
    /// <summary>
    /// 1つのリージョン（512×512 ブロック）の地形の画像
    /// </summary>
    /// <param name="RegionX">リージョンの X 座標（ブロックの X 座標 ÷ 512）</param>
    /// <param name="RegionZ">リージョンの Z 座標（ブロックの Z 座標 ÷ 512）</param>
    /// <param name="ImagePath">画像（PNG。1ブロック＝1画素で、左上が北西。地形の無いところは透明）のパス</param>
    public sealed record TerrainTile(int RegionX, int RegionZ, string ImagePath)
    {
        /// <summary>
        /// 画像の1辺の長さ（画素＝ブロック）
        /// </summary>
        public const int Size = 512;

        /// <summary>
        /// 画像の左端のブロックの X 座標
        /// </summary>
        public int BlockX => RegionX * Size;

        /// <summary>
        /// 画像の上端のブロックの Z 座標
        /// </summary>
        public int BlockZ => RegionZ * Size;
    }

    /// <summary>
    /// 地形の画像を作った結果
    /// </summary>
    /// <param name="Tiles">画像（リージョンファイルが無いところは入らない）</param>
    /// <param name="FailedRegionFiles">画像を作れなかった（開けない・画像を保存できない）リージョンファイルのパス</param>
    public sealed record TerrainMapResult(IReadOnlyList<TerrainTile> Tiles, IReadOnlyList<string> FailedRegionFiles)
    {
        /// <summary>
        /// キャンセルされたか（<see cref="Tiles"/> には、それまでに用意できた画像だけが入る）
        /// </summary>
        public bool IsCanceled { get; init; }
    }

    /// <summary>
    /// ブロックのリージョンファイル（region/r.&lt;x&gt;.&lt;z&gt;.mca）から、上から見た地形の画像を作る
    /// </summary>
    /// <remarks>
    /// <para>ゲームの地図と同じく、北隣の列より高ければ明るく、低ければ暗くする。水は、深いほど暗くする。</para>
    /// <para>画像はリージョンごとに PNG で保存し、リージョンファイル・jar・色の求め方が変わるまで使い回す。</para>
    /// </remarks>
    public sealed class TerrainMapRenderer
    {
        /// <summary>
        /// 画像の作り方のバージョン（作り方を変えたら増やす。保存した画像を使わなくなる）
        /// </summary>
        private const int FormatVersion = 1;

        /// <summary>
        /// 1リージョンのチャンクの数（1辺）
        /// </summary>
        private const int ChunksPerRegion = TerrainTile.Size / ChunkSurface.Size;

        /// <summary>
        /// 北隣の列より高いときの明るさ（ゲームの地図と同じ。255 が元の色）
        /// </summary>
        private const int HigherBrightness = 255;

        /// <summary>
        /// 北隣の列と同じ高さのときの明るさ
        /// </summary>
        private const int FlatBrightness = 220;

        /// <summary>
        /// 北隣の列より低いときの明るさ
        /// </summary>
        private const int LowerBrightness = 180;

        /// <summary>
        /// いちばん深い水の明るさ
        /// </summary>
        private const int DeepestWaterBrightness = 140;

        /// <summary>
        /// 水が1ブロック深くなるごとに暗くする量
        /// </summary>
        private const int WaterDepthStep = 4;

        /// <summary>
        /// ブロックの色
        /// </summary>
        private readonly BlockColorProvider _colors;

        /// <summary>
        /// リージョンファイルのフォルダ
        /// </summary>
        private readonly string _regionDirectory;

        /// <summary>
        /// 画像を保存するフォルダ
        /// </summary>
        private readonly string _cacheDirectory;

        /// <summary>
        /// この高さから下を描く（null なら、いちばん上から）
        /// </summary>
        private readonly int? _maxY;

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="colors">ブロックの色（破棄は呼び出し側で行う）</param>
        /// <param name="regionDirectory">リージョンファイルのフォルダ（ディメンションの <c>region</c>）</param>
        /// <param name="cacheDirectory">画像を保存するフォルダ（ワールドとディメンションごとに分ける）</param>
        /// <param name="maxY">この高さから下を描く（ネザーのように天井のあるディメンションのため。null なら、いちばん上から）</param>
        public TerrainMapRenderer(BlockColorProvider colors, string regionDirectory, string cacheDirectory, int? maxY = null)
        {
            ArgumentNullException.ThrowIfNull(colors);
            ArgumentNullException.ThrowIfNull(regionDirectory);
            ArgumentNullException.ThrowIfNull(cacheDirectory);
            _colors = colors;
            _regionDirectory = regionDirectory;
            _cacheDirectory = cacheDirectory;
            _maxY = maxY;
        }

        /// <summary>
        /// 範囲にかかるリージョンの画像を、別のスレッドで作る（保存した画像が使えれば、それを返す）。
        /// </summary>
        /// <remarks>
        /// 新しく作った画像があれば、求めたブロックの色も保存する（<see cref="BlockColorProvider.Save"/>）。
        /// キャンセルされたときは例外にせず、<see cref="TerrainMapResult.IsCanceled"/> で知らせる（別のスレッドの処理から例外を出すと、デバッガーがそこで止まるため）。
        /// </remarks>
        /// <param name="corner1">範囲の角の1つ（ブロック座標。両端を含む）</param>
        /// <param name="corner2">範囲の対角の角（<paramref name="corner1"/> との大小は問わない）</param>
        /// <param name="progress">進捗（0～1）</param>
        /// <param name="cancellationToken">キャンセル（チャンクを1つ読むごとに確かめる。作り終えた画像は残る）</param>
        /// <returns>画像</returns>
        public async Task<TerrainMapResult> RenderAsync(PointXZ corner1, PointXZ corner2, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(corner1);
            ArgumentNullException.ThrowIfNull(corner2);
            return await Task.Run(() => Render(corner1, corner2, progress, cancellationToken), CancellationToken.None);
        }

        /// <summary>
        /// チャンクの、上から見たブロック（地図に描いているもの）を、別のスレッドで読む。
        /// </summary>
        /// <remarks>
        /// 画像には入っていない、位置ごとのブロック・高さ・バイオームを調べるため。呼ぶたびにリージョンファイルを読む。
        /// </remarks>
        /// <param name="chunkX">チャンクの X 座標（ブロックの X 座標 ÷ 16）</param>
        /// <param name="chunkZ">チャンクの Z 座標（ブロックの Z 座標 ÷ 16）</param>
        /// <param name="cancellationToken">キャンセル（読み始める前に確かめる）</param>
        /// <returns>表面。チャンクが無い・読めないときは null</returns>
        /// <exception cref="OperationCanceledException">キャンセルされたとき</exception>
        /// <exception cref="ObjectDisposedException">ブロックの色を破棄した後に呼んだ</exception>
        public async Task<ChunkSurface?> ReadChunkAsync(int chunkX, int chunkZ, CancellationToken cancellationToken = default)
        {
            return await Task.Run(() =>
            {
                try
                {
                    using var region = new MCRegion();
                    region.ReadFile(GetRegionPath(ToRegion(chunkX * ChunkSurface.Size), ToRegion(chunkZ * ChunkSurface.Size)));
                    return ReadSurface(region, chunkX, chunkZ);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return null;
                }
            }, cancellationToken);
        }

        /// <summary>
        /// 保存した画像を消す（画像を作っている間は呼ばないこと。消した後に保存されてしまう）。
        /// </summary>
        /// <param name="cacheDirectory">画像を保存したフォルダ（無ければ何もしない。画像と、その情報のファイルだけを消す）</param>
        /// <returns>消せなかったファイル（フォルダの中を調べられなかったときは、そのフォルダ）</returns>
        public static IReadOnlyList<string> DeleteImages(string cacheDirectory)
        {
            try
            {
                return Directory.GetFiles(cacheDirectory, "r.*.*")
                    .Where(path => Path.GetExtension(path) is ".png" or ".json")
                    .Where(path => !BlockColorProvider.DeleteCacheFile(path))
                    .ToList();
            }
            catch (DirectoryNotFoundException)
            {
                return [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return [cacheDirectory];
            }
        }

        /// <summary>
        /// 範囲にかかるリージョンの画像を作る。
        /// </summary>
        private TerrainMapResult Render(PointXZ corner1, PointXZ corner2, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new TerrainMapResult([], []) { IsCanceled = true };
            }

            List<(int X, int Z)> regions = [];
            for (int z = ToRegion(Math.Min(corner1.Z, corner2.Z)); z <= ToRegion(Math.Max(corner1.Z, corner2.Z)); z++)
            {
                for (int x = ToRegion(Math.Min(corner1.X, corner2.X)); x <= ToRegion(Math.Max(corner1.X, corner2.X)); x++)
                {
                    if (!IsMissing(GetRegionPath(x, z)))
                    {
                        regions.Add((x, z));
                    }
                }
            }

            if (regions.Count == 0)
            {
                progress?.Report(1);
                return new TerrainMapResult([], []) { IsCanceled = cancellationToken.IsCancellationRequested };
            }

            List<TerrainTile> tiles = [];
            List<string> failed = [];
            bool isRendered = false;
            for (int i = 0; i < regions.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return new TerrainMapResult(tiles, failed) { IsCanceled = true };
                }

                (int x, int z) = regions[i];
                string imagePath = GetImagePath(x, z);
                try
                {
                    CacheInfo info = CreateCacheInfo(x, z);
                    if (!IsCached(imagePath, info))
                    {
                        isRendered = true;
                        byte[]? image = RenderRegion(x, z, row => progress?.Report((i + (row / (double)ChunksPerRegion)) / regions.Count), cancellationToken);
                        if ((image == null) || cancellationToken.IsCancellationRequested)
                        {
                            return new TerrainMapResult(tiles, failed) { IsCanceled = true };
                        }

                        SaveImage(imagePath, image, info);
                    }

                    tiles.Add(new TerrainTile(x, z, imagePath));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    failed.Add(GetRegionPath(x, z));
                }

                progress?.Report((i + 1) / (double)regions.Count);
            }

            if (isRendered)
            {
                _colors.Save();
            }

            // 最後の進捗を知らせたところでキャンセルされたときも、キャンセルとして知らせる
            return new TerrainMapResult(tiles, failed) { IsCanceled = cancellationToken.IsCancellationRequested };
        }

        /// <summary>
        /// 1つのリージョンの画像を作る。
        /// </summary>
        /// <param name="regionX">リージョンの X 座標</param>
        /// <param name="regionZ">リージョンの Z 座標</param>
        /// <param name="onRowCompleted">チャンクを1行描くごとに、描いた行の数を知らせる処理</param>
        /// <param name="cancellationToken">キャンセル</param>
        /// <returns>PNG。キャンセルされたときは null</returns>
        private byte[]? RenderRegion(int regionX, int regionZ, Action<int> onRowCompleted, CancellationToken cancellationToken)
        {
            using var region = new MCRegion();
            region.ReadFile(GetRegionPath(regionX, regionZ));

            // 北隣の列の高さ（無ければ null）。チャンクを北から順に描きながら、いちばん南の列の高さに置き換えていく
            int?[] northHeights = ReadNorthHeights(regionX, regionZ, cancellationToken);
            using var image = new Mat<Vec4b>(TerrainTile.Size, TerrainTile.Size);
            image.SetTo(Scalar.All(0));
            MatIndexer<Vec4b> pixels = image.GetIndexer();
            for (int chunkZ = 0; chunkZ < ChunksPerRegion; chunkZ++)
            {
                for (int chunkX = 0; chunkX < ChunksPerRegion; chunkX++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return null;
                    }

                    ChunkSurface? surface = ReadSurface(region, chunkX, chunkZ);
                    for (int x = 0; x < ChunkSurface.Size; x++)
                    {
                        int imageX = (chunkX * ChunkSurface.Size) + x;
                        int? northHeight = northHeights[imageX];
                        for (int z = 0; z < ChunkSurface.Size; z++)
                        {
                            SurfaceColumn? column = surface?[x, z];
                            if ((column != null) && (_colors.GetColor(column.Block, column.Biome) is int color))
                            {
                                int brightness = GetBrightness(column, northHeight);
                                pixels[(chunkZ * ChunkSurface.Size) + z, imageX] = new Vec4b(
                                    (byte)((color & 0xFF) * brightness / 255), (byte)(((color >> 8) & 0xFF) * brightness / 255), (byte)(((color >> 16) & 0xFF) * brightness / 255), 255);
                            }

                            northHeight = column?.Y;
                        }

                        northHeights[imageX] = northHeight;
                    }
                }

                onRowCompleted(chunkZ + 1);
            }

            Cv2.ImEncode(".png", image, out byte[] png);
            return png;
        }

        /// <summary>
        /// 北隣のリージョンの、いちばん南の列の高さを読む。
        /// </summary>
        /// <returns>X ごとの高さ。リージョンやチャンクが無い・読めないところは null（同じ高さとみなす）</returns>
        private int?[] ReadNorthHeights(int regionX, int regionZ, CancellationToken cancellationToken)
        {
            var heights = new int?[TerrainTile.Size];
            try
            {
                using var region = new MCRegion();
                region.ReadFile(GetRegionPath(regionX, regionZ - 1));
                for (int chunkX = 0; chunkX < ChunksPerRegion; chunkX++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        // 呼び出し側が、最初のチャンクを描く前に確かめて止まる
                        break;
                    }

                    ChunkSurface? surface = ReadSurface(region, chunkX, ChunksPerRegion - 1);
                    for (int x = 0; x < ChunkSurface.Size; x++)
                    {
                        heights[(chunkX * ChunkSurface.Size) + x] = surface?[x, ChunkSurface.Size - 1]?.Y;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 上端の1行の明るさにしか使わないので、無くても・読めなくても画像は作る
            }

            return heights;
        }

        /// <summary>
        /// チャンクの表面を読む。
        /// </summary>
        /// <returns>表面。チャンクが無い・読めないときは null</returns>
        private ChunkSurface? ReadSurface(MCRegion region, int chunkX, int chunkZ)
        {
            return region.TryGetChunkData(chunkX, chunkZ, out NbtTag? chunk) ? ChunkSurfaceReader.Read(chunk, _colors.IsTransparent, _maxY) : null;
        }

        /// <summary>
        /// 列の明るさを求める。
        /// </summary>
        /// <param name="column">列</param>
        /// <param name="northHeight">北隣の列の高さ（無ければ null）</param>
        /// <returns>明るさ（255 が元の色）</returns>
        internal static int GetBrightness(SurfaceColumn column, int? northHeight)
        {
            if (column.WaterDepth > 0)
            {
                return Math.Max(DeepestWaterBrightness, HigherBrightness - (WaterDepthStep * (column.WaterDepth - 1)));
            }

            return column.Y.CompareTo(northHeight ?? column.Y) switch
            {
                > 0 => HigherBrightness,
                < 0 => LowerBrightness,
                _ => FlatBrightness,
            };
        }

        /// <summary>
        /// ブロックの座標から、リージョンの座標を求める（負の座標も、小さいほうへ丸める）。
        /// </summary>
        private static int ToRegion(int block) => (int)Math.Floor(block / (double)TerrainTile.Size);

        /// <summary>
        /// ファイルが無いか調べる。
        /// </summary>
        /// <returns>無ければ true。あるのにアクセスできないとき（<see cref="File.Exists"/> は false を返す）は false</returns>
        private static bool IsMissing(string path)
        {
            try
            {
                _ = File.GetAttributes(path);
                return false;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>
        /// リージョンファイルのパスを作る。
        /// </summary>
        private string GetRegionPath(int regionX, int regionZ)
        {
            return Path.Combine(_regionDirectory, string.Create(CultureInfo.InvariantCulture, $"r.{regionX}.{regionZ}.mca"));
        }

        /// <summary>
        /// 画像のパスを作る（描く高さが違う画像は、別のファイルにする）。
        /// </summary>
        private string GetImagePath(int regionX, int regionZ)
        {
            string height = (_maxY is int maxY) ? string.Create(CultureInfo.InvariantCulture, $".y{maxY}") : "";
            return Path.Combine(_cacheDirectory, string.Create(CultureInfo.InvariantCulture, $"r.{regionX}.{regionZ}{height}.png"));
        }

        /// <summary>
        /// 画像を作るもとの情報を作る。
        /// </summary>
        private CacheInfo CreateCacheInfo(int regionX, int regionZ)
        {
            var file = new FileInfo(GetRegionPath(regionX, regionZ));
            return new CacheInfo(FormatVersion, file.Length, file.LastWriteTimeUtc.Ticks, _colors.Fingerprint);
        }

        /// <summary>
        /// 保存した画像が使えるか調べる。
        /// </summary>
        /// <param name="imagePath">画像のパス</param>
        /// <param name="info">今のもとの情報</param>
        /// <returns>画像があり、もとの情報が変わっていなければ true</returns>
        private static bool IsCached(string imagePath, CacheInfo info)
        {
            if (!File.Exists(imagePath))
            {
                return false;
            }

            try
            {
                return JsonSerializer.Deserialize<CacheInfo>(File.ReadAllBytes(GetInfoPath(imagePath))) == info;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return false;
            }
        }

        /// <summary>
        /// 画像と、もとの情報を保存する。
        /// </summary>
        /// <exception cref="IOException">保存できないとき</exception>
        private void SaveImage(string imagePath, byte[] image, CacheInfo info)
        {
            // 前の情報が残っていると、新しい画像を正しいものとして使い回すことがあるので、先に消す
            if (!BlockColorProvider.DeleteCacheFile(GetInfoPath(imagePath)))
            {
                throw new IOException($"{GetInfoPath(imagePath)} を消せませんでした。");
            }

            SafeFileWriter.Write(imagePath, image);
            if (!_colors.HasReadError)
            {
                // 読めない jar があったときは、色が正しくないかもしれないので、次に作り直すよう情報を残さない
                SafeFileWriter.Write(GetInfoPath(imagePath), JsonSerializer.SerializeToUtf8Bytes(info));
            }
        }

        /// <summary>
        /// もとの情報のファイルのパスを作る。
        /// </summary>
        private static string GetInfoPath(string imagePath) => Path.ChangeExtension(imagePath, ".json");

        /// <summary>
        /// 画像を作ったもとの情報（どれかが変わったら作り直す）
        /// </summary>
        /// <param name="FormatVersion">画像の作り方のバージョン</param>
        /// <param name="RegionLength">リージョンファイルの大きさ</param>
        /// <param name="RegionWriteTime">リージョンファイルの更新日時</param>
        /// <param name="Colors">色を求めたもと（<see cref="BlockColorProvider.Fingerprint"/>）</param>
        private sealed record CacheInfo(int FormatVersion, long RegionLength, long RegionWriteTime, string Colors);
    }
}
