using System.IO;
using fNbt;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Utils;

namespace MCLibsTests.MCToolsCommonLib.Utils
{
    /// <summary>
    /// MCRegion のテスト
    /// </summary>
    public class MCRegionTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        /// <summary>
        /// テスト用のリージョンファイルを作成する。
        /// </summary>
        /// <param name="chunks">チャンク座標（リージョン内 0～31）・圧縮形式・NBT の組</param>
        /// <returns>作成したファイルのパス</returns>
        private string CreateRegionFile(params (int x, int z, byte compression, NbtCompound root)[] chunks)
        {
            return TestRegion.Create(_temp.Combine("r.0.0.mca"), chunks);
        }

        /// <summary>
        /// テスト用のチャンク NBT を作成する。
        /// </summary>
        private static NbtCompound CreateChunkNbt(int marker)
        {
            return new NbtCompound("") { new NbtInt("Marker", marker) };
        }

        // ── HeaderOffset ──────────────────────────────────────────────────────

        [Theory]
        [InlineData(0, 0, 0)]
        [InlineData(1, 0, 4)]
        [InlineData(0, 1, 128)]
        [InlineData(31, 31, 4092)]
        [InlineData(33, 34, 260)]   // リージョン内座標に折り返す
        public void HeaderOffset_ReturnsLocationTableOffset(int chunkX, int chunkZ, int expected)
        {
            using var region = new MCRegion();

            Assert.Equal(expected, region.HeaderOffset(chunkX, chunkZ));
        }

        [Theory]
        [InlineData(-1, -1, 4092)]  // リージョン(-1, -1) 内の (31, 31)
        [InlineData(-32, 0, 0)]     // リージョン(-1, 0) 内の (0, 0)
        [InlineData(-33, -2, 3964)] // リージョン(-2, -1) 内の (31, 30)
        public void HeaderOffset_NegativeChunk_WrapsIntoRegion(int chunkX, int chunkZ, int expected)
        {
            using var region = new MCRegion();

            Assert.Equal(expected, region.HeaderOffset(chunkX, chunkZ));
        }

        // ── GetChunkLocation ──────────────────────────────────────────────────

        [Fact]
        public void GetChunkLocation_ExistingChunk_ReturnsOffsetAndSectors()
        {
            string path = CreateRegionFile((1, 2, 2, CreateChunkNbt(1)));
            using var region = new MCRegion();
            region.ReadFile(path);

            var (offset, sectors) = region.GetChunkLocation(1, 2);

            Assert.Equal(2, offset);
            Assert.Equal(1, sectors);
        }

        [Fact]
        public void GetChunkLocation_EmptyChunk_ReturnsZero()
        {
            string path = CreateRegionFile((1, 2, 2, CreateChunkNbt(1)));
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.Equal((0, 0), region.GetChunkLocation(0, 0));
        }

        // ── GetChunkData ──────────────────────────────────────────────────────

