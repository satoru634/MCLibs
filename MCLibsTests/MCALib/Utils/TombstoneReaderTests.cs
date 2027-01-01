using System.IO;
using fNbt;
using fNbt.Tags;
using MCALib.Data;
using MCALib.Utils;
using MCLibsTests.Helpers;

namespace MCLibsTests.MCALib.Utils
{
    public class TombstoneReaderTests : IDisposable
    {
        private static readonly int[] Ann = [-973639944, 12, 13, 14];
        private static readonly int[] Ben = [21, 22, 23, 24];

        private readonly TempDirectory _temp = new TempDirectory();

        private string SavePath => _temp.Combine("world");

        private string DataPath => Path.Combine(SavePath, "data", TombstoneReader.FileName);

        public void Dispose() => _temp.Dispose();

        [Fact]
        public void Read_NoFile_IsEmpty() => Assert.Empty(TombstoneReader.Read(SavePath));

        [Fact]
        public void Read_ReturnsPositionsAndOccupants()
        {
            // 負の座標・別のリージョンも読めること
            TestMCA.CreateGraveyard(SavePath, ((-188, 74, 84), Ann, "Ann"), ((-190, -60, 85), Ben, "Ben"), ((600, 70, 5), Ben, "Ben"), ((-200, 75, 90), null, ""));

            Assert.Equal(
                [
                    new Tombstone(-190, -60, 85, true) { Uuid = TestMCA.ToUUIDString(Ben), Name = "Ben" },
                    new Tombstone(-188, 74, 84, true) { Uuid = TestMCA.ToUUIDString(Ann), Name = "Ann" },
                    new Tombstone(600, 70, 5, true) { Uuid = TestMCA.ToUUIDString(Ben), Name = "Ben" },
                    new Tombstone(-200, 75, 90, false),
                ],
                TombstoneReader.Read(SavePath).OrderByDescending(tombstone => tombstone.IsFilled).ThenBy(tombstone => tombstone.X));
        }

        [Fact]
        public void Read_ActualValue_IsDecoded()
        {
            // テストワールドの値（ブロックは無いので、だれの墓かは分からない）
            WriteData(new NbtCompound("FILLED") { new NbtLongArray("25769803764", [-51677046161334]) });

            Assert.Equal([new Tombstone(-188, 74, 84, true)], TombstoneReader.Read(SavePath));
        }

        [Fact]
        public void Read_ListOfLong_IsRead()
        {
            WriteData(new NbtCompound("EMPTY") { new NbtList("25769803764", [new NbtLong(-51677046161334)]), new NbtString("0", "?") });

            Assert.Equal([new Tombstone(-188, 74, 84, false)], TombstoneReader.Read(SavePath));
        }

        [Fact]
        public void Read_OccupantUnreadable_KeepsPositions()
        {
            TestMCA.CreateGraveyard(SavePath, ((1, 70, 2), Ann, "Ann"));
            string region = Path.Combine(SavePath, "region", "r.0.0.mca");
            var expected = new[] { new Tombstone(1, 70, 2, true) };

            TestRegion.CorruptChunk(region, 0, 0);
            Assert.Equal(expected, TombstoneReader.Read(SavePath));

            using (new FileStream(region, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.Equal(expected, TombstoneReader.Read(SavePath));
            }

            File.Delete(region);
            Assert.Equal(expected, TombstoneReader.Read(SavePath));
        }

        [Fact]
        public void Read_BrokenOrLockedFile_Throws()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DataPath)!);
            File.WriteAllBytes(DataPath, [0x1F, 0x8B, 0x08, 0x00]);
            Assert.Throws<InvalidDataException>(() => TombstoneReader.Read(SavePath));

            using var stream = new FileStream(DataPath, FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.ThrowsAny<IOException>(() => TombstoneReader.Read(SavePath));
        }

        private void WriteData(NbtCompound state)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DataPath)!);
            new NbtFile(new NbtCompound("") { new NbtCompound("data") { state } }).SaveToFile(DataPath, NbtCompression.GZip);
        }
    }
}
