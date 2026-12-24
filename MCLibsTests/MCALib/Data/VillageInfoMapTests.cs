using System.IO;
using MCALib.Data;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Common;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// VillageInfoMap のテスト
    /// </summary>
    public class VillageInfoMapTests : IDisposable
    {
        private const string Player = "player-uuid";

        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        /// <summary>
        /// 種類の違う建物 3 つ・ベッド 5・住民 2 人・プレイヤーの総好感度 12（村の reputation）・住民の好感度の合計 15 の村
        /// </summary>
        private static VillageInfo CreateVillage()
        {
            return new VillageInfo
            {
                VillageId = 3,
                VillageName = "Alpha",
                ResidentCount = 2,
                Beds = 5,
                BuildingCounts = new Dictionary<string, int> { ["house"] = 2, ["inn"] = 1 },
                Reputation = new Dictionary<string, int> { [Player] = 12 },
                ResidentHearts = new Dictionary<string, int> { [Player] = 15 },
            };
        }

        /// <summary>
        /// CSV に出力し、ヘッダーと1行目を列名→値の辞書で返す。
        /// </summary>
        private Dictionary<string, string> WriteAndReadFirstRow(VillageInfoMap map)
        {
            string path = _temp.Combine("villages.csv");
            CommonLib.WriteCsv(path, new List<VillageInfo> { CreateVillage() }, map);

            string[] lines = File.ReadAllLines(path);
            string[] header = lines[0].Split(',');
            string[] values = lines[1].Split(',');
            return header.Zip(values).ToDictionary(p => p.First, p => p.Second);
        }

        [Fact]
        public void Constructor_WriteCsv_KeepsExistingColumnsAndAppendsNewColumns()
        {
            // 既存の列は名前・順番を変えず、新しい列は末尾に足す
            string path = _temp.Combine("villages.csv");

            CommonLib.WriteCsv(path, new List<VillageInfo> { new VillageInfo() }, new VillageInfoMap(Player));

            string[] header = File.ReadAllLines(path)[0].Split(',');
            string[] expected =
            [
                "village_name", "left_top_x", "left_top_y", "left_top_z", "right_bottom_x", "right_bottom_y", "right_bottom_z",
                "center_x", "center_y", "center_z", "population", "guards", "guard_rate",
                "village_id", "resident_count", "beds", "buildings", "reputation", "has_range", "total_hearts",
            ];
            Assert.Equal(expected, header);
        }

        [Fact]
        public void Constructor_WriteCsv_WritesNewColumnValues()
        {
            var row = WriteAndReadFirstRow(new VillageInfoMap(Player));

            Assert.Equal("3", row["village_id"]);
            Assert.Equal("2", row["resident_count"]);
            Assert.Equal("5", row["beds"]);
            Assert.Equal("3", row["buildings"]);
            Assert.Equal("12", row["reputation"]);
            Assert.Equal("True", row["has_range"]);
            Assert.Equal("15", row["total_hearts"]);
        }

        [Fact]
        public void Constructor_NoRange_WritesHasRangeFalse()
        {
            // 範囲が無い村は座標が 0 なので、has_range の列で見分ける
            string path = _temp.Combine("villages.csv");

            CommonLib.WriteCsv(path, new List<VillageInfo> { new VillageInfo(new fNbt.NbtCompound()) }, new VillageInfoMap(Player));

            string[] lines = File.ReadAllLines(path);
            var row = lines[0].Split(',').Zip(lines[1].Split(',')).ToDictionary(p => p.First, p => p.Second);
            Assert.Equal("False", row["has_range"]);
            Assert.Equal("0", row["center_x"]);
        }

        [Fact]
        public void Constructor_OtherPlayer_ReputationIsZero()
        {
            var row = WriteAndReadFirstRow(new VillageInfoMap("other-player"));

            Assert.Equal("0", row["reputation"]);
            Assert.Equal("0", row["total_hearts"]);
        }

        [Fact]
        public void Constructor_Default_ReputationIsZero()
        {
            // プレイヤーを指定しないとき（WriteCsv<VillageInfo, VillageInfoMap> で使う）は 0
            var row = WriteAndReadFirstRow(new VillageInfoMap());

            Assert.Equal("Alpha", row["village_name"]);
            Assert.Equal("0", row["reputation"]);
            Assert.Equal("0", row["total_hearts"]);
        }

        // ── 追加の列 ─────────────────────────────────────────────────────────

        [Fact]
        public void Constructor_WithExtraColumns_AppendsAfterFixedColumnsInOrder()
        {
            CsvExtraColumn<VillageInfo>[] extra =
            [
                new CsvExtraColumn<VillageInfo>("favorite", village => (village.VillageId == 3).ToString()),
                new CsvExtraColumn<VillageInfo>("tags", village => village.VillageName + "-tag"),
                new CsvExtraColumn<VillageInfo>("memo", village => null),
            ];
            string path = _temp.Combine("villages.csv");

            CommonLib.WriteCsv(path, new List<VillageInfo> { CreateVillage() }, new VillageInfoMap(Player, extra));

            string[] lines = File.ReadAllLines(path);
            string[] header = lines[0].Split(',');
            Assert.Equal(VillageInfoMap.ColumnCount + 3, header.Length);
            Assert.Equal("total_hearts", header[VillageInfoMap.ColumnCount - 1]);
            Assert.Equal(["favorite", "tags", "memo"], header[VillageInfoMap.ColumnCount..]);
            // 値が null の列は空
            Assert.Equal(["True", "Alpha-tag", ""], lines[1].Split(',')[VillageInfoMap.ColumnCount..]);
        }

        [Fact]
        public void Constructor_NoExtraColumns_WritesFixedColumnsOnly()
        {
            string path = _temp.Combine("villages.csv");

            CommonLib.WriteCsv(path, new List<VillageInfo> { CreateVillage() }, new VillageInfoMap(Player));

            Assert.Equal(VillageInfoMap.ColumnCount, File.ReadAllLines(path)[0].Split(',').Length);
        }
    }
}
