using System.IO;
using System.IO.Compression;
using MCALib.Data;
using MCALib.Utils;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Util;
using MCToolsCommonLib.Utils;
using OpenCvSharp;

namespace MCLibsTests.MCALib.Utils
{
    /// <summary>
    /// LayeredSkinComposer のテスト
    /// </summary>
    /// <remarks>
    /// 期待値は MCA 7.7.3 の SkinExporter・EyeTextureLayers の計算をなぞったもの。
    /// </remarks>
    public class LayeredSkinComposerTests : IDisposable
    {
        private const string FacePath = "assets/mca/skins/face/normal/0.png";

        private const string FaceId = "mca:skins/face/normal/0.png";

        private static readonly Scalar Red = new Scalar(0, 0, 255, 255);

        private static readonly Scalar Blue = new Scalar(255, 0, 0, 255);

        private static readonly Scalar Green = new Scalar(0, 255, 0, 255);

        private static readonly Scalar White = new Scalar(255, 255, 255, 255);

        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        private string GameDirectory => _temp.Combine("game");

        /// <summary>
        /// 7.7.3 のテスト用の jar から、テクスチャとカラーマップを用意する（素体・髪は全体が白、服と性別のフォルダの顔は透明）。
        /// </summary>
        private SkinTextureSource CreateTextures(Action<ZipArchive>? addEntries = null, byte[]? hairColormapPng = null)
        {
            string jar = TestMCA.CreateModJar(GameDirectory, hairColormapPng, "7.7.3+1.20.1", addEntries);
            var resourcePack = new ResourcePackInfo(Path.Combine(GameDirectory, "resourcepacks"));
            resourcePack.GetList();
            return new SkinTextureSource(GameDirectory, new JarLoader(jar, "ja-jp"), resourcePack);
        }

        /// <summary>
        /// 顔の一覧（normal.json）と顔のテクスチャを jar に入れる。
        /// </summary>
        private static Action<ZipArchive> AddFace(byte[] facePng)
        {
            return zip =>
            {
                zip.AddText("assets/mca/eyes/normal.json", $$"""{"textures": ["{{FaceId}}"]}""");
                zip.AddBytes(FacePath, facePng);
            };
        }

        /// <summary>
        /// テスト用の村人情報（男性。遺伝子は Skin・Face・色素が 0、EyeBrightness は既定値 0.5）を作成する。
        /// </summary>
        private static MCAVillagerInfo CreateVillager(string gender = "male")
        {
            var villager = new MCAVillagerInfo { Gender = gender };
            foreach (string gene in new[] { VillagerAppearance.GeneSkin, VillagerAppearance.GeneFace, VillagerAppearance.GeneMelanin,
                VillagerAppearance.GeneHemoglobin, VillagerAppearance.GeneEumelanin, VillagerAppearance.GenePheomelanin })
            {
                villager.Appearance.Genes[gene] = 0.0F;
            }

            return villager;
        }

        /// <summary>
        /// 透明なスキンの大きさの画像に描いて PNG にする。
        /// </summary>
        private static byte[] CreatePng(Action<Mat> draw)
        {
            using var mat = new Mat(TestMCA.SkinSize, TestMCA.SkinSize, MatType.CV_8UC4, Scalar.All(0));
            draw(mat);
            Cv2.ImEncode(".png", mat, out byte[] png);
            return png;
        }

        /// <summary>
        /// 行ごとに色が異なるカラーマップ（PNG）を作成する。行 r の色は BGRA = (10 * (r + 1), 20, 30, 255)。
        /// </summary>
        private static byte[] CreateRowColormap(int width, int height)
        {
            using var mat = new Mat(height, width, MatType.CV_8UC4);
            for (int r = 0; r < height; r++)
            {
                mat.Row(r).SetTo(new Scalar(10 * (r + 1), 20, 30, 255));
            }

            Cv2.ImEncode(".png", mat, out byte[] png);
            return png;
        }

