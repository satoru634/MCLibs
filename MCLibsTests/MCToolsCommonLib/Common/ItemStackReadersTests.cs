using MCToolsCommonLib.Common;

namespace MCLibsTests.MCToolsCommonLib.Common
{
    /// <summary>
    /// ItemStackReaders のテスト
    /// </summary>
    public class ItemStackReadersTests
    {
        [Theory]
        [InlineData("1.20.1")]
        [InlineData("1.19.2")]
        [InlineData("")]
        [InlineData(null)]
        public void ForMinecraftVersion_UpTo1204OrUnknown_ReturnsTagReader(string? version)
        {
            Assert.IsType<TagItemStackReader>(ItemStackReaders.ForMinecraftVersion(version));
        }

        [Fact]
        public void ForMinecraftVersion_ComponentsFormat_ReturnsTagReaderForNow()
        {
            // 1.20.5 以降の読み取りはまだ無いので、count も読める TagItemStackReader を返す
            Assert.IsType<TagItemStackReader>(ItemStackReaders.ForMinecraftVersion(ItemStackReaders.ComponentsFormatVersion));
        }
    }
}
