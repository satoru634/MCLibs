using System.IO;
using MCALib.Data;
using MCALib.Utils;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Util;
using MCToolsCommonLib.Utils;
using OpenCvSharp;

namespace MCLibsTests.MCALib.Utils
{
    /// <summary>
    /// LegacySkinComposer のテスト
    /// </summary>
    /// <remarks>
    /// 色の計算（カラーマップ・染めた髪・アルビノ）は、VillagerSkinGenerator のテストで確かめている。ここでは重ねる順番と選ぶテクスチャを確かめる。
    /// </remarks>
    public class LegacySkinComposerTests : IDisposable
    {
        private static readonly Scalar Red = new Scalar(0, 0, 255, 255);

        private static readonly Scalar Blue = new Scalar(255, 0, 0, 255);

        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        private string GameDirectory => _temp.Combine("game");

        /// <summary>
        /// テスト用の jar から、テクスチャとカラーマップを用意する。
        /// </summary>
        private SkinTextureSource CreateTextures(Action<System.IO.Compression.ZipArchive>? addEntries = null)
        {
            string jar = TestMCA.CreateModJar(GameDirectory, addEntries: addEntries);
            var resourcePack = new ResourcePackInfo(Path.Combine(GameDirectory, "resourcepacks"));
            resourcePack.GetList();
            return new SkinTextureSource(GameDirectory, new JarLoader(jar, "ja-jp"), resourcePack);
        }

        /// <summary>
        /// テスト用の村人情報（遺伝子はすべて 0、髪と服は無し）を作成する。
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

        [Fact]
        public void ComposeSkin_ClothesAreDrawnOverHair()
        {
            // 古い jar の順番は 素体 → 目 → 髪 → 服（新しい jar の SkinExporter は 服 → 髪）
            using var textures = CreateTextures(zip =>
            {
                zip.AddPng("assets/mca/skins/hair/red.png", Red, TestMCA.SkinSize);
                zip.AddPng("assets/mca/skins/clothing/blue.png", Blue, TestMCA.SkinSize);
            });
            var composer = new LegacySkinComposer(textures);
            var villager = CreateVillager();
            villager.Appearance.Hair = "mca:skins/hair/red.png";
            villager.Appearance.Clothes = "mca:skins/clothing/blue.png";
            villager.Appearance.HairColor = unchecked((int)0xFFFFFFFF);   // 染めた白（赤のまま掛ける）

            using var skin = composer.ComposeSkin(villager);

            Assert.Equal(new Vec4b(255, 0, 0, 255), skin.GetIndexer()[0, 0]);
        }

        [Theory]
        [InlineData(false, 255)]   // オッドアイでなければ標準の目（透明）なので、素体の白
        [InlineData(true, 0)]      // オッドアイなら _hetero の目（赤）
        public void ComposeSkin_Heterochromia_UsesHeteroEye(bool hetero, int expectedBlue)
        {
            using var textures = CreateTextures(zip => zip.AddPng("assets/mca/skins/face/normal/male/0_hetero.png", Red, TestMCA.SkinSize));
            var composer = new LegacySkinComposer(textures);
            var villager = CreateVillager();
            if (hetero)
            {
                villager.TraitIds.Add(CommonDefine.HeterochromiaTraitId);
            }

            using var skin = composer.ComposeSkin(villager);

            Assert.Equal(new Vec4b((byte)expectedBlue, (byte)expectedBlue, 255, 255), skin.GetIndexer()[0, 0]);
        }

        [Fact]
        public void ComposeSkin_FaceGeneSelectsEyeInGenderFolder()
        {
            // 目は性別のフォルダから、遺伝子 Face × 22（0〜21 に丸める）で選ぶ。1.0 → 21
            using var textures = CreateTextures(zip => zip.AddPng("assets/mca/skins/face/normal/female/21.png", Red, TestMCA.SkinSize));
            var composer = new LegacySkinComposer(textures);
            var villager = CreateVillager("female");
            villager.Appearance.Genes[VillagerAppearance.GeneFace] = 1.0F;

            using var skin = composer.ComposeSkin(villager);

            Assert.Equal(new Vec4b(0, 0, 255, 255), skin.GetIndexer()[0, 0]);
        }

        [Fact]
        public void ComposeSkin_SkinGeneSelectsBaseTexture()
        {
            // 遺伝子 Skin × 5（0〜4 に丸める）で素体を選ぶ。1.0 → 4
            using var textures = CreateTextures(zip => zip.AddPng("assets/mca/skins/skin/male/4.png", Blue, TestMCA.SkinSize));
            var composer = new LegacySkinComposer(textures);
            var villager = CreateVillager();
            villager.Appearance.Genes[VillagerAppearance.GeneSkin] = 1.0F;

            using var skin = composer.ComposeSkin(villager);

            Assert.Equal(new Vec4b(255, 0, 0, 255), skin.GetIndexer()[0, 0]);
        }
    }
}
