using System.IO;
using System.Text;
using MCLibsTests.Helpers;
using MCModelRenderer.Utils;

namespace MCLibsTests.MCModelRenderer.Utils
{
    public class ResourceJarsTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory();

        private readonly string _vanilla;

        private readonly string _mods;

        public ResourceJarsTests()
        {
            _vanilla = TestZip.Create(_temp.Combine("vanilla.jar"), zip =>
            {
                zip.AddText("assets/minecraft/a.txt", "vanilla a");
                zip.AddText("assets/minecraft/b.txt", "vanilla b");
            });
            _mods = _temp.CreateDirectory("mods");
        }

        public void Dispose()
        {
            _temp.Dispose();
        }

        private static string? ReadText(ResourceJars jars, string path)
        {
            return jars.Read(path) is byte[] data ? Encoding.UTF8.GetString(data) : null;
        }

        [Fact]
        public void Read_ModOverridesVanillaAndUsesAnyNamespace()
        {
            // mods.toml が無くても、中のフォルダで探す
            TestZip.Create(Path.Combine(_mods, "mod.jar"), zip =>
            {
                zip.AddText("assets/minecraft/a.txt", "mod a");
                zip.AddText("data/other/c.txt", "mod c");
            });
            using var jars = new ResourceJars(_vanilla, _mods);

            Assert.Equal("mod a", ReadText(jars, "assets/minecraft/a.txt"));
            Assert.Equal("vanilla b", ReadText(jars, "assets/minecraft/b.txt"));
            Assert.Equal("mod c", ReadText(jars, "data/other/c.txt"));
            Assert.Null(jars.Read("assets/other/c.txt"));
            Assert.Null(jars.Read("a.txt"));
            Assert.False(jars.HasReadError);
        }

        [Fact]
        public void Read_BrokenJar_IsIgnored()
        {
            File.WriteAllText(Path.Combine(_mods, "broken.jar"), "zip ではない");
            using var jars = new ResourceJars(_vanilla, _mods);

            Assert.Equal("vanilla a", ReadText(jars, "assets/minecraft/a.txt"));
            Assert.False(jars.HasReadError);
        }

        [Fact]
        public void Read_JarInUse_SetsHasReadError()
        {
            using var used = new FileStream(_vanilla, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using var jars = new ResourceJars(_vanilla, _mods);

            Assert.Null(jars.Read("assets/minecraft/a.txt"));
            Assert.True(jars.HasReadError);
        }

        [Fact]
        public void Read_FilesMissing_ReturnsNull()
        {
            using var jars = new ResourceJars("", _temp.Combine("none"));

            Assert.Null(jars.Read("assets/minecraft/a.txt"));
            Assert.False(jars.HasReadError);
        }

        [Fact]
        public void Read_JarStaysOpen_DoesNotBlockDeletion()
        {
            using var jars = new ResourceJars(_vanilla, _mods);
            Assert.NotNull(jars.Read("assets/minecraft/a.txt"));

            File.Delete(_vanilla);

            Assert.False(File.Exists(_vanilla));
        }

        [Fact]
        public void Fingerprint_ChangesWhenJarsChange()
        {
            string Get()
            {
                using var jars = new ResourceJars(_vanilla, _mods);
                return jars.Fingerprint;
            }

            string first = Get();
            Assert.Equal(first, Get());

            string mod = TestZip.Create(Path.Combine(_mods, "mod.jar"), zip => zip.AddText("assets/mod/a.txt", ""));
            string added = Get();
            Assert.NotEqual(first, added);

            File.SetLastWriteTimeUtc(mod, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.NotEqual(added, Get());
        }
    }
}
