using System.IO;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Utils;
using OpenCvSharp;

namespace MCLibsTests.MCToolsCommonLib.Utils
{
    /// <summary>
    /// JarLoader のテスト
    /// </summary>
    public class JarLoaderTests : IDisposable
    {
        private const string Version = "1.20.1";

        private const string LangHash = "abcdef0123456789abcdef0123456789abcdef01";

        private readonly TempDirectory _temp = new TempDirectory();

        private readonly string _jarPath;

        public JarLoaderTests()
        {
            _jarPath = TestMinecraft.CreateJar(_temp.Path, Version, zip =>
            {
                zip.AddText("assets/minecraft/lang/en_us.json", """{ "block.minecraft.stone": "Stone" }""");
                zip.AddText("assets/minecraft/items/stone.json", "{}");
                zip.AddText("assets/minecraft/items/apple.json", "{}");
                zip.AddPng("assets/minecraft/textures/block/bgra.png", new Scalar(10, 20, 30, 40));

                // 3チャンネル（BGR）の PNG
                using var bgr = new Mat(4, 4, MatType.CV_8UC3, new Scalar(50, 60, 70));
                Cv2.ImEncode(".png", bgr, out byte[] png);
                zip.AddBytes("assets/minecraft/textures/block/bgr.png", png);
            });

            TestMinecraft.CreateAssetIndex(_temp.Path, Version, "5", new Dictionary<string, string>
            {
                ["minecraft/sounds.json"] = "0000000000000000000000000000000000000000",
                ["minecraft/lang/ja_jp.json"] = LangHash,
            });
        }

        public void Dispose()
        {
            _temp.Dispose();
        }

        // ── GetMincraftPath ───────────────────────────────────────────────────

        [Fact]
        public void GetMincraftPath_ReturnsThreeLevelsAboveJar()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            Assert.Equal(_temp.Path, loader.GetMincraftPath());
        }

        [Fact]
        public void GetMincraftPath_DefaultConstructor_ReturnsEmpty()
        {
            Assert.Equal("", new JarLoader().GetMincraftPath());
        }

        // ── Exists ────────────────────────────────────────────────────────────

