using fNbt;
using MCALib.Data;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// VillagerAppearance のテスト
    /// </summary>
    public class VillagerAppearanceTests
    {
        // ── コンストラクタ ────────────────────────────────────────────────────

        [Fact]
        public void Constructor_Default_UsesMcaDefaults()
        {
            var appearance = new VillagerAppearance();

            Assert.Equal("", appearance.Clothes);
            Assert.Equal("", appearance.Hair);
            Assert.Equal("", appearance.Skin);
            Assert.False(appearance.HairLayers.HasAny());
            Assert.Equal(unchecked((int)0xFF000000), appearance.SkinColor);
            Assert.Equal(unchecked((int)0xFF000000), appearance.HairColor);
            Assert.Equal(unchecked((int)0xFFFFFFFF), appearance.EyeColor);
            Assert.Equal(unchecked((int)0xFFFFFFFF), appearance.EyeColorLeft);
            Assert.Empty(appearance.Genes);
        }

        [Fact]
        public void Constructor_Nbt_ReadsValues()
        {
            var data = new NbtCompound
            {
                new NbtString("Clothes", "mca:clothes.png"),
                new NbtString("Hair", "mca:hair.png"),
                new NbtString("HairFront", "mca:front.png"),
                new NbtString("Skin", "mca:skin.png"),
                new NbtInt("SkinColor", 1),
                new NbtInt("HairColor", 2),
                new NbtInt("EyeColor", 3),
                new NbtInt("EyeColorLeft", 4),
            };

            var appearance = new VillagerAppearance(data);

            Assert.Equal("mca:clothes.png", appearance.Clothes);
            Assert.Equal("mca:hair.png", appearance.Hair);
            Assert.Equal("mca:front.png", appearance.HairLayers.Front);
            Assert.Equal("mca:skin.png", appearance.Skin);
            Assert.Equal(1, appearance.SkinColor);
            Assert.Equal(2, appearance.HairColor);
            Assert.Equal(3, appearance.EyeColor);
            Assert.Equal(4, appearance.EyeColorLeft);
        }

        [Fact]
        public void Constructor_EmptyNbt_UsesMcaDefaults()
        {
            var appearance = new VillagerAppearance(new NbtCompound());

            Assert.Equal(VillagerAppearance.DefaultSkinColor, appearance.SkinColor);
            Assert.Equal(VillagerAppearance.UndyedHairColor, appearance.HairColor);
            Assert.Equal(VillagerAppearance.DefaultEyeColor, appearance.EyeColor);
            Assert.Equal(VillagerAppearance.DefaultEyeColor, appearance.EyeColorLeft);
            Assert.Empty(appearance.Genes);
        }

        [Fact]
        public void Constructor_Nbt_ReadsOnlyNumericGeneKeys()
        {
            // Gene<名前> の数値のキーだけを遺伝子として読む（アドオンの遺伝子も含む）
            var data = new NbtCompound
            {
                new NbtFloat("GeneSkin", 0.25F),
                new NbtDouble("GeneAddon", 0.75),
                new NbtString("GeneText", "x"),
                new NbtFloat("Gene", 0.1F),
                new NbtFloat("gene_face", 0.3F),
            };

            var appearance = new VillagerAppearance(data);

            Assert.Equal(2, appearance.Genes.Count);
            Assert.Equal(0.25F, appearance.Genes["Skin"]);
            Assert.Equal(0.75F, appearance.Genes["Addon"]);
        }

        [Fact]
        public void Constructor_Copy_CopiesValuesAsIndependentInstance()
        {
            var source = new VillagerAppearance { Hair = "mca:hair.png", HairColor = 5 };
            source.Genes["Skin"] = 0.2F;
            source.HairLayers.Base = "mca:base.png";

            var copy = new VillagerAppearance(source);
            source.Genes["Skin"] = 0.9F;
            source.HairLayers.Base = "changed";

            Assert.Equal("mca:hair.png", copy.Hair);
            Assert.Equal(5, copy.HairColor);
            Assert.Equal(0.2F, copy.Genes["Skin"]);
            Assert.Equal("mca:base.png", copy.HairLayers.Base);
        }

        // ── GetGene ──────────────────────────────────────────────────────────

        [Fact]
        public void GetGene_Recorded_ReturnsValue()
        {
            var appearance = new VillagerAppearance();
            appearance.Genes[VillagerAppearance.GeneFace] = 0.3F;

            Assert.Equal(0.3F, appearance.GetGene(VillagerAppearance.GeneFace));
        }

        [Fact]
        public void GetGene_NotRecorded_ReturnsDefault()
        {
            Assert.Equal(0.5F, new VillagerAppearance().GetGene(VillagerAppearance.GeneFace));
        }

        // ── IsHairDyed ───────────────────────────────────────────────────────

        [Theory]
        [InlineData(0xFF000000u, false)]
        [InlineData(0xFF000001u, true)]
        [InlineData(0xFFFFFFFFu, true)]
        [InlineData(0x00000000u, true)]
        public void IsHairDyed_ReturnsWhetherNotUndyedColor(uint hairColor, bool expected)
        {
            var appearance = new VillagerAppearance { HairColor = unchecked((int)hairColor) };

            Assert.Equal(expected, appearance.IsHairDyed);
        }
    }
}
