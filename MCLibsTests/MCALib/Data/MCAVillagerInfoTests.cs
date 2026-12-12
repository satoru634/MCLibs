using fNbt;
using MCALib.Data;
using MCLibsTests.Helpers;
using MCToolsCommonLib.BaseData;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// MCAVillagerInfo のテスト
    /// </summary>
    [Collection(MCAStringsCultureCollection.Name)]
    public class MCAVillagerInfoTests
    {
        private static readonly int[] PlayerUUID = [1, 2, 3, 4];
        private static readonly int[] OtherPlayerUUID = [5, 6, 7, 8];
        private static readonly int[] VillagerUUID = [11, 12, 13, 14];

        private static string Player => TestMCA.ToUUIDString(PlayerUUID);

        /// <summary>
        /// 村人 NBT から MCAVillagerInfo を作成する。
        /// </summary>
        private static MCAVillagerInfo Create(NbtCompound entity)
        {
            return new MCAVillagerInfo(entity, Player, new PointXZ(0, 0), new PointXZ(1, 2), new PointXZ(1, 2));
        }

        // ── コンストラクタ ────────────────────────────────────────────────────

        [Fact]
        public void Constructor_VillagerNbt_SetsBasicInfo()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (1.4, 64.0, -2.6), "mca:guard", (Player, 20));

            var info = Create(entity);

            Assert.Equal("Taro", info.Name);
            Assert.Equal("male", info.Gender);
            Assert.Equal(TestMCA.ToUUIDString(VillagerUUID), info.UUID);
            Assert.Equal(10, info.Mood);
            Assert.Equal(CommonDefine.AgeState.Adult, info.Age);
            Assert.Equal("衛兵", info.Profession);
            Assert.Equal(TestMCA.HairTexture, info.Hair);
            Assert.Equal(TestMCA.ClothesTexture, info.Clothes);
            Assert.Equal(1, info.CoordinatePos.X);
            Assert.Equal(64, info.CoordinatePos.Y);
            Assert.Equal(-3, info.CoordinatePos.Z);
        }

        [Fact]
        public void Constructor_UnknownProfession_SetsUnknownProfession()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "unknown:profession");

            var info = Create(entity);

            Assert.Equal("unknown:profession", info.ProfessionId);
            Assert.Equal("未知の職業", info.Profession);
        }

        [Fact]
        public void Constructor_VillagerNbt_SetsProfessionId()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard");

            var info = Create(entity);

            Assert.Equal("mca:guard", info.ProfessionId);
        }

        [Fact]
        public void Constructor_NoVillagerData_SetsEmptyProfessionId()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Remove("VillagerData");

            var info = Create(entity);

            Assert.Equal("", info.ProfessionId);
            Assert.Equal("未知の職業", info.Profession);
        }

        // ── Profession ───────────────────────────────────────────────────────

        [Theory]
        [InlineData(null, "衛兵")]
        [InlineData("ja", "衛兵")]
        [InlineData("en", "Guard")]
        public void Profession_FollowsCulture(string? culture, string expected)
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard"));
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, info.Profession);
        }

        [Fact]
        public void Profession_IsNotWrittenToJson()
        {
            // 中間キャッシュには表示言語に依存しない職業 ID だけを保存する
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard"));

            string json = System.Text.Json.JsonSerializer.Serialize(info);
            var loaded = System.Text.Json.JsonSerializer.Deserialize<MCAVillagerInfo>(json)!;

            Assert.DoesNotContain("\"Profession\"", json);
            Assert.Equal("mca:guard", loaded.ProfessionId);
            Assert.Equal("衛兵", loaded.Profession);
        }

        [Fact]
        public void CopyConstructor_CopiesProfessionId()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:archer"));

            var copy = new MCAVillagerInfo(info);

            Assert.Equal("mca:archer", copy.ProfessionId);
        }

        // ── SearchKey ────────────────────────────────────────────────────────

        [Fact]
        public void SearchKey_IsLanguageIndependent()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard"));

            Assert.Equal("<Gender:male><Age:Adult><HasBaby:False><Traded:False><Profession:mca:guard>", info.SearchKey);
        }

        [Fact]
        public void Constructor_Traits_SetsAlbinismAndHetero()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            var traits = (NbtCompound)entity["traits"];
            traits.Add(new NbtByte("ALBINISM", 1));
            traits.Add(new NbtByte("HETEROCHROMIA", 1));

            var info = Create(entity);

            Assert.Equal(0.1F, info.Albinism);
            Assert.True(info.Hetero);
        }

        [Fact]
        public void Constructor_PlayerMemory_SetsHearts()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20));

            var info = Create(entity);

            Assert.Equal(20, info.Hearts[Player]);
        }

        [Fact]
        public void Constructor_EmptyMemories_DoesNotSetHearts()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));

            var info = Create(entity);

            Assert.Empty(info.Hearts);
        }

        [Fact]
        public void Constructor_OtherPlayerMemoryOnly_DoesNotThrow()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (TestMCA.ToUUIDString(OtherPlayerUUID), 30));

            var info = Create(entity);

            Assert.False(info.Hearts.ContainsKey(Player));
        }

        [Fact]
        public void Constructor_Copy_CopiesValues()
        {
            var original = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (1, 2, 3), "mca:guard", (Player, 20)));

            var copy = new MCAVillagerInfo(original);

            Assert.Equal(original.UUID, copy.UUID);
            Assert.Equal(20, copy.Hearts[Player]);
            Assert.NotSame(original.Hearts, copy.Hearts);
            Assert.NotSame(original.CoordinatePos, copy.CoordinatePos);
        }

        // ── GetHearts ─────────────────────────────────────────────────────────

        [Fact]
        public void GetHearts_PlayerMemory_ReturnsHearts()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20)));

            Assert.Equal(20, info.GetHearts(Player));
        }

        [Fact]
        public void GetHearts_NoMemory_ReturnsZero()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0)));

            Assert.Equal(0, info.GetHearts(Player));
        }

        // ── RecordResidenceVillageName ────────────────────────────────────────

        [Fact]
        public void RecordResidenceVillageName_Resident_SetsVillageName()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0)));

            info.RecordResidenceVillageName(new Dictionary<string, string> { { info.UUID, "Alpha" } });

            Assert.Equal("Alpha", info.ResidenceVillageName);
        }

        [Fact]
        public void RecordResidenceVillageName_NotResident_KeepsDefault()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0)));

            info.RecordResidenceVillageName(new Dictionary<string, string>());

            Assert.Equal("-", info.ResidenceVillageName);
        }

        // ── GetSummary ────────────────────────────────────────────────────────

        [Fact]
        public void GetSummary_PlayerMemory_ReturnsHearts()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20)));

            var summary = info.GetSummary(Player);

            Assert.Equal("Taro", summary["VillagerName"]);
            Assert.Equal("男", summary["Gender"]);
            Assert.Equal("20", summary["Hearts"]);
            Assert.Equal("衛兵", summary["Profession"]);
        }

        [Fact]
        public void GetSummary_English_ReturnsEnglishGenderAndProfession()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20)));
            using var scope = new MCAStringsCultureScope("en");

            var summary = info.GetSummary(Player);

            Assert.Equal("Male", summary["Gender"]);
            Assert.Equal("Guard", summary["Profession"]);
        }

        [Fact]
        public void GetSummary_NoMemory_ReturnsZeroHearts()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0)));

            var summary = info.GetSummary(Player);

            Assert.Equal("0", summary["Hearts"]);
        }
    }
}
