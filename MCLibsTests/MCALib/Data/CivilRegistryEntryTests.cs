using MCALib.Data;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// CivilRegistryEntry のテスト
    /// </summary>
    public class CivilRegistryEntryTests
    {
        private const string VictimUuid = "9f6c7ebe-fdb0-4903-b16b-b5981e008e79";

        /// <summary>
        /// 死亡の記録（Minecraft の表示名の形。名前の後ろに状態の表示、hoverEvent に UUID が付く）
        /// </summary>
        private const string DeathJson = """
            {"translate":"death.attack.mob.item","with":[
              {"insertion":"9f6c7ebe-fdb0-4903-b16b-b5981e008e79","hoverEvent":{"action":"show_entity","contents":{"type":"mca:male_villager","id":"9F6C7EBE-fdb0-4903-b16b-b5981e008e79","name":{"text":"Alter"}}},"extra":[{"text":" ("},{"translate":"state.follow"},{"text":")"}],"text":"Alter"},
              {"hoverEvent":{"action":"show_entity","contents":{"type":"minecraft:zombie","id":"00000000-0000-0001-0000-000000000002","name":{"translate":"entity.minecraft.zombie"}}},"translate":"entity.minecraft.zombie"},
              {"translate":"chat.square_brackets","with":[{"text":"","extra":[{"translate":"item.minecraft.iron_sword"}]}]}]}
            """;

        private static string? Translate(string key)
        {
            return key switch
            {
                "events.marry" => "%1$sと%2$sが結婚しました！",
                "death.attack.mob.item" => "%1$sは%2$sの%3$sで殺害された",
                "entity.minecraft.zombie" => "ゾンビ",
                "chat.square_brackets" => "[%s]",
                "item.minecraft.iron_sword" => "鉄の剣",
                "state.follow" => "ついていく",
                _ => null,
            };
        }

        [Theory]
        [InlineData("events.marry", CivilRegistryEventKind.Marriage)]
        [InlineData("events.baby", CivilRegistryEventKind.Birth)]
        [InlineData("death.attack.generic", CivilRegistryEventKind.Death)]
        [InlineData("death.fell.accident.generic", CivilRegistryEventKind.Death)]
        [InlineData("civil_registry.bounty_hunters", CivilRegistryEventKind.Other)]
        [InlineData("deathly", CivilRegistryEventKind.Other)]
        [InlineData("", CivilRegistryEventKind.Other)]
        public void Kind_IsDecidedByTranslationKey(string key, CivilRegistryEventKind expected)
        {
            var entry = new CivilRegistryEntry($$"""{"translate":"{{key}}"}""");

            Assert.Equal(key, entry.TranslationKey);
            Assert.Equal(expected, entry.Kind);
        }

        [Fact]
        public void Marriage_ReadsPeopleAndText()
        {
            var entry = new CivilRegistryEntry("""{"translate":"events.marry","with":[{"text":"Alter"},{"text":"Olga"}]}""");

            var alter = new CivilRegistryPerson("Alter", "");
            var olga = new CivilRegistryPerson("Olga", "");
            Assert.Equal([alter, olga], entry.People);
            Assert.Equal("AlterとOlgaが結婚しました！", entry.GetText(Translate));
            Assert.Equal([new("Alter", alter), new("と"), new("Olga", olga), new("が結婚しました！")], entry.GetParts(Translate));
        }

        [Fact]
        public void Death_SeparatesNameFromStateAndReadsUuid()
        {
            var entry = new CivilRegistryEntry(DeathJson);

            // 名前の無いモブ（種類の名前）と道具は、人として扱わない
            CivilRegistryPerson victim = Assert.Single(entry.People);
            Assert.Equal(new CivilRegistryPerson("Alter", VictimUuid), victim);
            Assert.Equal(CivilRegistryEventKind.Death, entry.Kind);
            Assert.Equal("Alter (ついていく)はゾンビの[鉄の剣]で殺害された", entry.GetText(Translate));
            Assert.Equal(new CivilRegistryTextPart("Alter", victim), entry.GetParts(Translate)[0]);
            Assert.Equal(new CivilRegistryTextPart(" (ついていく)"), entry.GetParts(Translate)[1]);
        }

        [Fact]
        public void NoTranslation_ShowsKeyAndNames()
        {
            var entry = new CivilRegistryEntry("""{"translate":"events.unknown","with":["Alter",{"text":"Olga"}]}""");

            Assert.Equal("events.unknown (Alter, Olga)", entry.GetText(_ => null));
            Assert.Equal(2, entry.GetParts(_ => null).Count(part => part.Person != null));
        }

        [Fact]
        public void Extra_IsAppended()
        {
            var entry = new CivilRegistryEntry("""{"translate":"events.unknown","extra":["!",{"translate":"entity.minecraft.zombie"}]}""");

            Assert.Equal("events.unknown!ゾンビ", entry.GetText(Translate));
        }

        [Theory]
        [InlineData("not json", "not json")]
        [InlineData("", "")]
        [InlineData("{}", "{}")]
        [InlineData("[]", "[]")]
        [InlineData("null", "null")]
        [InlineData("\"plain\"", "plain")]
        [InlineData("{\"text\":\"plain\"}", "plain")]
        [InlineData("{\"text\":\"plain\",\"translate\":\"events.marry\",\"with\":[\"A\",\"B\"]}", "plain")] // text が本文になり、翻訳キーは使われない
        public void NoTranslationKey_IsOtherAndShowsText(string json, string expected)
        {
            var entry = new CivilRegistryEntry(json);

            Assert.Equal(json, entry.Json);
            Assert.Equal("", entry.TranslationKey);
            Assert.Equal(CivilRegistryEventKind.Other, entry.Kind);
            Assert.Empty(entry.People);
            Assert.Equal(expected, entry.GetText(Translate));
        }

        [Theory]
        [InlineData("""{"text":"A","hoverEvent":"broken"}""")]
        [InlineData("""{"text":"A","hoverEvent":{"action":"show_text","contents":{"id":"9f6c7ebe-fdb0-4903-b16b-b5981e008e79"}}}""")]
        [InlineData("""{"text":"A","hoverEvent":{"action":"show_entity","contents":{"id":"broken"}}}""")]
        [InlineData("""{"text":"A","hoverEvent":{"action":"show_entity"}}""")]
        public void BrokenHoverEvent_HasNoUuid(string argument)
        {
            var entry = new CivilRegistryEntry($$"""{"translate":"events.baby","with":[{{argument}}]}""");

            Assert.Equal(new CivilRegistryPerson("A", ""), Assert.Single(entry.People));
        }
    }
}
