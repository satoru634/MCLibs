using System.IO;
using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Principal;
using fNbt;
using MCLibsTests.Helpers;
using MCModelRenderer.Utils;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Utils;
using OpenCvSharp;

namespace MCLibsTests.MCModelRenderer.Utils
{
    public class TerrainMapRendererTests : IDisposable
    {
        private const int Stone = 0xFF8040;

        private const int Dirt = 0x4080FF;

        private readonly TempDirectory _temp = new TempDirectory();

        private readonly string _jar;

        private readonly string _region;

        private readonly string _cache;

        private readonly BlockColorProvider _colors;

        public TerrainMapRendererTests()
        {
            _jar = TestZip.Create(_temp.Combine("vanilla.jar"), zip =>
            {
                AddBlock(zip, "stone", Stone);
                AddBlock(zip, "dirt", Dirt);
                AddBlock(zip, "water", 0xFFFFFF);
            });
            _region = _temp.CreateDirectory("world", "region");
            _cache = _temp.Combine("work", "_map");
            _colors = CreateColors();
        }

        public void Dispose()
        {
            _colors.Dispose();
            _temp.Dispose();
        }

        private static void AddBlock(ZipArchive zip, string name, int rgb)
        {
            zip.AddText($"assets/minecraft/blockstates/{name}.json", $$"""{ "variants": { "": { "model": "block/{{name}}" } } }""");
            zip.AddText($"assets/minecraft/models/block/{name}.json", $$"""{ "textures": { "particle": "block/{{name}}" } }""");
            zip.AddPng($"assets/minecraft/textures/block/{name}.png", new Scalar(rgb & 0xFF, (rgb >> 8) & 0xFF, rgb >> 16, 255));
        }

        private BlockColorProvider CreateColors() => new BlockColorProvider(_jar, null, _temp.Combine("work", "colors.json"));

        private TerrainMapRenderer CreateRenderer(int? maxY = null) => new TerrainMapRenderer(_colors, _region, _cache, maxY);

        private string RegionPath(int x, int z) => Path.Combine(_region, $"r.{x}.{z}.mca");

        /// <summary>
        /// 高さがどこでも同じか、列ごとに決めた石のチャンク（y=0～15 の section だけ）を作る。
        /// </summary>
        private static NbtCompound Chunk(Func<int, int, int> getHeight, string block = "minecraft:stone")
        {
            return TestChunk.Create([TestChunk.Section(0, (x, y, z) => (y <= getHeight(x, z)) ? block : "minecraft:air")]);
        }

        private void CreateRegion(int x, int z, params (int X, int Z, NbtCompound Chunk)[] chunks)
        {
            TestRegion.Create(RegionPath(x, z), chunks.Select(chunk => (chunk.X, chunk.Z, (byte)2, chunk.Chunk)).ToArray());
        }

        private static async Task<TerrainMapResult> RenderAsync(TerrainMapRenderer renderer, int x1 = 0, int z1 = 0, int x2 = 0, int z2 = 0)
        {
            return await renderer.RenderAsync(new PointXZ(x1, z1), new PointXZ(x2, z2), null, TestContext.Current.CancellationToken);
        }

        /// <summary>
        /// 画像の画素を 0xRRGGBB で読む（透明なら null）。
        /// </summary>
        private static int? Pixel(string path, int x, int z)
        {
            using Mat image = Cv2.ImDecode(File.ReadAllBytes(path), ImreadModes.Unchanged);
            Assert.Equal((512, 512, 4), (image.Width, image.Height, image.Channels()));
            Vec4b pixel = image.At<Vec4b>(z, x);
            return (pixel.Item3 == 0) ? null : (pixel.Item2 << 16) | (pixel.Item1 << 8) | pixel.Item0;
        }

        /// <summary>
        /// 明るさを変えた色
        /// </summary>
        private static int Shade(int rgb, int brightness)
        {
            return (((rgb >> 16) * brightness / 255) << 16) | ((((rgb >> 8) & 0xFF) * brightness / 255) << 8) | ((rgb & 0xFF) * brightness / 255);
        }

