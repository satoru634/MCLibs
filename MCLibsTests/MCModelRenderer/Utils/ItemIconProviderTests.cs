using System.IO;
using MCLibsTests.Helpers;
using MCModelRenderer.Utils;
using OpenCvSharp;

namespace MCLibsTests.MCModelRenderer.Utils
{
    /// <summary>
    /// ItemIconProvider のテスト
    /// </summary>
    /// <remarks>
    /// ブロックのアイコンは画面に出さずに描画するので、Direct3D 11 が使える環境が必要（<see cref="OffscreenModelRenderTests"/> と同じ）。
    /// </remarks>
    public class ItemIconProviderTests : IDisposable
    {
        private const string Version = "1.20.1";

        private static readonly Scalar Red = new Scalar(0, 0, 255, 255);

        private static readonly Scalar Blue = new Scalar(255, 0, 0, 255);

        private readonly TempDirectory _temp = new TempDirectory();

        private readonly string _vanillaJar;

        private readonly string _modsPath;

        private readonly string _cache;

        public ItemIconProviderTests()
        {
            _vanillaJar = TestMinecraft.CreateJar(_temp.Combine(".minecraft"), Version, zip =>
            {
                zip.AddText("assets/minecraft/lang/en_us.json",
                    """
                    {
                      "item.minecraft.apple": "Apple",
                      "item.minecraft.clock": "Clock",
                      "item.minecraft.no_model": "No Model",
                      "item.minecraft.chest_like": "Chest Like",
                      "block.minecraft.stone": "Stone",
                      "block.minecraft.wheat": "Wheat Crops",
                      "item.minecraft.wheat": "Wheat",
                      "enchantment.minecraft.sharpness": "Sharpness"
                    }
                    """);

                // アイテムのモデル
                zip.AddText("assets/minecraft/models/item/generated.json", """{ "parent": "builtin/generated" }""");
                zip.AddText("assets/minecraft/models/item/apple.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "item/apple" } }""");
                zip.AddText("assets/minecraft/models/item/clock.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "item/clock" } }""");
                zip.AddText("assets/minecraft/models/item/wheat.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "item/apple" } }""");

                // layer のテクスチャが無いモデル（盾・チェストのように、ゲームではプログラムで描くもの）
                zip.AddText("assets/minecraft/models/item/chest_like.json",
                    """{ "parent": "builtin/entity", "textures": { "particle": "block/stone" } }""");

                // ブロックのモデル: item/stone → block/stone → block/cube_all → block/cube
                zip.AddText("assets/minecraft/models/item/stone.json", """{ "parent": "minecraft:block/stone" }""");
                zip.AddText("assets/minecraft/models/block/stone.json",
                    """{ "parent": "block/cube_all", "textures": { "all": "minecraft:block/stone" } }""");
                zip.AddText("assets/minecraft/models/block/cube_all.json",
                    """{ "parent": "block/cube", "textures": { "particle": "#all", "up": "#all", "down": "#all", "north": "#all", "south": "#all", "east": "#all", "west": "#all" } }""");
                zip.AddText("assets/minecraft/models/block/cube.json",
                    """
                    {
                      "elements": [ {
                        "from": [0, 0, 0], "to": [16, 16, 16],
                        "faces": {
                          "up": { "uv": [0, 0, 16, 16], "texture": "#up" }, "down": { "uv": [0, 0, 16, 16], "texture": "#down" },
                          "north": { "uv": [0, 0, 16, 16], "texture": "#north" }, "south": { "uv": [0, 0, 16, 16], "texture": "#south" },
                          "east": { "uv": [0, 0, 16, 16], "texture": "#east" }, "west": { "uv": [0, 0, 16, 16], "texture": "#west" }
                        }
                      } ]
                    }
                    """);

                zip.AddPng("assets/minecraft/textures/item/apple.png", Red);
                zip.AddPng("assets/minecraft/textures/block/stone.png", new Scalar(128, 128, 128, 255));

                // アニメーションするテクスチャ（16×32 の縦長。上が赤、下が青）
                zip.AddBytes("assets/minecraft/textures/item/clock.png", EncodeStripPng());
            });

            _modsPath = _temp.CreateDirectory("game", "mods");
            TestZip.Create(Path.Combine(_modsPath, "testmod.jar"), zip =>
            {
                zip.AddText("META-INF/mods.toml", "modLoader=\"javafml\"\n[[mods]]\nmodId=\"testmod\"\n");
                zip.AddText("assets/testmod/lang/en_us.json", """{ "item.testmod.gem": "Gem", "block.testmod.box": "Box" }""");
                zip.AddText("assets/testmod/lang/ja_jp.json", """{ "item.testmod.gem": "宝石" }""");

                // 親はバニラ（名前空間の無い item/generated、minecraft:block/cube_all）
                zip.AddText("assets/testmod/models/item/gem.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "testmod:item/gem" } }""");
                zip.AddText("assets/testmod/models/item/box.json",
                    """{ "parent": "minecraft:block/cube_all", "textures": { "all": "testmod:block/box" } }""");
                zip.AddPng("assets/testmod/textures/item/gem.png", Blue);
                zip.AddPng("assets/testmod/textures/block/box.png", Blue);
            });

            _cache = _temp.Combine("work", "_icons");
        }

