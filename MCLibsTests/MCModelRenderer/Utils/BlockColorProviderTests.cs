using System.IO;
using System.IO.Compression;
using MCLibsTests.Helpers;
using MCModelRenderer.Utils;
using MCToolsCommonLib.BaseData;
using OpenCvSharp;

namespace MCLibsTests.MCModelRenderer.Utils
{
    public class BlockColorProviderTests : IDisposable
    {
        private const int Gray = 0xC8C8C8;

        private readonly TempDirectory _temp = new TempDirectory();

        private readonly string _vanilla;

        private readonly string _mods;

        private readonly string _cache;

        public BlockColorProviderTests()
        {
            _vanilla = TestZip.Create(_temp.Combine("vanilla.jar"), zip =>
            {
                AddBlock(zip, "minecraft:stone", Color(0x102030), tinted: false);
                AddBlock(zip, "minecraft:grass_block", Color(Gray));
                AddBlock(zip, "minecraft:oak_leaves", Color(Gray));
                AddBlock(zip, "minecraft:spruce_leaves", Color(Gray));
                AddBlock(zip, "minecraft:azalea_leaves", Color(Gray));
                AddBlock(zip, "minecraft:water", Color(Gray, 100));
                AddBlock(zip, "minecraft:water_cauldron", Color(Gray, 100));
                AddBlock(zip, "minecraft:lava_cauldron", Color(0xD45A12, 100), tinted: false);
                AddBlock(zip, "minecraft:barrier", Color(0xFF0000));
                AddBlock(zip, "minecraft:glass", Color(0xFFFFFF, 100));

                zip.AddText("data/minecraft/worldgen/biome/colored.json",
                    """{ "temperature": 0.5, "downfall": 0.5, "effects": { "grass_color": 1122867, "foliage_color": 4478310, "water_color": 7833753 } }""");
                zip.AddText("data/minecraft/worldgen/biome/mapped.json", """{ "temperature": 0.5, "downfall": 0.5, "effects": { "water_color": 255 } }""");
                zip.AddText("data/minecraft/worldgen/biome/hot.json", """{ "temperature": 2.0, "downfall": 0.0, "effects": { } }""");
                zip.AddText("data/minecraft/worldgen/biome/swamp.json", """{ "effects": { "grass_color_modifier": "swamp" } }""");
                zip.AddText("data/minecraft/worldgen/biome/dark.json", """{ "effects": { "grass_color": 7979098, "grass_color_modifier": "dark_forest" } }""");
                zip.AddBytes("assets/minecraft/textures/colormap/grass.png", Colormap(0));
                zip.AddBytes("assets/minecraft/textures/colormap/foliage.png", Colormap(128));
            });
            _mods = _temp.CreateDirectory("mods");
            TestZip.Create(Path.Combine(_mods, "mod.jar"), zip =>
            {
                AddBlock(zip, "mod:gray_leaves", Color(Gray));
                AddBlock(zip, "mod:autumn_leaves", Color(0xC86420));
                AddBlock(zip, "mod:tall_grass", Color(Gray));
                AddBlock(zip, "mod:machine", Color(Gray));
                AddBlock(zip, "mod:plain_leaves", Color(Gray), tinted: false);
            });
            _cache = _temp.Combine("work", "_block_colors.json");
        }

        public void Dispose()
        {
            _temp.Dispose();
        }

        private BlockColorProvider CreateProvider() => new BlockColorProvider(_vanilla, _mods, _cache);

        private static Scalar Color(int rgb, int alpha = 255) => new Scalar(rgb & 0xFF, (rgb >> 8) & 0xFF, (rgb >> 16) & 0xFF, alpha);

