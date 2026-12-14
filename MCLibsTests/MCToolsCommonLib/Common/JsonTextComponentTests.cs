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
    }
}
