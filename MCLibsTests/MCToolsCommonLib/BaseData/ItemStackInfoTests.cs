using System.Text.Json;
using MCToolsCommonLib.BaseData;

namespace MCLibsTests.MCToolsCommonLib.BaseData
{
    /// <summary>
    /// ItemStackInfo のテスト
    /// </summary>
    public class ItemStackInfoTests
    {
        private static ItemStackInfo CreateSword()
        {
            return new ItemStackInfo("minecraft:iron_sword", 1)
            {
                Tag = "{Damage:5}",
                CustomName = "Excalibur",
                Damage = 5,
                Enchantments = [new ItemEnchantment("minecraft:sharpness", 2), new ItemEnchantment("minecraft:unbreaking", 3)],
            };
        }

        [Fact]
        public void Constructor_Default_InitializesToEmpty()
        {
            var item = new ItemStackInfo();

            Assert.Equal("", item.Id);
            Assert.Equal(0, item.Count);
            Assert.Equal("", item.Tag);
            Assert.Equal("", item.CustomName);
            Assert.Empty(item.Enchantments);
            Assert.Equal(0, item.Damage);
        }

        [Fact]
        public void Constructor_IdAndCount_SetsValuesAndLeavesOthersEmpty()
        {
            var item = new ItemStackInfo("minecraft:bread", 3);

            Assert.Equal("minecraft:bread", item.Id);
            Assert.Equal(3, item.Count);
            Assert.Equal("", item.Tag);
            Assert.Empty(item.Enchantments);
        }

        [Fact]
        public void Constructor_Copy_CopiesValuesDeeply()
        {
            var original = CreateSword();

            var copy = new ItemStackInfo(original);

            Assert.Equal(original.Id, copy.Id);
            Assert.Equal(original.Count, copy.Count);
            Assert.Equal(original.Tag, copy.Tag);
            Assert.Equal(original.CustomName, copy.CustomName);
            Assert.Equal(original.Damage, copy.Damage);
            Assert.NotSame(original.Enchantments, copy.Enchantments);
            Assert.NotSame(original.Enchantments[0], copy.Enchantments[0]);
            Assert.Equal(original.Enchantments.Select(e => (e.Id, e.Level)), copy.Enchantments.Select(e => (e.Id, e.Level)));
        }

        [Fact]
        public void Json_RoundTrip_KeepsValues()
        {
            // 中間キャッシュ（JSON）に保存されるので、書いて読み直しても同じ値になる
            var original = CreateSword();

            var loaded = JsonSerializer.Deserialize<ItemStackInfo>(JsonSerializer.Serialize(original))!;

            Assert.Equal(("minecraft:iron_sword", 1, "{Damage:5}", "Excalibur", 5),
                (loaded.Id, loaded.Count, loaded.Tag, loaded.CustomName, loaded.Damage));
            Assert.Equal(original.Enchantments.Select(e => (e.Id, e.Level)), loaded.Enchantments.Select(e => (e.Id, e.Level)));
        }
    }
}
