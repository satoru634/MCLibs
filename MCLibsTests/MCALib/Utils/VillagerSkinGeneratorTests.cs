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

        // ── OutputSkin ────────────────────────────────────────────────────────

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
    }
}
