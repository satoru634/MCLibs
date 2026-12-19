using System.Reflection;
using System.Runtime.CompilerServices;
using MCLibsTests.Helpers;
using MCModelRenderer.Utils;
using OpenCvSharp;

namespace MCLibsTests.MCModelRenderer.Utils
{
    /// <summary>
    /// BlockModelLoarder のテスト
    /// </summary>
    public class BlockModelLoarderTests : IDisposable
    {
        /// <summary>
        /// テスト用のバージョン（1.21.3 以前の読み込み処理を通す）
        /// </summary>
        private const string Version = "1.20.1";

        /// <summary>
        /// テスト用のバージョン（1.21.4 以降の読み込み処理を通す）
        /// </summary>
        private const string NewVersion = "1.21.4";

        private const string JaLangHash = "1234567890abcdef1234567890abcdef12345678";

        private static readonly Scalar Gray = new Scalar(128, 128, 128, 255);

        private static readonly Scalar White = new Scalar(255, 255, 255, 255);

        private static readonly Scalar Red = new Scalar(0, 0, 255, 255);

        private readonly TempDirectory _temp = new TempDirectory();

        private readonly string _jarPath;

        public BlockModelLoarderTests()
        {
            _jarPath = TestMinecraft.CreateJar(_temp.Path, Version, zip =>
            {
                zip.AddText("assets/minecraft/lang/en_us.json",
                    """
                    {
                      "itemGroup.buildingBlocks": "Building Blocks",
                      "block.minecraft.stone": "Stone",
                      "block.minecraft.stone.desc": "Stone Description",
                      "block.minecraft.grass_block": "Grass Block",
                      "block.minecraft.glazed": "Glazed",
                      "block.minecraft.child_first": "Child First",
                      "item.minecraft.apple": "Apple",
                      "item.minecraft.leather_boots": "Leather Boots",
                      "item.minecraft.music_disc_cat": "Music Disc",
                      "item.minecraft.music_disc_far": "Music Disc",
                      "item.minecraft.two_layer": "Two Layer",
                      "item.minecraft.no_model": "No Model",
                      "item.minecraft.allay_spawn_egg": "Allay Spawn Egg",
                      "item.minecraft.unknown_spawn_egg": "Unknown Spawn Egg",
                      "lore.item.minecraft.apple": "途中に名前空間を含むキー（アイテムではない）"
                    }
                    """);

                // ブロックモデル: item/stone → block/stone → block/cube_all → block/cube
                zip.AddText("assets/minecraft/models/item/stone.json", """{ "parent": "minecraft:block/stone" }""");
                zip.AddText("assets/minecraft/models/block/stone.json",
                    """{ "parent": "block/cube_all", "textures": { "all": "minecraft:block/stone" } }""");
                zip.AddText("assets/minecraft/models/block/cube_all.json",
                    """{ "parent": "block/cube", "textures": { "particle": "#all", "up": "#all" } }""");
                zip.AddText("assets/minecraft/models/block/cube.json",
                    """
                    {
                      "elements": [ { "from": [0, 0, 0], "to": [16, 16, 16], "faces": { "up": { "texture": "#up" } } } ],
                      "display": { "gui": { "rotation": [30, 225, 0], "scale": [0.625, 0.625, 0.625] } }
                    }
                    """);

                // 親（block/cube）と自分の両方に elements があるモデル（彩釉テラコッタと同じ形）:
                // item/glazed → block/glazed → block/template_glazed（elements あり） → block/cube（elements あり）
                zip.AddText("assets/minecraft/models/item/glazed.json", """{ "parent": "minecraft:block/glazed" }""");
                zip.AddText("assets/minecraft/models/block/glazed.json",
                    """{ "parent": "minecraft:block/template_glazed", "textures": { "pattern": "minecraft:block/stone" } }""");
                zip.AddText("assets/minecraft/models/block/template_glazed.json",
                    """
                    {
                      "parent": "block/cube",
                      "elements": [ { "from": [0, 0, 0], "to": [16, 16, 16], "faces": { "up": { "texture": "#pattern" } } } ]
                    }
                    """);

                // 自分のテクスチャを親の指定より前に書いたモデル: item/child_first → block/child_first（textures が parent より前） → block/stone
                zip.AddText("assets/minecraft/models/item/child_first.json", """{ "parent": "minecraft:block/child_first" }""");
                zip.AddText("assets/minecraft/models/block/child_first.json",
                    """{ "textures": { "all": "minecraft:item/apple" }, "parent": "minecraft:block/stone" }""");

                // 固定色が乗算されるブロック
                zip.AddText("assets/minecraft/models/item/grass_block.json", """{ "parent": "minecraft:block/grass_block" }""");
                zip.AddText("assets/minecraft/models/block/grass_block.json",
                    """
                    {
                      "textures": { "top": "minecraft:block/grass_block_top" },
                      "elements": [ { "from": [0, 0, 0], "to": [16, 16, 16], "faces": { "up": { "texture": "#top" } } } ]
                    }
                    """);

                // アイテムモデル
                zip.AddText("assets/minecraft/models/item/generated.json", """{ "parent": "builtin/generated" }""");
                zip.AddText("assets/minecraft/models/item/apple.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "item/apple" } }""");
                zip.AddText("assets/minecraft/models/item/two_layer.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "item/red", "layer1": "item/white_dot" } }""");

                // 固定色が乗算されるアイテム（染めていない革の防具の色）
                zip.AddText("assets/minecraft/models/item/leather_boots.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "minecraft:item/leather_boots" } }""");

                // 名前が同じアイテム（英語のレコードはすべて「Music Disc」）
                zip.AddText("assets/minecraft/models/item/music_disc_cat.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "item/red" } }""");
                zip.AddText("assets/minecraft/models/item/music_disc_far.json",
                    """{ "parent": "item/generated", "textures": { "layer0": "item/apple" } }""");

                // スポーンエッグ
                string spawnEgg = """{ "textures": { "layer0": "minecraft:item/spawn_egg" } }""";
                zip.AddText("assets/minecraft/models/item/allay_spawn_egg.json", spawnEgg);
                zip.AddText("assets/minecraft/models/item/unknown_spawn_egg.json", spawnEgg);

                // テクスチャ
                zip.AddPng("assets/minecraft/textures/block/stone.png", Gray);
                zip.AddPng("assets/minecraft/textures/block/grass_block_top.png", White);
                zip.AddPng("assets/minecraft/textures/item/apple.png", Red);
                zip.AddPng("assets/minecraft/textures/item/red.png", Red);
                zip.AddPng("assets/minecraft/textures/item/spawn_egg.png", White);
                zip.AddPng("assets/minecraft/textures/item/leather_boots.png", White);
                zip.AddBytes("assets/minecraft/textures/item/white_dot.png", EncodeDotPng());
            });
        }

