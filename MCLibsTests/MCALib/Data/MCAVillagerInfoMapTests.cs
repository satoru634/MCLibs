using System.Globalization;
using System.IO;
using CsvHelper;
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
        private Dictionary<string, string> WriteAndReadFirstRow(MCAVillagerInfo info, FamilyTree? familyTree = null)
        {
            string path = _temp.Combine("villagers.csv");
            CommonLib.WriteCsv(path, new List<MCAVillagerInfo> { info }, new MCAVillagerInfoMap(Player, familyTree));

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
            Assert.Equal(43, header.Length);
            Assert.Equal("villager_name", header[0]);
            Assert.Equal("hearts", header[3]);
            Assert.Equal("hetero", header[31]);
        }

        [Fact]
        public void Constructor_WriteCsv_KeepsExistingColumnsAndAppendsNewColumns()
        {
            // 既存の列は名前・順番を変えず、新しい列は末尾に足す
            string path = _temp.Combine("villagers.csv");

            CommonLib.WriteCsv(path, new List<MCAVillagerInfo> { new MCAVillagerInfo() }, new MCAVillagerInfoMap(Player));

            string[] header = File.ReadAllLines(path)[0].Split(',');
            string[] expected =
            [
                "villager_name", "gender", "UUID", "hearts", "mood", "age_state", "has_baby", "profession", "traded", "residence_village_name",
                "position(coordinate_x)", "position(coordinate_y)", "position(coordinate_z)", "position(region_x)", "position(region_z)",
                "position(chunk_x)", "position(chunk_z)", "position(world_chunk_x)", "position(world_chunk_z)",
                "clothes", "hair", "gene_eumelanin", "gene_face", "gene_hemoglobin", "gene_melanin", "gene_pheomelanin", "gene_skin",
                "hair_color_blue", "hair_color_green", "hair_color_red", "albinism", "hetero",
                "village_id", "profession_id", "profession_level", "personality", "personality_source", "traits",
                "is_baby_male", "infection_progress", "nickname", "data_format", "generation",
            ];
            Assert.Equal(expected, header);
        }

        [Fact]
        public void Constructor_WithFamilyTree_WritesGeneration()
        {
            // 親 → 本人の2世代。本人は第2世代
            var tree = new FamilyTree(
            [
                new FamilyTreeMember("parent", "Parent", 1, false, false, "", "", "", McaRelationshipState.Single, ["self"]),
                new FamilyTreeMember("self", "Self", 1, false, false, "parent", "", "", McaRelationshipState.Single, []),
            ]);

            var row = WriteAndReadFirstRow(new MCAVillagerInfo { UUID = "self" }, tree);

            Assert.Equal("2", row["generation"]);
        }

        [Fact]
        public void Constructor_NotInFamilyTree_WritesEmptyGeneration()
        {
            var tree = new FamilyTree([new FamilyTreeMember("other", "Other", 1, false, false, "", "", "", McaRelationshipState.Single, [])]);

            var row = WriteAndReadFirstRow(new MCAVillagerInfo { UUID = "self" }, tree);

            Assert.Equal("", row["generation"]);
        }

        [Fact]
        public void Constructor_NoFamilyTree_WritesEmptyGeneration()
        {
            var row = WriteAndReadFirstRow(new MCAVillagerInfo { UUID = "self" });

            Assert.Equal("", row["generation"]);
        }

        [Fact]
        public void Constructor_WriteCsv_WritesAppearanceInLegacyColumns()
        {
            var info = new MCAVillagerInfo();
            info.Appearance.Clothes = "mca:clothes.png";
            info.Appearance.Hair = "mca:hair.png";
            info.Appearance.Genes[VillagerAppearance.GeneFace] = 0.25F;
            info.Appearance.HairColor = unchecked((int)0xFFFF0000);
            info.TraitIds.Add(CommonDefine.AlbinismTraitId);
            info.TraitIds.Add(CommonDefine.HeterochromiaTraitId);

            var row = WriteAndReadFirstRow(info);

            Assert.Equal("mca:clothes.png", row["clothes"]);
            Assert.Equal("mca:hair.png", row["hair"]);
            Assert.Equal("0.25", row["gene_face"]);
            Assert.Equal("0.5", row["gene_skin"]);
            Assert.Equal("1", row["hair_color_red"]);
            Assert.Equal("0", row["hair_color_green"]);
            Assert.Equal("0", row["hair_color_blue"]);
            Assert.Equal("0.1", row["albinism"]);
            Assert.Equal("True", row["hetero"]);
        }

        [Fact]
        public void Constructor_WriteCsv_UndyedHairAndNoTraits_WritesLegacyDefaults()
        {
            var row = WriteAndReadFirstRow(new MCAVillagerInfo());

            Assert.Equal("0", row["hair_color_red"]);
            Assert.Equal("0", row["hair_color_green"]);
            Assert.Equal("0", row["hair_color_blue"]);
            Assert.Equal("1", row["albinism"]);
            Assert.Equal("False", row["hetero"]);
        }

        [Fact]
        public void Constructor_WriteCsv_WritesNewColumns()
        {
            var info = new MCAVillagerInfo
            {
                VillageId = 7,
                ProfessionId = "mca:guard",
                ProfessionLevel = 3,
                PersonalityId = "mca:upbeat",
                PersonalitySourceName = "witty",
                TraitIds = ["mca:weak", "mca:tough"],
                IsBabyMale = true,
                InfectionProgress = 0.5F,
                DataFormat = McaDataFormat.Legacy,
            };
            info.Nicknames.Add(Player, "Tarochan");
            info.Nicknames.Add("other-player", "Other");

            var row = WriteAndReadFirstRow(info);

            Assert.Equal("7", row["village_id"]);
            Assert.Equal("mca:guard", row["profession_id"]);
            Assert.Equal("3", row["profession_level"]);
            Assert.Equal("mca:upbeat", row["personality"]);
            Assert.Equal("witty", row["personality_source"]);
            Assert.Equal("mca:weak;mca:tough", row["traits"]);
            Assert.Equal("True", row["is_baby_male"]);
            Assert.Equal("0.5", row["infection_progress"]);
            Assert.Equal("Tarochan", row["nickname"]);
            Assert.Equal("Legacy", row["data_format"]);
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

        // ── 追加の列 ─────────────────────────────────────────────────────────

        [Fact]
        public void Constructor_WithExtraColumns_AppendsAfterFixedColumnsInOrder()
        {
            string path = _temp.Combine("villagers.csv");
            CsvExtraColumn<MCAVillagerInfo>[] extra =
            [
                new CsvExtraColumn<MCAVillagerInfo>("favorite", info => (info.UUID == "a").ToString()),
                new CsvExtraColumn<MCAVillagerInfo>("tags", info => info.UUID + "-tag"),
            ];

            CommonLib.WriteCsv(path, new List<MCAVillagerInfo> { new MCAVillagerInfo { UUID = "a" } }, new MCAVillagerInfoMap(Player, null, extra));

            string[] lines = File.ReadAllLines(path);
            string[] header = lines[0].Split(',');
            Assert.Equal(MCAVillagerInfoMap.ColumnCount + 2, header.Length);
            Assert.Equal("generation", header[MCAVillagerInfoMap.ColumnCount - 1]);
            Assert.Equal(["favorite", "tags"], header[MCAVillagerInfoMap.ColumnCount..]);
            string[] values = lines[1].Split(',');
            Assert.Equal(["True", "a-tag"], values[MCAVillagerInfoMap.ColumnCount..]);
        }

        [Fact]
        public void Constructor_ExtraColumnReturnsNull_WritesEmpty()
        {
            var extra = new CsvExtraColumn<MCAVillagerInfo>("memo", info => null);
            string path = _temp.Combine("villagers.csv");

            CommonLib.WriteCsv(path, new List<MCAVillagerInfo> { new MCAVillagerInfo() }, new MCAVillagerInfoMap(Player, null, [extra]));

            string[] values = File.ReadAllLines(path)[1].Split(',');
            Assert.Equal("", values[MCAVillagerInfoMap.ColumnCount]);
        }

        [Fact]
        public void Constructor_ExtraColumnWithCommaAndNewLine_CanBeReadBack()
        {
            // メモのように「,」「"」・改行を含む値も、CSV として読み戻せる形で書く
            const string memo = "1行目, \"引用\"\n2行目";
            var extra = new CsvExtraColumn<MCAVillagerInfo>("memo", info => memo);
            string path = _temp.Combine("villagers.csv");

            CommonLib.WriteCsv(path, new List<MCAVillagerInfo> { new MCAVillagerInfo() }, new MCAVillagerInfoMap(Player, null, [extra]));

            using var reader = new StreamReader(path);
            using var csv = new CsvReader(reader, CultureInfo.InvariantCulture);
            csv.Read();
            csv.ReadHeader();
            csv.Read();
            Assert.Equal(memo, csv.GetField("memo"));
        }

        [Fact]
        public void Constructor_NoExtraColumns_WritesFixedColumnsOnly()
        {
            string path = _temp.Combine("villagers.csv");

            CommonLib.WriteCsv(path, new List<MCAVillagerInfo> { new MCAVillagerInfo() }, new MCAVillagerInfoMap(Player, null, []));

            Assert.Equal(MCAVillagerInfoMap.ColumnCount, File.ReadAllLines(path)[0].Split(',').Length);
        }
    }
}