        // ── 顔の一覧 ──────────────────────────────────────────────────────────

        [Fact]
        public void SortFaceTextures_SortsByNumberAndPutsBlinkLast()
        {
            var sorted = LayeredSkinComposer.SortFaceTextures(new[]
            {
                "mca:skins/face/normal/10.png",
                "mca:skins/face/normal/blink.png",
                "mca:skins/face/normal/2.png",
                "mca:skins/face/normal/0.png",
                "mca:skins/face/normal/01.png",
            });

            Assert.Equal(new[]
            {
                "mca:skins/face/normal/0.png",
                "mca:skins/face/normal/01.png",   // 0 を除くと 1 なので 0 の後
                "mca:skins/face/normal/2.png",
                "mca:skins/face/normal/10.png",
                "mca:skins/face/normal/blink.png", // 数字が無いので文字列で比べる（'b' は数字より後）
            }, sorted);
        }

        [Fact]
        public void SortFaceTextures_SkipsPathsOutsideFaceFolder()
        {
            var sorted = LayeredSkinComposer.SortFaceTextures(new[] { "mca:skins/hair/0.png", "skins/face/normal/1.png", "mca:skins/face/normal/0.png" });

            Assert.Equal(new[] { "mca:skins/face/normal/0.png", "skins/face/normal/1.png" }, sorted);
        }

        [Theory]
        [InlineData(0.0F, "mca:skins/face/normal/0.png")]
        [InlineData(0.5F, "mca:skins/face/normal/6.png")]       // 12 件 × 0.5
        [InlineData(0.9F, "mca:skins/face/normal/10.png")]
        [InlineData(0.95F, "mca:skins/face/normal/blink.png")]  // MCA と同じく、目を閉じた顔も選ばれる
        [InlineData(1.0F, "mca:skins/face/normal/blink.png")]
        public void GetFaceTextureId_PicksFromSortedListByGene(float gene, string expected)
        {
            // 7.7.3 の jar と同じ一覧（ファイルの順は並べ替える前）
            string list = string.Join(",", new[] { "blink", "10", "9", "8", "7", "6", "5", "4", "3", "2", "1", "0" }
                .Select(name => $"\"mca:skins/face/normal/{name}.png\""));
            using var textures = CreateTextures(zip => zip.AddText("assets/mca/eyes/normal.json", $$"""{"replace": false, "textures": [{{list}}]}"""));
            var composer = new LayeredSkinComposer(textures);
            var villager = CreateVillager();
            villager.Appearance.Genes[VillagerAppearance.GeneFace] = gene;

            Assert.Equal(12, composer.FaceTextures.Count);
            Assert.Equal(expected, composer.GetFaceTextureId(villager));
        }

        [Fact]
        public void GetFaceTextureId_NoFaceList_UsesGenderFolder()
        {
            using var textures = CreateTextures();
            var composer = new LayeredSkinComposer(textures);
            var villager = CreateVillager("female");
            villager.Appearance.Genes[VillagerAppearance.GeneFace] = 1.0F;

            Assert.Empty(composer.FaceTextures);
            Assert.Equal("mca:skins/face/normal/female/21.png", composer.GetFaceTextureId(villager));
        }

        // ── 肌 ────────────────────────────────────────────────────────────────

        [Fact]
        public void GetSkinTextureId_SkinIsSet_UsesSkin()
        {
            var villager = CreateVillager();
            villager.Appearance.Skin = "mca:skins/skin/female/0_classic.png";

            Assert.Equal("mca:skins/skin/female/0_classic.png", LayeredSkinComposer.GetSkinTextureId(villager));
        }