        private static void AddBlock(ZipArchive zip, string id, Scalar color, bool tinted = true)
        {
            string[] parts = id.Split(':');
            zip.AddText($"assets/{parts[0]}/blockstates/{parts[1]}.json", $$"""{ "variants": { "": { "model": "{{parts[0]}}:block/{{parts[1]}}" } } }""");
            zip.AddText($"assets/{parts[0]}/models/block/{parts[1]}.json",
                $$"""{ "elements": [ { "from": [0, 0, 0], "to": [16, 16, 16], "faces": { "up": { "texture": "{{parts[0]}}:block/{{parts[1]}}", "tintindex": {{(tinted ? 0 : -1)}} } } } ] }""");
            zip.AddPng($"assets/{parts[0]}/textures/block/{parts[1]}.png", color);
        }

        /// <summary>
        /// 画素が「赤＝X、緑＝Y、青＝決まった値」のカラーマップ
        /// </summary>
        private static byte[] Colormap(byte blue)
        {
            using var image = new Mat<Vec3b>(256, 256);
            var indexer = image.GetIndexer();
            for (int y = 0; y < 256; y++)
            {
                for (int x = 0; x < 256; x++)
                {
                    indexer[y, x] = new Vec3b(blue, (byte)y, (byte)x);
                }
            }

            Cv2.ImEncode(".png", image, out byte[] png);
            return png;
        }

        private static int? Get(BlockColorProvider provider, string id, string biome = "") => provider.GetColor(new BlockState(id), biome);

        private static int? Tinted(int tint) => BlockColorProvider.Multiply(Gray, tint);

        [Fact]
        public void GetColor_ReturnsAverageOfOpaquePixels()
        {
            // 上半分が赤（濃さが2種類）、下の3行は透明な緑
            using var image = new Mat(16, 16, MatType.CV_8UC4, Color(0xC80000));
            image[new Rect(0, 0, 8, 16)].SetTo(Color(0x640000));
            image[new Rect(0, 13, 16, 3)].SetTo(Color(0x00FF00, 0));
            Cv2.ImEncode(".png", image, out byte[] png);
            string jar = TestZip.Create(_temp.Combine("average.jar"), zip =>
            {
                AddBlock(zip, "minecraft:a", Color(0));
                zip.AddText("assets/minecraft/blockstates/b.json", """{ "variants": { "": { "model": "block/b" } } }""");
                zip.AddText("assets/minecraft/models/block/b.json", """{ "textures": { "particle": "block/b" } }""");
                zip.AddBytes("assets/minecraft/textures/block/b.png", png);
            });
            using var provider = new BlockColorProvider(jar, null, _cache);

            Assert.Equal(0x960000, Get(provider, "minecraft:b"));
        }

        [Theory]
        [InlineData(8, false)]
        [InlineData(7, true)]
        public void IsTransparent_LessThanHalfOpaque_ReturnsTrue(int opaqueRows, bool expected)
        {
            using var image = new Mat(16, 16, MatType.CV_8UC4, Color(0xFFFFFF, 127));
            image[new Rect(0, 0, 16, opaqueRows)].SetTo(Color(0xFFFFFF, 128));
            Cv2.ImEncode(".png", image, out byte[] png);
            string jar = TestZip.Create(_temp.Combine("half.jar"), zip =>
            {
                zip.AddText("assets/minecraft/blockstates/b.json", """{ "variants": { "": { "model": "block/b" } } }""");
                zip.AddText("assets/minecraft/models/block/b.json", """{ "textures": { "particle": "block/b" } }""");
                zip.AddBytes("assets/minecraft/textures/block/b.png", png);
            });
            using var provider = new BlockColorProvider(jar, "", _cache);

            Assert.Equal(expected, provider.IsTransparent(new BlockState("minecraft:b")));
        }

