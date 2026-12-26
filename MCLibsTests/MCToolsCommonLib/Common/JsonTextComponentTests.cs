using System.Text.Json;
using MCToolsCommonLib.Common;

namespace MCLibsTests.MCToolsCommonLib.Common
{
    /// <summary>
    /// JsonTextComponent のテスト
    /// </summary>
    public class JsonTextComponentTests
    {
        [Theory]
        [InlineData("{\"text\":\"Excalibur\"}", "Excalibur")]
        [InlineData("\"Plain\"", "Plain")]
        [InlineData("{\"text\":\"名前\",\"italic\":false,\"color\":\"gold\"}", "名前")]
        [InlineData("{\"text\":\"A\",\"extra\":[\"B\",{\"text\":\"C\",\"extra\":[{\"text\":\"D\"}]}]}", "ABCD")]
        [InlineData("[{\"text\":\"A\"},\"B\",{\"text\":\"C\"}]", "ABC")]
        [InlineData("{\"translate\":\"item.minecraft.bread\"}", "item.minecraft.bread")]
        [InlineData("{\"translate\":\"item.custom\",\"fallback\":\"Bread\"}", "Bread")]
        [InlineData("{\"keybind\":\"key.jump\"}", "key.jump")]
        [InlineData("{\"score\":{\"name\":\"@p\",\"objective\":\"x\"}}", "")]
        [InlineData("{\"text\":\"\",\"extra\":[{\"text\":\"Hi\"}]}", "Hi")]
        [InlineData("123", "123")]
        [InlineData("{\"text\":5}", "5")]
        public void ToPlainText_JsonText_ReturnsPlainText(string json, string expected)
        {
            Assert.Equal(expected, JsonTextComponent.ToPlainText(json));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("not json")]
        [InlineData("{\"text\":")]
        public void ToPlainText_EmptyOrInvalid_ReturnsEmpty(string? json)
        {
            Assert.Equal("", JsonTextComponent.ToPlainText(json));
        }

        [Fact]
        public void ToPlainText_TooDeep_DoesNotThrow()
        {
            // 壊れたデータ（入れ子が深すぎる）でも例外にしない
            string json = string.Concat(Enumerable.Repeat("[", 1000)) + "\"x\"" + string.Concat(Enumerable.Repeat("]", 1000));

            Assert.Equal("", JsonTextComponent.ToPlainText(json));
        }

        // ── 翻訳 ─────────────────────────────────────────────────────────────

        /// <summary>
        /// テスト用の翻訳
        /// </summary>
        private static string? Translate(string key)
        {
            return key switch
            {
                "greet" => "%1$sと%2$s",
                "reverse" => "%2$s < %1$s",
                "order" => "%s, %s",
                "percent" => "100%% %s",
                "mob" => "ゾンビ",
                _ => null,
            };
        }

        [Theory]
        [InlineData("{\"translate\":\"greet\",\"with\":[{\"text\":\"A\"},\"B\"]}", "AとB")]
        [InlineData("{\"translate\":\"reverse\",\"with\":[\"A\",\"B\"]}", "B < A")]
        [InlineData("{\"translate\":\"order\",\"with\":[\"A\",\"B\"]}", "A, B")]
        [InlineData("{\"translate\":\"percent\",\"with\":[\"A\"]}", "100% A")]
        [InlineData("{\"translate\":\"greet\",\"with\":[\"A\",{\"translate\":\"mob\"}],\"extra\":[\"！\"]}", "Aとゾンビ！")]
        [InlineData("{\"translate\":\"greet\",\"with\":[\"%2$s\",\"%s\"]}", "%2$sと%s")] // 引数の中の % は埋め込みとして扱わない
        [InlineData("{\"translate\":\"greet\",\"with\":[\"A\"]}", "Aと%2$s")] // 引数が足りない
        [InlineData("{\"translate\":\"none\",\"fallback\":\"<%s>\",\"with\":[\"A\"]}", "<A>")]
        [InlineData("{\"translate\":\"none\"}", "none")]
        [InlineData("{\"translate\":\"no%sne\",\"with\":[\"A\",\"B\"]}", "no%sne (A, B)")]
        [InlineData("{\"translate\":\"greet\",\"with\":\"broken\"}", "%1$sと%2$s")]
        [InlineData("{\"text\":\"A\"}", "A")]
        [InlineData("not json", "")]
        public void ToPlainText_WithTranslate_FormatsArguments(string json, string expected)
        {
            Assert.Equal(expected, JsonTextComponent.ToPlainText(json, Translate));
        }

        [Theory]
        [InlineData("{\"translate\":\"greet\"}", "greet")]
        [InlineData("{\"text\":\"A\",\"translate\":\"greet\"}", "")]
        [InlineData("{\"text\":\"\",\"translate\":\"greet\"}", "")]
        [InlineData("{\"text\":{},\"translate\":\"greet\"}", "greet")] // 文字にできない text は、ToPlainText と同じく無いものとする
        [InlineData("{\"text\":\"A\"}", "")]
        [InlineData("\"greet\"", "")]
        public void GetTranslationKey_TextHasPriority(string json, string expected)
        {
            using JsonDocument document = JsonDocument.Parse(json);

            Assert.Equal(expected, JsonTextComponent.GetTranslationKey(document.RootElement));
            Assert.Equal(expected.Length > 0, JsonTextComponent.GetTemplate(document.RootElement, Translate) != null);
        }

        [Fact]
        public void ToPlainText_WithTranslateNestedTooDeep_DoesNotThrow()
        {
            string json = string.Concat(Enumerable.Repeat("{\"translate\":\"percent\",\"with\":[", 1000)) + "1" + string.Concat(Enumerable.Repeat("]}", 1000));

            Assert.Equal("", JsonTextComponent.ToPlainText(json, Translate));
        }

        [Fact]
        public void SplitTemplate_SeparatesTextAndArguments()
        {
            Assert.Equal(
                [new TextTemplatePart("", 1), new TextTemplatePart(" 50% ", null), new TextTemplatePart("", 0), new TextTemplatePart("!", null)],
                JsonTextComponent.SplitTemplate("%2$s 50%% %s!", 2));
        }

        [Theory]
        [InlineData("%0$s")]
        [InlineData("%3$s")]
        [InlineData("%99999999999$s")]
        [InlineData("%d")]
        [InlineData("50%")]
        public void SplitTemplate_InvalidPlaceholder_IsKeptAsText(string template)
        {
            Assert.Equal([new TextTemplatePart(template, null)], JsonTextComponent.SplitTemplate(template, 2));
        }

        [Fact]
        public void SplitTemplate_Empty_ReturnsNoParts()
        {
            Assert.Empty(JsonTextComponent.SplitTemplate("", 0));
        }
    }
}