        public void Dispose()
        {
            _temp.Dispose();
        }

        /// <summary>
        /// MOD の jar（名前空間 testmod）を作成する。
        /// </summary>
        /// <param name="lang">en_us.json の内容</param>
        /// <param name="build">jar の中身を追加する処理</param>
        /// <returns>jar のパス</returns>
        private string CreateModJar(string lang, Action<System.IO.Compression.ZipArchive> build)
        {
            return TestZip.Create(_temp.Combine("mods", "testmod.jar"), zip =>
            {
                zip.AddText("META-INF/mods.toml", "modLoader=\"javafml\"\n[[mods]]\nmodId=\"testmod\"\n");
                zip.AddText("assets/testmod/lang/en_us.json", lang);
                build(zip);
            });
        }

        /// <summary>
        /// 層のテクスチャだけを持つアイテムのモデルの jar を作成する（大きさの違う層・読めない層を確かめるため）。
        /// </summary>
        /// <param name="layer0">layer0 のテクスチャ（PNG。null なら jar に入れない）</param>
        /// <param name="layer1">layer1 のテクスチャ（PNG。null なら jar に入れない）</param>
        /// <returns>jar のパス</returns>
        private string CreateLayerJar(byte[]? layer0, byte[]? layer1)
        {
            return TestMinecraft.CreateJar(_temp.Combine("layers"), Version, zip =>
            {
                zip.AddText("assets/minecraft/lang/en_us.json", """{ "item.minecraft.layered": "Layered" }""");
                zip.AddText("assets/minecraft/models/item/layered.json",
                    """{ "textures": { "layer0": "item/layer0", "layer1": "item/layer1" } }""");
                if (layer0 != null)
                {
                    zip.AddBytes("assets/minecraft/textures/item/layer0.png", layer0);
                }

                if (layer1 != null)
                {
                    zip.AddBytes("assets/minecraft/textures/item/layer1.png", layer1);
                }
            });
        }

