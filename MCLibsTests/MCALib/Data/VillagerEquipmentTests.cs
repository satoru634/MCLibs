using fNbt;
using MCALib.Data;
using MCLibsTests.Helpers;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// VillagerEquipment のテスト
    /// </summary>
    public class VillagerEquipmentTests
    {
        private static NbtCompound CreateData(NbtCompound[] handItems, NbtCompound[] armorItems)
        {
            var hands = new NbtList("HandItems", NbtTagType.Compound);
            hands.AddRange(handItems);
            var armor = new NbtList("ArmorItems", NbtTagType.Compound);
            armor.AddRange(armorItems);
            return new NbtCompound { hands, armor };
        }

        private static VillagerEquipment Read(NbtCompound data)
        {
            return new VillagerEquipment(data, TagItemStackReader.Instance);
        }

        [Fact]
        public void Constructor_Nbt_MapsSlotsInVanillaOrder()
        {
            // HandItems は [メイン, オフ]、ArmorItems は [足, 脚, 胴, 頭]
            var data = CreateData(
                [TestMCA.CreateItemNbt("minecraft:iron_sword"), TestMCA.CreateItemNbt("minecraft:shield")],
                [TestMCA.CreateItemNbt("minecraft:iron_boots"), TestMCA.CreateItemNbt("minecraft:iron_leggings"),
                 TestMCA.CreateItemNbt("minecraft:iron_chestplate"), TestMCA.CreateItemNbt("minecraft:iron_helmet")]);

            var equipment = Read(data);

            Assert.Equal("minecraft:iron_sword", equipment.MainHand?.Id);
            Assert.Equal("minecraft:shield", equipment.OffHand?.Id);
            Assert.Equal("minecraft:iron_boots", equipment.Feet?.Id);
            Assert.Equal("minecraft:iron_leggings", equipment.Legs?.Id);
            Assert.Equal("minecraft:iron_chestplate", equipment.Chest?.Id);
            Assert.Equal("minecraft:iron_helmet", equipment.Head?.Id);
            Assert.True(equipment.HasAny());
        }

        [Fact]
        public void Constructor_EmptySlots_AreNull()
        {
            var data = CreateData(
                [new NbtCompound(), TestMCA.CreateItemNbt("minecraft:shield")],
                [new NbtCompound(), new NbtCompound(), new NbtCompound(), new NbtCompound()]);

            var equipment = Read(data);

            Assert.Null(equipment.MainHand);
            Assert.Equal("minecraft:shield", equipment.OffHand?.Id);
            Assert.Null(equipment.Feet);
            Assert.Null(equipment.Legs);
            Assert.Null(equipment.Chest);
            Assert.Null(equipment.Head);
        }

        [Fact]
        public void Constructor_NoKeys_NothingEquipped()
        {
            var equipment = Read(new NbtCompound());

            Assert.False(equipment.HasAny());
        }

        [Fact]
        public void Constructor_ShortLists_MissingSlotsAreNull()
        {
            // リストの要素が足りなくても例外にしない
            var data = CreateData([TestMCA.CreateItemNbt("minecraft:iron_sword")], [TestMCA.CreateItemNbt("minecraft:iron_boots")]);

            var equipment = Read(data);

            Assert.Equal("minecraft:iron_sword", equipment.MainHand?.Id);
            Assert.Null(equipment.OffHand);
            Assert.Equal("minecraft:iron_boots", equipment.Feet?.Id);
            Assert.Null(equipment.Head);
        }

        [Fact]
        public void Constructor_ListsWrongType_NothingEquipped()
        {
            var data = new NbtCompound { new NbtString("HandItems", "x"), new NbtInt("ArmorItems", 1) };

            Assert.False(Read(data).HasAny());
        }

        [Fact]
        public void Constructor_Default_NothingEquipped()
        {
            Assert.False(new VillagerEquipment().HasAny());
        }

        [Fact]
        public void Constructor_Copy_CopiesItemsDeeply()
        {
            var original = new VillagerEquipment
            {
                MainHand = new ItemStackInfo("minecraft:iron_sword", 1) { Enchantments = [new ItemEnchantment("minecraft:sharpness", 2)] },
                Head = new ItemStackInfo("minecraft:iron_helmet", 1),
            };

            var copy = new VillagerEquipment(original);

            Assert.NotSame(original.MainHand, copy.MainHand);
            Assert.NotSame(original.MainHand!.Enchantments, copy.MainHand!.Enchantments);
            Assert.Equal("minecraft:iron_sword", copy.MainHand.Id);
            Assert.Equal("minecraft:iron_helmet", copy.Head?.Id);
            Assert.Null(copy.OffHand);
        }

        [Fact]
        public void Json_RoundTrip_KeepsSlots()
        {
            var original = new VillagerEquipment { OffHand = new ItemStackInfo("minecraft:shield", 1) };

            var loaded = System.Text.Json.JsonSerializer.Deserialize<VillagerEquipment>(System.Text.Json.JsonSerializer.Serialize(original))!;

            Assert.Equal("minecraft:shield", loaded.OffHand?.Id);
            Assert.Null(loaded.MainHand);
        }
    }
}
