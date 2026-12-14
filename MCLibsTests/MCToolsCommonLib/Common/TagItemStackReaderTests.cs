using fNbt;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Common;

namespace MCLibsTests.MCToolsCommonLib.Common
{
    /// <summary>
    /// TagItemStackReader のテスト
    /// </summary>
    public class TagItemStackReaderTests
    {
        private readonly TagItemStackReader _reader = TagItemStackReader.Instance;

        // ── 基本 ─────────────────────────────────────────────────────────────

        [Fact]
        public void Read_WithoutTag_ReturnsIdAndCount()
        {
            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:bread", 3))!;

            Assert.Equal("minecraft:bread", item.Id);
            Assert.Equal(3, item.Count);
            Assert.Equal("", item.Tag);
            Assert.Equal("", item.CustomName);
            Assert.Empty(item.Enchantments);
            Assert.Equal(0, item.Damage);
        }

        [Fact]
        public void Read_WithTag_ReadsDamageNameAndEnchantments()
        {
            var tag = new NbtCompound
            {
                new NbtInt("Damage", 12),
                new NbtCompound("display") { new NbtString("Name", "{\"text\":\"Excalibur\",\"italic\":false}") },
                new NbtList("Enchantments", NbtTagType.Compound)
                {
                    new NbtCompound { new NbtString("id", "minecraft:sharpness"), new NbtShort("lvl", 2) },
                    new NbtCompound { new NbtString("id", "cyclic:quickshot"), new NbtShort("lvl", 1) },
                },
            };

            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:iron_sword", 1, tag))!;

            Assert.Equal(12, item.Damage);
            Assert.Equal("Excalibur", item.CustomName);
            Assert.Equal(new[] { ("minecraft:sharpness", 2), ("cyclic:quickshot", 1) }, item.Enchantments.Select(e => (e.Id, e.Level)));
            Assert.StartsWith("{Damage:12,", item.Tag);
        }

        [Fact]
        public void Read_Tag_SameStringAsGenerateDataTagCompound()
        {
            // Tag は今までの InventoryItem.Name の {...} の部分と同じ文字列
            var tag = new NbtCompound { new NbtString("Potion", "minecraft:healing") };

            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:potion", 1, tag))!;

            Assert.Equal("{Potion:minecraft:healing}", item.Tag);
        }

        [Fact]
        public void Read_LoreStringList_ReadsTagWithoutException()
        {
            // display.Lore などの文字列のリストを持つアイテムでも読める
            var tag = new NbtCompound
            {
                new NbtCompound("display")
                {
                    new NbtString("Name", "{\"text\":\"Blade\"}"),
                    new NbtList("Lore", NbtTagType.String) { new NbtString("line1"), new NbtString("line2") },
                },
                new NbtList("CanDestroy", NbtTagType.String) { new NbtString("minecraft:stone") },
            };

            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:iron_sword", 1, tag))!;

            Assert.Equal("Blade", item.CustomName);
            Assert.Equal("{display:{Name:{\"text\":\"Blade\"},Lore:[line1,line2]},CanDestroy:[minecraft:stone]}", item.Tag);
        }

        // ── 空のスロット ──────────────────────────────────────────────────────

        [Fact]
        public void Read_EmptyCompound_ReturnsNull()
        {
            Assert.Null(_reader.Read(new NbtCompound()));
        }