        /// <summary>
        /// 左上の2×2画素だけが不透明な白で、それ以外が透明な 32×32 の PNG を作成する（高解像度の層）。
        /// </summary>
        private static byte[] EncodeLargeDotPng()
        {
            using var mat = new Mat(32, 32, MatType.CV_8UC4, new Scalar(0, 0, 0, 0));
            mat.Rectangle(new Rect(0, 0, 2, 2), new Scalar(255, 255, 255, 255), -1);
            Cv2.ImEncode(".png", mat, out byte[] png);
            return png;
        }

        /// <summary>
        /// 左上の1画素だけが不透明な白で、それ以外が透明な PNG を作成する。
        /// </summary>
        private static byte[] EncodeDotPng()
        {
            using var mat = new Mat(16, 16, MatType.CV_8UC4, new Scalar(0, 0, 0, 0));
            mat.Set(0, 0, new Vec4b(255, 255, 255, 255));
            Cv2.ImEncode(".png", mat, out byte[] png);
            return png;
        }

        // ── コンストラクター ───────────────────────────────────────────────────

        [Fact]
        public void Constructor_CreatesSortedItemListFromLangFile()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            Assert.Equal(
                [
                    "minecraft:allay_spawn_egg", "minecraft:apple", "minecraft:child_first", "minecraft:glazed", "minecraft:grass_block",
                    "minecraft:leather_boots", "minecraft:music_disc_cat", "minecraft:music_disc_far", "minecraft:no_model",
                    "minecraft:stone", "minecraft:two_layer", "minecraft:unknown_spawn_egg",
                ],
                loader.ItemIDList);
            Assert.Equal(
                [
                    "Allay Spawn Egg", "Apple", "Child First", "Glazed", "Grass Block", "Leather Boots", "Music Disc", "Music Disc",
                    "No Model", "Stone", "Two Layer", "Unknown Spawn Egg",
                ],
                loader.ItemNameList);
        }

        [Fact]
        public void Constructor_KeyContainsNameSpaceNotAtStart_IsNotItem()
        {
            // lore.item.minecraft.apple のように途中に名前空間を含むキーは、アイテムにしない（以前は ID が作れず例外になった）
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            Assert.DoesNotContain(loader.ItemIDList, id => !id.StartsWith("minecraft:", StringComparison.Ordinal));
            Assert.Equal("Apple", loader.GetItemName("minecraft:apple"));
        }