        [Theory]
        [InlineData("male", 0.0F, "mca:skins/skin/male/0.png")]
        [InlineData("female", 0.5F, "mca:skins/skin/female/2.png")]
        [InlineData("female", 1.0F, "mca:skins/skin/female/4.png")]
        public void GetSkinTextureId_SkinIsBlank_UsesGene(string gender, float gene, string expected)
        {
            var villager = CreateVillager(gender);
            villager.Appearance.Skin = " ";
            villager.Appearance.Genes[VillagerAppearance.GeneSkin] = gene;

            Assert.Equal(expected, LayeredSkinComposer.GetSkinTextureId(villager));
        }

        [Fact]
        public void GetSkinColor_SkinColorIsSet_UsesSkinColor()
        {
            using var textures = CreateTextures();
            var villager = CreateVillager();
            villager.Appearance.SkinColor = unchecked((int)0xFF804020);

            Assert.Equal(unchecked((int)0xFF804020), new LayeredSkinComposer(textures).GetSkinColor(villager));
        }

        [Fact]
        public void GetSkinColor_Default_UsesColormap()
        {
            using var textures = CreateTextures();

            Assert.Equal(LayeredSkinComposer.NoTint, new LayeredSkinComposer(textures).GetSkinColor(CreateVillager()));
        }

        // ── 髪の色 ────────────────────────────────────────────────────────────

        [Fact]
        public void GetHairColor_Rainbow_UsesRainbowColor()
        {
            using var textures = CreateTextures();
            var villager = CreateVillager();
            villager.TraitIds.Add("mca:rainbow");
            villager.Appearance.HairColor = unchecked((int)0xFF112233);

            Assert.Equal(LayeredSkinComposer.RainbowColor, new LayeredSkinComposer(textures).GetHairColor(villager));
        }

        [Fact]
        public void GetHairColor_Dyed_UsesHairColor()
        {
            using var textures = CreateTextures();
            var villager = CreateVillager();
            villager.Appearance.HairColor = unchecked((int)0xFF112233);

            Assert.Equal(unchecked((int)0xFF112233), new LayeredSkinComposer(textures).GetHairColor(villager));
        }

        [Theory]
        [InlineData(false, 1.0F, 3)]
        [InlineData(false, 0.5F, 1)]
        [InlineData(true, 1.0F, 0)]    // アルビノは参照位置を 0.1 倍にする
        public void GetHairColor_Undyed_UsesColormapRowByEumelanin(bool albino, float eumelanin, int expectedRow)
        {
            using var textures = CreateTextures(hairColormapPng: CreateRowColormap(2, 4));
            var villager = CreateVillager();
            villager.Appearance.Genes[VillagerAppearance.GeneEumelanin] = eumelanin;
            if (albino)
            {
                villager.TraitIds.Add(CommonDefine.AlbinismTraitId);
            }

            // 行 r の色は BGRA = (10 * (r + 1), 20, 30, 255)
            int expected = unchecked((int)0xFF000000) | (30 << 16) | (20 << 8) | (10 * (expectedRow + 1));
            Assert.Equal(expected, new LayeredSkinComposer(textures).GetHairColor(villager));
        }

        // ── 目の色 ────────────────────────────────────────────────────────────

        [Theory]
        [InlineData(0.0F, unchecked((int)0xFF3A98E8))]   // 青
        [InlineData(0.35F, unchecked((int)0xFF4CB346))]  // 緑
        [InlineData(0.70F, unchecked((int)0xFFC29B35))]  // ヘーゼル
        [InlineData(1.0F, unchecked((int)0xFF3A98E8))]   // 小数部を使うので 1 は 0 と同じ
        public void GetStaticEyeColor_Genetic_DependsOnFaceGene(float face, int expected)
        {
            var villager = CreateVillager();
            villager.Appearance.Genes[VillagerAppearance.GeneFace] = face;

            Assert.Equal(expected, LayeredSkinComposer.GetStaticEyeColor(villager, false));
        }

