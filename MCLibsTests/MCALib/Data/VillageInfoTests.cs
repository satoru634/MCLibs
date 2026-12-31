using fNbt;
using MCALib.Data;
using MCLibsTests.Helpers;
using MCToolsCommonLib.BaseData;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// VillageInfo のテスト
    /// </summary>
    public class VillageInfoTests
    {
        private const string PlayerA = "00000001-0000-0002-0000-000300000004";
        private const string PlayerB = "00000005-0000-0006-0000-000700000008";
        private const string VillagerA = "0000000b-0000-000c-0000-000d0000000e";
        private const string VillagerB = "00000015-0000-0016-0000-001700000018";

        /// <summary>
        /// 建物が2つ（house・town_center）、住民が2人の村の NBT を作る。
        /// </summary>
        private static NbtCompound CreateVillage()
        {
            return TestMCA.CreateVillageNbt(7, "Alpha", [VillagerA, VillagerB],
                ("house", (0, 60, 0), (10, 70, 10)),
                ("town_center", (20, 62, -5), (30, 66, 5)));
        }

        // ── 既定のコンストラクタ ──────────────────────────────────────────────

        [Fact]
        public void Constructor_Default_InitializesDefaults()
        {
            var info = new VillageInfo();

            Assert.Equal(VillageInfo.NoVillageId, info.VillageId);
            Assert.Equal("", info.VillageName);
            Assert.True(info.HasRange);
            Assert.Equal(0, info.Population);
            Assert.Equal("0.00%", info.GuardRate);
            Assert.Equal(0, info.ResidentCount);
            Assert.Equal(0, info.Beds);
            Assert.Empty(info.BuildingCounts);
            Assert.Empty(info.Reputation);
            Assert.Empty(info.UnspentHearts);
            Assert.Empty(info.ResidentHearts);
            Assert.Equal(0, info.GetTotalBuildings());
        }

        // ── NBT からのコンストラクタ ──────────────────────────────────────────

        [Fact]
        public void Constructor_Nbt_ReadsIdNameResidentsAndBeds()
        {
            var village = CreateVillage();
            village.Add(new NbtInt("beds", 12));

            var info = new VillageInfo(village);

            Assert.Equal(7, info.VillageId);
            Assert.Equal("Alpha", info.VillageName);
            Assert.Equal(2, info.ResidentCount);
            Assert.Equal(12, info.Beds);
            // 人口・衛兵は村人から集計するので、ここでは 0 のまま
            Assert.Equal(0, info.Population);
            Assert.Equal(0, info.Guards);
        }

        [Fact]
        public void Constructor_Nbt_SetsRangeWithMarginAndCenter()
        {
            var info = new VillageInfo(CreateVillage());

            Assert.True(info.HasRange);
            // pos0 の最小値（0,60,-5）と pos1 の最大値（30,70,10）に、32 ブロックの余白を足す
            Assert.Equal((-32, 28, -37), (info.LeftTop.X, info.LeftTop.Y, info.LeftTop.Z));
            Assert.Equal((62, 102, 42), (info.RightBottom.X, info.RightBottom.Y, info.RightBottom.Z));
            Assert.Equal((15, 65, 2), (info.Center.X, info.Center.Y, info.Center.Z));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Constructor_Nbt_NoBuildings_HasNoRange(bool emptyList)
        {
            // 建物が無い（buildings が無い・空）ときは範囲を決められないので、範囲なしにして座標は 0 にする
            var village = TestMCA.CreateVillageNbt(1, "Alpha", []);
            if (!emptyList)
            {
                village.Remove("buildings");
            }

            var info = new VillageInfo(village);

            Assert.False(info.HasRange);
            Assert.Equal((0, 0, 0), (info.LeftTop.X, info.LeftTop.Y, info.LeftTop.Z));
            Assert.Equal((0, 0, 0), (info.RightBottom.X, info.RightBottom.Y, info.RightBottom.Z));
            Assert.Equal((0, 0, 0), (info.Center.X, info.Center.Y, info.Center.Z));
        }

        [Fact]
        public void Constructor_Nbt_NonCompoundBuildings_AreIgnored()
        {
            // buildings が compound 以外（文字列など）のリストなら、建物として数えず、範囲も作らない
            var village = TestMCA.CreateVillageNbt(1, "Alpha", []);
            village["buildings"] = new NbtList("buildings", NbtTagType.String) { new NbtString("house") };

            var info = new VillageInfo(village);

            Assert.Empty(info.BuildingCounts);
            Assert.False(info.HasRange);
            Assert.Equal((0, 0, 0), (info.Center.X, info.Center.Y, info.Center.Z));
        }

        [Fact]
        public void Constructor_Nbt_CountsBuildingsByType()
        {
            var village = TestMCA.CreateVillageNbt(1, "Alpha", [],
                ("house", (0, 0, 0), (1, 1, 1)),
                ("big_house", (0, 0, 0), (1, 1, 1)),
                ("house", (0, 0, 0), (1, 1, 1)));

            var info = new VillageInfo(village);

            Assert.Equal(new Dictionary<string, int> { ["house"] = 2, ["big_house"] = 1 }, info.BuildingCounts);
            Assert.Equal(3, info.GetTotalBuildings());
        }

        [Fact]
        public void Constructor_Nbt_ReadsBuildingTypesAndPositions()
        {
            var village = TestMCA.CreateVillageNbt(1, "Alpha", [], ("inn", (-5, 60, 7), (3, 70, 12)), ("", (20, 1, 2), (21, 3, 4)));

            var info = new VillageInfo(village);

            Assert.Equal(["inn: (-5, 60, 7) - (3, 70, 12)", $"{VillageInfo.DefaultBuildingType}: (20, 1, 2) - (21, 3, 4)"],
                info.Buildings.Select(b => $"{b.Type}: ({b.Min.X}, {b.Min.Y}, {b.Min.Z}) - ({b.Max.X}, {b.Max.Y}, {b.Max.Z})"));
            Assert.Empty(new VillageInfo().Buildings);
        }

        [Fact]
        public void Constructor_Nbt_BuildingWithoutType_CountsAsDefaultType()
        {
            var village = TestMCA.CreateVillageNbt(1, "Alpha", [], ("house", (0, 0, 0), (1, 1, 1)));
            ((NbtCompound)((NbtList)village["buildings"]!)[0]).Remove("type");

            var info = new VillageInfo(village);

            Assert.Equal(new Dictionary<string, int> { [VillageInfo.DefaultBuildingType] = 1 }, info.BuildingCounts);
        }

        [Fact]
        public void Constructor_Nbt_EmptyCompound_UsesDefaults()
        {
            // キーが無くても例外にしない
            var info = new VillageInfo(new NbtCompound());

            Assert.Equal(VillageInfo.NoVillageId, info.VillageId);
            Assert.Equal("", info.VillageName);
            Assert.Equal(0, info.ResidentCount);
            Assert.Equal(0, info.Beds);
            Assert.Empty(info.BuildingCounts);
            Assert.Empty(info.Reputation);
        }

        [Fact]
        public void Constructor_Nbt_WrongTypes_UsesDefaults()
        {
            var village = new NbtCompound
            {
                new NbtString("id", "x"),
                new NbtInt("name", 1),
                new NbtList("residentNames", NbtTagType.String),
                new NbtString("beds", "x"),
                new NbtCompound("buildings"),
                new NbtList("reputation", NbtTagType.Int),
            };

            var info = new VillageInfo(village);

            Assert.Equal(VillageInfo.NoVillageId, info.VillageId);
            Assert.Equal("", info.VillageName);
            Assert.Equal(0, info.ResidentCount);
            Assert.Equal(0, info.Beds);
            Assert.Empty(info.BuildingCounts);
            Assert.Empty(info.Reputation);
        }

        // ── 総好感度 ──────────────────────────────────────────────────────────

        [Fact]
        public void Constructor_Nbt_NoUnspentHearts_SumsReputation()
        {
            // C 形式（unspentHearts が無い）：reputation の値の合計
            var village = CreateVillage();
            village.Add(TestMCA.CreateReputationNbt(
                (PlayerA, [(VillagerA, 30), (VillagerB, -5)]),
                (PlayerB, [(VillagerA, 7)])));

            var info = new VillageInfo(village);

            Assert.Equal(25, info.GetReputation(PlayerA));
            Assert.Equal(7, info.GetReputation(PlayerB));
        }

        [Fact]
        public void Constructor_Nbt_WithUnspentHearts_AddsUnspentHearts()
        {
            // A・B 形式（unspentHearts がある）：reputation の合計 ＋ unspentHearts
            var village = CreateVillage();
            village.Add(TestMCA.CreateReputationNbt((PlayerA, [(VillagerA, 30), (VillagerB, -5)])));
            village.Add(new NbtCompound("unspentHearts") { new NbtInt(PlayerA, 4) });

            var info = new VillageInfo(village);

            Assert.Equal(29, info.GetReputation(PlayerA));
        }

        [Fact]
        public void Constructor_Nbt_UnspentHeartsOnly_IsReputation()
        {
            // reputation に載っていないプレイヤーも、unspentHearts があれば総好感度になる
            var village = CreateVillage();
            village.Add(new NbtCompound("unspentHearts") { new NbtInt(PlayerB, 9) });

            var info = new VillageInfo(village);

            Assert.Equal(9, info.GetReputation(PlayerB));
        }

        [Fact]
        public void Constructor_Nbt_ReputationWrongTypes_AreIgnored()
        {
            var village = CreateVillage();
            village.Add(new NbtCompound("reputation")
            {
                new NbtInt(PlayerA, 5),
                new NbtCompound(PlayerB) { new NbtInt(VillagerA, 3), new NbtString(VillagerB, "x") },
            });
            village.Add(new NbtCompound("unspentHearts") { new NbtString(PlayerB, "x") });

            var info = new VillageInfo(village);

            Assert.False(info.Reputation.ContainsKey(PlayerA));
            Assert.Equal(3, info.GetReputation(PlayerB));
        }

        [Fact]
        public void Constructor_Nbt_ReputationOverflow_WrapsLikeJava()
        {
            // MCA（Java）と同じく int で足すので、あふれたときは折り返す
            var village = CreateVillage();
            village.Add(TestMCA.CreateReputationNbt((PlayerA, [(VillagerA, int.MaxValue), (VillagerB, 1)])));

            var info = new VillageInfo(village);

            Assert.Equal(int.MinValue, info.GetReputation(PlayerA));
        }

        [Fact]
        public void Constructor_Nbt_UnspentHearts_ReadsNumericValuesOnly()
        {
            var village = CreateVillage();
            village.Add(new NbtCompound("unspentHearts") { new NbtInt(PlayerA, 4), new NbtString(PlayerB, "x") });

            var info = new VillageInfo(village);

            Assert.Equal(new Dictionary<string, int> { [PlayerA] = 4 }, info.UnspentHearts);

            // 住民の好感度は村人の読み込み後に決まるので、村の NBT だけでは空
            Assert.Empty(info.ResidentHearts);
        }

        [Fact]
        public void Constructor_Nbt_NoUnspentHearts_UnspentHeartsIsEmpty()
        {
            // C 形式（unspentHearts が無い）
            var info = new VillageInfo(CreateVillage());

            Assert.Empty(info.UnspentHearts);
        }

        [Fact]
        public void GetTotalHearts_SumsResidentHeartsAndUnspentHearts()
        {
            // 村の reputation（MCA が写すまで古いままのことがある）は使わない
            var village = CreateVillage();
            village.Add(TestMCA.CreateReputationNbt((PlayerA, [(VillagerA, 0)])));
            village.Add(new NbtCompound("unspentHearts") { new NbtInt(PlayerA, 4) });
            var info = new VillageInfo(village);
            info.ResidentHearts = new Dictionary<string, int> { [PlayerA] = 10, [PlayerB] = -3 };

            Assert.Equal(14, info.GetTotalHearts(PlayerA));
            Assert.Equal(-3, info.GetTotalHearts(PlayerB));
            Assert.Equal(4, info.GetReputation(PlayerA));
        }

        [Fact]
        public void GetTotalHearts_UnknownPlayer_ReturnsZero()
        {
            var info = new VillageInfo(CreateVillage());

            Assert.Equal(0, info.GetTotalHearts(PlayerA));
            Assert.Equal(0, info.GetTotalHearts(""));
        }

        [Fact]
        public void GetTotalHearts_Overflow_WrapsLikeJava()
        {
            var info = new VillageInfo
            {
                ResidentHearts = new Dictionary<string, int> { [PlayerA] = int.MaxValue },
                UnspentHearts = new Dictionary<string, int> { [PlayerA] = 1 },
            };

            Assert.Equal(int.MinValue, info.GetTotalHearts(PlayerA));
        }

        [Fact]
        public void GetReputation_UnknownPlayer_ReturnsZero()
        {
            var info = new VillageInfo(CreateVillage());

            Assert.Equal(0, info.GetReputation(PlayerA));
            Assert.Equal(0, info.GetReputation(""));
        }

        // ── 家の登録・範囲 ────────────────────────────────────────────────────

        [Fact]
        public void Constructor_ResidentHomes_SetsUuidsIgnoringCase()
        {
            NbtCompound village = CreateVillage();
            Assert.Empty(new VillageInfo(village).ResidentHomeUuids);
            village.Add(new NbtCompound("residentHomes") { new NbtLong(PlayerA, 1) });

            var info = new VillageInfo(village);

            Assert.Single(info.ResidentHomeUuids);
            Assert.Contains(PlayerA.ToUpperInvariant(), info.ResidentHomeUuids);
        }

        [Theory]
        [InlineData(0, 60, -5, true)]
        [InlineData(10, 70, 5, true)]
        [InlineData(-1, 65, 0, false)]
        [InlineData(11, 65, 0, false)]
        [InlineData(5, 59, 0, false)]
        [InlineData(5, 71, 0, false)]
        [InlineData(5, 65, -6, false)]
        [InlineData(5, 65, 6, false)]
        public void IsInRange_IncludesBothEnds(int x, int y, int z, bool expected)
        {
            var info = new VillageInfo { LeftTop = new Point3D(0, 60, -5), RightBottom = new Point3D(10, 70, 5) };

            Assert.Equal(expected, info.IsInRange(new Point3D(x, y, z)));
        }

        [Fact]
        public void IsInRange_NoRange_ReturnsFalse()
        {
            Assert.False(new VillageInfo { HasRange = false }.IsInRange(new Point3D()));
        }

        // ── そのほか ──────────────────────────────────────────────────────────

        [Fact]
        public void GetDistanceToVillageCenter_ReturnsDistanceOnXZ()
        {
            var info = new VillageInfo { Center = new Point3D(3, 100, 4) };

            Assert.Equal(5.0, info.GetDistanceToVillageCenter(new PointXZ(0, 0)), 6);
        }
    }
}