        [Fact]
        public void Constructor_SelectsFirstItem()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            Assert.Equal("minecraft:allay_spawn_egg", loader.ItemID);
            Assert.Equal("Allay Spawn Egg", loader.ItemName);
            Assert.True(loader.ModelEnabled);
        }

        [Fact]
        public void Constructor_NoLangFile_HasNoItems()
        {
            string jar = TestZip.Create(_temp.Combine("other", "versions", Version, $"{Version}.jar"), zip => zip.AddText("dummy.txt", ""));

            using var loader = new BlockModelLoarder(jar, "en_us", Version);

            Assert.Empty(loader.ItemIDList);
            Assert.Equal("", loader.ItemID);
            Assert.Equal("", loader.ItemName);
            Assert.False(loader.ModelEnabled);
        }

        [Fact]
        public void Constructor_Japanese_ReadsNamesFromAssetObjects()
        {
            TestMinecraft.CreateAssetIndex(_temp.Path, Version, "5", new Dictionary<string, string>
            {
                ["minecraft/lang/ja_jp.json"] = JaLangHash,
            });
            TestMinecraft.CreateAssetObject(_temp.Path, JaLangHash,
                """
                {
                  "block.minecraft.stone": "石",
                  "block.minecraft.stone.desc": "石の説明",
                  "block.minecraft.grass_block": "草ブロック",
                  "block.minecraft.glazed": "彩釉",
                  "block.minecraft.child_first": "子が先",
                  "item.minecraft.apple": "リンゴ",
                  "item.minecraft.leather_boots": "革のブーツ",
                  "item.minecraft.music_disc_cat": "レコード",
                  "item.minecraft.music_disc_far": "レコード",
                  "item.minecraft.two_layer": "2層",
                  "item.minecraft.no_model": "モデルなし",
                  "item.minecraft.allay_spawn_egg": "アレイのスポーンエッグ",
                  "item.minecraft.unknown_spawn_egg": "不明なスポーンエッグ"
                }
                """);

            using var loader = new BlockModelLoarder(_jarPath, "ja_jp", Version);

            Assert.Equal("石", loader.GetItemName("minecraft:stone"));
            Assert.Equal("minecraft:apple", loader.GetItemID("リンゴ"));
        }

        [Fact]
        public void Constructor_NewVersion_FiltersByItemsDefinition()
        {
            string jar = TestMinecraft.CreateJar(_temp.Combine("new"), NewVersion, zip =>
            {
                zip.AddText("assets/minecraft/lang/en_us.json",
                    """{ "block.minecraft.stone": "Stone", "block.minecraft.wall_torch": "Wall Torch" }""");
                zip.AddText("assets/minecraft/items/stone.json", "{}");
            });

            using var loader = new BlockModelLoarder(jar, "en_us", NewVersion);

            Assert.Equal(["minecraft:stone"], loader.ItemIDList);
        }

        [Fact]
        public void Constructor_Default_HasNoItems()
        {
            using var loader = new BlockModelLoarder();

            Assert.Empty(loader.ItemIDList);
            Assert.Empty(loader.ItemNameList);
            Assert.Equal("", loader.ItemID);
            Assert.False(loader.ModelEnabled);
        }

        // ── GetItemID / GetItemName / ExsistsItemID / ExistsItemName ──────────

        [Theory]
        [InlineData("Stone", "minecraft:stone")]
        [InlineData("Unknown", "")]
        public void GetItemID_ReturnsIDForName(string itemName, string expected)
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            Assert.Equal(expected, loader.GetItemID(itemName));
        }

        [Theory]
        [InlineData("minecraft:apple", "Apple")]
        [InlineData("minecraft:stone", "Stone")]    // ".desc" などの派生キーでは上書きされない
        [InlineData("minecraft:unknown", "")]
        public void GetItemName_ReturnsNameForID(string itemID, string expected)
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            Assert.Equal(expected, loader.GetItemName(itemID));
        }

        [Theory]
        [InlineData("minecraft:apple", true)]
        [InlineData("minecraft:unknown", false)]
        [InlineData("apple", false)]
        public void ExsistsItemID_ReturnsWhetherIDExists(string itemID, bool expected)
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            Assert.Equal(expected, loader.ExsistsItemID(itemID));
        }

        [Theory]
        [InlineData("Apple", true)]
        [InlineData("apple", false)]    // 大文字小文字を区別する
        [InlineData("Building Blocks", false)]
        public void ExistsItemName_ReturnsWhetherNameExists(string itemName, bool expected)
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            Assert.Equal(expected, loader.ExistsItemName(itemName));
        }

        // ── LoadModel ─────────────────────────────────────────────────────────

        [Fact]
        public void LoadModel_Block_LoadsParentsRecursively()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Stone");

            Assert.Equal(
                [
                    "assets/minecraft/models/item/stone.json",
                    "assets/minecraft/models/block/stone.json",
                    "assets/minecraft/models/block/cube_all.json",
                    "assets/minecraft/models/block/cube.json",
                ],
                loader.Model.ModelFilePath);
            Assert.Equal("block", loader.Model.ModelType);
            Assert.Equal("minecraft:stone", loader.Model.ItemID);
            Assert.Single(loader.Model.Elements);
            Assert.Equal("minecraft:block/stone", loader.Model.Textures["all"]);
            Assert.Equal("#all", loader.Model.Textures["up"]);
            Assert.True(loader.Model.Displays.ContainsKey("gui"));
        }

        [Fact]
        public void LoadModel_ChildAndParentHaveElements_UsesOnlyChildElements()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Glazed");

            var element = Assert.Single(loader.Model.Elements);
            Assert.Equal("#pattern", element.Faces["up"].Texture);
        }

        [Fact]
        public void LoadModel_TexturesWrittenBeforeParent_ChildTexturesWin()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Child First");

            // 親（block/stone）の all は灰色だが、JSON の中で先に書いた子の all（赤）を使う
            Assert.Equal(new Vec4b(0, 0, 255, 255), loader.Model.TextureImages["all"].GetIndexer()[0, 0]);
            Assert.Single(loader.Model.Elements);
            Assert.Equal(
                [
                    "assets/minecraft/models/item/child_first.json", "assets/minecraft/models/block/child_first.json",
                    "assets/minecraft/models/block/stone.json", "assets/minecraft/models/block/cube_all.json",
                    "assets/minecraft/models/block/cube.json",
                ],
                loader.Model.ModelFilePath);
        }

        [Fact]
        public void LoadModel_Block_LoadsOnlyNonReferenceTextures()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Stone");

            // "#" で始まる参照はテクスチャ画像として読み込まない
            Assert.Equal(["all"], loader.Model.TextureImages.Keys);
            Assert.Equal(new Vec4b(128, 128, 128, 255), loader.Model.TextureImages["all"].GetIndexer()[0, 0]);
        }

        [Fact]
        public void LoadModel_Success_UpdatesSelectedItem()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Stone");

            Assert.Equal("minecraft:stone", loader.ItemID);
            Assert.Equal("Stone", loader.ItemName);
            Assert.True(loader.ModelEnabled);
        }

        [Fact]
        public void LoadModel_Item_ModelTypeIsItem()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Apple");

            Assert.Equal("item", loader.Model.ModelType);
            Assert.Empty(loader.Model.Elements);
            Assert.Equal(new Vec4b(0, 0, 255, 255), loader.Model.TextureImages["layer"].GetIndexer()[8, 8]);
        }

        [Fact]
        public void LoadModel_ItemWithLayers_OverlaysLayersInOrder()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Two Layer");

            var indexer = loader.Model.TextureImages["layer"].GetIndexer();
            Assert.Single(loader.Model.TextureImages);
            Assert.Equal(new Vec4b(255, 255, 255, 255), indexer[0, 0]);   // layer1 の不透明部分
            Assert.Equal(new Vec4b(0, 0, 255, 255), indexer[1, 1]);       // layer1 の透明部分は layer0 のまま
        }

        [Fact]
        public void LoadModel_TextureWithFixedColor_MultipliesColor()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Grass Block");

            // 白(255,255,255)に colorset.json の 91BD59 を乗算した色（BGRA）
            Assert.Equal(new Vec4b(0x59, 0xBD, 0x91, 255), loader.Model.TextureImages["top"].GetIndexer()[0, 0]);
        }

        [Fact]
        public void LoadModel_LeatherArmor_MultipliesUndyedColor()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Leather Boots");

            // 白(255,255,255)に、染めていない革の色 A06540 を乗算した色（BGRA）
            Assert.Equal(new Vec4b(0x40, 0x65, 0xA0, 255), loader.Model.TextureImages["layer"].GetIndexer()[0, 0]);
        }

        [Fact]
        public void LoadModel_RegisteredSpawnEgg_MultipliesColor()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Allay Spawn Egg");

            // 白(255,255,255)に 00DAFF を乗算した色（BGRA）
            Assert.Equal(new Vec4b(255, 218, 0, 255), loader.Model.TextureImages["layer"].GetIndexer()[0, 0]);
        }

        [Fact]
        public void LoadModel_UnregisteredSpawnEgg_DoesNotThrowAndKeepsColor()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            var exception = Record.Exception(() => loader.LoadModel("Unknown Spawn Egg"));

            Assert.Null(exception);
            Assert.Equal(new Vec4b(255, 255, 255, 255), loader.Model.TextureImages["layer"].GetIndexer()[0, 0]);
        }

        [Fact]
        public void LoadModel_UnknownName_ResetsModelAndKeepsSelection()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);
            loader.LoadModel("Stone");

            loader.LoadModel("Unknown");

            Assert.Empty(loader.Model.ModelFilePath);
            Assert.Equal("", loader.Model.ItemID);
            Assert.Equal("minecraft:stone", loader.ItemID);
        }

        [Fact]
        public void LoadModel_ModelFileNotExists_KeepsSelection()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);
            loader.LoadModel("Stone");

            loader.LoadModel("No Model");

            Assert.Empty(loader.Model.ModelFilePath);
            Assert.Equal("minecraft:stone", loader.ItemID);
            Assert.Equal("Stone", loader.ItemName);
        }

        [Fact]
        public void LoadModel_SameNameItems_LoadsFirstID()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModel("Music Disc");

            Assert.Equal("minecraft:music_disc_cat", loader.ItemID);
        }

        [Fact]
        public void LoadModel_Layer1NotExists_KeepsLayer0()
        {
            string jar = CreateLayerJar(TestZip.EncodePng(Red), null);
            using var loader = new BlockModelLoarder(jar, "en_us", Version);

            loader.LoadModel("Layered");

            Assert.Equal(new Vec4b(0, 0, 255, 255), loader.Model.TextureImages["layer"].GetIndexer()[0, 0]);
        }

        [Fact]
        public void LoadModel_Layer0NotExists_UsesLayer1()
        {
            string jar = CreateLayerJar(null, TestZip.EncodePng(White));
            using var loader = new BlockModelLoarder(jar, "en_us", Version);

            loader.LoadModel("Layered");

            Mat<Vec4b> layer = loader.Model.TextureImages["layer"];
            Assert.Equal(new Size(16, 16), layer.Size());
            Assert.Equal(new Vec4b(255, 255, 255, 255), layer.GetIndexer()[8, 8]);
        }

        [Fact]
        public void LoadModel_LayersOfDifferentSize_ResizesUpperLayerToLowerLayer()
        {
            // 16×16 の赤に、32×32 の層（左上の2×2画素だけ白）を重ねる。上の層を 16×16 にして重ねる
            string jar = CreateLayerJar(TestZip.EncodePng(Red), EncodeLargeDotPng());
            using var loader = new BlockModelLoarder(jar, "en_us", Version);

            loader.LoadModel("Layered");

            Mat<Vec4b> layer = loader.Model.TextureImages["layer"];
            Assert.Equal(new Size(16, 16), layer.Size());
            Assert.Equal(new Vec4b(255, 255, 255, 255), layer.GetIndexer()[0, 0]);
            Assert.Equal(new Vec4b(0, 0, 255, 255), layer.GetIndexer()[1, 1]);
        }

        // ── NameSpaceResolver ─────────────────────────────────────────────────

        /// <summary>
        /// ほかの名前空間の親モデル・テクスチャを使う MOD のモデル（名前空間 testmod）を持つ jar を作成する。
        /// </summary>
        private string CreateModJarUsingVanilla()
        {
            return CreateModJar(
                """{ "block.testmod.box": "Box", "block.testmod.grassy": "Grassy", "block.testmod.missing": "Missing" }""",
                zip =>
                {
                    // 親はバニラの block/cube_all、テクスチャは自分の名前空間
                    zip.AddText("assets/testmod/models/item/box.json", """{ "parent": "testmod:block/box" }""");
                    zip.AddText("assets/testmod/models/block/box.json",
                        """{ "parent": "minecraft:block/cube_all", "textures": { "all": "testmod:block/box" } }""");
                    zip.AddPng("assets/testmod/textures/block/box.png", Red);

                    // 名前空間の無い親（block/cube は minecraft）と、バニラのテクスチャ（固定色が乗算される）
                    zip.AddText("assets/testmod/models/item/grassy.json",
                        """{ "parent": "block/cube", "textures": { "up": "minecraft:block/grass_block_top" } }""");

                    // 無い名前空間のテクスチャ
                    zip.AddText("assets/testmod/models/item/missing.json",
                        """{ "parent": "block/cube", "textures": { "up": "othermod:block/none" } }""");
                });
        }

        [Fact]
        public void NameSpaceResolver_Set_LoadsParentFromOtherJar()
        {
            using var vanilla = new BlockModelLoarder(_jarPath, "en_us", Version);
            using var loader = new BlockModelLoarder(CreateModJarUsingVanilla(), "en_us", Version);
            loader.NameSpaceResolver = nameSpace => nameSpace == "minecraft" ? vanilla : null;

            loader.LoadModelByID("testmod:box");

            Assert.Equal(
                [
                    "assets/testmod/models/item/box.json", "assets/testmod/models/block/box.json",
                    "assets/minecraft/models/block/cube_all.json", "assets/minecraft/models/block/cube.json",
                ],
                loader.Model.ModelFilePath);
            Assert.Equal("block", loader.Model.ModelType);
            Assert.Single(loader.Model.Elements);
            Assert.Equal(new Vec4b(0, 0, 255, 255), loader.Model.TextureImages["all"].GetIndexer()[0, 0]);
        }

        [Fact]
        public void NameSpaceResolver_Set_TreatsLocationWithoutNameSpaceAsMinecraftAndUsesItsColor()
        {
            using var vanilla = new BlockModelLoarder(_jarPath, "en_us", Version);
            using var loader = new BlockModelLoarder(CreateModJarUsingVanilla(), "en_us", Version);
            loader.NameSpaceResolver = nameSpace => nameSpace == "minecraft" ? vanilla : null;

            loader.LoadModelByID("testmod:grassy");

            Assert.Contains("assets/minecraft/models/block/cube.json", loader.Model.ModelFilePath);
            Assert.Single(loader.Model.Elements);

            // バニラのテクスチャ（白）に、minecraft の色の表の 91BD59 を乗算した色（BGRA）
            Assert.Equal(new Vec4b(0x59, 0xBD, 0x91, 255), loader.Model.TextureImages["up"].GetIndexer()[0, 0]);
        }

        [Fact]
        public void NameSpaceResolver_ReturnsNull_SkipsTextureOfThatNameSpace()
        {
            using var vanilla = new BlockModelLoarder(_jarPath, "en_us", Version);
            using var loader = new BlockModelLoarder(CreateModJarUsingVanilla(), "en_us", Version);
            loader.NameSpaceResolver = nameSpace => nameSpace == "minecraft" ? vanilla : null;

            var exception = Record.Exception(() => loader.LoadModelByID("testmod:missing"));

            Assert.Null(exception);
            Assert.False(loader.Model.TextureImages.ContainsKey("up"));
        }

        [Fact]
        public void NameSpaceResolver_NotSet_ReadsOnlyOwnNameSpace()
        {
            // 今までどおり、親（minecraft:block/cube_all）も自分の jar の自分の名前空間から探すので、見つからない
            using var loader = new BlockModelLoarder(CreateModJarUsingVanilla(), "en_us", Version);

            loader.LoadModelByID("testmod:box");

            Assert.Equal(["assets/testmod/models/item/box.json", "assets/testmod/models/block/box.json"], loader.Model.ModelFilePath);
            Assert.Empty(loader.Model.Elements);
            Assert.Equal("item", loader.Model.ModelType);
        }

        // ── LoadModelByID ─────────────────────────────────────────────────────

        [Fact]
        public void LoadModelByID_SameNameItems_LoadsModelOfThatID()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModelByID("minecraft:music_disc_far");

            // 名前が同じでも、指定した ID のモデルを読む（名前で読むと music_disc_cat になる）
            Assert.Equal(["assets/minecraft/models/item/music_disc_far.json", "assets/minecraft/models/item/generated.json"], loader.Model.ModelFilePath);
            Assert.Equal("minecraft:music_disc_far", loader.ItemID);
            Assert.Equal("minecraft:music_disc_far", loader.Model.ItemID);
            Assert.Equal("Music Disc", loader.ItemName);
            Assert.True(loader.ModelEnabled);
        }

        [Fact]
        public void LoadModelByID_Block_LoadsSameModelAsByName()
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);

            loader.LoadModelByID("minecraft:stone");

            Assert.Equal("block", loader.Model.ModelType);
            Assert.Single(loader.Model.Elements);
            Assert.Equal("Stone", loader.ItemName);
        }

        [Theory]
        [InlineData("minecraft:unknown")]
        [InlineData("stone")]       // 名前空間の無い ID は登録されていない
        [InlineData("")]
        public void LoadModelByID_UnknownID_ResetsModelAndKeepsSelection(string itemID)
        {
            using var loader = new BlockModelLoarder(_jarPath, "en_us", Version);
            loader.LoadModelByID("minecraft:apple");

            loader.LoadModelByID(itemID);

            Assert.Empty(loader.Model.ModelFilePath);
            Assert.Equal("minecraft:apple", loader.ItemID);
            Assert.Equal("Apple", loader.ItemName);
        }

        /// <summary>
        /// 親をたどると同じモデルに戻る（壊れた）モデルを持つ MOD の jar を作成する。
        /// </summary>
        private string CreateCyclicModJar()
        {
            return CreateModJar(
                """{ "item.testmod.fine": "Fine", "item.testmod.self": "Self", "item.testmod.mutual": "Mutual", "item.testmod.cross": "Cross" }""",
                zip =>
                {
                    zip.AddText("assets/testmod/models/item/fine.json", """{ "parent": "item/generated", "textures": { "layer0": "testmod:item/fine" } }""");
                    zip.AddPng("assets/testmod/textures/item/fine.png", Red);

                    // 自分自身を親にする
                    zip.AddText("assets/testmod/models/item/self.json", """{ "parent": "testmod:item/self" }""");

                    // 互いを親にする（item/mutual → block/mutual_a → block/mutual_b → block/mutual_a）
                    zip.AddText("assets/testmod/models/item/mutual.json", """{ "parent": "testmod:block/mutual_a" }""");
                    zip.AddText("assets/testmod/models/block/mutual_a.json", """{ "parent": "testmod:block/mutual_b" }""");
                    zip.AddText("assets/testmod/models/block/mutual_b.json", """{ "parent": "testmod:block/mutual_a" }""");

                    // ほかの名前空間を通って戻る（testmod:item/cross → othermod:block/back → testmod:item/cross）
                    zip.AddText("assets/testmod/models/item/cross.json", """{ "parent": "othermod:block/back" }""");
                });
        }

        [Theory]
        [InlineData("testmod:self")]
        [InlineData("testmod:mutual")]
        [InlineData("testmod:cross")]
        public void LoadModelByID_CyclicParent_ResetsModelAndKeepsSelection(string itemID)
        {
            using var loader = new BlockModelLoarder(CreateCyclicModJar(), "en_us", Version);
            using var other = new BlockModelLoarder(TestZip.Create(_temp.Combine("othermod.jar"), zip =>
            {
                zip.AddText("META-INF/mods.toml", "modLoader=\"javafml\"\n[[mods]]\nmodId=\"othermod\"\n");
                zip.AddText("assets/othermod/lang/en_us.json", "{}");
                zip.AddText("assets/othermod/models/block/back.json", """{ "parent": "testmod:item/cross" }""");
            }), "en_us", Version);
            loader.NameSpaceResolver = nameSpace => nameSpace switch { "testmod" => loader, "othermod" => other, _ => null };
            other.NameSpaceResolver = loader.NameSpaceResolver;
            loader.LoadModelByID("testmod:fine");

            // 再帰が止まらなくなる（StackOverflowException でプロセスが終わる）ことなく、読み込めなかったものとして扱う
            loader.LoadModelByID(itemID);

            Assert.Empty(loader.Model.ModelFilePath);
            Assert.Empty(loader.Model.Elements);
            Assert.Equal("testmod:fine", loader.ItemID);
        }

        [Fact]
        public void LoadModel_CyclicParent_ReturnsEmptyModel()
        {
            using var loader = new BlockModelLoarder(CreateCyclicModJar(), "en_us", Version);

            loader.LoadModel("Mutual");

            Assert.Empty(loader.Model.ModelFilePath);
        }

        [Fact]
        public void LoadModel_NewVersion_ResolvesModelPathFromItemsDefinition()
        {
            string jar = TestMinecraft.CreateJar(_temp.Combine("new"), NewVersion, zip =>
            {
                zip.AddText("assets/minecraft/lang/en_us.json", """{ "block.minecraft.stone": "Stone" }""");
                zip.AddText("assets/minecraft/items/stone.json",
                    """{ "model": { "type": "minecraft:model", "model": "minecraft:block/stone" } }""");
                zip.AddText("assets/minecraft/models/block/stone.json",
                    """{ "textures": { "all": "minecraft:block/stone" }, "elements": [ { "from": [0, 0, 0], "to": [16, 16, 16] } ] }""");
                zip.AddPng("assets/minecraft/textures/block/stone.png", Gray);
            });
            using var loader = new BlockModelLoarder(jar, "en_us", NewVersion);

            loader.LoadModel("Stone");

            Assert.Equal(["assets/minecraft/models/block/stone.json"], loader.Model.ModelFilePath);
            Assert.Equal("block", loader.Model.ModelType);
            Assert.True(loader.Model.TextureImages.ContainsKey("all"));
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        [Fact]
        public void Dispose_ClearsItemLists()
        {
            var loader = new BlockModelLoarder(_jarPath, "en_us", Version);
            loader.LoadModel("Stone");

            loader.Dispose();

            Assert.Empty(loader.ItemIDList);
            Assert.Empty(loader.ItemNameList);
            Assert.Empty(loader.Model.ModelFilePath);
            Assert.False(loader.ExsistsItemID("minecraft:stone"));
        }

        [Fact]
        public void Dispose_FromFinalizerWithoutFields_DoesNotThrow()
        {
            // コンストラクターの途中で例外になり、フィールドが null のままのインスタンスを、ファイナライザーと同じ引数で破棄する。
            // 例外になると、ファイナライザーのスレッドでプロセスが落ちる
            var loader = (BlockModelLoarder)RuntimeHelpers.GetUninitializedObject(typeof(BlockModelLoarder));
            GC.SuppressFinalize(loader);
            MethodInfo dispose = typeof(BlockModelLoarder).GetMethod("Dispose", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(bool)])!;

            var exception = Record.Exception(() => dispose.Invoke(loader, [false]));

            Assert.Null(exception);
        }

        [Fact]
        public void Dispose_CalledTwice_DoesNotThrow()
        {
            var loader = new BlockModelLoarder();
            loader.Dispose();

            var exception = Record.Exception(loader.Dispose);

            Assert.Null(exception);
        }
    }
}