        [Fact]
        public void GetStaticEyeColor_Genetic_InterpolatesBetweenColors()
        {
            var villager = CreateVillager();
            villager.Appearance.Genes[VillagerAppearance.GeneFace] = 0.175F;

            // 青と緑の中間（成分ごとに切り捨て）
            Assert.Equal(LayeredSkinComposer.LerpArgb(0.175F / 0.35F, LayeredSkinComposer.BlueEyeColor, LayeredSkinComposer.GreenEyeColor),
                LayeredSkinComposer.GetStaticEyeColor(villager, false));
        }

        [Fact]
        public void GetStaticEyeColor_Albino_UsesAlbinismColor()
        {
            var villager = CreateVillager();
            villager.TraitIds.Add(CommonDefine.AlbinismTraitId);

            Assert.Equal(LayeredSkinComposer.AlbinismEyeColor, LayeredSkinComposer.GetStaticEyeColor(villager, false));
        }

        [Theory]
        [InlineData(false, false, unchecked((int)0xFF102030))]   // 右目は EyeColor
        [InlineData(false, true, unchecked((int)0xFF102030))]    // オッドアイでなければ左目も EyeColor
        [InlineData(true, true, unchecked((int)0xFF405060))]     // オッドアイの左目は EyeColorLeft
        public void GetStaticEyeColor_Dyed_UsesEyeColor(bool heterochromia, bool left, int expected)
        {
            var villager = CreateVillager();
            villager.Appearance.EyeColor = unchecked((int)0xFF102030);
            villager.Appearance.EyeColorLeft = unchecked((int)0xFF405060);
            if (heterochromia)
            {
                villager.TraitIds.Add(CommonDefine.HeterochromiaTraitId);
            }

            Assert.Equal(expected, LayeredSkinComposer.GetStaticEyeColor(villager, left));
        }

        [Fact]
        public void GetStaticEyeColor_HeterochromiaLeftEye_ShiftsGene()
        {
            var villager = CreateVillager();
            villager.TraitIds.Add(CommonDefine.HeterochromiaTraitId);

            // Face 0 + 0.43 → 緑とヘーゼルの間
            Assert.Equal(LayeredSkinComposer.BlueEyeColor, LayeredSkinComposer.GetStaticEyeColor(villager, false));
            Assert.Equal(LayeredSkinComposer.LerpArgb((0.43F - 0.35F) / 0.35F, LayeredSkinComposer.GreenEyeColor, LayeredSkinComposer.HazelEyeColor),
                LayeredSkinComposer.GetStaticEyeColor(villager, true));
        }

        [Theory]
        [InlineData(false, false, unchecked((int)0xFFE6E6E6))]
        [InlineData(true, false, unchecked((int)0xFFE6E6E6))]
        [InlineData(true, true, unchecked((int)0xFF767671))]     // オッドアイの左目は時間がずれた色
        public void GetEyeColor_RainbowEyes_UsesRainbowColor(bool heterochromia, bool left, int expected)
        {
            var villager = CreateVillager();
            villager.TraitIds.Add("mca:rainbow_eyes");
            villager.Appearance.EyeColor = unchecked((int)0xFF102030);
            if (heterochromia)
            {
                villager.TraitIds.Add(CommonDefine.HeterochromiaTraitId);
            }

            Assert.Equal(expected, LayeredSkinComposer.GetEyeColor(villager, left));
        }

        [Theory]
        [InlineData(0.5F, unchecked((int)0xFF204060))]
        [InlineData(0.0F, unchecked((int)0xFF102030))]
        [InlineData(1.0F, unchecked((int)0xFF306090))]
        public void GetEyeColor_AppliesEyeBrightnessGene(float brightness, int expected)
        {
            var villager = CreateVillager();
            villager.Appearance.EyeColor = unchecked((int)0xFF204060);
            villager.Appearance.Genes[VillagerAppearance.GeneEyeBrightness] = brightness;

            Assert.Equal(expected, LayeredSkinComposer.GetEyeColor(villager, false));
        }