        [Fact]
        public async Task RenderAsync_ShadesByNorthNeighbor()
        {
            // 北（z=0）から南へ、高さ 5・5・7・6
            int[] heights = [5, 5, 7, 6];
            CreateRegion(0, 0, (2, 1, Chunk((_, z) => heights[Math.Min(z, 3)])));

            TerrainMapResult result = await RenderAsync(CreateRenderer());

            Assert.Empty(result.FailedRegionFiles);
            TerrainTile tile = Assert.Single(result.Tiles);
            Assert.Equal((0, 0, Path.Combine(_cache, "r.0.0.png")), (tile.RegionX, tile.RegionZ, tile.ImagePath));
            Assert.Equal(Shade(Stone, 220), Pixel(tile.ImagePath, 32, 16));   // 北隣が無いので、同じ高さとみなす
            Assert.Equal(Shade(Stone, 220), Pixel(tile.ImagePath, 32, 17));
            Assert.Equal(Stone, Pixel(tile.ImagePath, 32, 18));
            Assert.Equal(Shade(Stone, 180), Pixel(tile.ImagePath, 47, 19));
            Assert.Null(Pixel(tile.ImagePath, 48, 16));                       // チャンクが無い
            Assert.Null(Pixel(tile.ImagePath, 0, 0));
        }

        [Fact]
        public async Task RenderAsync_NorthNeighborInOtherChunkAndRegion()
        {
            CreateRegion(-1, -2, (3, 31, Chunk((_, _) => 8)));
            CreateRegion(-1, -1, (3, 0, Chunk((_, _) => 5)), (3, 1, Chunk((_, _) => 9)));

            TerrainMapResult result = await RenderAsync(CreateRenderer(), -1, -1, -1, -1);

            string path = Assert.Single(result.Tiles).ImagePath;
            Assert.Equal(Shade(Stone, 180), Pixel(path, 48, 0));    // 北隣のリージョンのほうが高い
            Assert.Equal(Stone, Pixel(path, 48, 16));               // 北隣のチャンクより高い
        }

        [Theory]
        [InlineData(1, null, 255)]
        [InlineData(1, 100, 255)]
        [InlineData(11, null, 215)]
        [InlineData(500, null, 140)]
        public void GetBrightness_Water_UsesDepthOnly(int depth, int? northHeight, int expected)
        {
            Assert.Equal(expected, TerrainMapRenderer.GetBrightness(new SurfaceColumn(ChunkSurfaceReader.Water, 62, "", depth), northHeight));
        }

        [Fact]
        public async Task RenderAsync_Range_ReturnsExistingRegionsInAnyCornerOrder()
        {
            CreateRegion(-1, -1, (0, 0, Chunk((_, _) => 0)));
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            CreateRegion(1, 0, (0, 0, Chunk((_, _) => 0)));

            TerrainMapResult result = await RenderAsync(CreateRenderer(), 511, 0, -1, -512);

            Assert.Equal([(-1, -1), (0, 0)], result.Tiles.Select(tile => (tile.RegionX, tile.RegionZ)));
            Assert.Equal((-512, -512), (result.Tiles[0].BlockX, result.Tiles[0].BlockZ));
            Assert.Empty((await RenderAsync(CreateRenderer(), 5000, 5000, 5000, 5000)).Tiles);
        }

        [Fact]
        public async Task RenderAsync_ReusesImageUntilRegionOrColorsChange()
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            string path = Assert.Single((await RenderAsync(CreateRenderer())).Tiles).ImagePath;
            Assert.True(File.Exists(_temp.Combine("work", "colors.json")));   // 求めた色も保存する

            // 使い回したことが分かるよう、画像を書き換える
            byte[] marker = [1, 2, 3];
            File.WriteAllBytes(path, marker);
            await RenderAsync(CreateRenderer());
            Assert.Equal(marker, File.ReadAllBytes(path));

