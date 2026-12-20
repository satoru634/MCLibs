using System.IO;
using MCALib.Data;
using MCALib.Utils;
using MCLibsTests.Helpers;
using MCToolsCommonLib.BaseData;
using OpenCvSharp;

namespace MCLibsTests.MCALib.Utils
{
    /// <summary>
    /// VillagerSkinGenerator のテスト
    /// </summary>
    [Collection(MCAStringsCultureCollection.Name)]
    public class VillagerSkinGeneratorTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        private string GameDirectory => _temp.Combine("game");

        /// <summary>
        /// テスト用の村人情報（男性、髪は白、服は透明）を作成する。
        /// </summary>
        private static MCAVillagerInfo CreateVillager()
        {
            var villager = new MCAVillagerInfo
            {
                UUID = "villager-uuid",
                Gender = "male",
                Appearance = new VillagerAppearance { Hair = TestMCA.HairTexture, Clothes = TestMCA.ClothesTexture },
                RegionPos = new PointXZ(-1, 2),
            };

            // 遺伝子が無いと既定値 0.5 になり、テスト用 jar に無い素体（2.png）・顔（11.png）を探すため、0 にそろえる
            foreach (string gene in new[] { VillagerAppearance.GeneSkin, VillagerAppearance.GeneFace, VillagerAppearance.GeneMelanin,
                VillagerAppearance.GeneHemoglobin, VillagerAppearance.GeneEumelanin, VillagerAppearance.GenePheomelanin })
            {
                villager.Appearance.Genes[gene] = 0.0F;
            }

            return villager;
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

        // ── コンストラクタ ────────────────────────────────────────────────────

        [Fact]
        public void Constructor_NoMcaMod_ThrowsFileNotFoundException()
        {
            Directory.CreateDirectory(Path.Combine(GameDirectory, "mods"));

            Assert.Throws<FileNotFoundException>(() => new VillagerSkinGenerator(GameDirectory));
        }

        [Fact]
        public void Constructor_NoMcaMod_CollectingFailedInstanceDoesNotCrash()
        {
            // コンストラクターが途中で例外になったインスタンス（テクスチャが未設定）が GC で回収されても落ちない。
            // ファイナライザーで未設定のフィールドに触れると、ファイナライザースレッドの例外でプロセスごと終了する
            Directory.CreateDirectory(Path.Combine(GameDirectory, "mods"));

            ThrowOnCreate(() => new VillagerSkinGenerator(GameDirectory));
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        /// <summary>
        /// 生成処理が例外を投げることを確認する（インスタンスへの参照を残さないよう別メソッドにする）。
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void ThrowOnCreate(Func<VillagerSkinGenerator> create)
        {
            Assert.ThrowsAny<Exception>(() => create());
        }

        [Theory]
        [InlineData(null, "MCA Rebornが見つかりません。")]
        [InlineData("en", "MCA Reborn was not found.")]
        public void Constructor_NoMcaMod_MessageIsInCulture(string? culture, string expected)
        {
            Directory.CreateDirectory(Path.Combine(GameDirectory, "mods"));
            using var scope = new MCAStringsCultureScope(culture);

            var ex = Assert.Throws<FileNotFoundException>(() => new VillagerSkinGenerator(GameDirectory));

            Assert.Equal(expected, ex.Message);
        }

        [Fact]
        public void Constructor_Default_CanGenerateSkinWithoutVersion()
        {
            using var generator = new VillagerSkinGenerator();

            Assert.Null(generator.ModVersion);
            Assert.True(generator.CanGenerateSkin);
        }

        // ── ModVersion・CanGenerateSkin ───────────────────────────────────────

        [Theory]
        [InlineData(null, null, true)]                                          // バージョンが分からない jar は古い jar と同じに扱う
        [InlineData("7.6.12+1.20.1", "7.6.12+1.20.1", true)]
        [InlineData("7.6.27+1.20.1", "7.6.27+1.20.1", true)]
        [InlineData("7.6.28-beta.1+1.20.1", "7.6.28-beta.1+1.20.1", false)]   // 顔と髪の構成が変わった版から
        [InlineData("7.7.3+1.20.1", "7.7.3+1.20.1", false)]
        [InlineData("${file.jarVersion}", null, true)]                          // 置き換え前の値（MANIFEST.MF も無い）
        public void Constructor_ModVersion_DecidesCanGenerateSkin(string? modVersion, string? expectedVersion, bool expected)
        {
            TestMCA.CreateModJar(GameDirectory, modVersion: modVersion);

            using var generator = new VillagerSkinGenerator(GameDirectory);

            Assert.Equal(expectedVersion, generator.ModVersion?.Text);
            Assert.Equal(expected, generator.CanGenerateSkin);
        }

        // ── CreateComposer・UsesLayeredSkin ───────────────────────────────────

        [Theory]
        [InlineData(null, false)]
        [InlineData("7.6.12+1.20.1", false)]
        [InlineData("7.6.28-beta.1+1.20.1", true)]
        [InlineData("7.7.0+1.20.1", true)]
        public void UsesLayeredSkin_DependsOnModVersion(string? version, bool expected)
        {
            McaModVersion? modVersion = (version == null) ? null : McaModVersion.Parse(version);

            Assert.Equal(expected, VillagerSkinGenerator.UsesLayeredSkin(modVersion));
        }

        [Fact]
        public void CreateComposer_OldOrUnknownVersion_ReturnsLegacyComposer()
        {
            using var textures = new SkinTextureSource();

            Assert.IsType<LegacySkinComposer>(VillagerSkinGenerator.CreateComposer(null, textures));
            Assert.IsType<LegacySkinComposer>(VillagerSkinGenerator.CreateComposer(McaModVersion.Parse("7.6.12+1.20.1"), textures));
        }

        [Fact]
        public void CreateComposer_LayeredSkinVersion_ReturnsNull()
        {
            // 7.6.28-beta.1 以降の方式（LayeredSkinComposer）はまだ無い
            using var textures = new SkinTextureSource();

            Assert.Null(VillagerSkinGenerator.CreateComposer(McaModVersion.LayeredSkin, textures));
        }

        // ── GenerateSkinFileName ──────────────────────────────────────────────

        [Fact]
        public void GenerateSkinFileName_UuidOnly_ReturnsUuidFileName()
        {
            using var generator = new VillagerSkinGenerator();

            Assert.Equal("villager-uuid.png", generator.GenerateSkinFileName(CreateVillager()));
        }

        [Fact]
        public void GenerateSkinFileName_NotUuidOnly_ReturnsRegionPrefixedFileName()
        {
            using var generator = new VillagerSkinGenerator();

            Assert.Equal("region_-1_2_villager-uuid.png", generator.GenerateSkinFileName(CreateVillager(), uuidOnly: false));
        }

        // ── GenerateSkin ──────────────────────────────────────────────────────

        [Fact]
        public void GenerateSkin_ReturnsSkinSizedImage()
        {
            TestMCA.CreateModJar(GameDirectory);
            using var generator = new VillagerSkinGenerator(GameDirectory);

            using var skin = generator.GenerateSkin(CreateVillager());

            Assert.Equal(TestMCA.SkinSize, skin.Width);
            Assert.Equal(TestMCA.SkinSize, skin.Height);
        }

        [Fact]
        public void GenerateSkin_HairColorSet_MultipliesHairColor()
        {
            TestMCA.CreateModJar(GameDirectory);
            using var generator = new VillagerSkinGenerator(GameDirectory);
            var villager = CreateVillager();
            villager.Appearance.HairColor = unchecked((int)0xFFFF8040);

            using var skin = generator.GenerateSkin(villager);

            // HairColor（ARGB）の色を掛ける（画像は BGRA）
            Assert.Equal(new Vec4b(0x40, 0x80, 0xFF, 255), skin.GetIndexer()[0, 0]);
        }

        [Fact]
        public void GenerateSkin_LegacyHairColorNbt_MultipliesConvertedHairColor()
        {
            // A 形式の髪の色（float 3つ）も、読み込み時に HairColor に変換されて使われる
            TestMCA.CreateModJar(GameDirectory);
            using var generator = new VillagerSkinGenerator(GameDirectory);
            var entity = TestMCA.CreateVillagerNbt([1, 2, 3, 4], (0, 0, 0));
            entity["hair_color_red"] = new fNbt.NbtFloat("hair_color_red", 1.0F);
            var villager = new MCAVillagerInfo(entity, "player", new PointXZ(), new PointXZ(), new PointXZ());

            using var skin = generator.GenerateSkin(villager);

            Assert.Equal(new Vec4b(0, 0, 255, 255), skin.GetIndexer()[0, 0]);
        }

        [Theory]
        [InlineData(false, 3)]
        [InlineData(true, 0)]
        public void GenerateSkin_Albino_ScalesColormapPosition(bool albino, int expectedRow)
        {
            // アルビノはカラーマップの参照位置を 0.1 倍にする（ユーメラニン 1.0 → 行 3 が行 0 になる）
            TestMCA.CreateModJar(GameDirectory, CreateRowColormap(2, 4));
            using var generator = new VillagerSkinGenerator(GameDirectory);
            var villager = CreateVillager();
            villager.Appearance.Genes[VillagerAppearance.GeneEumelanin] = 1.0F;
            if (albino)
            {
                villager.TraitIds.Add(CommonDefine.AlbinismTraitId);
            }

            using var skin = generator.GenerateSkin(villager);

            Assert.Equal(new Vec4b((byte)(10 * (expectedRow + 1)), 20, 30, 255), skin.GetIndexer()[0, 0]);
        }

        [Fact]
        public void GenerateSkin_EmptyHairAndClothes_DoesNotThrow()
        {
            // 7.7.x で髪型の移行を通った村人は Hair が空になる（髪の層は描かない）
            TestMCA.CreateModJar(GameDirectory);
            using var generator = new VillagerSkinGenerator(GameDirectory);
            var villager = CreateVillager();
            villager.Appearance.Hair = "";
            villager.Appearance.Clothes = "";

            using var skin = generator.GenerateSkin(villager);

            Assert.Equal(TestMCA.SkinSize, skin.Width);
        }

        [Fact]
        public void GenerateSkin_V1VillagerNbt_ReturnsSkin()
        {
            TestMCA.CreateModJar(GameDirectory);
            using var generator = new VillagerSkinGenerator(GameDirectory);
            var villager = new MCAVillagerInfo(TestMCA.CreateV1VillagerNbt([1, 2, 3, 4], (0, 0, 0)), "player", new PointXZ(), new PointXZ(), new PointXZ());

            using var skin = generator.GenerateSkin(villager);

            Assert.Equal(TestMCA.SkinSize, skin.Width);
        }

        [Theory]
        [InlineData(0.0F, 0)]
        [InlineData(0.5F, 1)]
        [InlineData(1.0F, 3)]
        public void GenerateSkin_TallHairColormap_UsesEumelaninForRow(float eumelanin, int expectedRow)
        {
            TestMCA.CreateModJar(GameDirectory, CreateRowColormap(2, 4));
            using var generator = new VillagerSkinGenerator(GameDirectory);
            var villager = CreateVillager();
            villager.Appearance.Genes[VillagerAppearance.GeneEumelanin] = eumelanin;

            using var skin = generator.GenerateSkin(villager);

            Assert.Equal(new Vec4b((byte)(10 * (expectedRow + 1)), 20, 30, 255), skin.GetIndexer()[0, 0]);
        }

        [Theory]
        [InlineData(null, "このバージョンの MCA Reborn（7.7.3+1.20.1）のスキンは、まだ生成できません。")]
        [InlineData("en", "Skins cannot be generated yet for this version of MCA Reborn (7.7.3+1.20.1).")]
        public void GenerateSkin_NewSkinVersion_ThrowsNotSupportedInCulture(string? culture, string expected)
        {
            TestMCA.CreateModJar(GameDirectory, modVersion: "7.7.3+1.20.1");
            using var generator = new VillagerSkinGenerator(GameDirectory);
            using var scope = new MCAStringsCultureScope(culture);

            var ex = Assert.Throws<NotSupportedException>(() => generator.GenerateSkin(CreateVillager()));

            Assert.Equal(expected, ex.Message);
        }

        // ── OutputSkin ────────────────────────────────────────────────────────

        [Fact]
        public void OutputSkin_NewSkinVersion_ThrowsAndWritesNothing()
        {
            TestMCA.CreateModJar(GameDirectory, modVersion: "7.6.28-beta.1+1.20.1");
            using var generator = new VillagerSkinGenerator(GameDirectory);
            string outputPath = _temp.CreateDirectory("out");

            Assert.Throws<NotSupportedException>(() => generator.OutputSkin(CreateVillager(), outputPath));

            Assert.Empty(Directory.GetFiles(outputPath));
        }

        [Fact]
        public void OutputSkin_WritesPng()
        {
            TestMCA.CreateModJar(GameDirectory);
            using var generator = new VillagerSkinGenerator(GameDirectory);
            string outputPath = _temp.CreateDirectory("out");

            generator.OutputSkin(CreateVillager(), outputPath);

            using var img = Cv2.ImRead(Path.Combine(outputPath, "villager-uuid.png"), ImreadModes.Unchanged);
            Assert.Equal(TestMCA.SkinSize, img.Width);
        }

        // ── GenerateFaceThumb ─────────────────────────────────────────────────

        [Fact]
        public void GenerateFaceThumb_ReturnsSpecifiedSize()
        {
            TestMCA.CreateModJar(GameDirectory);
            using var generator = new VillagerSkinGenerator(GameDirectory);

            var thumb = generator.GenerateFaceThumb(CreateVillager(), 16);

            Assert.Equal(16, thumb.PixelWidth);
            Assert.Equal(16, thumb.PixelHeight);
        }

        [Fact]
        public void GenerateFaceThumb_NewSkinVersion_ReturnsTransparentImage()
        {
            // スキンを生成できなくても、村人の一覧は出せるよう例外にしない
            TestMCA.CreateModJar(GameDirectory, modVersion: "7.7.3+1.20.1");
            using var generator = new VillagerSkinGenerator(GameDirectory);

            var thumb = generator.GenerateFaceThumb(CreateVillager(), 16);

            Assert.Equal(16, thumb.PixelWidth);
            Assert.Equal(16, thumb.PixelHeight);
            byte[] pixels = new byte[16 * 16 * 4];
            thumb.CopyPixels(pixels, 16 * 4, 0);
            Assert.All(pixels, b => Assert.Equal(0, b));
        }

        [Fact]
        public void GenerateFaceThumb_ShowsHeadArmorLayerOverHead()
        {
            // 頭（正面 8,8 から 8x8）に、頭の外側の層（40,8 から 8x8）を重ねる。服で外側の層を赤に塗る
            // （テスト用の素体と髪は全体が白なので、外側の層が頭を隠す）
            TestMCA.CreateModJar(GameDirectory, addEntries: zip => zip.AddBytes("assets/mca/skins/clothing/red_head.png", CreateHeadArmorPng(new Scalar(0, 0, 255, 255))));
            using var generator = new VillagerSkinGenerator(GameDirectory);
            var villager = CreateVillager();
            villager.Appearance.Clothes = "mca:skins/clothing/red_head.png";

            var thumb = generator.GenerateFaceThumb(villager, 8);

            byte[] pixels = new byte[8 * 8 * 4];
            thumb.CopyPixels(pixels, 8 * 4, 0);
            Assert.Equal(new byte[] { 0, 0, 255, 255 }, pixels[..4]);
        }

        /// <summary>
        /// 頭の外側の層の正面（40,8 から 8x8）だけを塗ったスキンの大きさの画像（PNG）を作成する。
        /// </summary>
        private static byte[] CreateHeadArmorPng(Scalar bgra)
        {
            using var mat = new Mat(TestMCA.SkinSize, TestMCA.SkinSize, MatType.CV_8UC4, Scalar.All(0));
            mat[new Rect(40, 8, 8, 8)].SetTo(bgra);
            Cv2.ImEncode(".png", mat, out byte[] png);
            return png;
        }
    }
}