        [Theory]
        [InlineData("assets/minecraft/items/stone.json", true)]
        [InlineData("assets/minecraft/items/none.json", false)]
        [InlineData("assets/minecraft/items", false)]   // 完全一致のみ
        public void Exists_ReturnsWhetherEntryExists(string path, bool expected)
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            Assert.Equal(expected, loader.Exists(path));
        }

        // ── GetNameSpace ──────────────────────────────────────────────────────

        [Fact]
        public void GetNameSpace_WithoutModsToml_ReturnsMinecraft()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            Assert.Equal("minecraft", loader.GetNameSpace());
        }

        [Fact]
        public void GetNameSpace_WithModsToml_ReturnsModId()
        {
            string modJar = TestZip.Create(_temp.Combine("mods", "example.jar"), zip =>
            {
                zip.AddText("META-INF/mods.toml",
                    """
                    modLoader="javafml"
                    [[mods]]
                    modId="examplemod"
                    """);
            });

            var loader = new JarLoader(modJar, "en_us");

            Assert.Equal("examplemod", loader.GetNameSpace());
        }

        // ── JsonLoad ──────────────────────────────────────────────────────────

        [Fact]
        public void JsonLoad_ExistingEntry_ReturnsDeserializedData()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            var lang = loader.JsonLoad<Dictionary<string, string>>("assets/minecraft/lang/en_us.json");

            Assert.Equal("Stone", lang["block.minecraft.stone"]);
        }

        [Fact]
        public void JsonLoad_MissingEntry_ReturnsNewInstance()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            var data = loader.JsonLoad<Dictionary<string, string>>("assets/minecraft/lang/none.json");

            Assert.Empty(data);
        }

        // ── GetFileList ───────────────────────────────────────────────────────

        [Fact]
        public void GetFileList_ReturnsRelativePathsUnderBasePath()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            var files = loader.GetFileList("assets/minecraft/items");

            Assert.Equal(["apple.json", "stone.json"], files.OrderBy(f => f));
        }

        [Fact]
        public void GetFileList_NoMatch_ReturnsEmpty()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            Assert.Empty(loader.GetFileList("assets/other"));
        }

        // ── GetAssetListPath ──────────────────────────────────────────────────

        [Fact]
        public void GetAssetListPath_ReturnsIndexPathFromVersionJson()
        {
            var loader = new JarLoader(_jarPath, "ja_jp", Version);

            Assert.Equal(_temp.Combine("assets", "indexes", "5.json"), loader.GetAssetListPath());
        }

        // ── LoadImage ─────────────────────────────────────────────────────────

        [Fact]
        public void LoadImage_BgraPng_KeepsPixelValues()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            using var img = loader.LoadImage("assets/minecraft/textures/block/bgra.png");

            Assert.Equal(16, img.Width);
            Assert.Equal(new Vec4b(10, 20, 30, 40), img.GetIndexer()[0, 0]);
        }

        [Fact]
        public void LoadImage_BgrPng_ConvertsToOpaqueBgra()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            using var img = loader.LoadImage("assets/minecraft/textures/block/bgr.png");

            Assert.Equal(4, img.Width);
            Assert.Equal(new Vec4b(50, 60, 70, 255), img.GetIndexer()[3, 3]);
        }

        [Fact]
        public void LoadImage_MissingEntry_ReturnsEmptyMat()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            using var img = loader.LoadImage("assets/minecraft/textures/none.png");

            Assert.True(img.Empty());
        }

        // ── GetResourceHash / GenerateResourcePath ────────────────────────────

        [Fact]
        public void GetResourceHash_MatchingLanguage_ReturnsHash()
        {
            var loader = new JarLoader(_jarPath, "ja_jp", Version);

            Assert.Equal(LangHash, loader.GetResourceHash());
        }

        [Fact]
        public void GetResourceHash_LanguageIsCaseInsensitive()
        {
            var loader = new JarLoader(_jarPath, "JA_JP", Version);

            Assert.Equal(LangHash, loader.GetResourceHash());
        }

        [Fact]
        public void GetResourceHash_UnknownLanguage_ReturnsEmpty()
        {
            var loader = new JarLoader(_jarPath, "zz_zz", Version);

            Assert.Equal("", loader.GetResourceHash());
        }

        [Fact]
        public void GenerateResourcePath_ReturnsObjectPathFromHash()
        {
            var loader = new JarLoader(_jarPath, "ja_jp", Version);

            Assert.Equal(_temp.Combine("assets", "objects", "ab", LangHash), loader.GenerateResourcePath());
        }

        // ── GetTranslation ────────────────────────────────────────────────────

        /// <summary>
        /// mods.toml と言語ファイルを持つ MOD の jar を作成する（名前空間 examplemod）。
        /// </summary>
        private string CreateLangModJar(Action<System.IO.Compression.ZipArchive> addLang)
        {
            return TestZip.Create(_temp.Combine("mods", "lang_mod.jar"), zip =>
            {
                zip.AddText("META-INF/mods.toml",
                    """
                    modLoader="javafml"
                    [[mods]]
                    modId="examplemod"
                    """);
                addLang(zip);
            });
        }

        [Fact]
        public void GetTranslation_ModJar_ReturnsTextInLanguageOrEnglish()
        {
            string modJar = CreateLangModJar(zip =>
            {
                zip.AddText("assets/examplemod/lang/ja_jp.json", """{ "a": "あ" }""");
                zip.AddText("assets/examplemod/lang/en_us.json", """{ "a": "A", "b": "B" }""");
            });
            var loader = new JarLoader(modJar, "en_us");

            Assert.Equal("あ", loader.GetTranslation("a", "ja_jp"));
            Assert.Equal("B", loader.GetTranslation("b", "ja_jp"));
            Assert.Null(loader.GetTranslation("c", "ja_jp"));
            Assert.Equal("A", loader.GetTranslation("a", "en_us"));
        }

        [Theory]
        [InlineData("ja-JP")]
        [InlineData("JA_JP")]
        [InlineData(" ja_jp ")]
        public void GetTranslation_LanguageCodeIsNormalized(string languageCode)
        {
            string modJar = CreateLangModJar(zip => zip.AddText("assets/examplemod/lang/ja_jp.json", """{ "a": "あ" }"""));
            var loader = new JarLoader(modJar, "en_us");

            Assert.Equal("あ", loader.GetTranslation("a", languageCode));
        }

        [Fact]
        public void GetTranslation_WithoutLanguage_UsesConstructorLanguage()
        {
            string modJar = CreateLangModJar(zip =>
            {
                zip.AddText("assets/examplemod/lang/ja_jp.json", """{ "a": "あ" }""");
                zip.AddText("assets/examplemod/lang/en_us.json", """{ "a": "A" }""");
            });

            Assert.Equal("あ", new JarLoader(modJar, "ja-jp").GetTranslation("a"));
            Assert.Equal("A", new JarLoader(modJar, "en_us").GetTranslation("a"));
        }

        [Fact]
        public void GetTranslation_LanguageFilesOfOtherNameSpaces_AreMergedAndOwnNameSpaceWins()
        {
            string modJar = CreateLangModJar(zip =>
            {
                zip.AddText("assets/aaa/lang/en_us.json", """{ "key": "other", "x": "X" }""");
                zip.AddText("assets/examplemod/lang/en_us.json", """{ "key": "own" }""");
                zip.AddText("assets/zzz/lang/en_us.json", """{ "key": "last", "z": "Z" }""");
            });
            var loader = new JarLoader(modJar, "en_us");

            Assert.Equal("own", loader.GetTranslation("key"));
            Assert.Equal("X", loader.GetTranslation("x"));
            Assert.Equal("Z", loader.GetTranslation("z"));
        }

        [Fact]
        public void GetTranslation_FilesNotDirectlyUnderLang_AreIgnored()
        {
            string modJar = CreateLangModJar(zip =>
            {
                zip.AddText("assets/examplemod/sub/lang/en_us.json", """{ "nested": "N" }""");
                zip.AddText("data/examplemod/lang/en_us.json", """{ "data": "D" }""");
                zip.AddText("assets/examplemod/lang/old_en_us.json", """{ "old": "O" }""");
            });
            var loader = new JarLoader(modJar, "en_us");

            Assert.Null(loader.GetTranslation("nested"));
            Assert.Null(loader.GetTranslation("data"));
            Assert.Null(loader.GetTranslation("old"));
        }

        [Fact]
        public void GetTranslation_InvalidJson_IsTreatedAsMissingFile()
        {
            string modJar = CreateLangModJar(zip =>
            {
                zip.AddText("assets/examplemod/lang/ja_jp.json", """{ "a": "あ", """);
                zip.AddText("assets/examplemod/lang/en_us.json", """{ "a": "A" }""");
            });
            var loader = new JarLoader(modJar, "en_us");

            Assert.Equal("A", loader.GetTranslation("a", "ja_jp"));
        }

        /// <summary>
        /// jar の中のエントリの圧縮データの先頭を、Deflate として読めない値（予約済みのブロック形式）に書き換える。
        /// </summary>
        private static void CorruptEntryData(string jarPath, string entryName)
        {
            byte[] bytes = File.ReadAllBytes(jarPath);
            byte[] name = System.Text.Encoding.UTF8.GetBytes(entryName);

            // 最初に現れる名前はローカルファイルヘッダー（30 バイトの固定部分の後ろ）のもの。圧縮データは名前と拡張フィールドの後ろから始まる
            int nameIndex = bytes.AsSpan().IndexOf(name);
            Assert.True(nameIndex >= 30);
            int headerIndex = nameIndex - 30;
            Assert.Equal(8, BitConverter.ToUInt16(bytes, headerIndex + 8));
            int extraLength = BitConverter.ToUInt16(bytes, headerIndex + 28);
            bytes[nameIndex + name.Length + extraLength] = 0xFF;
            File.WriteAllBytes(jarPath, bytes);
        }

        [Fact]
        public void GetTranslation_CorruptedCompressedFile_SkipsOnlyThatFile()
        {
            string modJar = CreateLangModJar(zip =>
            {
                zip.AddText("assets/examplemod/lang/en_us.json", """{ "own": "Own" }""");
                zip.AddText("assets/aaa/lang/en_us.json", """{ "broken": "Broken", "padding": "0123456789012345678901234567890123456789" }""");
                zip.AddText("assets/zzz/lang/en_us.json", """{ "z": "Z" }""");
            });
            CorruptEntryData(modJar, "assets/aaa/lang/en_us.json");
            var loader = new JarLoader(modJar, "en_us");

            Assert.Equal("Own", loader.GetTranslation("own"));
            Assert.Null(loader.GetTranslation("broken"));
            Assert.Equal("Z", loader.GetTranslation("z"));
        }

        [Fact]
        public void GetTranslation_CorruptedSelectedLanguage_FallsBackToEnglish()
        {
            string modJar = CreateLangModJar(zip =>
            {
                zip.AddText("assets/examplemod/lang/ja_jp.json", """{ "a": "あ", "padding": "0123456789012345678901234567890123456789" }""");
                zip.AddText("assets/examplemod/lang/en_us.json", """{ "a": "A" }""");
            });
            CorruptEntryData(modJar, "assets/examplemod/lang/ja_jp.json");
            var loader = new JarLoader(modJar, "en_us");

            Assert.Equal("A", loader.GetTranslation("a", "ja_jp"));
        }

        [Fact]
        public void GetTranslation_NonStringValues_AreIgnored()
        {
            string modJar = CreateLangModJar(zip =>
                zip.AddText("assets/examplemod/lang/en_us.json", """{ "num": 1, "obj": { "a": "b" }, "text": "T" }"""));
            var loader = new JarLoader(modJar, "en_us");

            Assert.Null(loader.GetTranslation("num"));
            Assert.Null(loader.GetTranslation("obj"));
            Assert.Equal("T", loader.GetTranslation("text"));
        }

        [Fact]
        public void GetTranslation_DuplicateKeyInFile_UsesLastValue()
        {
            string modJar = CreateLangModJar(zip =>
                zip.AddText("assets/examplemod/lang/en_us.json", """{ "a": "first", "a": "last" }"""));
            var loader = new JarLoader(modJar, "en_us");

            Assert.Equal("last", loader.GetTranslation("a"));
        }

        [Fact]
        public void GetTranslation_CommentsAndTrailingCommas_AreAllowed()
        {
            string modJar = CreateLangModJar(zip =>
                zip.AddText("assets/examplemod/lang/en_us.json", "{\n  // comment\n  \"a\": \"A\",\n}"));
            var loader = new JarLoader(modJar, "en_us");

            Assert.Equal("A", loader.GetTranslation("a"));
        }

        [Fact]
        public void GetTranslation_VanillaJar_ReadsOtherLanguageFromAssetObjects()
        {
            TestMinecraft.CreateAssetObject(_temp.Path, LangHash, """{ "block.minecraft.stone": "石" }""");
            var loader = new JarLoader(_jarPath, "en_us", Version);

            Assert.Equal("石", loader.GetTranslation("block.minecraft.stone", "ja_jp"));
            Assert.Equal("Stone", loader.GetTranslation("block.minecraft.stone", "en_us"));
        }

        [Fact]
        public void GetTranslation_VanillaJarWithoutAssetObject_FallsBackToEnglish()
        {
            var loader = new JarLoader(_jarPath, "en_us", Version);

            Assert.Equal("Stone", loader.GetTranslation("block.minecraft.stone", "ja_jp"));
        }

        [Fact]
        public void GetTranslation_VanillaJarWithoutAssetIndex_FallsBackToEnglish()
        {
            string jar = TestMinecraft.CreateJar(_temp.Combine("other"), "1.0", zip =>
                zip.AddText("assets/minecraft/lang/en_us.json", """{ "a": "A" }"""));
            var loader = new JarLoader(jar, "en_us", "1.0");

            Assert.Equal("A", loader.GetTranslation("a", "ja_jp"));
        }

        [Fact]
        public void GetTranslation_JarNotExists_ReturnsNull()
        {
            Assert.Null(new JarLoader().GetTranslation("a", "ja_jp"));
        }

        [Fact]
        public void GetTranslation_LoadedLanguage_IsCachedUntilNewInstance()
        {
            string modJar = CreateLangModJar(zip => zip.AddText("assets/examplemod/lang/en_us.json", """{ "a": "A" }"""));
            var loader = new JarLoader(modJar, "en_us");
            Assert.Equal("A", loader.GetTranslation("a"));

            File.Delete(modJar);

            Assert.Equal("A", loader.GetTranslation("a"));
        }

        // ── NormalizeLanguageCode ─────────────────────────────────────────────

        [Theory]
        [InlineData("ja-JP", "ja_jp")]
        [InlineData(" EN_US ", "en_us")]
        [InlineData("ja_jp", "ja_jp")]
        [InlineData("", "en_us")]
        [InlineData(" ", "en_us")]
        [InlineData(null, "en_us")]
        public void NormalizeLanguageCode_ReturnsMinecraftStyleCode(string? languageCode, string expected)
        {
            Assert.Equal(expected, JarLoader.NormalizeLanguageCode(languageCode));
        }

        // ── GetModVersion ─────────────────────────────────────────────────────

        /// <summary>
        /// 指定した mods.toml（と MANIFEST.MF）を持つ jar を作成する。
        /// </summary>
        private string CreateTomlJar(string? modsToml, string? manifest = null)
        {
            return TestZip.Create(_temp.Combine("mods", "version.jar"), zip =>
            {
                if (modsToml != null)
                {
                    zip.AddText("META-INF/mods.toml", modsToml);
                }

                if (manifest != null)
                {
                    zip.AddText("META-INF/MANIFEST.MF", manifest);
                }
            });
        }

        [Fact]
        public void GetModVersion_WithVersion_ReturnsVersion()
        {
            string jar = CreateTomlJar("""
                modLoader="javafml"
                [[mods]]
                modId="mca"
                version="7.6.12+1.20.1"
                [[dependencies.mca]]
                modId="minecraft"
                version="[1.20.1]"
                """);

            Assert.Equal("7.6.12+1.20.1", new JarLoader(jar, "en_us").GetModVersion());
        }

        [Fact]
        public void GetModVersion_PlaceholderVersion_ReturnsManifestVersion()
        {
            string jar = CreateTomlJar("""
                [[mods]]
                modId="examplemod"
                version="${file.jarVersion}"
                """, "Manifest-Version: 1.0\r\nImplementation-Version: 1.2.3\r\n");

            Assert.Equal("1.2.3", new JarLoader(jar, "en_us").GetModVersion());
        }

        [Fact]
        public void GetModVersion_PlaceholderVersionWithoutManifest_ReturnsEmpty()
        {
            string jar = CreateTomlJar("""
                [[mods]]
                modId="examplemod"
                version="${file.jarVersion}"
                """);

            Assert.Equal("", new JarLoader(jar, "en_us").GetModVersion());
        }

        [Fact]
        public void GetModVersion_WithoutVersionKey_ReturnsEmpty()
        {
            string jar = CreateTomlJar("""
                [[mods]]
                modId="examplemod"
                """);

            Assert.Equal("", new JarLoader(jar, "en_us").GetModVersion());
        }

        [Fact]
        public void GetModVersion_WithoutModsToml_ReturnsEmpty()
        {
            Assert.Equal("", new JarLoader(_jarPath, "en_us", Version).GetModVersion());
        }

        [Fact]
        public void GetModVersion_InvalidModsToml_ReturnsEmpty()
        {
            // GetNameSpace はコンストラクタで mods.toml を読むので、作った後に壊れた jar に差し替える
            string jar = CreateTomlJar("""
                [[mods]]
                modId="examplemod"
                """);
            var loader = new JarLoader(jar, "en_us");
            File.Delete(jar);
            CreateTomlJar("[[mods]\nversion = = \"1\"");

            Assert.Equal("", loader.GetModVersion());
        }

        [Fact]
        public void GetModVersion_JarNotExists_ReturnsEmpty()
        {
            Assert.Equal("", new JarLoader().GetModVersion());
        }
    }
}
