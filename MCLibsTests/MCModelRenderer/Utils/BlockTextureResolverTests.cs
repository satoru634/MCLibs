using MCLibsTests.Helpers;
using MCModelRenderer.Utils;
using MCToolsCommonLib.BaseData;

namespace MCLibsTests.MCModelRenderer.Utils
{
    public class BlockTextureResolverTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory();

        private int _count;

        public void Dispose()
        {
            _temp.Dispose();
        }

        /// <summary>
        /// 上・南・下・北の面のテクスチャが違うブロックのモデル
        /// </summary>
        private const string Sides =
            """
            { "textures": { "u": "block/u", "s": "block/s", "d": "block/d", "n": "block/n", "particle": "block/p" },
              "elements": [ { "from": [0, 0, 0], "to": [16, 16, 16], "faces": {
                "up": { "texture": "#u" }, "south": { "texture": "#s" }, "down": { "texture": "#d" }, "north": { "texture": "#n" } } } ] }
            """;

        /// <summary>
        /// blockstates（a.json）とモデルを入れた jar で、ブロック a のテクスチャを探す。
        /// </summary>
        private TopTexture? Find(string blockState, Dictionary<string, string> models, Dictionary<string, string>? properties = null)
        {
            string jar = TestZip.Create(_temp.Combine($"{_count++}.jar"), zip =>
            {
                zip.AddText("assets/minecraft/blockstates/a.json", blockState);
                foreach ((string name, string json) in models)
                {
                    zip.AddText($"assets/minecraft/models/block/{name}.json", json);
                }
            });
            using var jars = new ResourceJars(jar, "");
            return new BlockTextureResolver(jars).Find(new BlockState("minecraft:a", properties));
        }

        private static string Variant(string model, int x = 0) => $$"""{ "variants": { "": { "model": "minecraft:block/{{model}}", "x": {{x}} } } }""";

        private static string Flat(string texture) => $$"""{ "textures": { "particle": "block/{{texture}}" } }""";

        [Theory]
        [InlineData(0, "block/u")]
        [InlineData(90, "block/s")]
        [InlineData(180, "block/d")]
        [InlineData(270, "block/n")]
        [InlineData(-90, "block/n")]
        public void Find_RotatedModel_UsesSideFacingUp(int x, string expected)
        {
            Assert.Equal(new TopTexture(expected, false), Find(Variant("m", x), new() { ["m"] = Sides }));
        }

        [Fact]
        public void Find_Parents_ChildTexturesAndElementsWin()
        {
            TopTexture? top = Find(Variant("child"), new()
            {
                ["child"] = """{ "parent": "block/middle", "textures": { "all": "mod:block/x" } }""",
                ["middle"] = """{ "parent": "minecraft:block/base", "textures": { "all": "block/y", "top": "#all" } }""",
                ["base"] = """{ "elements": [ { "from": [0, 0, 0], "to": [16, 16, 16], "faces": { "up": { "texture": "#top", "tintindex": 0 } } } ] }""",
            });

            Assert.Equal(new TopTexture("mod:block/x", true), top);
        }

        [Fact]
        public void Find_SeveralElements_UsesLargestThenHighest()
        {
            static string Element(string to, string texture) =>
                $$"""{ "from": [0, 0, 0], "to": {{to}}, "faces": { "up": { "texture": "block/{{texture}}" } } }""";

            TopTexture? top = Find(Variant("m"), new()
            {
                ["m"] = $$"""{ "elements": [ {{Element("[4, 16, 4]", "small")}}, {{Element("[16, 2, 16]", "low")}}, {{Element("[16, 8, 16]", "high")}} ] }""",
            });

            Assert.Equal("block/high", top?.Texture);
        }

        [Fact]
        public void Find_NoTopFace_UsesParticle()
        {
            Assert.Equal(new TopTexture("block/p", true), Find(Variant("m"), new() { ["m"] = Flat("p") }));
        }

