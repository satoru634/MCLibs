using System.IO;
using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using MCALib.Data;
using MCALib.Resources;
using MCLibsTests.Helpers;

namespace MCLibsTests.MCALib.Resources
{
    /// <summary>
    /// MCAStrings のテスト
    /// </summary>
    [Collection(MCAStringsCultureCollection.Name)]
    public class MCAStringsTests
    {
        /// <summary>
        /// リソースマネージャーの文言をキーと値の辞書で取得する。
        /// </summary>
        private static Dictionary<string, string> ReadResources(ResourceManager manager)
        {
            ResourceSet set = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
            return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
        }

        private static Dictionary<string, string> Japanese => ReadResources(MCAStrings.ResourceManager);

        private static Dictionary<string, string> English => ReadResources(MCAStrings.EnglishResourceManager);

        /// <summary>
        /// 書式文字列に含まれるプレースホルダー（{0} など）を取得する。
        /// </summary>
        private static string[] Placeholders(string format)
        {
            return Regex.Matches(format, @"\{\d+\}").Select(m => m.Value).Order().ToArray();
        }

        // ── リソース ──────────────────────────────────────────────────────────

        [Fact]
        public void Resources_EnglishHasSameKeysAsJapanese()
        {
            Dictionary<string, string> ja = Japanese;
            Dictionary<string, string> en = English;

            Assert.NotEmpty(ja);
            Assert.Equal(ja.Keys.Order(), en.Keys.Order());
        }

        [Fact]
        public void Resources_EnglishIsEmbeddedInMainAssembly()
        {
            // 利用側が Costura.Fody で MCALib を埋め込んでも読めるよう、英語はサテライトアセンブリにしない
            string[] names = typeof(MCAStrings).Assembly.GetManifestResourceNames();

            Assert.Contains("MCALib.Resources.Strings.resources", names);
            Assert.Contains("MCALib.Resources.Strings.en.resources", names);
            Assert.False(File.Exists(Path.Combine(AppContext.BaseDirectory, "en", "MCALib.resources.dll")));
        }

        [Fact]
        public void Resources_AllValuesAreNotEmpty()
        {
            Dictionary<string, string> ja = Japanese;
            Dictionary<string, string> en = English;

            Assert.All(ja, e => Assert.False(string.IsNullOrWhiteSpace(e.Value), e.Key));
            Assert.All(en, e => Assert.False(string.IsNullOrWhiteSpace(e.Value), e.Key));
        }

        [Fact]
        public void Resources_EnglishHasSamePlaceholdersAsJapanese()
        {
            Dictionary<string, string> ja = Japanese;
            Dictionary<string, string> en = English;

            Assert.All(ja, e => Assert.Equal(Placeholders(e.Value), Placeholders(en[e.Key])));
        }

        // ── Get / Format ─────────────────────────────────────────────────────

        [Fact]
        public void Get_CultureNotSet_ReturnsJapanese()
        {
            using var scope = new MCAStringsCultureScope(null);

            Assert.Equal("処理が完了しました。", MCAStrings.Get("Progress_Completed"));
        }

        [Theory]
        [InlineData("ja", "処理が完了しました。")]
        [InlineData("en", "Completed.")]
        [InlineData("en-US", "Completed.")]
        [InlineData("fr", "処理が完了しました。")]
        public void Get_Culture_ReturnsTextInCulture(string culture, string expected)
        {
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, MCAStrings.Get("Progress_Completed"));
        }

        [Fact]
        public void Get_UnknownKey_ReturnsKeyItself()
        {
            Assert.Equal("NonExistentKey", MCAStrings.Get("NonExistentKey"));
        }

        [Theory]
        [InlineData("ja", "チャンクを確認中... 1 / 2 (50%)")]
        [InlineData("en", "Checking chunks... 1 / 2 (50%)")]
        public void Format_Culture_EmbedsArguments(string culture, string expected)
        {
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, MCAStrings.Format("Progress_CheckChunk", 1, 2, "50%"));
        }

        // ── GetProfessionName / IsKnownProfession ────────────────────────────

        [Theory]
        [InlineData("ja", "mca:guard", "衛兵")]
        [InlineData("en", "mca:guard", "Guard")]
        [InlineData("ja", "minecraft:farmer", "農民")]
        [InlineData("en", "minecraft:farmer", "Farmer")]
        [InlineData("ja", "brewery:brewer", "醸造家")]
        [InlineData("en", "brewery:brewer", "Brewer")]
        public void GetProfessionName_KnownProfession_ReturnsNameInCulture(string culture, string professionId, string expected)
        {
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, MCAStrings.GetProfessionName(professionId));
        }

        [Theory]
        [InlineData("ja", "未知の職業")]
        [InlineData("en", "Unknown profession")]
        public void GetProfessionName_UnknownProfession_ReturnsUnknown(string culture, string expected)
        {
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, MCAStrings.GetProfessionName("unknown:profession"));
            Assert.Equal(expected, MCAStrings.GetProfessionName(""));
            Assert.Equal(expected, MCAStrings.GetProfessionName(null));
        }

        [Theory]
        [InlineData("mca:guard", true)]
        [InlineData("minecraft:nitwit", true)]
        [InlineData("unknown:profession", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsKnownProfession_ReturnsWhetherNameExists(string? professionId, bool expected)
        {
            Assert.Equal(expected, MCAStrings.IsKnownProfession(professionId));
        }

        // ── GetMinecraftLanguageCode ─────────────────────────────────────────

        [Theory]
        [InlineData(null, "ja_jp")]
        [InlineData("ja", "ja_jp")]
        [InlineData("en", "en_us")]
        [InlineData("en-US", "en_us")]
        [InlineData("fr", "ja_jp")]
        public void GetMinecraftLanguageCode_ReturnsCodeForCulture(string? culture, string expected)
        {
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, MCAStrings.GetMinecraftLanguageCode());
        }

        // ── GetGenderName ────────────────────────────────────────────────────

        [Theory]
        [InlineData("ja", "male", "男")]
        [InlineData("ja", "female", "女")]
        [InlineData("en", "male", "Male")]
        [InlineData("en", "female", "Female")]
        [InlineData("ja", "other", "other")]
        public void GetGenderName_ReturnsNameInCulture(string culture, string gender, string expected)
        {
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, MCAStrings.GetGenderName(gender));
        }

        // ── GetAgeStateName ──────────────────────────────────────────────────

        [Theory]
        [InlineData("ja", CommonDefine.AgeState.Baby, "赤ちゃん")]
        [InlineData("ja", CommonDefine.AgeState.Adult, "大人")]
        [InlineData("en", CommonDefine.AgeState.Teen, "Teen")]
        [InlineData("en", (CommonDefine.AgeState)99, "99")]
        public void GetAgeStateName_ReturnsNameInCulture(string culture, CommonDefine.AgeState age, string expected)
        {
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, MCAStrings.GetAgeStateName(age));
        }
    }
}
