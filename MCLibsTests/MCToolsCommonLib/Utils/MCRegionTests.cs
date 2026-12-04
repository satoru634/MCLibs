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

        // ── ReadFile ──────────────────────────────────────────────────────────

        [Fact]
        public void ReadFile_FileNotFound_ThrowsFileNotFoundException()
        {
            using var region = new MCRegion();

            Assert.Throws<FileNotFoundException>(() => region.ReadFile(_temp.Combine("none.mca")));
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
