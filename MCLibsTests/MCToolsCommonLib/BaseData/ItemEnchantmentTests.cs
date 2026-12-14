using MCToolsCommonLib.BaseData;

namespace MCLibsTests.MCToolsCommonLib.BaseData
{
    /// <summary>
    /// ItemEnchantment のテスト
    /// </summary>
    public class ItemEnchantmentTests
    {
        [Fact]
        public void Constructor_Default_InitializesToEmpty()
        {
            var enchantment = new ItemEnchantment();

            Assert.Equal("", enchantment.Id);
            Assert.Equal(0, enchantment.Level);
        }

        [Fact]
        public void Constructor_WithValues_SetsValues()
        {
            var enchantment = new ItemEnchantment("minecraft:sharpness", 3);

            Assert.Equal("minecraft:sharpness", enchantment.Id);
            Assert.Equal(3, enchantment.Level);
        }

        [Fact]
        public void Constructor_Copy_CopiesValues()
        {
            var original = new ItemEnchantment("minecraft:protection", 4);

            var copy = new ItemEnchantment(original);

            Assert.NotSame(original, copy);
            Assert.Equal(("minecraft:protection", 4), (copy.Id, copy.Level));
        }
    }
}
