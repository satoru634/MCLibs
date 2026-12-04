using System.IO;
using MCALib.Data;
using MCLibsTests.Helpers;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// MCAVillagerInfoMap のテスト
    /// </summary>
    public class MCAVillagerInfoMapTests : IDisposable
    {
        private const string Player = "player-uuid";

        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        /// <summary>
        /// CSV に出力し、ヘッダーと1行目を列名→値の辞書で返す。
        /// </summary>
        private Dictionary<string, string> WriteAndReadFirstRow(MCAVillagerInfo info)
        {
            string path = _temp.Combine("villagers.csv");
            CommonLib.WriteCsv(path, new List<MCAVillagerInfo> { info }, new MCAVillagerInfoMap(Player));

            string[] lines = File.ReadAllLines(path);
            string[] header = lines[0].Split(',');
            string[] values = lines[1].Split(',');
            return header.Zip(values).ToDictionary(p => p.First, p => p.Second);
        }

        // ── コンストラクタ（CSV 出力） ─────────────────────────────────────────

        [Fact]
        public void Constructor_WriteCsv_WritesColumnsInOrder()
        {
            string path = _temp.Combine("villagers.csv");

            CommonLib.WriteCsv(path, new List<MCAVillagerInfo> { new MCAVillagerInfo() }, new MCAVillagerInfoMap(Player));

            string[] header = File.ReadAllLines(path)[0].Split(',');
            Assert.Equal(32, header.Length);
            Assert.Equal("villager_name", header[0]);
            Assert.Equal("hearts", header[3]);
            Assert.Equal("hetero", header[31]);
        }

        [Fact]
        public void Constructor_WriteCsv_WritesPlayerHearts()
        {
            var info = new MCAVillagerInfo { Name = "Taro", Gender = "male", CoordinatePos = new Point3D(1, 2, 3) };
            info.Hearts.Add(Player, 20);

            var row = WriteAndReadFirstRow(info);

            Assert.Equal("Taro", row["villager_name"]);
            Assert.Equal("20", row["hearts"]);
            Assert.Equal("2", row["position(coordinate_y)"]);
        }

        [Fact]
        public void Constructor_WriteCsv_NoPlayerHearts_WritesZero()
        {
            var info = new MCAVillagerInfo { Name = "Taro" };
            info.Hearts.Add("other-player", 30);

            var row = WriteAndReadFirstRow(info);

            Assert.Equal("0", row["hearts"]);
        }
    }
}