        public void Dispose()
        {
            _temp.Dispose();
        }

        /// <summary>
        /// 上半分が赤、下半分が青の 16×32 の PNG を作成する。
        /// </summary>
        private static byte[] EncodeStripPng()
        {
            using var mat = new Mat(32, 16, MatType.CV_8UC4, Blue);
            mat.Rectangle(new Rect(0, 0, 16, 16), Red, -1);
            Cv2.ImEncode(".png", mat, out byte[] png);
            return png;
        }

        private ItemIconProvider CreateProvider(int iconSize = 32)
        {
            return new ItemIconProvider(_vanillaJar, _modsPath, Version, _cache, iconSize);
        }

        private static Mat<Vec4b> ReadPng(string path)
        {
            using Mat mat = Cv2.ImDecode(File.ReadAllBytes(path), ImreadModes.Unchanged);
            return new Mat<Vec4b>(mat.Clone());
        }

        // ── コンストラクター ───────────────────────────────────────────────────

        [Theory]
        [InlineData(0)]
        [InlineData(15)]
        public void Constructor_IconSizeLessThan16_Throws(int iconSize)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ItemIconProvider(_vanillaJar, _modsPath, Version, _cache, iconSize));
        }

        [Fact]
        public void Constructor_EmptyCacheDirectory_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ItemIconProvider(_vanillaJar, _modsPath, Version, "", 32));
        }

        [Fact]
        public void Constructor_SetsProperties()
        {
            using var provider = CreateProvider(48);

            Assert.Equal(_cache, provider.CacheDirectory);
            Assert.Equal(48, provider.IconSize);
        }

        // ── GetIconPathAsync ──────────────────────────────────────────────────

        [Fact]
        public async Task GetIconPathAsync_ItemModel_SavesLayerImageAsIcon()
        {
            using var provider = CreateProvider();

            string? path = await provider.GetIconPathAsync("minecraft:apple");

            Assert.Equal(Path.Combine(_cache, "minecraft_apple.png"), path);
            using Mat<Vec4b> icon = ReadPng(path!);
            Assert.Equal(new Size(32, 32), icon.Size());
            Assert.Equal(new Vec4b(0, 0, 255, 255), icon.GetIndexer()[31, 31]);
        }

        [Fact]
        public async Task GetIconPathAsync_IdWithoutNameSpace_UsesMinecraft()
        {
            using var provider = CreateProvider();

            string? path = await provider.GetIconPathAsync("apple");

            Assert.Equal(Path.Combine(_cache, "minecraft_apple.png"), path);
        }

        [Fact]
        public async Task GetIconPathAsync_AnimatedTexture_UsesTopSquare()
        {
            using var provider = CreateProvider();

            string? path = await provider.GetIconPathAsync("minecraft:clock");

            using Mat<Vec4b> icon = ReadPng(path!);
            Assert.Equal(new Size(32, 32), icon.Size());
            Assert.Equal(new Vec4b(0, 0, 255, 255), icon.GetIndexer()[31, 0]);   // 下の端も、上の正方形（赤）
        }

        [Fact]
        public async Task GetIconPathAsync_BlockModel_RendersBlockWithTransparentBackground()
        {
            using var provider = CreateProvider(64);

            string? path = await provider.GetIconPathAsync("minecraft:stone");

            Assert.Equal(Path.Combine(_cache, "minecraft_stone.png"), path);
            using Mat<Vec4b> icon = ReadPng(path!);
            Assert.Equal(new Size(64, 64), icon.Size());
            Assert.Equal(0, icon.GetIndexer()[0, 0].Item3);
            Assert.Equal(255, icon.GetIndexer()[32, 32].Item3);
        }

        [Fact]
        public async Task GetIconPathAsync_ModItemWithVanillaParent_UsesModTexture()
        {
            using var provider = CreateProvider();

            string? path = await provider.GetIconPathAsync("testmod:gem");

            Assert.Equal(Path.Combine(_cache, "testmod_gem.png"), path);
            using Mat<Vec4b> icon = ReadPng(path!);
            Assert.Equal(new Vec4b(255, 0, 0, 255), icon.GetIndexer()[16, 16]);
        }

        [Fact]
        public async Task GetIconPathAsync_ModBlockWithVanillaParent_RendersBlock()
        {
            // 親（minecraft:block/cube_all → block/cube）はバニラの jar から読む
            using var provider = CreateProvider(64);

            string? path = await provider.GetIconPathAsync("testmod:box");

            using Mat<Vec4b> icon = ReadPng(path!);
            Assert.Equal(255, icon.GetIndexer()[32, 32].Item3);
            Assert.Equal(0, icon.GetIndexer()[0, 0].Item3);
        }

        [Theory]
        [InlineData("minecraft:unknown")]          // 言語ファイルに無い
        [InlineData("minecraft:no_model")]         // モデルが無い
        [InlineData("minecraft:chest_like")]       // layer のテクスチャが無い
        [InlineData("othermod:gem")]               // jar が無い
        [InlineData("Minecraft:Apple")]            // 大文字は ID に使えない
        [InlineData("minecraft:app le")]
        [InlineData("")]
        public async Task GetIconPathAsync_CannotCreate_ReturnsNull(string itemId)
        {
            using var provider = CreateProvider();

            Assert.Null(await provider.GetIconPathAsync(itemId));
        }

        [Fact]
        public async Task GetIconPathAsync_VanillaJarNotExists_ReturnsNull()
        {
            using var provider = new ItemIconProvider(_temp.Combine("none.jar"), _modsPath, Version, _cache, 32);

            Assert.Null(await provider.GetIconPathAsync("minecraft:apple"));
            Assert.NotNull(await provider.GetIconPathAsync("testmod:gem"));
        }

        [Fact]
        public async Task GetIconPathAsync_BrokenModJar_CreatesVanillaIcon()
        {
            // 壊れた jar があると MOD の jar を探せないが、バニラのアイコンは作れる
            File.WriteAllText(Path.Combine(_modsPath, "broken.jar"), "zip ではない");
            using var provider = CreateProvider();

            Assert.Null(await provider.GetIconPathAsync("testmod:gem"));
            Assert.NotNull(await provider.GetIconPathAsync("minecraft:apple"));
        }

        [Fact]
        public async Task GetIconPathAsync_SameItem_ReturnsSameTask()
        {
            using var provider = CreateProvider();

            Task<string?> first = provider.GetIconPathAsync("minecraft:apple");
            Task<string?> second = provider.GetIconPathAsync("apple");

            Assert.Same(first, second);
            await first;
        }

        [Fact]
        public async Task GetIconPathAsync_SavedIconExists_UsesSavedFile()
        {
            // 保存済みのアイコン（青）があれば作り直さない
            Directory.CreateDirectory(_cache);
            string saved = Path.Combine(_cache, "minecraft_apple.png");
            File.WriteAllBytes(saved, TestZip.EncodePng(Blue, 32));
            using var provider = CreateProvider();

            string? path = await provider.GetIconPathAsync("minecraft:apple");

            Assert.Equal(saved, path);
            using Mat<Vec4b> icon = ReadPng(path!);
            Assert.Equal(new Vec4b(255, 0, 0, 255), icon.GetIndexer()[0, 0]);
        }

        [Fact]
        public async Task GetIconPathAsync_AnotherInstance_UsesSavedFile()
        {
            string? first;
            using (var provider = CreateProvider())
            {
                first = await provider.GetIconPathAsync("minecraft:apple");
            }

            DateTime written = File.GetLastWriteTimeUtc(first!);
            using var another = CreateProvider();

            Assert.Equal(first, await another.GetIconPathAsync("minecraft:apple"));
            Assert.Equal(written, File.GetLastWriteTimeUtc(first!));
            Assert.False(File.Exists(first + ".tmp"));
        }

        [Fact]
        public async Task GetIconPathAsync_ManyInstancesRenderBlocks_CreatesRendererOnlyOnce()
        {
            // 描画の部品はアイコンの大きさごとに1つだけ作り、インスタンスを作り直しても使い回す
            // （作り直すたびに部品を作ると、GPU のドライバーのスレッドが1つあたり数十本残る）。
            // ほかのテストと重ならないよう、このテストだけで使う大きさ（40）にする
            const int size = 40;
            for (int i = 0; i < 3; i++)
            {
                using var provider = new ItemIconProvider(_vanillaJar, _modsPath, Version, _temp.Combine($"cache{i}"), size);
                Assert.NotNull(await provider.GetIconPathAsync("minecraft:stone"));
            }

            Assert.Equal(1, ItemIconProvider.GetRendererCreationCount(size));
        }

        [Fact]
        public async Task GetIconPathAsync_AfterDispose_Throws()
        {
            var provider = CreateProvider();
            provider.Dispose();

            await Assert.ThrowsAsync<ObjectDisposedException>(() => provider.GetIconPathAsync("minecraft:apple"));
        }

        // ── ClearCacheAsync ───────────────────────────────────────────────────

        [Fact]
        public async Task ClearCacheAsync_DeletesPngFilesAndCreatesAgain()
        {
            using var provider = CreateProvider();
            string? path = await provider.GetIconPathAsync("minecraft:apple");
            string other = Path.Combine(_cache, "memo.txt");
            File.WriteAllText(other, "PNG 以外は消さない");

            await provider.ClearCacheAsync();

            Assert.False(File.Exists(path));
            Assert.True(File.Exists(other));
            Assert.Equal(path, await provider.GetIconPathAsync("minecraft:apple"));
            Assert.True(File.Exists(path));
        }

        [Fact]
        public async Task ClearCacheAsync_CacheDirectoryNotExists_DoesNotThrow()
        {
            using var provider = CreateProvider();

            await provider.ClearCacheAsync();

            Assert.False(Directory.Exists(_cache));
        }

        [Fact]
        public async Task ClearCacheAsync_AfterDispose_Throws()
        {
            var provider = CreateProvider();
            provider.Dispose();

            await Assert.ThrowsAsync<ObjectDisposedException>(() => provider.ClearCacheAsync());
        }

        // ── GetItemName / GetEnchantmentName ─────────────────────────────────

        [Theory]
        [InlineData("minecraft:apple", "en_us", "Apple")]
        [InlineData("minecraft:stone", "en_us", "Stone")]          // item.* が無ければ block.*
        [InlineData("minecraft:wheat", "en_us", "Wheat")]          // 両方あれば item.*
        [InlineData("apple", "en_us", "Apple")]
        [InlineData("testmod:gem", "ja_jp", "宝石")]
        [InlineData("testmod:box", "ja_jp", "Box")]               // 選んだ言語に無ければ en_us
        [InlineData("minecraft:unknown", "en_us", null)]
        [InlineData("othermod:gem", "en_us", null)]
        [InlineData("Bad Id", "en_us", null)]
        public void GetItemName_ReturnsTranslation(string itemId, string languageCode, string? expected)
        {
            using var provider = CreateProvider();

            Assert.Equal(expected, provider.GetItemName(itemId, languageCode));
        }

        [Theory]
        [InlineData("minecraft:sharpness", "Sharpness")]
        [InlineData("sharpness", "Sharpness")]
        [InlineData("minecraft:unknown", null)]
        public void GetEnchantmentName_ReturnsTranslation(string enchantmentId, string? expected)
        {
            using var provider = CreateProvider();

            Assert.Equal(expected, provider.GetEnchantmentName(enchantmentId, "en_us"));
        }

        [Fact]
        public void GetItemName_AfterDispose_Throws()
        {
            var provider = CreateProvider();
            provider.Dispose();

            Assert.Throws<ObjectDisposedException>(() => provider.GetItemName("minecraft:apple", "en_us"));
            Assert.Throws<ObjectDisposedException>(() => provider.GetEnchantmentName("minecraft:sharpness", "en_us"));
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        [Fact]
        public void Dispose_CalledTwice_DoesNotThrow()
        {
            var provider = CreateProvider();
            provider.Dispose();

            var exception = Record.Exception(provider.Dispose);

            Assert.Null(exception);
        }

        // ── 内部の処理 ────────────────────────────────────────────────────────

        [Theory]
        [InlineData("minecraft:iron_sword", true, "minecraft", "iron_sword")]
        [InlineData("iron_sword", true, "minecraft", "iron_sword")]
        [InlineData(" mod.name-1:block/sub_dir.x ", true, "mod.name-1", "block/sub_dir.x")]
        [InlineData("Minecraft:stone", false, "", "")]
        [InlineData("minecraft:Stone", false, "", "")]
        [InlineData("a:b:c", false, "", "")]
        [InlineData(":stone", false, "", "")]
        [InlineData("minecraft:", false, "", "")]
        [InlineData("", false, "", "")]
        [InlineData(null, false, "", "")]
        public void TryParseId_SplitsNameSpaceAndPath(string? id, bool expected, string expectedNameSpace, string expectedPath)
        {
            bool result = ItemIconProvider.TryParseId(id, out string nameSpace, out string path);

            Assert.Equal(expected, result);
            Assert.Equal(expectedNameSpace, nameSpace);
            Assert.Equal(expectedPath, path);
        }

        [Theory]
        [InlineData("minecraft", "iron_sword", "minecraft_iron_sword.png")]
        [InlineData("testmod", "tools/gem", "testmod_tools_gem.png")]
        public void GetCacheFileName_ReplacesSlash(string nameSpace, string path, string expected)
        {
            Assert.Equal(expected, ItemIconProvider.GetCacheFileName(nameSpace, path));
        }

        [Fact]
        public void ResizeIcon_UsesNearestColor()
        {
            // 2×2 の市松模様を 4×4 にすると、2×2 ずつ同じ色になる（色を混ぜない）
            using var image = new Mat<Vec4b>(2, 2);
            image.SetTo(new Scalar(0, 0, 0, 255));
            image.Set(0, 0, new Vec4b(255, 255, 255, 255));
            image.Set(1, 1, new Vec4b(255, 255, 255, 255));

            using Mat<Vec4b> icon = ItemIconProvider.ResizeIcon(image, 4);

            var indexer = icon.GetIndexer();
            Assert.Equal(new Vec4b(255, 255, 255, 255), indexer[1, 1]);
            Assert.Equal(new Vec4b(0, 0, 0, 255), indexer[1, 2]);
            Assert.Equal(new Vec4b(255, 255, 255, 255), indexer[3, 3]);
        }

        [Fact]
        public void HasVisiblePixel_ReturnsWhetherAnyAlphaIsNotZero()
        {
            using var image = new Mat<Vec4b>(4, 4);
            image.SetTo(new Scalar(255, 255, 255, 0));
            Assert.False(ItemIconProvider.HasVisiblePixel(image));

            image.Set(3, 3, new Vec4b(0, 0, 0, 1));
            Assert.True(ItemIconProvider.HasVisiblePixel(image));
        }
    }
}