        [Fact]
        public void Read_Air_ReturnsNull()
        {
            Assert.Null(_reader.Read(TestMCA.CreateItemNbt(TagItemStackReader.AirId, 1)));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void Read_CountZeroOrLess_ReturnsNull(int count)
        {
            var item = new NbtCompound { new NbtString("id", "minecraft:bread"), new NbtInt("Count", count) };

            Assert.Null(_reader.Read(item));
        }

        [Fact]
        public void Read_NullOrNotCompound_ReturnsNull()
        {
            Assert.Null(_reader.Read(null));
            Assert.Null(_reader.Read(new NbtString("item", "minecraft:bread")));
        }

        [Fact]
        public void Read_IdNotString_ReturnsNull()
        {
            var item = new NbtCompound { new NbtInt("id", 5), new NbtByte("Count", 1) };

            Assert.Null(_reader.Read(item));
        }

        // ── 個数 ─────────────────────────────────────────────────────────────

        [Fact]
        public void Read_LowercaseCount_ReadsCount()
        {
            var item = new NbtCompound { new NbtString("id", "minecraft:bread"), new NbtInt("count", 12) };

            Assert.Equal(12, _reader.Read(item)!.Count);
        }

        [Fact]
        public void Read_NoCount_CountIsOne()
        {
            var item = new NbtCompound { new NbtString("id", "minecraft:apple") };

            Assert.Equal(1, _reader.Read(item)!.Count);
        }

        // ── エンチャント ──────────────────────────────────────────────────────

        [Fact]
        public void Read_EnchantmentWithoutNamespace_AddsMinecraftNamespace()
        {
            var tag = new NbtCompound
            {
                new NbtList("Enchantments", NbtTagType.Compound) { new NbtCompound { new NbtString("id", "protection"), new NbtShort("lvl", 4) } },
            };

            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:iron_chestplate", 1, tag))!;

            Assert.Equal("minecraft:protection", Assert.Single(item.Enchantments).Id);
        }

        [Theory]
        [InlineData(-3, 0)]
        [InlineData(300, TagItemStackReader.MaxEnchantmentLevel)]
        public void Read_EnchantmentLevelOutOfRange_IsClamped(int level, int expected)
        {
            var tag = new NbtCompound
            {
                new NbtList("Enchantments", NbtTagType.Compound) { new NbtCompound { new NbtString("id", "minecraft:sharpness"), new NbtInt("lvl", level) } },
            };

            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:iron_sword", 1, tag))!;

            Assert.Equal(expected, Assert.Single(item.Enchantments).Level);
        }

        [Fact]
        public void Read_EnchantmentWithoutId_IsSkipped()
        {
            var tag = new NbtCompound
            {
                new NbtList("Enchantments", NbtTagType.Compound)
                {
                    new NbtCompound { new NbtShort("lvl", 1) },
                    new NbtCompound { new NbtString("id", "minecraft:unbreaking"), new NbtShort("lvl", 3) },
                },
            };

            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:iron_sword", 1, tag))!;

            Assert.Equal("minecraft:unbreaking", Assert.Single(item.Enchantments).Id);
        }

        [Fact]
        public void Read_EnchantedBook_ReadsStoredEnchantments()
        {
            // エンチャントの本は StoredEnchantments に記録している
            var tag = new NbtCompound
            {
                new NbtList("StoredEnchantments", NbtTagType.Compound)
                {
                    new NbtCompound { new NbtString("id", "minecraft:mending"), new NbtShort("lvl", 1) },
                },
            };

            var item = _reader.Read(TestMCA.CreateItemNbt(TagItemStackReader.EnchantedBookId, 1, tag))!;

            Assert.Equal(new[] { ("minecraft:mending", 1) }, item.Enchantments.Select(e => (e.Id, e.Level)));
        }

        [Fact]
        public void Read_NotEnchantedBook_IgnoresStoredEnchantments()
        {
            // 本以外は StoredEnchantments を読まない（Minecraft と同じ）
            var tag = new NbtCompound
            {
                new NbtList("StoredEnchantments", NbtTagType.Compound)
                {
                    new NbtCompound { new NbtString("id", "minecraft:mending"), new NbtShort("lvl", 1) },
                },
                new NbtList("Enchantments", NbtTagType.Compound)
                {
                    new NbtCompound { new NbtString("id", "minecraft:unbreaking"), new NbtShort("lvl", 3) },
                },
            };

            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:diamond_pickaxe", 1, tag))!;

            Assert.Equal(new[] { ("minecraft:unbreaking", 3) }, item.Enchantments.Select(e => (e.Id, e.Level)));
        }

        // ── 型が違う値 ────────────────────────────────────────────────────────

        [Fact]
        public void Read_WrongTypes_UsesDefaults()
        {
            // tag の中身の型が違っても例外にせず、読めない値は既定値にする
            var tag = new NbtCompound
            {
                new NbtString("Damage", "many"),
                new NbtString("display", "broken"),
                new NbtCompound("Enchantments"),
            };

            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:iron_sword", 1, tag))!;

            Assert.Equal(0, item.Damage);
            Assert.Equal("", item.CustomName);
            Assert.Empty(item.Enchantments);
        }

        [Fact]
        public void Read_TagNotCompound_IgnoresTag()
        {
            var item = TestMCA.CreateItemNbt("minecraft:stone", 2);
            item.Add(new NbtString("tag", "broken"));

            var result = _reader.Read(item)!;

            Assert.Equal(("minecraft:stone", 2, ""), (result.Id, result.Count, result.Tag));
        }

        [Fact]
        public void Read_CustomNameNotJson_IsEmpty()
        {
            var tag = new NbtCompound { new NbtCompound("display") { new NbtString("Name", "not json") } };

            var item = _reader.Read(TestMCA.CreateItemNbt("minecraft:stone", 1, tag))!;

            Assert.Equal("", item.CustomName);
        }
    }
}
