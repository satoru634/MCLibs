using System.IO;
using MCALib.Utils;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Common;
using MCToolsCommonLib.Util;
using MCToolsCommonLib.Utils;
using OpenCvSharp;

namespace MCLibsTests.MCALib.Utils
{
    /// <summary>
    /// SkinTextureSource のテスト
    /// </summary>
    public class SkinTextureSourceTests : IDisposable
    {
        private static readonly Scalar Red = new Scalar(0, 0, 255, 255);

        private static readonly Scalar Blue = new Scalar(255, 0, 0, 255);

        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        private string GameDirectory => _temp.Combine("game");

        /// <summary>
        /// テスト用の jar と、ゲームディレクトリのリソースパックから、テクスチャを用意する。
        /// </summary>
        private SkinTextureSource CreateTextures(Action<System.IO.Compression.ZipArchive>? addEntries = null)
        {
            string jar = TestMCA.CreateModJar(GameDirectory, addEntries: addEntries);
            var resourcePack = new ResourcePackInfo(Path.Combine(GameDirectory, "resourcepacks"));
            resourcePack.GetList();
            return new SkinTextureSource(GameDirectory, new JarLoader(jar, "ja-jp"), resourcePack);
        }

        /// <summary>
        /// ディレクトリ形式のリソースパックに PNG を置く。
        /// </summary>
        private void CreateResourcePackPng(string resourcePath, Scalar bgra)
        {
            string path = Path.Combine(GameDirectory, "resourcepacks", "Pack", "assets", resourcePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, TestZip.EncodePng(bgra));
        }

        [Fact]
        public void Constructor_LoadsColormapsFromJar()
        {
            using var textures = CreateTextures();

            Assert.Equal(4, textures.SkinColormap.Width);
            Assert.Equal(4, textures.HairColormap.Height);
        }

        [Fact]
        public void Constructor_Default_HasEmptyColormaps()
        {
            using var textures = new SkinTextureSource();

            Assert.True(textures.SkinColormap.Empty());
            Assert.True(textures.HairColormap.Empty());
        }

        [Fact]
        public void GetTexture_Mca_ReadsFromJar()
        {
            using var textures = CreateTextures(zip => zip.AddPng("assets/mca/skins/hair/red.png", Red));
            using var tracker = new ResourcesTracker();

            Mat<Vec4b> img = textures.GetTexture(tracker, "mca:skins/hair/red.png");

            Assert.Equal(new Vec4b(0, 0, 255, 255), img.GetIndexer()[0, 0]);
        }

        [Fact]
        public void GetTexture_McaInResourcePack_PrefersResourcePack()
        {
            Directory.CreateDirectory(Path.Combine(GameDirectory, "resourcepacks"));
            CreateResourcePackPng("mca/skins/hair/red.png", Blue);
            using var textures = CreateTextures(zip => zip.AddPng("assets/mca/skins/hair/red.png", Red));
            using var tracker = new ResourcesTracker();

            Mat<Vec4b> img = textures.GetTexture(tracker, "mca:skins/hair/red.png");

            Assert.Equal(new Vec4b(255, 0, 0, 255), img.GetIndexer()[0, 0]);
        }