        [Fact]
        public void GetColor_SpecialBlocks()
        {
            using var provider = CreateProvider();

            Assert.Equal(0x102030, Get(provider, "minecraft:stone"));
            Assert.Null(Get(provider, "minecraft:glass"));
            Assert.Null(Get(provider, "minecraft:air"));
            Assert.Null(Get(provider, "minecraft:barrier"));                 // テクスチャは不透明でも、ゲームでは見えない
            Assert.Equal(BlockColorProvider.UnknownColor, Get(provider, "minecraft:none"));
            Assert.Equal(BlockColorProvider.UnknownColor, Get(provider, "other:none"));
            Assert.False(provider.IsTransparent(new BlockState("minecraft:water")));   // テクスチャは半透明でも、水は描く
        }

        [Fact]
        public void GetColor_VanillaTints()
        {
            using var provider = CreateProvider();

            Assert.Equal(Tinted(0x112233), Get(provider, "minecraft:grass_block", "minecraft:colored"));
            Assert.Equal(Tinted(0x445566), Get(provider, "minecraft:oak_leaves", "minecraft:colored"));
            Assert.Equal(Tinted(0x778899), Get(provider, "minecraft:water", "minecraft:colored"));
            Assert.Equal(Tinted(0x619961), Get(provider, "minecraft:spruce_leaves", "minecraft:colored"));   // いつも同じ色
            Assert.Equal(Gray, Get(provider, "minecraft:azalea_leaves", "minecraft:colored"));               // 色を付けない葉
        }

        [Fact]
        public void GetColor_TranslucentLiquidInCauldron_IsNotTransparent()
        {
            using var provider = CreateProvider();

            Assert.Equal(Tinted(0x778899), Get(provider, "minecraft:water_cauldron", "minecraft:colored"));
            Assert.Equal(0xD45A12, Get(provider, "minecraft:lava_cauldron", "minecraft:colored"));
        }

        [Fact]
        public void GetColor_BiomeColors()
        {
            using var provider = CreateProvider();

            // 気温 0.5・降水量 0.5 → X = 127、Y = (1 - 0.25) * 255 = 191
            Assert.Equal(Tinted(0x7FBF00), Get(provider, "minecraft:grass_block", "minecraft:mapped"));
            Assert.Equal(Tinted(0x7FBF80), Get(provider, "minecraft:oak_leaves", "minecraft:mapped"));
            Assert.Equal(Tinted(0x0000FF), Get(provider, "minecraft:water", "minecraft:mapped"));
            Assert.Equal(Tinted(0x00FF00), Get(provider, "minecraft:grass_block", "minecraft:hot"));         // 気温は 1 までに収める
            Assert.Equal(Tinted(0x6A7039), Get(provider, "minecraft:grass_block", "minecraft:swamp"));
            Assert.Equal(Tinted(0x507A32), Get(provider, "minecraft:grass_block", "minecraft:dark"));
            Assert.Equal(Tinted(0x91BD59), Get(provider, "minecraft:grass_block", "datapack:unknown"));
            Assert.Equal(Tinted(0x91BD59), Get(provider, "minecraft:grass_block", ""));
        }

        [Fact]
        public void GetColor_ModBlocks_TintOnlyGrayPlants()
        {
            using var provider = CreateProvider();

            Assert.Equal(Tinted(0x445566), Get(provider, "mod:gray_leaves", "minecraft:colored"));
            Assert.Equal(Tinted(0x112233), Get(provider, "mod:tall_grass", "minecraft:colored"));
            Assert.Equal(0xC86420, Get(provider, "mod:autumn_leaves", "minecraft:colored"));   // テクスチャに色が付いている
            Assert.Equal(Gray, Get(provider, "mod:machine", "minecraft:colored"));
            Assert.Equal(Gray, Get(provider, "mod:plain_leaves", "minecraft:colored"));        // tintindex が無い
        }

