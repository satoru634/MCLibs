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

        [Fact]
        public void Dispose_Twice_DoesNotThrow()
        {
            var textures = CreateTextures();

            textures.Dispose();
            textures.Dispose();
        }
    }
}
