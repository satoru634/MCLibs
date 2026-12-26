using MCALib.Data;
using MCALib.Utils;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Utils;

namespace MCLibsTests.MCALib.Utils
{
    /// <summary>
    /// CivilRegistryTranslator のテスト
    /// </summary>
    [Collection(MCAStringsCultureCollection.Name)]
    public class CivilRegistryTranslatorTests : IDisposable
    {
        private const string Version = "1.20.1";

        private readonly TempDirectory _temp = new TempDirectory();

        private static readonly CivilRegistryEntry Marriage = new("""{"translate":"events.marry","with":[{"text":"A"},{"text":"B"}]}""");

        private static readonly CivilRegistryEntry Death = new("""{"translate":"death.attack.mob","with":[{"text":"A"},{"translate":"entity.minecraft.zombie"}]}""");

        public void Dispose()
        {
            _temp.Dispose();
        }

        private McaNameResolver CreateModNames()
        {
            return McaNameResolver.FromModJar(TestMCA.CreateModJar(_temp.Combine("game"), addEntries: zip =>
            {
                zip.AddText("assets/mca/lang/ja_jp.json", """{"events.marry":"%1$sと%2$sが結婚しました！"}""");
                zip.AddText("assets/mca/lang/en_us.json", """{"events.marry":"%1$s and %2$s are now married!"}""");
            }));
        }

        private JarLoader CreateVanillaJar()
        {
            string minecraft = _temp.Combine("minecraft");
            string jar = TestMinecraft.CreateJar(minecraft, Version, zip =>
                zip.AddText("assets/minecraft/lang/en_us.json", """{"death.attack.mob":"%1$s was slain by %2$s","entity.minecraft.zombie":"Zombie"}"""));
            TestMinecraft.CreateAssetIndex(minecraft, Version, "5", new() { ["minecraft/lang/ja_jp.json"] = "abcdef" });
            TestMinecraft.CreateAssetObject(minecraft, "abcdef", """{"death.attack.mob":"%1$sは%2$sに殺害された","entity.minecraft.zombie":"ゾンビ"}""");
            return new JarLoader(jar, JarLoader.DefaultTranslationLanguage, Version);
        }

        [Fact]
        public void GetText_FollowsDisplayLanguage()
        {
            var translator = new CivilRegistryTranslator(CreateModNames(), CreateVanillaJar());

            Assert.Equal("AとBが結婚しました！", translator.GetText(Marriage));
            Assert.Equal("Aはゾンビに殺害された", translator.GetText(Death));

            using var scope = new MCAStringsCultureScope("en");
            Assert.Equal("A and B are now married!", translator.GetText(Marriage));
            Assert.Equal("A was slain by Zombie", translator.GetText(Death));
        }

        [Fact]
        public void GetText_NoJars_ShowsKeyAndNames()
        {
            var translator = new CivilRegistryTranslator(McaNameResolver.FromModJar(null), null);

            Assert.Equal("events.marry (A, B)", translator.GetText(Marriage));
            Assert.Equal("death.attack.mob (A, entity.minecraft.zombie)", translator.GetText(Death));
        }

        [Fact]
        public void GetParts_MarksNames()
        {
            var translator = new CivilRegistryTranslator(CreateModNames(), null);

            Assert.Equal(["A", "B"], translator.GetParts(Marriage).Where(part => part.Person != null).Select(part => part.Text));
        }
    }
}