        [Theory]
        [InlineData(unchecked((int)0xFF010101), 0.0F, unchecked((int)0xFF010101))]  // 0.5 は切り上げる（Java の Math.round）
        [InlineData(unchecked((int)0xFFC8C8C8), 1.0F, unchecked((int)0xFFFFFFFF))]  // 255 で止める
        [InlineData(unchecked((int)0x80204060), 2.0F, unchecked((int)0x80306090))]   // 明るさは 1 で止め、不透明度は変えない
        public void ApplyBrightness_ScalesRgb(int argb, float brightness, int expected)
        {
            Assert.Equal(expected, LayeredSkinComposer.ApplyBrightness(argb, brightness));
        }

        [Fact]
        public void LerpArgb_InterpolatesEachChannel()
        {
            Assert.Equal(unchecked((int)0xFF000000), LayeredSkinComposer.LerpArgb(0.0F, unchecked((int)0xFF000000), unchecked((int)0xFF0A0A0A)));
            Assert.Equal(unchecked((int)0xFF050505), LayeredSkinComposer.LerpArgb(0.5F, unchecked((int)0xFF000000), unchecked((int)0xFF0A0A0A)));
            Assert.Equal(unchecked((int)0xFF0A0A0A), LayeredSkinComposer.LerpArgb(1.0F, unchecked((int)0xFF000000), unchecked((int)0xFF0A0A0A)));
        }

        // ── 画素 ──────────────────────────────────────────────────────────────

        [Theory]
        [InlineData(1, 0, 0, 0, true, false, false)]          // 不透明度 1 は色に関係なく強膜
        [InlineData(255, 200, 200, 180, true, false, false)]  // 明るく色の差が小さい
        [InlineData(255, 200, 100, 100, false, true, false)]  // 色の差が大きい → 虹彩
        [InlineData(128, 200, 200, 200, false, true, false)]  // 半透明は強膜にならない
        [InlineData(255, 31, 20, 20, false, false, true)]     // 暗い → 細部
        [InlineData(0, 200, 200, 200, false, false, false)]   // 透明はどの層にも入らない
        public void IsPixelForLayer_ClassifiesPixel(int alpha, int red, int green, int blue, bool sclera, bool iris, bool details)
        {
            Assert.Equal(sclera, LayeredSkinComposer.IsPixelForLayer(LayeredSkinComposer.EyeLayer.Sclera, alpha, red, green, blue));
            Assert.Equal(iris, LayeredSkinComposer.IsPixelForLayer(LayeredSkinComposer.EyeLayer.Iris, alpha, red, green, blue));
            Assert.Equal(details, LayeredSkinComposer.IsPixelForLayer(LayeredSkinComposer.EyeLayer.Details, alpha, red, green, blue));
        }

        [Fact]
        public void BlendPixel_OpaqueOver_ReplacesWithTintedColor()
        {
            var result = LayeredSkinComposer.BlendPixel(new Vec4b(1, 2, 3, 255), new Vec4b(255, 128, 64, 255), unchecked((int)0xFF808080));

            // 成分 × 128 / 255（切り捨て）
            Assert.Equal(new Vec4b(128, 64, 32, 255), result);
        }

        [Fact]
        public void BlendPixel_TransparentOver_KeepsBase()
        {
            var basePixel = new Vec4b(1, 2, 3, 255);

            Assert.Equal(basePixel, LayeredSkinComposer.BlendPixel(basePixel, new Vec4b(255, 255, 255, 0), LayeredSkinComposer.NoTint));
            Assert.Equal(basePixel, LayeredSkinComposer.BlendPixel(basePixel, new Vec4b(255, 255, 255, 255), 0x00FFFFFF));
        }

        [Fact]
        public void BlendPixel_TranslucentOver_MixesWithBase()
        {
            // 赤の上に、不透明度 128 の白
            var result = LayeredSkinComposer.BlendPixel(new Vec4b(0, 0, 255, 255), new Vec4b(255, 255, 255, 128), LayeredSkinComposer.NoTint);

            Assert.Equal(new Vec4b(128, 128, 255, 255), result);
        }

