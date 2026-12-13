using fNbt;
using MCALib.Data;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// VillagerHairLayers のテスト
    /// </summary>
    public class VillagerHairLayersTests
    {
        // ── コンストラクタ ────────────────────────────────────────────────────

        [Fact]
        public void Constructor_Nbt_ReadsEachLayer()
        {
            var data = new NbtCompound
            {
                new NbtString("HairBack", "back"),
                new NbtString("HairBase", "base"),
                new NbtString("HairBangs", "bangs"),
                new NbtString("HairFront", "front"),
                new NbtString("HairExtra", "extra"),
            };

            var layers = new VillagerHairLayers(data);

            Assert.Equal("back", layers.Back);
            Assert.Equal("base", layers.Base);
            Assert.Equal("bangs", layers.Bangs);
            Assert.Equal("front", layers.Front);
            Assert.Equal("extra", layers.Extra);
        }

        [Fact]
        public void Constructor_EmptyNbt_AllLayersEmpty()
        {
            var layers = new VillagerHairLayers(new NbtCompound());

            Assert.False(layers.HasAny());
            Assert.Empty(layers.GetLayersInDrawOrder());
        }

        [Fact]
        public void Constructor_Copy_CopiesValues()
        {
            var source = new VillagerHairLayers { Back = "back", Extra = "extra" };

            var copy = new VillagerHairLayers(source);
            source.Back = "changed";

            Assert.Equal("back", copy.Back);
            Assert.Equal("extra", copy.Extra);
        }

        // ── HasAny / GetLayersInDrawOrder ────────────────────────────────────

        [Fact]
        public void GetLayersInDrawOrder_ReturnsNonEmptyLayersInDrawOrder()
        {
            // 重ねる順番は back → base → bangs → front → extra
            var layers = new VillagerHairLayers { Extra = "extra", Bangs = "bangs", Back = "back" };

            Assert.True(layers.HasAny());
            Assert.Equal(new[] { "back", "bangs", "extra" }, layers.GetLayersInDrawOrder());
        }
    }
}