        [Fact]
        public void GetTexture_ImmersiveLibrary_ReadsFromGameDirectory()
        {
            // Immersive Library からダウンロードされたテクスチャは <ゲームディレクトリ>/immersive_library/<パス>.png
            string path = Path.Combine(GameDirectory, "immersive_library", "skins", "42.png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, TestZip.EncodePng(Red));
            using var textures = CreateTextures();
            using var tracker = new ResourcesTracker();

            Mat<Vec4b> img = textures.GetTexture(tracker, "immersive_library:skins/42");

            Assert.Equal(new Vec4b(0, 0, 255, 255), img.GetIndexer()[0, 0]);
        }

        [Fact]
        public void GetTexture_OtherNameSpace_ReadsFromResourcePack()
        {
            Directory.CreateDirectory(Path.Combine(GameDirectory, "resourcepacks"));
            CreateResourcePackPng("examplemod/skins/hair/blue.png", Blue);
            using var textures = CreateTextures();
            using var tracker = new ResourcesTracker();

            Mat<Vec4b> img = textures.GetTexture(tracker, "examplemod:skins/hair/blue.png");

            Assert.Equal(new Vec4b(255, 0, 0, 255), img.GetIndexer()[0, 0]);
        }

        // ── Exists・TryGetTexture ─────────────────────────────────────────────

        [Fact]
        public void Exists_LooksAtSamePlacesAsGetTexture()
        {
            Directory.CreateDirectory(Path.Combine(GameDirectory, "resourcepacks"));
            CreateResourcePackPng("examplemod/skins/hair/blue.png", Blue);
            string immersive = Path.Combine(GameDirectory, "immersive_library", "42.png");
            Directory.CreateDirectory(Path.GetDirectoryName(immersive)!);
            File.WriteAllBytes(immersive, TestZip.EncodePng(Red));
            using var textures = CreateTextures();

            Assert.True(textures.Exists(TestMCA.HairTexture));
            Assert.False(textures.Exists("mca:skins/hair/missing.png"));
            Assert.True(textures.Exists("examplemod:skins/hair/blue.png"));
            Assert.False(textures.Exists("examplemod:skins/hair/missing.png"));
            Assert.True(textures.Exists("immersive_library:42"));
            Assert.False(textures.Exists("immersive_library:43"));
        }

        [Fact]
        public void Exists_Default_IsFalse()
        {
            using var textures = new SkinTextureSource();

            Assert.False(textures.Exists(TestMCA.HairTexture));
        }

        [Fact]
        public void TryGetTexture_Exists_ReturnsTexture()
        {
            using var textures = CreateTextures(zip => zip.AddPng("assets/mca/skins/hair/red.png", Red));
            using var tracker = new ResourcesTracker();

            Mat<Vec4b>? img = textures.TryGetTexture(tracker, "mca:skins/hair/red.png");

            Assert.NotNull(img);
            Assert.Equal(new Vec4b(0, 0, 255, 255), img.GetIndexer()[0, 0]);
        }

        [Theory]
        [InlineData("mca:skins/hair/missing.png")]
        [InlineData("examplemod:skins/hair/missing.png")]   // GetTexture では例外になる
        [InlineData("immersive_library:43")]
        public void TryGetTexture_Missing_ReturnsNull(string id)
        {
            using var textures = CreateTextures();
            using var tracker = new ResourcesTracker();

            Assert.Null(textures.TryGetTexture(tracker, id));
        }

        // ── ReadFaceTextures ──────────────────────────────────────────────────

        [Theory]
        [InlineData("""{"replace": false, "textures": ["mca:skins/face/normal/1.png", 3, "mca:skins/face/normal/0.png"]}""")]
        [InlineData("""["mca:skins/face/normal/1.png", {"id": "x"}, "mca:skins/face/normal/0.png"]""")]
        public void ReadFaceTextures_ReadsStringsInFileOrder(string json)
        {
            using var textures = CreateTextures(zip => zip.AddText("assets/mca/eyes/normal.json", json));

            Assert.Equal(new[] { "mca:skins/face/normal/1.png", "mca:skins/face/normal/0.png" }, textures.ReadFaceTextures("normal"));
        }

        [Theory]
        [InlineData(null)]                         // 7.6.12 などの jar には無い
        [InlineData("{ broken")]
        [InlineData("""{"textures": "mca:skins/face/normal/0.png"}""")]
        [InlineData("""{"faces": []}""")]
        public void ReadFaceTextures_MissingOrInvalid_ReturnsEmpty(string? json)
        {
            using var textures = CreateTextures(zip =>
            {
                if (json != null)
                {
                    zip.AddText("assets/mca/eyes/normal.json", json);
                }
            });

            Assert.Empty(textures.ReadFaceTextures("normal"));
        }

        [Fact]
        public void ReadFaceTextures_Default_ReturnsEmpty()
        {
            using var textures = new SkinTextureSource();

            Assert.Empty(textures.ReadFaceTextures("normal"));
        }

        [Fact]
        public void Dispose_Twice_DoesNotThrow()
        {
            var textures = CreateTextures();

            textures.Dispose();
            textures.Dispose();
        }
    }
}