            // リージョンファイルが変わった
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0, "minecraft:dirt")));
            File.SetLastWriteTimeUtc(RegionPath(0, 0), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            await RenderAsync(CreateRenderer());
            Assert.Equal(Shade(Dirt, 220), Pixel(path, 0, 0));

            // jar が変わった
            File.WriteAllBytes(path, marker);
            File.SetLastWriteTimeUtc(_jar, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            using (BlockColorProvider colors = CreateColors())
            {
                await RenderAsync(new TerrainMapRenderer(colors, _region, _cache));
            }

            Assert.NotEqual(marker, File.ReadAllBytes(path));

            // もとの情報のファイルが壊れている
            File.WriteAllBytes(path, marker);
            File.WriteAllText(Path.ChangeExtension(path, ".json"), "{ 壊れた JSON");
            await RenderAsync(CreateRenderer());
            Assert.NotEqual(marker, File.ReadAllBytes(path));
        }

        [Fact]
        public async Task RenderAsync_MaxY_UsesSeparateImage()
        {
            // 高さ 3 までが石、12 から上が天井の土
            CreateRegion(0, 0, (0, 0, TestChunk.Create([TestChunk.Section(0, (_, y, _) => (y <= 3) ? "minecraft:stone" : (y >= 12) ? "minecraft:dirt" : "minecraft:air")])));

            string whole = Assert.Single((await RenderAsync(CreateRenderer())).Tiles).ImagePath;
            string below = Assert.Single((await RenderAsync(CreateRenderer(10))).Tiles).ImagePath;

            Assert.Equal("r.0.0.y10.png", Path.GetFileName(below));
            Assert.Equal(Shade(Dirt, 220), Pixel(whole, 0, 0));
            Assert.Equal(Shade(Stone, 220), Pixel(below, 0, 0));
        }

        [Fact]
        public async Task RenderAsync_BrokenChunk_DrawsOthers()
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)), (1, 0, Chunk((_, _) => 0)));
            TestRegion.CorruptChunk(RegionPath(0, 0), 0, 0);

            TerrainMapResult result = await RenderAsync(CreateRenderer());

            string path = Assert.Single(result.Tiles).ImagePath;
            Assert.Null(Pixel(path, 0, 0));
            Assert.Equal(Shade(Stone, 220), Pixel(path, 16, 0));
        }

        [Fact]
        public async Task RenderAsync_RegionInUse_ReportsFailureAndDrawsOthers()
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            CreateRegion(1, 0, (0, 0, Chunk((_, _) => 0)));
            using var used = new FileStream(RegionPath(0, 0), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            TerrainMapResult result = await RenderAsync(CreateRenderer(), 0, 0, 512, 0);

            Assert.Equal(1, Assert.Single(result.Tiles).RegionX);
            Assert.Equal([RegionPath(0, 0)], result.FailedRegionFiles);
        }

        [Fact]
        public async Task RenderAsync_AccessDenied_ReportsFailure()
        {
            // フォルダとファイルの両方を拒否すると、File.Exists は false を返す
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.Read, AccessControlType.Deny);
            var directory = new DirectoryInfo(_region);
            var file = new FileInfo(RegionPath(0, 0));
            FileSecurity fileSecurity = file.GetAccessControl();
            DirectorySecurity directorySecurity = directory.GetAccessControl();
            fileSecurity.AddAccessRule(rule);
            directorySecurity.AddAccessRule(rule);
            file.SetAccessControl(fileSecurity);
            directory.SetAccessControl(directorySecurity);
            try
            {
                Assert.False(File.Exists(file.FullName));

                TerrainMapResult result = await RenderAsync(CreateRenderer());

                Assert.Empty(result.Tiles);
                Assert.Equal([file.FullName], result.FailedRegionFiles);
            }
            finally
            {
                // 拒否を外さないと、一時フォルダを片付けられない
                directorySecurity.RemoveAccessRule(rule);
                directory.SetAccessControl(directorySecurity);
                fileSecurity.RemoveAccessRule(rule);
                file.SetAccessControl(fileSecurity);
            }
        }

        [Fact]
        public async Task ReadChunkAsync_ReturnsSurface()
        {
            CreateRegion(-1, 0, (30, 2, Chunk((x, z) => x - z + 3)));
            TerrainMapRenderer renderer = CreateRenderer();

            ChunkSurface? surface = await renderer.ReadChunkAsync(-2, 2, TestContext.Current.CancellationToken);

            Assert.Equal(("minecraft:stone", 6), (surface![5, 2]!.Block.Name, surface[5, 2]!.Y));
            Assert.Null(await renderer.ReadChunkAsync(-1, 2, TestContext.Current.CancellationToken));    // チャンクが無い
            Assert.Null(await renderer.ReadChunkAsync(40, 2, TestContext.Current.CancellationToken));    // リージョンが無い
        }

        [Fact]
        public async Task RenderAsync_RegionDirectoryMissing_ReturnsNothing()
        {
            Directory.Delete(_region);

            TerrainMapResult result = await RenderAsync(CreateRenderer());

            Assert.Empty(result.Tiles);
            Assert.Empty(result.FailedRegionFiles);
        }

        [Fact]
        public async Task RenderAsync_JarInUseWithOldCacheInfo_RendersAgainNextTime()
        {
            // 前に作ったときの情報（.json）だけが残っていて、jar が使用中で正しい色が求められない
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            string path;
            using (BlockColorProvider colors = CreateColors())
            {
                path = Assert.Single((await RenderAsync(new TerrainMapRenderer(colors, _region, _cache))).Tiles).ImagePath;
            }

            File.Delete(path);
            File.Delete(_temp.Combine("work", "colors.json"));
            using (new FileStream(_jar, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            using (BlockColorProvider colors = CreateColors())
            {
                await RenderAsync(new TerrainMapRenderer(colors, _region, _cache));
                Assert.Equal(Shade(BlockColorProvider.UnknownColor, 220), Pixel(path, 0, 0));
            }

            await RenderAsync(CreateRenderer());

            Assert.Equal(Shade(Stone, 220), Pixel(path, 0, 0));
        }

        [Fact]
        public async Task RenderAsync_JarInUse_RendersAgainNextTime()
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            string path;
            using (new FileStream(_jar, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            using (BlockColorProvider colors = CreateColors())
            {
                path = Assert.Single((await RenderAsync(new TerrainMapRenderer(colors, _region, _cache))).Tiles).ImagePath;
                Assert.Equal(Shade(BlockColorProvider.UnknownColor, 220), Pixel(path, 0, 0));
            }

            await RenderAsync(CreateRenderer());

            Assert.Equal(Shade(Stone, 220), Pixel(path, 0, 0));
        }

        [Fact]
        public async Task RenderAsync_ProgressGoesUpToOne()
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            CreateRegion(1, 0, (0, 0, Chunk((_, _) => 0)));
            var progress = new ProgressList();

            await CreateRenderer().RenderAsync(new PointXZ(0, 0), new PointXZ(512, 0), progress, TestContext.Current.CancellationToken);

            Assert.Equal(progress.Values.Order(), progress.Values);
            Assert.Equal(1, progress.Values[^1]);
            Assert.True(progress.Values.Count > 32);
        }

        [Fact]
        public async Task RenderAsync_NoRegions_ReportsCompletion()
        {
            var progress = new ProgressList();

            await CreateRenderer().RenderAsync(new PointXZ(0, 0), new PointXZ(0, 0), progress, TestContext.Current.CancellationToken);

            Assert.Equal([1.0], progress.Values);
        }

        [Fact]
        public async Task RenderAsync_Canceled_ReturnsCanceledAndSavesNothing()
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            using var cancellation = new CancellationTokenSource();
            var progress = new ProgressList(cancellation.Cancel);   // 1行描いたところでキャンセルする

            TerrainMapResult result = await CreateRenderer().RenderAsync(new PointXZ(0, 0), new PointXZ(0, 0), progress, cancellation.Token);

            Assert.True(result.IsCanceled);
            Assert.Empty(result.Tiles);
            Assert.Empty(result.FailedRegionFiles);
            Assert.False(Directory.Exists(_cache));

            // 始める前にキャンセルされていても、例外にしない
            Assert.True((await CreateRenderer().RenderAsync(new PointXZ(0, 0), new PointXZ(0, 0), null, cancellation.Token)).IsCanceled);
        }

        [Fact]
        public async Task RenderAsync_CanceledAtSecondRegion_KeepsFirstImage()
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            CreateRegion(1, 0, (0, 0, Chunk((_, _) => 0)));
            using var cancellation = new CancellationTokenSource();
            ProgressList? progress = null;
            progress = new ProgressList(() =>
            {
                if (progress!.Values[^1] > 0.5)
                {
                    cancellation.Cancel();
                }
            });

            TerrainMapResult result = await CreateRenderer().RenderAsync(new PointXZ(0, 0), new PointXZ(512, 0), progress, cancellation.Token);

            Assert.True(result.IsCanceled);
            Assert.True(File.Exists(Assert.Single(result.Tiles).ImagePath));
        }

        [Fact]
        public async Task DeleteImages_DeletesOnlyImagesAndInfo()
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            string path = Assert.Single((await RenderAsync(CreateRenderer())).Tiles).ImagePath;
            string other = Path.Combine(_cache, "memo.png");
            File.WriteAllText(other, "");

            Assert.Empty(TerrainMapRenderer.DeleteImages(_cache));

            Assert.Equal([other], Directory.GetFiles(_cache));
            Assert.False(File.Exists(path));
            Assert.Empty(TerrainMapRenderer.DeleteImages(Path.Combine(_cache, "none")));
        }

        /// <remarks>
        /// リージョンが1つのとき、進捗の 1 は、最後の行を描いたとき（保存する前）と、保存した後の2回知らせる。
        /// </remarks>
        [Theory]
        [InlineData(1, 0)]
        [InlineData(2, 1)]
        public async Task RenderAsync_CanceledAtCompletion_ReturnsCanceled(int completionCount, int expectedTiles)
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            using var cancellation = new CancellationTokenSource();
            ProgressList? progress = null;
            progress = new ProgressList(() =>
            {
                if (progress!.Values.Count(value => value == 1) == completionCount)
                {
                    cancellation.Cancel();
                }
            });

            TerrainMapResult result = await CreateRenderer().RenderAsync(new PointXZ(0, 0), new PointXZ(0, 0), progress, cancellation.Token);

            Assert.True(result.IsCanceled);
            Assert.Equal(expectedTiles, result.Tiles.Count);
            Assert.Equal(expectedTiles == 1, Directory.Exists(_cache));
        }

        [Fact]
        public async Task RenderAsync_CanceledWithoutRegions_ReturnsCanceled()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var progress = new ProgressList();

            TerrainMapResult result = await CreateRenderer().RenderAsync(new PointXZ(0, 0), new PointXZ(0, 0), progress, cancellation.Token);

            Assert.True(result.IsCanceled);
            Assert.Empty(progress.Values);
        }

        [Fact]
        public void DeleteImages_CannotListFolder_ReturnsFolder()
        {
            Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows のアクセス権を使う");
            var folder = Directory.CreateDirectory(_cache);
            using var user = WindowsIdentity.GetCurrent();
            var rule = new FileSystemAccessRule(user.User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
            DirectorySecurity security = folder.GetAccessControl();
            security.AddAccessRule(rule);
            folder.SetAccessControl(security);
            try
            {
                Assert.Equal([_cache], TerrainMapRenderer.DeleteImages(_cache));
            }
            finally
            {
                // 後片付けで消せるように戻す
                security.RemoveAccessRule(rule);
                folder.SetAccessControl(security);
            }
        }

        [Fact]
        public async Task DeleteImages_InUse_ReturnsFileAndDeletesOthers()
        {
            CreateRegion(0, 0, (0, 0, Chunk((_, _) => 0)));
            string path = Assert.Single((await RenderAsync(CreateRenderer())).Tiles).ImagePath;
            using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

            Assert.Equal([path], TerrainMapRenderer.DeleteImages(_cache));

            Assert.Equal([path], Directory.GetFiles(_cache));
        }

        /// <summary>
        /// 進捗を、知らせたスレッドのまま記録する（<see cref="Progress{T}"/> は別のスレッドで呼ぶので、順番が変わることがある）。
        /// </summary>
        private sealed class ProgressList(Action? onReport = null) : IProgress<double>
        {
            public List<double> Values { get; } = [];

            public void Report(double value)
            {
                Values.Add(value);
                onReport?.Invoke();
            }
        }
    }
}