        [Theory]
        [InlineData("""{ "north": { "texture": "#particle" } }""", 0, true)]                            // 草・花のような、立っている板
        [InlineData("""{ "north": { "texture": "#particle" } }""", 270, false)]                         // 回すと上を向く
        [InlineData("""{ "north": { "texture": "#particle" }, "up": { "texture": "#none" } }""", 0, false)]   // 上の面はあるが、テクスチャが決まらない
        public void Find_IsUpright_OnlyWhenNoFaceLooksUp(string faces, int x, bool expected)
        {
            TopTexture? top = Find(Variant("m", x), new()
            {
                ["m"] = $$"""{ "textures": { "particle": "block/p" }, "elements": [ { "from": [0, 0, 8], "to": [16, 16, 8], "faces": {{faces}} } ] }""",
            });

            Assert.Equal(("block/p", expected), (top?.Texture, top?.IsUpright));
        }

        [Theory]
        [InlineData("top", "block/t")]
        [InlineData("bottom", "block/b")]
        [InlineData("other", "block/t")]   // 合うものが無ければ、最初のもの
        public void Find_Variants_MatchesAllProperties(string half, string expected)
        {
            string blockState =
                """
                { "variants": { "half=top,lit=true": [ { "model": "block/t" }, { "model": "block/x" } ], "half=bottom,lit=true": { "model": "block/b" } } }
                """;
            var models = new Dictionary<string, string> { ["t"] = Flat("t"), ["b"] = Flat("b"), ["x"] = Flat("x") };

            Assert.Equal(expected, Find(blockState, models, new() { ["half"] = half, ["lit"] = "true", ["waterlogged"] = "false" })?.Texture);
        }

        [Theory]
        [InlineData("""{ "side": "low|tall" }""", "tall", true)]
        [InlineData("""{ "side": "low|tall" }""", "none", false)]
        [InlineData("""{ "side": "!none" }""", "low", true)]
        [InlineData("""{ "side": "!none" }""", "none", false)]
        [InlineData("""{ "side": true }""", "true", true)]
        [InlineData("""{ "OR": [ { "side": "x" }, { "side": "low" } ] }""", "low", true)]
        [InlineData("""{ "AND": [ { "side": "low" }, { "up": "false" } ] }""", "low", false)]
        public void Find_Multipart_MatchesCondition(string when, string side, bool matches)
        {
            string blockState =
                $$"""{ "multipart": [ { "when": { "side": "never" }, "apply": { "model": "block/first" } }, { "when": {{when}}, "apply": { "model": "block/target" } }, { "when": { "up": "true" }, "apply": { "model": "block/last" } } ] }""";
            var models = new Dictionary<string, string> { ["first"] = Flat("first"), ["target"] = Flat("target"), ["last"] = Flat("last") };

            Assert.Equal(matches ? "block/target" : "block/last", Find(blockState, models, new() { ["side"] = side, ["up"] = "true" })?.Texture);
            if (matches)
            {
                return;
            }

            // 合うものが1つも無ければ、最初のもの
            Assert.Equal("block/first", Find(blockState, models)?.Texture);
        }

        [Theory]
        [InlineData("""{ "parent": "block/m" }""")]                                     // 自分が親
        [InlineData("""{ "textures": { "particle": "#a", "a": "#b", "b": "#a" } }""")]  // 変数が一回りする
        [InlineData("""{ "elements": [ 1, { "from": [0], "faces": { "up": 3 } } ], "textures": [] }""")]
        [InlineData("[]")]
        [InlineData("{ 壊れた JSON")]
        public void Find_BrokenModel_ReturnsNull(string model)
        {
            Assert.Null(Find(Variant("m"), new() { ["m"] = model }));
        }

        [Theory]
        [InlineData("""{ "variants": { } }""")]
        [InlineData("""{ "variants": { "": [ ] } }""")]
        [InlineData("""{ "variants": { "": { "model": 1 } } }""")]
        [InlineData("""{ "multipart": [ 1, { "when": 1 } ] }""")]
        [InlineData("1")]
        public void Find_BrokenBlockState_ReturnsNull(string blockState)
        {
            Assert.Null(Find(blockState, []));
        }

        [Fact]
        public void Find_JsonWithBomAndComment_IsRead()
        {
            Assert.Equal("block/p", Find("\uFEFF" + Variant("m"), new() { ["m"] = "// コメント\n" + Flat("p") })?.Texture);
        }
    }
}