        [Fact]
        public void BlendPixel_TintAlpha_ScalesOpacity()
        {
            var result = LayeredSkinComposer.BlendPixel(new Vec4b(0, 0, 0, 0), new Vec4b(255, 255, 255, 255), unchecked((int)0x80FFFFFF));

            Assert.Equal(new Vec4b(255, 255, 255, 128), result);
        }

        [Theory]
        [InlineData("mca:skins/layered_hair/base/1.png", "mca:skins/layered_hair/base/1_overlay.png")]
        [InlineData("skins/hair/1.png", "minecraft:skins/hair/1_overlay.png")]
        [InlineData("immersive_library:123", null)]
        [InlineData("mca:skins/hair/1", null)]
        public void GetOverlayTextureId_ReplacesPngSuffix(string identifier, string? expected)
        {
            Assert.Equal(expected, LayeredSkinComposer.GetOverlayTextureId(identifier));
        }

        // ── ComposeSkin ───────────────────────────────────────────────────────

        [Fact]
        public void ComposeSkin_NoTextures_ReturnsTransparentSkin()
        {
            using var textures = new SkinTextureSource();

            using var skin = new LayeredSkinComposer(textures).ComposeSkin(CreateVillager());

            Assert.Equal(new OpenCvSharp.Size(TestMCA.SkinSize, TestMCA.SkinSize), skin.Size());
            Assert.Equal(new Vec4b(0, 0, 0, 0), skin.GetIndexer()[10, 10]);
        }

        [Fact]
        public void ComposeSkin_SkinColor_TintsSkin()
        {
            using var textures = CreateTextures();
            var villager = CreateVillager();
            villager.Appearance.SkinColor = unchecked((int)0xFF808080);

            using var skin = new LayeredSkinComposer(textures).ComposeSkin(villager);

            Assert.Equal(new Vec4b(128, 128, 128, 255), skin.GetIndexer()[0, 0]);
        }

        [Fact]
        public void ComposeSkin_HairIsDrawnOverClothes()
        {
            using var textures = CreateTextures(zip => zip.AddPng("assets/mca/skins/clothing/red.png", Red, TestMCA.SkinSize));
            var villager = CreateVillager();
            villager.Appearance.Clothes = "mca:skins/clothing/red.png";
            villager.Appearance.Hair = TestMCA.HairTexture;
            villager.Appearance.HairColor = unchecked((int)0xFF0000FF);

            using var skin = new LayeredSkinComposer(textures).ComposeSkin(villager);

            // 白い髪に青を掛けたもの
            Assert.Equal(new Vec4b(255, 0, 0, 255), skin.GetIndexer()[0, 0]);
        }

        [Fact]
        public void ComposeSkin_HairLayers_DrawnInOrderWithUntintedOverlay()
        {
            // back は全体が赤、base は左半分が青、base の上塗りは (1,1) だけ緑
            using var textures = CreateTextures(zip =>
            {
                zip.AddPng("assets/mca/skins/layered_hair/back/0.png", Red, TestMCA.SkinSize);
                zip.AddBytes("assets/mca/skins/layered_hair/base/0.png", CreatePng(mat => mat[new Rect(0, 0, 32, 64)].SetTo(Blue)));
                zip.AddBytes("assets/mca/skins/layered_hair/base/0_overlay.png", CreatePng(mat => mat.Set(1, 1, new Vec4b(0, 255, 0, 255))));
            });
            var villager = CreateVillager();
            villager.Appearance.Hair = TestMCA.HairTexture;   // 層があるので描かない
            villager.Appearance.HairLayers.Base = "mca:skins/layered_hair/base/0.png";
            villager.Appearance.HairLayers.Back = "mca:skins/layered_hair/back/0.png";
            villager.Appearance.HairColor = unchecked((int)0xFF808080);

            using var skin = new LayeredSkinComposer(textures).ComposeSkin(villager);
            var indexer = skin.GetIndexer();

            Assert.Equal(new Vec4b(128, 0, 0, 255), indexer[0, 0]);    // back の上に base（色を掛ける）
            Assert.Equal(new Vec4b(0, 0, 128, 255), indexer[0, 40]);   // base の無いところは back
            Assert.Equal(new Vec4b(0, 255, 0, 255), indexer[1, 1]);    // 上塗りは色を掛けない
        }

