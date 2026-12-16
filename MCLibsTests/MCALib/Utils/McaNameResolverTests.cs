using System.IO;
using System.IO.Compression;
using MCALib.Data;
using MCALib.Utils;
using MCLibsTests.Helpers;

namespace MCLibsTests.MCALib.Utils
{
    /// <summary>
    /// McaNameResolver のテスト
    /// </summary>
    [Collection(MCAStringsCultureCollection.Name)]
    public class McaNameResolverTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        private string GameDirectory => _temp.Combine("game");

        /// <summary>
        /// 日本語の言語ファイルの内容（7.6.12 の jar の値の一部と、テスト用のキー）
        /// </summary>
        private const string JapaneseLang = """
            {
              "personality.witty": "物知り",
              "personality.athletic": "活発",
              "personality.unassigned": "不明",
              "personality.upbeat": "陽気",
              "personality.addon.calm": "穏やか",
              "trait.albinism": "アルビノ",
              "mood.happy": "幸せ",
              "mood.depressed": "落胆",
              "buildingType.house": "家"
            }
            """;

        /// <summary>
        /// 英語の言語ファイルの内容（日本語に無いキー only.english を含む）
        /// </summary>
        private const string EnglishLang = """
            {
              "personality.witty": "Witty",
              "personality.upbeat": "Upbeat",
              "trait.albinism": "Albinism",
              "mood.happy": "Happy",
              "buildingType.house": "House",
              "trait.only_english": "Only English"
            }
            """;

        /// <summary>
        /// &lt;GameDirectory&gt;/mods/mca.jar を作る。
        /// </summary>
        /// <param name="version">mods.toml の version（null なら書かない）</param>
        /// <param name="addLang">言語ファイルを足す処理（null なら日本語・英語の言語ファイル）</param>
        private string CreateModJar(string? version, Action<ZipArchive>? addLang = null)
        {
            return TestZip.Create(Path.Combine(GameDirectory, "mods", "mca.jar"), zip =>
            {
                string versionLine = version == null ? "" : $"version=\"{version}\"";
                zip.AddText("META-INF/mods.toml", $"""
                    modLoader="javafml"
                    [[mods]]
                    modId="mca"
                    {versionLine}
                    """);
                if (addLang != null)
                {
                    addLang(zip);
                }
                else
                {
                    zip.AddText("assets/mca/lang/ja_jp.json", JapaneseLang);
                    zip.AddText("assets/mca/lang/en_us.json", EnglishLang);
                }
            });
        }

        /// <summary>
        /// 指定したバージョンの jar から名前の解決を作る。
        /// </summary>
        private McaNameResolver CreateResolver(string? version)
        {
            return McaNameResolver.FromModJar(CreateModJar(version));
        }

        // ── コンストラクタ ────────────────────────────────────────────────────

        [Fact]
        public void Constructor_GameDirectoryWithModJar_ReadsVersion()
        {
            CreateModJar("7.6.12+1.20.1");

            var resolver = new McaNameResolver(GameDirectory);

            Assert.True(resolver.HasModJar);
            Assert.Equal(McaModVersion.Parse("7.6.12"), resolver.ModVersion);
            Assert.Equal("1.20.1", resolver.ModVersion!.BuildMetadata);
            Assert.Equal("アルビノ", resolver.GetTraitName("mca:albinism"));
        }

        [Fact]
        public void Constructor_WithoutModJar_ReturnsIds()
        {
            Directory.CreateDirectory(Path.Combine(GameDirectory, "mods"));

            var resolver = new McaNameResolver(GameDirectory);

            Assert.False(resolver.HasModJar);
            Assert.Null(resolver.ModVersion);
            Assert.False(resolver.UsesV1PersonalityNames);
            Assert.Equal("mca:upbeat", resolver.GetPersonalityName("mca:upbeat", "witty"));
            Assert.Equal("mca:albinism", resolver.GetTraitName("mca:albinism"));
            Assert.Equal("happy", resolver.GetMoodName(8));
            Assert.Equal("house", resolver.GetBuildingTypeName("house"));
            Assert.Null(resolver.GetTranslation("trait.albinism"));
        }

