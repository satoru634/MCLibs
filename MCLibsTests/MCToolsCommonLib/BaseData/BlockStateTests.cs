using MCToolsCommonLib.BaseData;

namespace MCLibsTests.MCToolsCommonLib.BaseData
{
    /// <summary>
    /// BlockState のテスト
    /// </summary>
    public class BlockStateTests
    {
        [Fact]
        public void Equals_ComparesNameAndProperties_IgnoringOrder()
        {
            var a = new BlockState("minecraft:oak_slab", new Dictionary<string, string> { ["type"] = "top", ["waterlogged"] = "true" });
            var b = new BlockState("minecraft:oak_slab", new Dictionary<string, string> { ["waterlogged"] = "true", ["type"] = "top" });

            Assert.Equal(a, b);
            Assert.Equal(a.GetHashCode(), b.GetHashCode());
            Assert.Equal("minecraft:oak_slab[type=top,waterlogged=true]", a.ToString());
            Assert.NotEqual(a, new BlockState("minecraft:oak_slab"));
            Assert.NotEqual(a, new BlockState("minecraft:stone_slab", a.Properties));
            Assert.False(a.Equals(null));
        }

        [Fact]
        public void Properties_AreCopied()
        {
            var properties = new Dictionary<string, string> { ["snowy"] = "false" };
            var state = new BlockState("minecraft:grass_block", properties);
            properties["snowy"] = "true";

            Assert.Equal("false", state.Properties["snowy"]);
            Assert.Empty(new BlockState("minecraft:stone").Properties);
            Assert.Equal("minecraft:stone", new BlockState("minecraft:stone").ToString());
        }
    }
}