        [Fact]
        public void ComposeSkin_NoHairLayers_DrawsHair()
        {
            using var textures = CreateTextures(zip => zip.AddPng("assets/mca/skins/hair/red.png", Red, TestMCA.SkinSize));
            var villager = CreateVillager();
            villager.Appearance.Hair = "mca:skins/hair/red.png";
            villager.Appearance.HairLayers.Extra = " ";   // 空白だけの層は無いものとする

            using var skin = new LayeredSkinComposer(textures).ComposeSkin(villager);

            Assert.Equal(new Vec4b(0, 0, 255, 255), skin.GetIndexer()[0, 0]);
        }

        [Fact]
        public void ComposeSkin_Face_DrawsScleraDetailsAndTintedIris()
        {
            // (8,12) 強膜、(9,12) 虹彩、(10,12) 細部
            byte[] face = CreatePng(mat =>
            {
                mat.Set(12, 8, new Vec4b(255, 255, 255, 255));
                mat.Set(12, 9, new Vec4b(100, 100, 100, 255));
                mat.Set(12, 10, new Vec4b(10, 10, 10, 255));
            });
            using var textures = CreateTextures(AddFace(face));
            var villager = CreateVillager();
            villager.Appearance.EyeColor = unchecked((int)0xFF00FF00);

            using var skin = new LayeredSkinComposer(textures).ComposeSkin(villager);
            var indexer = skin.GetIndexer();

            Assert.Equal(new Vec4b(255, 255, 255, 255), indexer[12, 8]);
            Assert.Equal(new Vec4b(0, 100, 0, 255), indexer[12, 9]);     // 目の色（緑）を掛ける
            Assert.Equal(new Vec4b(5, 5, 5, 255), indexer[12, 10]);      // 0xFF808080 を掛ける
        }

        [Fact]
        public void ComposeSkin_Heterochromia_TintsEachSideOfFace()
        {
            // 見える画素は x = 10〜13 なので、x = 12 から左目（画像の右側）
            byte[] face = CreatePng(mat =>
            {
                mat.Set(12, 10, new Vec4b(100, 100, 100, 255));
                mat.Set(12, 11, new Vec4b(100, 100, 100, 255));
                mat.Set(12, 12, new Vec4b(100, 100, 100, 255));
                mat.Set(12, 13, new Vec4b(100, 100, 100, 255));
            });
            using var textures = CreateTextures(AddFace(face));
            var villager = CreateVillager();
            villager.TraitIds.Add(CommonDefine.HeterochromiaTraitId);
            villager.Appearance.EyeColor = unchecked((int)0xFFFF0000);
            villager.Appearance.EyeColorLeft = unchecked((int)0xFF0000FF);

            using var skin = new LayeredSkinComposer(textures).ComposeSkin(villager);
            var indexer = skin.GetIndexer();

            Assert.Equal(new Vec4b(0, 0, 100, 255), indexer[12, 11]);    // 右目は EyeColor（赤）
            Assert.Equal(new Vec4b(100, 0, 0, 255), indexer[12, 12]);    // 左目は EyeColorLeft（青）
        }

        [Fact]
        public void ComposeSkin_FaceWithoutVisiblePixels_SkipsFace()
        {
            using var textures = CreateTextures(AddFace(CreatePng(_ => { })));

            using var skin = new LayeredSkinComposer(textures).ComposeSkin(CreateVillager());

            Assert.Equal(new Vec4b(255, 255, 255, 255), skin.GetIndexer()[12, 8]);
        }
    }
}
