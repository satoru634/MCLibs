using System.IO;
using fNbt;
using MCALib.Data;
using MCLibsTests.Helpers;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// CivilRegistry のテスト
    /// </summary>
    public class CivilRegistryTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        [Fact]
        public void Load_ReadsEntriesInFileOrder()
        {
            TestMCA.CreateCivilRegistryDat(_temp.Path, 0,
                """{"translate":"events.baby","with":[{"text":"A"},{"text":"B"}]}""",
                """{"translate":"events.marry","with":[{"text":"A"},{"text":"B"}]}""");
            TestMCA.CreateCivilRegistryDat(_temp.Path, 1, """{"translate":"death.attack.generic","with":[{"text":"C"}]}""");

            // ファイルの先頭が新しい記録なので、順を変えずに返す
            Assert.Equal([CivilRegistryEventKind.Birth, CivilRegistryEventKind.Marriage], CivilRegistry.Load(_temp.Path, 0).Entries.Select(entry => entry.Kind));
            Assert.Equal([CivilRegistryEventKind.Death], CivilRegistry.Load(_temp.Path, 1).Entries.Select(entry => entry.Kind));
        }

        [Fact]
        public void Load_NoFileOrFolder_ReturnsEmpty()
        {
            Assert.Same(CivilRegistry.Empty, CivilRegistry.Load(_temp.Path, 0));

            Directory.CreateDirectory(_temp.Combine("data"));
            Assert.Same(CivilRegistry.Empty, CivilRegistry.Load(_temp.Path, 0));
            Assert.Empty(CivilRegistry.Empty.Entries);
        }

        [Fact]
        public void Load_NoVillageId_ReturnsEmpty()
        {
            TestMCA.CreateCivilRegistryDat(_temp.Path, VillageInfo.NoVillageId, """{"translate":"events.marry"}""");

            Assert.Same(CivilRegistry.Empty, CivilRegistry.Load(_temp.Path, VillageInfo.NoVillageId));
        }

        [Fact]
        public void Load_PathIsFolder_ThrowsInsteadOfReturningEmpty()
        {
            Directory.CreateDirectory(CivilRegistry.GetFilePath(_temp.Path, 0));

            Assert.Throws<UnauthorizedAccessException>(() => CivilRegistry.Load(_temp.Path, 0));
        }

        [Fact]
        public void Load_FileLockedByOtherProcess_ThrowsIOException()
        {
            string path = TestMCA.CreateCivilRegistryDat(_temp.Path, 0);
            using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

            Assert.Throws<IOException>(() => CivilRegistry.Load(_temp.Path, 0));
        }

        [Fact]
        public void Load_BrokenFile_ThrowsInvalidDataException()
        {
            Directory.CreateDirectory(_temp.Combine("data"));
            File.WriteAllBytes(CivilRegistry.GetFilePath(_temp.Path, 0), [0x0A, 0x00, 0x05, 0x41]);

            Assert.Throws<InvalidDataException>(() => CivilRegistry.Load(_temp.Path, 0));
        }

        [Fact]
        public void FromNbt_MissingOrWrongType_ReturnsEmpty()
        {
            Assert.Empty(CivilRegistry.FromNbt(null).Entries);
            Assert.Empty(CivilRegistry.FromNbt(new NbtCompound("")).Entries);
            Assert.Empty(CivilRegistry.FromNbt(new NbtCompound("") { new NbtCompound("data") { new NbtInt("entries", 1) } }).Entries);
            Assert.Empty(CivilRegistry.FromNbt(new NbtCompound("") { new NbtCompound("data") { new NbtList("entries", [new NbtInt(1)]) } }).Entries);
        }
    }
}