        [Fact]
        public void Save_ColorsAreReusedUntilJarsChange()
        {
            using (var provider = CreateProvider())
            {
                Get(provider, "minecraft:stone");
                Get(provider, "minecraft:grass_block", "minecraft:colored");
                Get(provider, "minecraft:glass");
                Assert.True(provider.Save());
            }

            // 保存した色を使ったことが分かるよう、ファイルの石の色を書き換える
            string saved = File.ReadAllText(_cache);
            Assert.Contains(0x102030.ToString(), saved);
            File.WriteAllText(_cache, saved.Replace(0x102030.ToString(), "1"));
            using (var provider = CreateProvider())
            {
                Assert.Equal(1, Get(provider, "minecraft:stone"));
                Assert.Equal(Tinted(0x112233), Get(provider, "minecraft:grass_block", "minecraft:colored"));
                Assert.Null(Get(provider, "minecraft:glass"));
            }

            TestZip.Create(Path.Combine(_mods, "added.jar"), zip => zip.AddText("a.txt", ""));
            using (var provider = CreateProvider())
            {
                Assert.Equal(0x102030, Get(provider, "minecraft:stone"));
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("null")]
        [InlineData("{ 壊れた JSON")]
        [InlineData("""{ "SchemaVersion": 1, "Blocks": { "minecraft:stone": null } }""")]
        public void Constructor_BrokenCache_IsIgnored(string content)
        {
            _temp.WriteText(content, "work", "_block_colors.json");
            using var provider = CreateProvider();

            Assert.Equal(0x102030, Get(provider, "minecraft:stone"));
            Assert.True(provider.Save());
        }

        [Fact]
        public void Save_NothingNew_DoesNotCreateFile()
        {
            using var provider = CreateProvider();

            Assert.True(provider.Save());
            Assert.False(File.Exists(_cache));
        }

        [Fact]
        public void Save_JarInUse_DoesNotSaveWrongColors()
        {
            using var used = new FileStream(_vanilla, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using var provider = CreateProvider();

            Assert.Equal(BlockColorProvider.UnknownColor, Get(provider, "minecraft:stone"));
            Assert.False(provider.Save());
            Assert.False(File.Exists(_cache));
        }

        [Fact]
        public void Save_CannotWrite_ReturnsFalse()
        {
            Directory.CreateDirectory(_cache);   // 同じ名前のフォルダがあって書けない
            using var provider = CreateProvider();
            Get(provider, "minecraft:stone");

            Assert.False(provider.Save());
        }

        [Fact]
        public void ClearCache_DeletesFileAndReadsJarsAgain()
        {
            using var provider = CreateProvider();
            Get(provider, "minecraft:stone");
            Assert.Equal(BlockColorProvider.UnknownColor, Get(provider, "added:block"));
            Assert.True(provider.Save());
            TestZip.Create(Path.Combine(_mods, "added.jar"), zip => AddBlock(zip, "added:block", Color(0x010203)));

            Assert.True(provider.ClearCache());

            Assert.False(File.Exists(_cache));
            Assert.Equal(0x010203, Get(provider, "added:block"));
        }

        [Fact]
        public void DeleteCacheFile_FolderOrFileMissing_ReturnsTrue()
        {
            Assert.True(BlockColorProvider.DeleteCacheFile(_cache));
            Assert.True(BlockColorProvider.DeleteCacheFile(_temp.Combine("none.json")));
        }

        [Fact]
        public void GetColor_FromSeveralThreads_ReturnsSameColors()
        {
            using var provider = CreateProvider();

            Parallel.For(0, 200, i =>
            {
                Assert.Equal(0x102030, Get(provider, "minecraft:stone", $"b{i % 7}"));
                Assert.Equal(Tinted(0x112233), Get(provider, "minecraft:grass_block", "minecraft:colored"));
            });
        }

        [Fact]
        public void AfterDispose_Throws()
        {
            var provider = CreateProvider();
            provider.Dispose();
            provider.Dispose();

            Assert.Throws<ObjectDisposedException>(() => Get(provider, "minecraft:stone"));
            Assert.Throws<ObjectDisposedException>(() => provider.Save());
            Assert.Throws<ObjectDisposedException>(() => provider.ClearCache());
        }
    }
}