        [Fact]
        public void Constructor_WithoutModsFolder_ReturnsIds()
        {
            var resolver = new McaNameResolver(GameDirectory);

            Assert.False(resolver.HasModJar);
            Assert.Equal("mca:albinism", resolver.GetTraitName("mca:albinism"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not_exists.jar")]
        public void FromModJar_NoJar_HasNoModJar(string? path)
        {
            var resolver = McaNameResolver.FromModJar(path == "not_exists.jar" ? _temp.Combine(path) : path);

            Assert.False(resolver.HasModJar);
            Assert.Null(resolver.ModVersion);
        }

        [Fact]
        public void FromModJar_NotZipFile_HasNoModJar()
        {
            string path = _temp.WriteText("not a zip", "broken.jar");

            var resolver = McaNameResolver.FromModJar(path);

            Assert.False(resolver.HasModJar);
            Assert.Equal("mca:albinism", resolver.GetTraitName("mca:albinism"));
        }

        [Fact]
        public void FromModJar_InvalidModsToml_HasNoModJar()
        {
            string path = TestZip.Create(_temp.Combine("invalid_toml.jar"), zip =>
                zip.AddText("META-INF/mods.toml", "[[mods]\nmodId = = \"mca\""));

            var resolver = McaNameResolver.FromModJar(path);

            Assert.False(resolver.HasModJar);
            Assert.Null(resolver.ModVersion);
        }

        [Fact]
        public void Constructor_BrokenJarInMods_HasNoModJarWithoutException()
        {
            CreateModJar("7.6.12+1.20.1");
            File.WriteAllText(Path.Combine(GameDirectory, "mods", "broken.jar"), "not a zip");

            var resolver = new McaNameResolver(GameDirectory);

            Assert.False(resolver.HasModJar);
            Assert.Equal("mca:albinism", resolver.GetTraitName("mca:albinism"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("invalid")]
        [InlineData("${file.jarVersion}")]
        public void ModVersion_MissingOrInvalidVersion_IsNull(string? version)
        {
            var resolver = CreateResolver(version);

            Assert.True(resolver.HasModJar);
            Assert.Null(resolver.ModVersion);
            Assert.False(resolver.UsesV1PersonalityNames);
        }

        [Theory]
        [InlineData("7.6.12+1.20.1", false)]
        [InlineData("7.6.28-beta.10+1.20.1", false)]
        [InlineData("7.7.0-beta.1+1.20.1", true)]
        [InlineData("7.7.3+1.20.1", true)]
        public void UsesV1PersonalityNames_DependsOnModVersion(string version, bool expected)
        {
            Assert.Equal(expected, CreateResolver(version).UsesV1PersonalityNames);
        }

        // ── ToLanguageKeySuffix ───────────────────────────────────────────────

        [Theory]
        [InlineData("mca:upbeat", "upbeat")]
        [InlineData("witty", "witty")]
        [InlineData("mca:foo/bar", "foo/bar")]
        [InlineData("addon:calm", "addon.calm")]
        [InlineData("addon:foo/bar", "addon.foo.bar")]
        [InlineData("", "")]
        public void ToLanguageKeySuffix_FollowsMcaRule(string id, string expected)
        {
            Assert.Equal(expected, McaNameResolver.ToLanguageKeySuffix(id));
        }

        // ── GetPersonalityName ────────────────────────────────────────────────

        [Fact]
        public void GetPersonalityName_OldJar_PrefersSourceName()
        {
            var resolver = CreateResolver("7.6.12+1.20.1");

            Assert.Equal("物知り", resolver.GetPersonalityName("mca:upbeat", "witty"));
        }

        [Fact]
        public void GetPersonalityName_NewJar_PrefersConvertedId()
        {
            var resolver = CreateResolver("7.7.3+1.20.1");

            Assert.Equal("陽気", resolver.GetPersonalityName("mca:upbeat", "witty"));
        }

        [Theory]
        [InlineData("7.6.12+1.20.1")]
        [InlineData("7.7.3+1.20.1")]
        public void GetPersonalityName_FirstKeyMissing_UsesSecondKey(string version)
        {
            McaNameResolver resolver = McaNameResolver.FromModJar(CreateModJar(version, zip =>
                zip.AddText("assets/mca/lang/ja_jp.json", """{ "personality.witty": "物知り" }""")));

            Assert.Equal("物知り", resolver.GetPersonalityName("mca:upbeat", "witty"));
        }

        [Fact]
        public void GetPersonalityName_OldJarUnassignedFromAthletic_ReturnsSourceName()
        {
            var resolver = CreateResolver("7.6.12+1.20.1");

            Assert.Equal("活発", resolver.GetPersonalityName("mca:unassigned", "athletic"));
            Assert.Equal("不明", resolver.GetPersonalityName("mca:unassigned", ""));
        }

        [Theory]
        [InlineData("ja", "不明（次に読み込まれたときに決まる）")]
        [InlineData("en", "Unknown (decided when next loaded)")]
        public void GetPersonalityName_NewJarUnassigned_ReturnsPendingText(string culture, string expected)
        {
            var resolver = CreateResolver("7.7.0-beta.1+1.20.1");
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, resolver.GetPersonalityName("mca:unassigned", "athletic"));
            Assert.Equal(expected, resolver.GetPersonalityName("mca:unassigned", ""));
        }

        [Fact]
        public void GetPersonalityName_AddonPersonality_UsesNameSpaceInKey()
        {
            var resolver = CreateResolver("7.7.3+1.20.1");

            Assert.Equal("穏やか", resolver.GetPersonalityName("addon:calm"));
        }

        [Fact]
        public void GetPersonalityName_NoKey_ReturnsIdOrSourceName()
        {
            var resolver = CreateResolver("7.6.12+1.20.1");

            Assert.Equal("mca:unknown_one", resolver.GetPersonalityName("mca:unknown_one", "unknown_two"));
            Assert.Equal("unknown_two", resolver.GetPersonalityName("", "unknown_two"));
        }

        [Fact]
        public void GetPersonalityName_LanguageChanged_ReturnsNameInNewLanguage()
        {
            var resolver = CreateResolver("7.6.12+1.20.1");

            using (new MCAStringsCultureScope("ja"))
            {
                Assert.Equal("物知り", resolver.GetPersonalityName("mca:upbeat", "witty"));
            }

            using (new MCAStringsCultureScope("en"))
            {
                Assert.Equal("Witty", resolver.GetPersonalityName("mca:upbeat", "witty"));
            }
        }

        // ── GetTraitName ──────────────────────────────────────────────────────

        [Theory]
        [InlineData("ja", "mca:albinism", "アルビノ")]
        [InlineData("en", "mca:albinism", "Albinism")]
        [InlineData("ja", "mca:only_english", "Only English")]
        [InlineData("ja", "mca:unknown", "mca:unknown")]
        [InlineData("ja", "", "")]
        public void GetTraitName_ReturnsNameInCultureOrId(string culture, string traitId, string expected)
        {
            var resolver = CreateResolver("7.6.12+1.20.1");
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, resolver.GetTraitName(traitId));
        }

        // ── GetMoodLevel ──────────────────────────────────────────────────────

        [Theory]
        [InlineData(int.MinValue, 0)]
        [InlineData(-100, 0)]
        [InlineData(-16, 0)]
        [InlineData(-15, 0)]
        [InlineData(-11, 0)]
        [InlineData(-10, 1)]
        [InlineData(-7, 1)]
        [InlineData(-6, 2)]
        [InlineData(0, 3)]
        [InlineData(7, 5)]
        [InlineData(10, 5)]
        [InlineData(11, 6)]
        [InlineData(15, 6)]
        [InlineData(16, 6)]
        [InlineData(int.MaxValue, 6)]
        public void GetMoodLevel_FollowsMcaCalculation(int mood, int expected)
        {
            Assert.Equal(expected, McaNameResolver.GetMoodLevel(mood));
        }

        // ── GetMoodName / GetMoodText ─────────────────────────────────────────

        [Theory]
        [InlineData("ja", 8, "幸せ")]
        [InlineData("en", 8, "Happy")]
        [InlineData("ja", -15, "落胆")]
        [InlineData("en", -15, "depressed")]
        [InlineData("ja", 0, "passive")]
        public void GetMoodName_ReturnsLevelNameInCulture(string culture, int mood, string expected)
        {
            var resolver = CreateResolver("7.6.12+1.20.1");
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, resolver.GetMoodName(mood));
        }

        [Theory]
        [InlineData("ja", 8, "幸せ（8）")]
        [InlineData("en", 8, "Happy (8)")]
        [InlineData("ja", -20, "落胆（-20）")]
        public void GetMoodText_ReturnsNameAndValue(string culture, int mood, string expected)
        {
            var resolver = CreateResolver("7.6.12+1.20.1");
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, resolver.GetMoodText(mood));
        }

        // ── GetBuildingTypeName ───────────────────────────────────────────────

        [Theory]
        [InlineData("ja", "house", "家")]
        [InlineData("en", "house", "House")]
        [InlineData("ja", "unknown_building", "unknown_building")]
        [InlineData("ja", "", "")]
        public void GetBuildingTypeName_ReturnsNameInCultureOrType(string culture, string buildingType, string expected)
        {
            var resolver = CreateResolver("7.6.12+1.20.1");
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, resolver.GetBuildingTypeName(buildingType));
        }

        // ── GetProfessionName ─────────────────────────────────────────────────

        [Theory]
        [InlineData("ja", "mca:guard", "衛兵")]
        [InlineData("en", "mca:guard", "Guard")]
        [InlineData("ja", "foo:bar", "未知の職業(foo:bar)")]
        [InlineData("en", "foo:bar", "Unknown profession (foo:bar)")]
        [InlineData("ja", "", "未知の職業")]
        [InlineData("ja", null, "未知の職業")]
        public void GetProfessionName_ReturnsNameFromResources(string culture, string? professionId, string expected)
        {
            var resolver = McaNameResolver.FromModJar(null);
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, resolver.GetProfessionName(professionId));
        }
    }
}
