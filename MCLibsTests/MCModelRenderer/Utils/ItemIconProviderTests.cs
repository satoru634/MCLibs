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
                      "enchantment.minecraft.sharpness": "Sharpness",
                      "entity.minecraft.iron_golem": "Iron Golem",
                      "biome.minecraft.plains": "Plains"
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
                zip.AddText("assets/testmod/lang/en_us.json", """{ "item.testmod.gem": "Gem", "block.testmod.box": "Box", "entity.testmod.golem": "Golem" }""");
                zip.AddText("assets/testmod/lang/ja_jp.json", """{ "item.testmod.gem": "宝石", "entity.testmod.golem": "ゴーレム" }""");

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

        /// <summary>
        /// アイコンを保存するパス（&lt;キャッシュ&gt;/&lt;大きさ&gt;/&lt;ファイル名&gt;）
        /// </summary>
        private string IconPath(int size, string fileName)
        {
            return Path.Combine(_cache, size.ToString(), fileName);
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

            Assert.Equal(IconPath(32, "minecraft+apple.png"), path);
            using Mat<Vec4b> icon = ReadPng(path!);
            Assert.Equal(new Size(32, 32), icon.Size());
            Assert.Equal(new Vec4b(0, 0, 255, 255), icon.GetIndexer()[31, 31]);
        }

        [Fact]
        public async Task GetIconPathAsync_IdWithoutNameSpace_UsesMinecraft()
        {
            using var provider = CreateProvider();

            string? path = await provider.GetIconPathAsync("apple");

            Assert.Equal(IconPath(32, "minecraft+apple.png"), path);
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

            Assert.Equal(IconPath(64, "minecraft+stone.png"), path);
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

            Assert.Equal(IconPath(32, "testmod+gem.png"), path);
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
            string saved = IconPath(32, "minecraft+apple.png");
            Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
            File.WriteAllBytes(saved, TestZip.EncodePng(Blue, 32));
            using var provider = CreateProvider();

            string? path = await provider.GetIconPathAsync("minecraft:apple");

            Assert.Equal(saved, path);
            using Mat<Vec4b> icon = ReadPng(path!);
            Assert.Equal(new Vec4b(255, 0, 0, 255), icon.GetIndexer()[0, 0]);
        }

        [Fact]
        public async Task GetIconPathAsync_DifferentIconSizeSharingCache_CreatesIconOfEachSize()
        {
            // 大きさの違うインスタンスで同じフォルダを使っても、ほかの大きさのアイコンは返さない
            using var small = CreateProvider(16);
            using var large = CreateProvider(48);

            string? smallPath = await small.GetIconPathAsync("minecraft:apple");
            string? largePath = await large.GetIconPathAsync("minecraft:apple");

            Assert.NotEqual(smallPath, largePath);
            using Mat<Vec4b> smallIcon = ReadPng(smallPath!);
            using Mat<Vec4b> largeIcon = ReadPng(largePath!);
            Assert.Equal(new Size(16, 16), smallIcon.Size());
            Assert.Equal(new Size(48, 48), largeIcon.Size());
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
        public async Task GetIconPathAsync_TemporaryFileInUseForAMoment_CreatesIcon()
        {
            // ウイルス対策ソフトなどが、書いたばかりのファイルを少しの間だけ開くことがある
            string iconPath = IconPath(32, "minecraft+apple.png");
            Directory.CreateDirectory(Path.GetDirectoryName(iconPath)!);
            using var provider = CreateProvider();
            using var used = new FileStream(iconPath + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
            using var retries = new RetryWatcher(iconPath, used.Dispose);

            Assert.Equal(iconPath, await provider.GetIconPathAsync("minecraft:apple"));
            Assert.True(File.Exists(iconPath));
            Assert.True(retries.Count > 0);
        }

        [Fact]
        public void DeleteCacheFiles_FileInUseForAMoment_Deletes()
        {
            string file = _temp.WriteText("", "cache", "a.png");
            using var used = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var retries = new RetryWatcher(file, used.Dispose);

            ItemIconProvider.DeleteCacheFiles(_temp.Combine("cache"));

            Assert.False(File.Exists(file));
            Assert.True(retries.Count > 0);
        }

        /// <summary>
        /// ファイルが使用中で試し直す回数を数え、試し直すたびに処理を行う（使用中で失敗した後に、ファイルを放すため）。
        /// </summary>
        private sealed class RetryWatcher : IDisposable
        {
            private readonly string _path;

            private readonly Action _onRetry;

            private int _count;

            public RetryWatcher(string path, Action onRetry)
            {
                _path = path;
                _onRetry = onRetry;
                SafeFileWriter.Retrying += OnRetrying;
            }

            public int Count => Volatile.Read(ref _count);

            public void Dispose()
            {
                SafeFileWriter.Retrying -= OnRetrying;
            }

            private void OnRetrying(string path)
            {
                // 同時に動くほかのテストのファイルは数えない
                if (path == _path)
                {
                    Interlocked.Increment(ref _count);
                    _onRetry();
                }
            }
        }

        [Fact]
        public void DeleteCacheFiles_FileStaysInUse_KeepsItAndDeletesOthers()
        {
            string used = _temp.WriteText("", "cache", "a.png");
            string other = _temp.WriteText("", "cache", "b.png");
            using (new FileStream(used, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                ItemIconProvider.DeleteCacheFiles(_temp.Combine("cache"));
            }

            Assert.True(File.Exists(used));
            Assert.False(File.Exists(other));
        }

        [Fact]
        public async Task ClearCacheAsync_DeletesPngFilesAndCreatesAgain()
        {
            using var provider = CreateProvider();
            string? path = await provider.GetIconPathAsync("minecraft:apple");
            string other = Path.Combine(_cache, "memo.txt");
            File.WriteAllText(other, "PNG 以外は消さない");
            using (var large = CreateProvider(48))
            {
                await large.GetIconPathAsync("minecraft:apple");
            }

            await provider.ClearCacheAsync();

            Assert.False(File.Exists(path));
            Assert.False(File.Exists(IconPath(48, "minecraft+apple.png")));   // ほかの大きさのアイコンも消す
            Assert.True(File.Exists(other));
            Assert.Equal(path, await provider.GetIconPathAsync("minecraft:apple"));
            Assert.True(File.Exists(path));
        }

        [Fact]
        public async Task ClearCacheAsync_ByAnotherInstance_CreatesDeletedIconAgain()
        {
            // 同じフォルダを使うほかのインスタンスが消したら、消えたファイルのパスを返さず作り直す
            using var provider = CreateProvider();
            using var other = CreateProvider();
            string? path = await provider.GetIconPathAsync("minecraft:apple");

            await other.ClearCacheAsync();

            Assert.False(File.Exists(path));
            Assert.Equal(path, await provider.GetIconPathAsync("minecraft:apple"));
            Assert.True(File.Exists(path));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ClearCacheAsync_JarUpdated_ReadsNewItemsAndNames(bool clearByAnotherInstance)
        {
            using var provider = CreateProvider();
            using var other = CreateProvider();
            Assert.Equal("Gem", provider.GetItemName("testmod:gem", "en_us"));
            Assert.Null(await provider.GetIconPathAsync("testmod:ruby"));
            Assert.Null(await provider.GetIconPathAsync("newmod:pearl"));

            await (clearByAnotherInstance ? other : provider).ClearCacheAsync();

            // jar を更新し（アイテムと表示名を変える）、MOD を追加する（読み込み部品が jar を開いたままにしていれば、ここで消せない）
            File.Delete(Path.Combine(_modsPath, "testmod.jar"));
            TestZip.Create(Path.Combine(_modsPath, "testmod.jar"), zip =>
            {
                zip.AddText("META-INF/mods.toml", "modLoader=\"javafml\"\n[[mods]]\nmodId=\"testmod\"\n");
                zip.AddText("assets/testmod/lang/en_us.json", """{ "item.testmod.gem": "Shiny Gem", "item.testmod.ruby": "Ruby" }""");
                zip.AddText("assets/testmod/models/item/ruby.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "testmod:item/ruby" } }""");
                zip.AddPng("assets/testmod/textures/item/ruby.png", Red);
            });
            TestZip.Create(Path.Combine(_modsPath, "newmod.jar"), zip =>
            {
                zip.AddText("META-INF/mods.toml", "modLoader=\"javafml\"\n[[mods]]\nmodId=\"newmod\"\n");
                zip.AddText("assets/newmod/lang/en_us.json", """{ "item.newmod.pearl": "Pearl" }""");
                zip.AddText("assets/newmod/models/item/pearl.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "newmod:item/pearl" } }""");
                zip.AddPng("assets/newmod/textures/item/pearl.png", Blue);
            });

            Assert.Equal("Shiny Gem", provider.GetItemName("testmod:gem", "en_us"));
            Assert.NotNull(await provider.GetIconPathAsync("testmod:ruby"));
            Assert.NotNull(await provider.GetIconPathAsync("newmod:pearl"));
        }

        [Fact]
        public async Task ClearCacheAsync_CacheDirectoryNotExists_DoesNotThrow()
        {
            using var provider = CreateProvider();

            await provider.ClearCacheAsync();

            Assert.False(Directory.Exists(_cache));
        }

        [Fact]
        public async Task ClearCacheAsync_AnotherInstanceRequestsWithoutWaiting_ReturnsExistingFile()
        {
            // 消し終わるのを待たずにほかのインスタンスが頼んでも、消した後に作ったファイルのパスを返す
            using var provider = CreateProvider();
            using var other = CreateProvider();
            string? path = await other.GetIconPathAsync("minecraft:apple");

            Task clear = provider.ClearCacheAsync();
            string? again = await other.GetIconPathAsync("minecraft:apple");
            await clear;

            Assert.Equal(path, again);
            Assert.True(File.Exists(again));
        }

        [Fact]
        public async Task ClearCacheAsync_DisposedBeforeDeleting_StillDeletes()
        {
            // ほかのインスタンスは消したものとして作り直すので、破棄しても消す
            using var other = CreateProvider();
            string? path = await other.GetIconPathAsync("minecraft:apple");
            var provider = CreateProvider();

            Task clear = provider.ClearCacheAsync();
            provider.Dispose();
            await clear;

            Assert.False(File.Exists(path));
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

        [Theory]
        [InlineData("minecraft:iron_golem", "en_us", "Iron Golem")]
        [InlineData("iron_golem", "en_us", "Iron Golem")]
        [InlineData("testmod:golem", "ja_jp", "ゴーレム")]
        [InlineData("testmod:golem", "fr_fr", "Golem")]           // 選んだ言語に無ければ en_us
        [InlineData("minecraft:apple", "en_us", null)]            // アイテムの名前は使わない
        [InlineData("minecraft:unknown", "en_us", null)]
        [InlineData("othermod:golem", "en_us", null)]
        [InlineData("Bad Id", "en_us", null)]
        public void GetEntityName_ReturnsTranslation(string entityId, string languageCode, string? expected)
        {
            using var provider = CreateProvider();

            Assert.Equal(expected, provider.GetEntityName(entityId, languageCode));
        }

        [Theory]
        [InlineData("minecraft:plains", "Plains")]
        [InlineData("minecraft:apple", null)]                     // アイテムの名前は使わない
        [InlineData("othermod:plains", null)]
        [InlineData("", null)]
        public void GetBiomeName_ReturnsTranslation(string biomeId, string? expected)
        {
            using var provider = CreateProvider();

            Assert.Equal(expected, provider.GetBiomeName(biomeId, "en_us"));
        }

        [Fact]
        public void GetItemName_AfterDispose_Throws()
        {
            var provider = CreateProvider();
            provider.Dispose();

            Assert.Throws<ObjectDisposedException>(() => provider.GetItemName("minecraft:apple", "en_us"));
            Assert.Throws<ObjectDisposedException>(() => provider.GetEnchantmentName("minecraft:sharpness", "en_us"));
            Assert.Throws<ObjectDisposedException>(() => provider.GetEntityName("minecraft:iron_golem", "en_us"));
            Assert.Throws<ObjectDisposedException>(() => provider.GetBiomeName("minecraft:plains", "en_us"));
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
        [InlineData("minecraft", "iron_sword", "minecraft+iron_sword.png")]
        [InlineData("testmod", "tools/gem", "testmod+tools+gem.png")]
        public void GetCacheFileName_ReplacesSlash(string nameSpace, string path, string expected)
        {
            Assert.Equal(expected, ItemIconProvider.GetCacheFileName(nameSpace, path));
        }

        [Theory]
        [InlineData("a:b_c", "a_b:c")]
        [InlineData("a:b/c", "a:b_c")]
        [InlineData("a:b/c", "a.b:c")]
        public void GetCacheFileName_DifferentIds_ReturnsDifferentNames(string id1, string id2)
        {
            Assert.True(ItemIconProvider.TryParseId(id1, out string nameSpace1, out string path1));
            Assert.True(ItemIconProvider.TryParseId(id2, out string nameSpace2, out string path2));

            Assert.NotEqual(ItemIconProvider.GetCacheFileName(nameSpace1, path1), ItemIconProvider.GetCacheFileName(nameSpace2, path2));
        }

        [Fact]
        public void RunWork_WorkThrows_DoesNotThrow()
        {
            // 例外でアイコンを作るスレッドが終わらない（その後の処理がいつまでも終わらなくならない）
            bool ran = false;

            ItemIconProvider.RunWork(() => throw new InvalidOperationException());
            ItemIconProvider.RunWork(() => ran = true);

            Assert.True(ran);
        }

        [Fact]
        public void DeleteCacheFiles_DeletesPngFilesInSubdirectories()
        {
            string png = Path.Combine(_temp.CreateDirectory("delete", "32"), "minecraft+apple.png");
            string text = Path.Combine(_temp.Combine("delete"), "memo.txt");
            File.WriteAllBytes(png, [1]);
            File.WriteAllText(text, "PNG 以外は消さない");

            ItemIconProvider.DeleteCacheFiles(_temp.Combine("delete"));

            Assert.False(File.Exists(png));
            Assert.True(File.Exists(text));
        }

        [Fact]
        public void DeleteCacheFiles_DirectoryNotExists_DoesNotThrow()
        {
            ItemIconProvider.DeleteCacheFiles(_temp.Combine("none"));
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