        [Fact]
        public void GetChunkData_ZlibChunk_ReturnsNbt()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)), (5, 3, 2, CreateChunkNbt(20)));
            using var region = new MCRegion();
            region.ReadFile(path);

            var first = region.GetChunkData(0, 0);
            var second = region.GetChunkData(5, 3);

            Assert.Equal(10, first?["Marker"].IntValue);
            Assert.Equal(20, second?["Marker"].IntValue);
        }

        [Fact]
        public void GetChunkData_EmptyChunk_ReturnsNull()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.Null(region.GetChunkData(1, 1));
        }

        [Fact]
        public void GetChunkData_GzipChunk_ReturnsNull()
        {
            string path = CreateRegionFile((0, 0, 1, CreateChunkNbt(10)));
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.Null(region.GetChunkData(0, 0));
        }

        [Fact]
        public void GetChunkData_BrokenCompressedData_ReturnsNull()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            TestRegion.CorruptChunk(path, 0, 0);
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.Null(region.GetChunkData(0, 0));
        }

        // ── TryGetChunkData ───────────────────────────────────────────────────

        [Fact]
        public void TryGetChunkData_ZlibChunk_ReturnsTrueAndNbt()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)), (5, 3, 2, CreateChunkNbt(20)));
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.True(region.TryGetChunkData(5, 3, out NbtTag? chunk));
            Assert.Equal(20, chunk?["Marker"].IntValue);
        }

        [Fact]
        public void TryGetChunkData_EmptyChunk_ReturnsTrueAndNull()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.True(region.TryGetChunkData(1, 1, out NbtTag? chunk));
            Assert.Null(chunk);
        }

        [Fact]
        public void TryGetChunkData_GzipChunk_ReturnsFalse()
        {
            string path = CreateRegionFile((0, 0, 1, CreateChunkNbt(10)));
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.False(region.TryGetChunkData(0, 0, out NbtTag? chunk));
            Assert.Null(chunk);
        }

        [Fact]
        public void TryGetChunkData_BrokenCompressedData_ReturnsFalseAndOtherChunksAreReadable()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)), (1, 0, 2, CreateChunkNbt(20)));
            TestRegion.CorruptChunk(path, 0, 0);
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.False(region.TryGetChunkData(0, 0, out NbtTag? broken));
            Assert.Null(broken);
            Assert.True(region.TryGetChunkData(1, 0, out NbtTag? chunk));
            Assert.Equal(20, chunk?["Marker"].IntValue);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(TestRegion.SectorSize)]     // データがファイルの外まである
        public void TryGetChunkData_InvalidLength_ReturnsFalse(int length)
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            TestRegion.SetChunkLength(path, 0, 0, length);
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.False(region.TryGetChunkData(0, 0, out _));
        }

        [Theory]
        [InlineData(3, 1)]      // ファイルの外
        [InlineData(1, 1)]      // ヘッダーの中
        [InlineData(0, 1)]
        public void TryGetChunkData_InvalidLocation_ReturnsFalse(int sectorOffset, int sectorCount)
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            TestRegion.SetLocation(path, 0, 0, sectorOffset, sectorCount);
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.False(region.TryGetChunkData(0, 0, out _));
        }

        [Fact]
        public void TryGetChunkData_LengthBeyondAllocatedSectors_ReturnsFalse()
        {
            // 長さが割り当てられた1セクターを超え、次のチャンクに食い込んでいる（ファイルの中には収まる）
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)), (1, 0, 2, CreateChunkNbt(20)));
            TestRegion.SetChunkLength(path, 0, 0, TestRegion.SectorSize - 3);
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.False(region.TryGetChunkData(0, 0, out _));
            Assert.True(region.TryGetChunkData(1, 0, out NbtTag? chunk));
            Assert.Equal(20, chunk?["Marker"].IntValue);
        }

        [Fact]
        public void TryGetChunkData_ZeroSectors_ReturnsFalse()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            TestRegion.SetLocation(path, 0, 0, 2, 0);
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.False(region.TryGetChunkData(0, 0, out _));
        }

        [Fact]
        public void TryGetChunkData_EmptyFile_ReturnsTrueAndNull()
        {
            // Minecraft と同じく、0 バイトのファイルはチャンクが1つも無いリージョン
            string path = _temp.Combine("r.0.0.mca");
            File.WriteAllBytes(path, []);
            using var region = new MCRegion();
            region.ReadFile(path);

            Assert.True(region.TryGetChunkData(0, 0, out NbtTag? chunk));
            Assert.Null(chunk);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(TestRegion.SectorSize)]
        [InlineData(TestRegion.SectorSize * 2 - 1)]
        public void TryGetChunkData_TruncatedHeader_ReturnsFalse(int fileLength)
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            File.WriteAllBytes(path, File.ReadAllBytes(path)[..fileLength]);
            using var region = new MCRegion();
            region.ReadFile(path);

            // 位置テーブルが残っているチャンクも、無くなったチャンクも読めない扱い
            Assert.False(region.TryGetChunkData(0, 0, out _));
            Assert.False(region.TryGetChunkData(31, 31, out _));
        }

        // ── ReadFile ──────────────────────────────────────────────────────────

        [Fact]
        public void ReadFile_FileNotFound_ThrowsFileNotFoundException()
        {
            using var region = new MCRegion();

            Assert.Throws<FileNotFoundException>(() => region.ReadFile(_temp.Combine("none.mca")));
        }

        [Fact]
        public void ReadFile_OpenedForWritingByOtherProcess_CanRead()
        {
            // Minecraft はワールドを開いている間、リージョンファイルを書き込みできる形で開いている（ほかの読み書きは妨げない）
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            using var region = new MCRegion();

            region.ReadFile(path);

            Assert.Equal(10, region.GetChunkData(0, 0)?["Marker"].IntValue);
        }

        [Fact]
        public void ReadFile_ReadOnlyFile_CanRead()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            File.SetAttributes(path, FileAttributes.ReadOnly);
            try
            {
                using var region = new MCRegion();

                region.ReadFile(path);

                Assert.Equal(10, region.GetChunkData(0, 0)?["Marker"].IntValue);
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }
        }

        [Fact]
        public void ReadFile_AfterReading_ClosesFile()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            using var region = new MCRegion();
            region.ReadFile(path);

            // 閉じていなければ、共有なしでは開けない
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
            }

            File.Delete(path);
            Assert.False(File.Exists(path));
        }

        [Fact]
        public void OpenRead_WhileReading_OtherProcessCanWrite()
        {
            // 開いたまま（読み込み中）に、ほかのプロセスが書き込みできる形で開いて書ける
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            using FileStream reader = MCRegion.OpenRead(path);
            Assert.False(reader.CanWrite);

            using (var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                writer.Seek(0, SeekOrigin.End);
                writer.Write(new byte[4096]);
            }

            Assert.Equal(File.ReadAllBytes(path).Length, reader.Length);
        }

        [Fact]
        public void OpenRead_WhileReading_OtherProcessCanDelete()
        {
            // 開いたまま（読み込み中）に、ほかのプロセスが削除できる。開いている側はそのまま読み続けられる
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            byte[] expected = File.ReadAllBytes(path);
            using FileStream reader = MCRegion.OpenRead(path);

            File.Delete(path);

            var actual = new MemoryStream();
            reader.CopyTo(actual);
            Assert.Equal(expected, actual.ToArray());
        }

        [Fact]
        public void ReadFile_LockedByOtherProcess_ThrowsIOException()
        {
            string path = CreateRegionFile((0, 0, 2, CreateChunkNbt(10)));
            using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            using var region = new MCRegion();

            Assert.Throws<IOException>(() => region.ReadFile(path));
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        [Fact]
        public void Dispose_CalledTwice_DoesNotThrow()
        {
            var region = new MCRegion();
            region.Dispose();

            var exception = Record.Exception(region.Dispose);

            Assert.Null(exception);
        }
    }
}
