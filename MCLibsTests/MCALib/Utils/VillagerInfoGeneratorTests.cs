using System.IO;
using MCALib.Data;
using MCALib.Utils;
using MCLibsTests.Helpers;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;
using OpenCvSharp;

namespace MCLibsTests.MCALib.Utils
{
    /// <summary>
    /// VillagerInfoGenerator のテスト
    /// </summary>
    [Collection(MCAStringsCultureCollection.Name)]
    public class VillagerInfoGeneratorTests : IDisposable
    {
        private const string WorldName = "World";

        private static readonly int[] PlayerUUID = [1, 2, 3, 4];
        private static readonly int[] ResidentUUID = [11, 12, 13, 14];
        private static readonly int[] WandererUUID = [21, 22, 23, 24];
        private static readonly int[] OutsiderUUID = [31, 32, 33, 34];

        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        private static string Player => TestMCA.ToUUIDString(PlayerUUID);

        private string GameDirectory => _temp.Combine("game");

        private string SavePath => Path.Combine(GameDirectory, "saves", WorldName);

        private string OutputBasePath => _temp.Combine("output");

        /// <summary>
        /// 同期的に進捗を記録する IProgress
        /// </summary>
        private sealed class ProgressRecorder : IProgress<ProgressInfo>
        {
            public List<ProgressInfo> Reports { get; } = new List<ProgressInfo>();

            public void Report(ProgressInfo value)
            {
                Reports.Add(value);
            }
        }

        /// <summary>
        /// テスト用のワールドを作成する。
        /// 村 Alpha（建物 0,60,0～10,70,10）に、住民（衛兵・好感度 20）と、
        /// 住民リスト外だが範囲内にいる村人（農民・好感度なし）がいる。範囲外にも村人が1人いる。
        /// </summary>
        private void CreateWorld()
        {
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID, "1.20.1");
            TestMCA.CreateVillagesDat(SavePath,
                ("Alpha", [TestMCA.ToUUIDString(ResidentUUID)], (0, 60, 0), (10, 70, 10)));

            // 住民（衛兵）は剣を持ち、インベントリにパンを入れている
            var resident = TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5), "mca:guard", (Player, 20));
            resident["HandItems"] = new fNbt.NbtList("HandItems", fNbt.NbtTagType.Compound) { TestMCA.CreateItemNbt("minecraft:iron_sword"), new fNbt.NbtCompound() };
            resident["Inventory"] = new fNbt.NbtList("Inventory", fNbt.NbtTagType.Compound) { TestMCA.CreateItemNbt("minecraft:bread", 3) };
            var wanderer = TestMCA.CreateVillagerNbt(WandererUUID, (8, 64, 8), "minecraft:farmer");
            var outsider = TestMCA.CreateVillagerNbt(OutsiderUUID, (500, 64, 500), "minecraft:farmer");
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, resident, wanderer)),
                (31, 31, 2, TestMCA.CreateEntityChunk(31, 31, outsider)));
        }

        /// <summary>
        /// テスト用のワールドを作成し、全エンティティ情報を生成した VillagerInfoGenerator を返す。
        /// </summary>
        private async Task<VillagerInfoGenerator> CreateGeneratedAsync()
        {
            CreateWorld();
            var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());
            return generator;
        }

        // ── コンストラクタ ────────────────────────────────────────────────────

        [Fact]
        public void Constructor_ValidWorld_CreatesOutputDirectories()
        {
            CreateWorld();

            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            Assert.True(generator.IsInitialized);
            Assert.True(Directory.Exists(Path.Combine(OutputBasePath, WorldName, "_region")));
        }

        [Fact]
        public void Constructor_NoMcaMod_ThrowsFileNotFoundException()
        {
            Directory.CreateDirectory(Path.Combine(GameDirectory, "mods"));
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);

            Assert.Throws<FileNotFoundException>(() => new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath));
        }

        [Fact]
        public void Constructor_NoMcaMod_CollectingFailedInstanceDoesNotCrash()
        {
            // コンストラクターが途中で例外になったインスタンス（_skinGenerator が未設定）が GC で回収されても落ちない。
            // ファイナライザーで未初期化のフィールドを参照すると、ファイナライザースレッドの例外でプロセスごと終了する
            Directory.CreateDirectory(Path.Combine(GameDirectory, "mods"));
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);

            CreateFailedInstanceAndCollect(() => new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath));
        }

        [Fact]
        public void Constructor_NoLevelDat_CollectingFailedInstanceDoesNotCrash()
        {
            // level.dat が無い（ワールド未選択など）と、住民リストなどのフィールドも未設定のまま例外になる
            TestMCA.CreateModJar(GameDirectory);

            CreateFailedInstanceAndCollect(() => new VillagerInfoGenerator(GameDirectory, "", OutputBasePath));
        }

        /// <summary>
        /// 生成に失敗するインスタンスを作り、GC でファイナライザーを実行させる。
        /// </summary>
        /// <param name="create">例外になる生成処理</param>
        private static void CreateFailedInstanceAndCollect(Func<VillagerInfoGenerator> create)
        {
            ThrowOnCreate(create);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        /// <summary>
        /// 生成処理が例外を投げることを確認する（インスタンスへの参照を残さないよう別メソッドにする）。
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void ThrowOnCreate(Func<VillagerInfoGenerator> create)
        {
            Assert.ThrowsAny<Exception>(() => create());
        }

        // ── 家系図 ────────────────────────────────────────────────────────────

        [Fact]
        public async Task StartGenerateInfoAll_ReadsFamilyTree()
        {
            CreateWorld();
            TestMCA.CreateFamilyTreeDat(SavePath,
                TestMCA.CreateFamilyTreeMemberNbt(ResidentUUID, "Resident", 1, spouse: WandererUUID, marriageState: 3),
                TestMCA.CreateFamilyTreeMemberNbt(WandererUUID, "Wanderer", 2, spouse: ResidentUUID, marriageState: 3));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            Assert.Equal(0, generator.FamilyTree.Count);
            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(2, generator.FamilyTree.Count);
            Assert.False(generator.IsFamilyTreeReadFailed);
            Assert.Equal("Wanderer", generator.FamilyTree.GetSpouse(TestMCA.ToUUIDString(ResidentUUID))?.Name);
        }

        [Fact]
        public async Task StartGenerateInfoAll_NoFamilyTree_IsEmpty()
        {
            using VillagerInfoGenerator generator = await CreateGeneratedAsync();

            Assert.Equal(0, generator.FamilyTree.Count);
            Assert.False(generator.IsFamilyTreeReadFailed);
        }

        [Fact]
        public async Task StartGenerateInfoAll_BrokenFamilyTree_IsEmptyAndLoadsVillagers()
        {
            // 家系図が読めなくても、村・村人の読み込みは止めない
            CreateWorld();
            File.WriteAllBytes(Path.Combine(SavePath, "data", "MCA-FamilyTree.dat"), [0x1F, 0x8B, 0x08, 0x00]);
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(0, generator.FamilyTree.Count);
            Assert.True(generator.IsFamilyTreeReadFailed);
            Assert.Equal(3, generator.VillagerList.Count);
        }

        [Fact]
        public async Task StartGenerateInfoAll_FamilyTreeCannotBeOpened_IsReadFailed()
        {
            // 家系図はあるのに開けない（ほかのプロセスが開いている）ときは、「無い」ではなく「読めなかった」にする
            CreateWorld();
            TestMCA.CreateFamilyTreeDat(SavePath, TestMCA.CreateFamilyTreeMemberNbt(ResidentUUID, "Resident"));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            using (new FileStream(Path.Combine(SavePath, "data", "MCA-FamilyTree.dat"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                await generator.StartGenerateInfoAll(new ProgressRecorder());
            }

            Assert.Equal(0, generator.FamilyTree.Count);
            Assert.True(generator.IsFamilyTreeReadFailed);
            Assert.Equal(3, generator.VillagerList.Count);
        }

        [Fact]
        public async Task StartGenerateInfoAll_FamilyTreeRemoved_IsEmptyOnReload()
        {
            // 読み直したときは、前の家系図を残さない
            CreateWorld();
            TestMCA.CreateFamilyTreeDat(SavePath, TestMCA.CreateFamilyTreeMemberNbt(ResidentUUID, "Resident"));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());
            File.Delete(Path.Combine(SavePath, "data", "MCA-FamilyTree.dat"));

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(0, generator.FamilyTree.Count);
        }

        [Fact]
        public async Task StartGenerateInfoAll_ReadsTombstones()
        {
            CreateWorld();
            TestMCA.CreateGraveyard(SavePath, ((3, 64, 4), OutsiderUUID, "Outsider"), ((5, 64, 4), null, ""));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            Assert.Empty(generator.Tombstones);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(["Outsider", ""], generator.Tombstones.Select(tombstone => tombstone.Name));
            Assert.False(generator.IsGraveyardReadFailed);

            // 読み直して無くなっていれば、前の墓石を残さない
            File.Delete(Path.Combine(SavePath, "data", TombstoneReader.FileName));
            await generator.StartGenerateInfoAll(new ProgressRecorder());
            Assert.Empty(generator.Tombstones);
            Assert.False(generator.IsGraveyardReadFailed);
        }

        [Fact]
        public async Task StartGenerateInfoAll_BrokenGraveyard_IsReadFailedAndLoadsVillagers()
        {
            CreateWorld();
            File.WriteAllBytes(Path.Combine(SavePath, "data", TombstoneReader.FileName), [0x1F, 0x8B, 0x08, 0x00]);
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Empty(generator.Tombstones);
            Assert.True(generator.IsGraveyardReadFailed);
            Assert.Equal(3, generator.VillagerList.Count);
        }

        // ── FindVillager / FindListingVillage ─────────────────────────────────

        [Fact]
        public async Task FindVillager_FindsByUuidIgnoringCase()
        {
            using VillagerInfoGenerator generator = await CreateGeneratedAsync();
            string resident = TestMCA.ToUUIDString(ResidentUUID);

            Assert.Same(generator.VillagerList.Single(v => v.UUID == resident), generator.FindVillager(resident));
            Assert.Same(generator.FindVillager(resident), generator.FindVillager(resident.ToUpperInvariant()));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("00000063-0000-0063-0000-006300000063")]
        public async Task FindVillager_Unknown_ReturnsNull(string? uuid)
        {
            using VillagerInfoGenerator generator = await CreateGeneratedAsync();

            Assert.Null(generator.FindVillager(uuid));
        }

        [Fact]
        public void FindVillager_BeforeLoad_ReturnsNull()
        {
            using var generator = new VillagerInfoGenerator();

            Assert.Null(generator.FindVillager(TestMCA.ToUUIDString(ResidentUUID)));
        }

        [Fact]
        public async Task FindListingVillage_ReturnsVillageOfVillagerList()
        {
            // 住民は住民リストの村、住民でない村人は範囲内の村。どちらでもなければ null（SelectVillagers と同じ）
            using VillagerInfoGenerator generator = await CreateGeneratedAsync();
            VillageInfo alpha = generator.VillageList.Single();

            foreach (int[] uuid in new[] { ResidentUUID, WandererUUID, OutsiderUUID })
            {
                MCAVillagerInfo villager = generator.FindVillager(TestMCA.ToUUIDString(uuid))!;
                VillageInfo? listing = generator.FindListingVillage(villager);
                Assert.Equal(generator.SelectVillagers(alpha).Contains(villager), ReferenceEquals(listing, alpha));
            }

            Assert.Null(generator.FindListingVillage(generator.FindVillager(TestMCA.ToUUIDString(OutsiderUUID))!));
        }

        [Fact]
        public async Task FindListingVillage_ResidentOutsideRange_ReturnsHomeVillage()
        {
            // 住民リストに登録されていれば、範囲外にいても住んでいる村
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID, "1.20.1");
            TestMCA.CreateVillagesDat(SavePath,
                ("Alpha", [], (0, 60, 0), (10, 70, 10)),
                ("Beta", [TestMCA.ToUUIDString(ResidentUUID)], (1000, 60, 1000), (1010, 70, 1010)));
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5)))));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());

            VillageInfo? listing = generator.FindListingVillage(generator.FindVillager(TestMCA.ToUUIDString(ResidentUUID))!);

            Assert.Equal("Beta", listing?.VillageName);
        }

        // ── FindResidentVillage / HasHome ─────────────────────────────────────

        [Fact]
        public async Task FindResidentVillage_ReturnsOnlyRegisteredVillage()
        {
            // 住民リストに無い村人は、範囲内にいても null
            using VillagerInfoGenerator generator = await CreateGeneratedAsync();

            Assert.Same(generator.VillageList.Single(), generator.FindResidentVillage(generator.FindVillager(TestMCA.ToUUIDString(ResidentUUID))!));
            Assert.Null(generator.FindResidentVillage(generator.FindVillager(TestMCA.ToUUIDString(WandererUUID))!));
            Assert.Null(generator.FindResidentVillage(generator.FindVillager(TestMCA.ToUUIDString(OutsiderUUID))!));
        }

        [Fact]
        public async Task HasHome_MemoryOrVillageRegistration_ReturnsTrue()
        {
            using VillagerInfoGenerator generator = await CreateGeneratedAsync();
            MCAVillagerInfo resident = generator.FindVillager(TestMCA.ToUUIDString(ResidentUUID))!;
            MCAVillagerInfo wanderer = generator.FindVillager(TestMCA.ToUUIDString(WandererUUID))!;
            resident.HomePosition = null;
            wanderer.HomePosition = null;
            Assert.False(generator.HasHome(resident));

            generator.VillageList.Single().ResidentHomeUuids.Add(resident.UUID);
            wanderer.HomePosition = new VillagerMemoryPosition(1, 64, 2, "minecraft:overworld");

            Assert.True(generator.HasHome(resident));
            Assert.True(generator.HasHome(wanderer));
            wanderer.HomePosition = null;
            Assert.False(generator.HasHome(wanderer));
        }

        // ── GetEntitiesFileList / GetEntitiesFileCount ────────────────────────

        [Fact]
        public void GetEntitiesFileCount_ReturnsMcaFileCount()
        {
            CreateWorld();
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            Assert.Equal(1, generator.GetEntitiesFileCount());
            Assert.EndsWith("r.0.0.mca", Assert.Single(generator.GetEntitiesFileList()));
        }

        // ── StartGenerateInfoAll ──────────────────────────────────────────────

        [Fact]
        public async Task StartGenerateInfoAll_FirstRun_RegistersEachVillagerOnce()
        {
            using var generator = await CreateGeneratedAsync();

            Assert.Equal(3, generator.VillagerList.Count);
            Assert.Equal(3, generator.VillagerList.Select(v => v.UUID).Distinct().Count());
        }

        [Fact]
        public async Task StartGenerateInfoAll_SecondRunWithoutChange_RegistersEachVillagerOnce()
        {
            using var generator = await CreateGeneratedAsync();

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(3, generator.VillagerList.Count);
            Assert.Equal(3, generator.VillagerList.Select(v => v.UUID).Distinct().Count());
        }

        [Fact]
        public async Task StartGenerateInfoAll_CountsPopulationAndGuards()
        {
            using var generator = await CreateGeneratedAsync();

            var village = Assert.Single(generator.VillageList);
            Assert.Equal("Alpha", village.VillageName);
            Assert.Equal(2, village.Population);
            Assert.Equal(1, village.Guards);
            Assert.Equal(0.5F.ToString("P"), village.GuardRate);
        }

        [Fact]
        public async Task StartGenerateInfoAll_SumsResidentHearts()
        {
            // 住民（好感度 20）だけを数える。住民リスト外の村人は好感度が無い
            using var generator = await CreateGeneratedAsync();

            var village = Assert.Single(generator.VillageList);
            Assert.Equal(new Dictionary<string, int> { [Player] = 20 }, village.ResidentHearts);
            Assert.Equal(20, village.GetTotalHearts(Player));

            // 村の reputation が無いので、MCA の村の画面と同じ計算では 0
            Assert.Equal(0, village.GetReputation(Player));
        }

        [Fact]
        public async Task StartGenerateInfoAll_ResidentHearts_CountsOnlyResidentsOfEachVillage()
        {
            // Alpha の住民2人（5・5）と Beta の住民（7）。Alpha の範囲内にいる住民リスト外の村人（9）は数えない。
            // 村の reputation は古いまま（Alpha は 0）で、Alpha には配り切れていない好感度 3 がある
            int[] secondUUID = [41, 42, 43, 44];
            int[] betaUUID = [51, 52, 53, 54];
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            var alpha = TestMCA.CreateVillageNbt(1, "Alpha", [TestMCA.ToUUIDString(ResidentUUID), TestMCA.ToUUIDString(secondUUID)], ("house", (0, 60, 0), (10, 70, 10)));
            alpha.Add(TestMCA.CreateReputationNbt((Player, [(TestMCA.ToUUIDString(ResidentUUID), 0)])));
            alpha.Add(new fNbt.NbtCompound("unspentHearts") { new fNbt.NbtInt(Player, 3) });
            var beta = TestMCA.CreateVillageNbt(2, "Beta", [TestMCA.ToUUIDString(betaUUID)], ("house", (1000, 60, 1000), (1010, 70, 1010)));
            TestMCA.CreateVillagesDat(SavePath, alpha, beta);
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0,
                    TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5), "minecraft:farmer", (Player, 5)),
                    TestMCA.CreateVillagerNbt(secondUUID, (6, 64, 6), "minecraft:farmer", (Player, 5)),
                    TestMCA.CreateVillagerNbt(WandererUUID, (8, 64, 8), "minecraft:farmer", (Player, 9)))),
                (31, 31, 2, TestMCA.CreateEntityChunk(31, 31,
                    TestMCA.CreateVillagerNbt(betaUUID, (1005, 64, 1005), "minecraft:farmer", (Player, 7)))));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            VillageInfo alphaInfo = generator.FindVillage("Alpha")!;
            Assert.Equal(10, alphaInfo.ResidentHearts[Player]);
            Assert.Equal(13, alphaInfo.GetTotalHearts(Player));
            Assert.Equal(3, alphaInfo.GetReputation(Player));
            Assert.Equal(7, generator.FindVillage("Beta")!.GetTotalHearts(Player));
        }

        [Fact]
        public async Task StartGenerateInfoAll_SetsVillageRangeWithMargin()
        {
            using var generator = await CreateGeneratedAsync();

            var village = Assert.Single(generator.VillageList);
            Assert.Equal(new Point3D(-32, 28, -32).ToString(), village.LeftTop.ToString());
            Assert.Equal(new Point3D(42, 102, 42).ToString(), village.RightBottom.ToString());
        }

        [Fact]
        public async Task StartGenerateInfoAll_SetsResidenceVillageName()
        {
            using var generator = await CreateGeneratedAsync();

            var resident = generator.VillagerList.Single(v => v.UUID == TestMCA.ToUUIDString(ResidentUUID));
            var wanderer = generator.VillagerList.Single(v => v.UUID == TestMCA.ToUUIDString(WandererUUID));
            Assert.Equal("Alpha", resident.ResidenceVillageName);
            Assert.Equal("-", wanderer.ResidenceVillageName);
        }

        /// <summary>
        /// 村 Alpha（ID 5、ベッド 4、house 2・inn 1）に住民が1人いるワールドを作成する。
        /// プレイヤーの reputation は 20 と 3、unspentHearts（A・B 形式）は 7。
        /// </summary>
        private void CreateWorldWithVillageItems()
        {
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            var village = TestMCA.CreateVillageNbt(5, "Alpha", [TestMCA.ToUUIDString(ResidentUUID)],
                ("house", (0, 60, 0), (10, 70, 10)),
                ("house", (2, 60, 2), (4, 64, 4)),
                ("inn", (6, 60, 6), (8, 64, 8)));
            village.Add(new fNbt.NbtInt("beds", 4));
            village.Add(TestMCA.CreateReputationNbt((Player, [(TestMCA.ToUUIDString(ResidentUUID), 20), (TestMCA.ToUUIDString(WandererUUID), 3)])));
            village.Add(new fNbt.NbtCompound("unspentHearts") { new fNbt.NbtInt(Player, 7) });
            TestMCA.CreateVillagesDat(SavePath, village);
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5), "mca:guard", (Player, 20)))));
        }

        [Fact]
        public async Task StartGenerateInfoAll_ReadsVillageItems()
        {
            CreateWorldWithVillageItems();
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            var village = Assert.Single(generator.VillageList);
            Assert.Equal(5, village.VillageId);
            Assert.Equal(1, village.ResidentCount);
            Assert.Equal(4, village.Beds);
            Assert.Equal(new Dictionary<string, int> { ["house"] = 2, ["inn"] = 1 }, village.BuildingCounts);
            Assert.Equal(30, village.GetReputation(Player));
            Assert.Equal(1, village.Population);
        }

        [Fact]
        public async Task StartGenerateInfoAll_VillageWithoutKeys_ReadsOtherVillages()
        {
            // キーが欠けた村があっても例外にせず、ほかの村も読む
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath,
                new fNbt.NbtCompound(),
                TestMCA.CreateVillageNbt(2, "Alpha", [TestMCA.ToUUIDString(ResidentUUID)], ("house", (0, 60, 0), (10, 70, 10))));
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5)))));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(2, generator.VillageList.Count);
            var alpha = generator.FindVillage("Alpha")!;
            Assert.Equal(2, alpha.VillageId);
            Assert.Equal(1, alpha.Population);
            var unnamed = generator.FindVillage("")!;
            Assert.Equal(VillageInfo.NoVillageId, unnamed.VillageId);
            Assert.Empty(unnamed.BuildingCounts);
            Assert.False(unnamed.HasRange);
        }

        /// <summary>
        /// 村 Alpha（建物 0,60,0～10,70,10）と、建物が無い村 Empty があるワールドを作成し、読み込む。
        /// どの村にも属さない村人が (0, 0, 0)（範囲が無い村の座標）にいる。
        /// </summary>
        private async Task<VillagerInfoGenerator> CreateGeneratedWithRangelessVillageAsync()
        {
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath,
                TestMCA.CreateVillageNbt(1, "Alpha", [TestMCA.ToUUIDString(ResidentUUID)], ("house", (0, 60, 0), (10, 70, 10))),
                TestMCA.CreateVillageNbt(2, "Empty", []));
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0,
                    TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5)),
                    TestMCA.CreateVillagerNbt(WandererUUID, (0, 0, 0), "minecraft:farmer"))));
            var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());
            return generator;
        }

        /// <summary>
        /// 村 ID 1（建物 0,60,0～10,70,10）と村 ID 2（建物 1000,60,1000～1010,70,1010）に、住民が1人ずつ（衛兵）いるワールドを作成する。
        /// </summary>
        /// <param name="name1">村 ID 1 の名前（null なら name キーを消す）</param>
        /// <param name="name2">村 ID 2 の名前（null なら name キーを消す）</param>
        private void CreateWorldWithTwoVillages(string? name1, string? name2)
        {
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            var village1 = TestMCA.CreateVillageNbt(1, name1 ?? "", [TestMCA.ToUUIDString(ResidentUUID)], ("house", (0, 60, 0), (10, 70, 10)));
            var village2 = TestMCA.CreateVillageNbt(2, name2 ?? "", [TestMCA.ToUUIDString(WandererUUID)], ("house", (1000, 60, 1000), (1010, 70, 1010)));
            if (name1 == null)
            {
                village1.Remove("name");
            }

            if (name2 == null)
            {
                village2.Remove("name");
            }

            TestMCA.CreateVillagesDat(SavePath, village1, village2);
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0,
                    TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5)),
                    TestMCA.CreateVillagerNbt(WandererUUID, (1005, 64, 1005)))));
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("Alpha", "Alpha")]
        public async Task SelectVillagers_SameOrMissingNames_SelectsResidentsOfEachVillage(string? name1, string? name2)
        {
            // 名前が無い・同じ村が2つあっても、住民はそれぞれの村だけに数える
            CreateWorldWithTwoVillages(name1, name2);
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            var village1 = generator.VillageList.Single(v => v.VillageId == 1);
            var village2 = generator.VillageList.Single(v => v.VillageId == 2);
            Assert.Equal(TestMCA.ToUUIDString(ResidentUUID), Assert.Single(generator.SelectVillagers(village1)).UUID);
            Assert.Equal(TestMCA.ToUUIDString(WandererUUID), Assert.Single(generator.SelectVillagers(village2)).UUID);
            Assert.Equal((1, 1), (village1.Population, village1.Guards));
            Assert.Equal((1, 1), (village2.Population, village2.Guards));
        }

        [Fact]
        public async Task StartGenerateInfoAll_ResidentOfTwoVillages_BelongsToFirstVillage()
        {
            // 同じ村人が2つの村の住民になっていても例外にせず、先に読んだ村の住民にする
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath,
                TestMCA.CreateVillageNbt(1, "Alpha", [TestMCA.ToUUIDString(ResidentUUID)], ("house", (0, 60, 0), (10, 70, 10))),
                TestMCA.CreateVillageNbt(2, "Beta", [TestMCA.ToUUIDString(ResidentUUID)], ("house", (1000, 60, 1000), (1010, 70, 1010))));
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5)))));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal("Alpha", Assert.Single(generator.VillagerList).ResidenceVillageName);
            Assert.Equal(1, generator.FindVillage("Alpha")!.Population);
            Assert.Equal(0, generator.FindVillage("Beta")!.Population);
        }

        [Fact]
        public async Task StartGenerateInfoAll_CurrentCache_UsesCurrentResidentList()
        {
            // エンティティのキャッシュを使うときも、住んでいる村は今の mca_villages.dat で決める
            CreateWorld();
            using (var first = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath))
            {
                await first.StartGenerateInfoAll(new ProgressRecorder());
            }

            TestMCA.CreateVillagesDat(SavePath,
                ("Alpha", [TestMCA.ToUUIDString(WandererUUID)], (0, 60, 0), (10, 70, 10)));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            var resident = generator.VillagerList.Single(v => v.UUID == TestMCA.ToUUIDString(ResidentUUID));
            var wanderer = generator.VillagerList.Single(v => v.UUID == TestMCA.ToUUIDString(WandererUUID));
            Assert.Equal("-", resident.ResidenceVillageName);
            Assert.Equal("Alpha", wanderer.ResidenceVillageName);
        }

        [Fact]
        public async Task FindVillageForTargetRange_VillageWithoutBuildings_IsExcluded()
        {
            using var generator = await CreateGeneratedWithRangelessVillageAsync();

            // どこを検索しても、範囲が無い村は見つからない
            var nearOrigin = generator.FindVillageForTargetRange(new PointRange(0, 0, 100));
            var farAway = generator.FindVillageForTargetRange(new PointRange(100000, 100000, 10));

            Assert.Equal("Alpha", Assert.Single(nearOrigin).VillageName);
            Assert.Empty(farAway);
        }

        [Fact]
        public async Task SelectVillagers_VillageWithoutBuildings_ReturnsOnlyResidents()
        {
            using var generator = await CreateGeneratedWithRangelessVillageAsync();

            // 範囲が無い村では、座標で村人を選ばない（住民リストの村人だけ）
            var empty = generator.SelectVillagers(generator.FindVillage("Empty"));

            Assert.Empty(empty);
            Assert.Equal(0, generator.FindVillage("Empty")!.Population);
        }

        [Fact]
        public async Task StartGenerateInfoAll_VillagesDatWithoutVillages_HasNoVillages()
        {
            // data.villages が無いときは村なしとして読む
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            string dataPath = Path.Combine(SavePath, "data");
            Directory.CreateDirectory(dataPath);
            new fNbt.NbtFile(new fNbt.NbtCompound("") { new fNbt.NbtCompound("data") })
                .SaveToFile(Path.Combine(dataPath, "mca_villages.dat"), fNbt.NbtCompression.GZip);
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5)))));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Empty(generator.VillageList);
            Assert.Single(generator.VillagerList);
        }

        [Fact]
        public async Task StartGenerateInfoAll_WritesIntermediateFiles()
        {
            using var generator = await CreateGeneratedAsync();

            string outputPath = Path.Combine(OutputBasePath, WorldName);
            Assert.True(File.Exists(Path.Combine(outputPath, "entities_list.json")));
            Assert.True(File.Exists(Path.Combine(outputPath, "_region", "region_0_0.json")));
        }

        [Fact]
        public async Task StartGenerateInfoAll_ReportsCompletion()
        {
            CreateWorld();
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            var progress = new ProgressRecorder();

            await generator.StartGenerateInfoAll(progress);

            Assert.Equal(100, progress.Reports.Last().ProgressValue);
        }

        [Theory]
        [InlineData(null, "チャンクを確認中... 1 / 1", "処理が完了しました。")]
        [InlineData("en", "Checking chunks... 1 / 1", "Completed.")]
        public async Task StartGenerateInfoAll_ReportsTextInCulture(string? culture, string checkPrefix, string completed)
        {
            CreateWorld();
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            var progress = new ProgressRecorder();
            using var scope = new MCAStringsCultureScope(culture);

            await generator.StartGenerateInfoAll(progress);

            Assert.StartsWith(checkPrefix, progress.Reports.First().ProgressText);
            Assert.Equal(completed, progress.Reports.Last().ProgressText);
        }

        [Fact]
        public async Task StartGenerateInfoAll_English_CountsGuardsByProfessionId()
        {
            // 職業の表示名が英語になっても、衛兵の集計は変わらない
            using var scope = new MCAStringsCultureScope("en");

            using var generator = await CreateGeneratedAsync();

            var village = Assert.Single(generator.VillageList);
            Assert.Equal(2, village.Population);
            Assert.Equal(1, village.Guards);
        }

        [Fact]
        public async Task StartGenerateInfoAll_Outlaw_IsNotCountedAsPopulation()
        {
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath,
                ("Alpha", [TestMCA.ToUUIDString(ResidentUUID), TestMCA.ToUUIDString(WandererUUID)], (0, 60, 0), (10, 70, 10)));
            var archer = TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5), "mca:archer");
            var outlaw = TestMCA.CreateVillagerNbt(WandererUUID, (8, 64, 8), "mca:outlaw");
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, archer, outlaw)));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            var village = Assert.Single(generator.VillageList);
            Assert.Equal(1, village.Population);
            Assert.Equal(1, village.Guards);
        }

        [Fact]
        public async Task StartGenerateInfoAll_WritesCacheInfo()
        {
            using var generator = await CreateGeneratedAsync();

            var cacheInfo = CommonLib.ReadJson<CacheInfo>(Path.Combine(OutputBasePath, WorldName, "cache_info.json"));
            Assert.Equal(VillagerInfoGenerator.CacheSchemaVersion, cacheInfo.SchemaVersion);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task StartGenerateInfoAll_OldCache_RegeneratesFromEntities(bool writeOldVersion)
        {
            // 職業 ID を保存していなかった頃のキャッシュ（cache_info.json が無い、または古い版）は使わずに読み直す
            using var generator = await CreateGeneratedAsync();
            string outputPath = Path.Combine(OutputBasePath, WorldName);
            string cacheInfoPath = Path.Combine(outputPath, "cache_info.json");
            File.Delete(cacheInfoPath);
            if (writeOldVersion)
            {
                CommonLib.WriteJson(cacheInfoPath, new CacheInfo { SchemaVersion = VillagerInfoGenerator.CacheSchemaVersion - 1 });
            }

            string regionCachePath = Path.Combine(outputPath, "_region", "region_0_0.json");
            File.WriteAllText(regionCachePath, """[ { "UUID": "old", "Name": "Old", "Profession": "衛兵" } ]""");
            File.WriteAllText(Path.Combine(outputPath, "_region", "region_9_9.json"), "[]");

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(3, generator.VillagerList.Count);
            Assert.DoesNotContain(generator.VillagerList, v => v.UUID == "old");
            var resident = generator.VillagerList.Single(v => v.UUID == TestMCA.ToUUIDString(ResidentUUID));
            Assert.Equal("mca:guard", resident.ProfessionId);
            Assert.False(File.Exists(Path.Combine(outputPath, "_region", "region_9_9.json")));
            Assert.Equal(VillagerInfoGenerator.CacheSchemaVersion, CommonLib.ReadJson<CacheInfo>(cacheInfoPath).SchemaVersion);
        }

        [Fact]
        public async Task StartGenerateInfoAll_CurrentCache_ReusesRegionCache()
        {
            // 形式が今のキャッシュは、エンティティのファイルが変わっていなければそのまま使う
            using var generator = await CreateGeneratedAsync();
            string regionCachePath = Path.Combine(OutputBasePath, WorldName, "_region", "region_0_0.json");
            File.WriteAllText(regionCachePath, """[ { "UUID": "cached", "Name": "Cached", "ProfessionId": "mca:guard" } ]""");

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal("cached", Assert.Single(generator.VillagerList).UUID);
        }

        [Fact]
        public async Task StartGenerateInfoAll_CurrentCache_KeepsNewItems()
        {
            // 2 回目（キャッシュから読む）でも、追加した項目が失われない
            using var generator = await CreateGeneratedAsync();

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            var resident = generator.VillagerList.Single(v => v.UUID == TestMCA.ToUUIDString(ResidentUUID));
            Assert.Equal(McaDataFormat.Legacy, resident.DataFormat);
            Assert.Equal(TestMCA.PersonalityId, resident.PersonalityId);
            Assert.Equal(TestMCA.LegacyPersonalityName, resident.PersonalitySourceName);
            Assert.Equal(TestMCA.HairTexture, resident.Appearance.Hair);
            Assert.Equal("minecraft:iron_sword", resident.Equipment.MainHand?.Id);
            Assert.Equal(("minecraft:bread", 3), (Assert.Single(resident.Inventory).Id, resident.Inventory[0].Count));
        }

        [Fact]
        public async Task StartGenerateInfoAll_ReadsEquipmentAndInventory()
        {
            using var generator = await CreateGeneratedAsync();

            var resident = generator.VillagerList.Single(v => v.UUID == TestMCA.ToUUIDString(ResidentUUID));
            Assert.Equal("minecraft:iron_sword", resident.Equipment.MainHand?.Id);
            Assert.Equal("minecraft:bread", Assert.Single(resident.Inventory).Id);
            Assert.Empty(resident.ItemInfo);
        }

        [Fact]
        public void Constructor_ReadsMinecraftVersion()
        {
            CreateWorld();

            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            Assert.Equal("1.20.1", generator.MinecraftVersion);
        }

        [Fact]
        public void Constructor_NoVersionInLevelDat_MinecraftVersionIsEmpty()
        {
            CreateWorld();
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);

            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            Assert.Equal("", generator.MinecraftVersion);
        }

        [Fact]
        public void Constructor_Default_MinecraftVersionIsEmpty()
        {
            using var generator = new VillagerInfoGenerator();

            Assert.Equal("", generator.MinecraftVersion);
        }

        /// <summary>
        /// 住民（衛兵）と、読み取りに失敗する村人（座標が無い）がいるワールドを作成する。
        /// </summary>
        private void CreateWorldWithBrokenVillager()
        {
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath,
                ("Alpha", [TestMCA.ToUUIDString(ResidentUUID)], (0, 60, 0), (10, 70, 10)));

            var resident = TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5), "mca:guard");
            var broken = TestMCA.CreateVillagerNbt(WandererUUID, (8, 64, 8), "minecraft:farmer");
            broken.Remove("Pos");
            var outsider = TestMCA.CreateVillagerNbt(OutsiderUUID, (500, 64, 500), "minecraft:farmer");
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, resident, broken)),
                (31, 31, 2, TestMCA.CreateEntityChunk(31, 31, outsider)));
        }

        [Fact]
        public async Task StartGenerateInfoAll_BrokenVillager_SkipsItAndReadsOthers()
        {
            // 1 人の読み取りに失敗しても、読み込み全体は止めず、その村人だけを読み飛ばして数える
            CreateWorldWithBrokenVillager();
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            var progress = new ProgressRecorder();

            await generator.StartGenerateInfoAll(progress);

            Assert.Equal(1, generator.SkippedVillagerCount);
            Assert.Equal(2, generator.VillagerList.Count);
            Assert.DoesNotContain(generator.VillagerList, v => v.UUID == TestMCA.ToUUIDString(WandererUUID));
            Assert.Equal(1, Assert.Single(generator.VillageList).Population);
            Assert.Equal(100, progress.Reports.Last().ProgressValue);
        }

        [Fact]
        public async Task StartGenerateInfoAll_BrokenVillager_RereadsFileAndCountsAgain()
        {
            // 読み飛ばした村人がいたファイルは更新日時を記録しないので、次の読み込みでも読み直して数える
            CreateWorldWithBrokenVillager();
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(1, generator.SkippedVillagerCount);
            Assert.Equal(2, generator.VillagerList.Count);
            var entitiesList = CommonLib.ReadJson<Dictionary<string, string>>(Path.Combine(OutputBasePath, WorldName, "entities_list.json"));
            Assert.False(entitiesList.ContainsKey("r.0.0.mca"));
        }

        [Fact]
        public async Task StartGenerateInfoAll_NoBrokenVillager_SkippedCountIsZero()
        {
            using var generator = await CreateGeneratedAsync();

            Assert.Equal(0, generator.SkippedVillagerCount);
        }

        [Fact]
        public async Task StartGenerateInfoAll_MixedFormats_ReadsAllVillagers()
        {
            // 1 つのワールドに A 形式と C 形式の村人が混ざっていても、どちらも読める
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath,
                ("Alpha", [TestMCA.ToUUIDString(ResidentUUID), TestMCA.ToUUIDString(WandererUUID)], (0, 60, 0), (10, 70, 10)));
            var legacy = TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5), "mca:guard", (Player, 20));
            var v1 = TestMCA.CreateV1VillagerNbt(WandererUUID, (8, 64, 8), "minecraft:farmer", (Player, 30));
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, legacy, v1)));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(0, generator.SkippedVillagerCount);
            var resident = generator.VillagerList.Single(v => v.UUID == TestMCA.ToUUIDString(ResidentUUID));
            var wanderer = generator.VillagerList.Single(v => v.UUID == TestMCA.ToUUIDString(WandererUUID));
            Assert.Equal(McaDataFormat.Legacy, resident.DataFormat);
            Assert.Equal(McaDataFormat.V1, wanderer.DataFormat);
            Assert.Equal(20, resident.GetHearts(Player));
            Assert.Equal(30, wanderer.GetHearts(Player));
            var village = Assert.Single(generator.VillageList);
            Assert.Equal(2, village.Population);
            Assert.Equal(1, village.Guards);
        }

        [Fact]
        public async Task StartGenerateInfoAll_V1VillagerOnBoat_ReadsPassenger()
        {
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath, ("Alpha", [], (0, 60, 0), (10, 70, 10)));
            var passenger = TestMCA.CreateV1VillagerNbt(ResidentUUID, (5, 64, 5));
            var boat = new fNbt.NbtCompound
            {
                new fNbt.NbtString("id", "minecraft:boat"),
                new fNbt.NbtList("Passengers", fNbt.NbtTagType.Compound) { passenger },
            };
            var emptyBoat = new fNbt.NbtCompound { new fNbt.NbtString("id", "minecraft:boat") };
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, boat, emptyBoat)));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(TestMCA.ToUUIDString(ResidentUUID), Assert.Single(generator.VillagerList).UUID);
        }

        [Fact]
        public async Task StartGenerateInfoAll_VillagerWithoutUUID_SkipsAndCountsIt()
        {
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath, ("Alpha", [], (0, 60, 0), (10, 70, 10)));
            var resident = TestMCA.CreateV1VillagerNbt(ResidentUUID, (5, 64, 5));
            var noUuid1 = TestMCA.CreateV1VillagerNbt(WandererUUID, (6, 64, 6));
            noUuid1.Remove("UUID");
            var noUuid2 = TestMCA.CreateV1VillagerNbt(OutsiderUUID, (7, 64, 7));
            noUuid2.Remove("UUID");
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, resident, noUuid1, noUuid2)));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(2, generator.SkippedVillagerCount);
            Assert.Equal(TestMCA.ToUUIDString(ResidentUUID), Assert.Single(generator.VillagerList).UUID);
        }

        [Fact]
        public async Task StartGenerateInfoAll_NonFiniteValues_SavesCacheAndReadsVillager()
        {
            // NaN・無限大の遺伝子や感染進行度があっても、中間キャッシュの保存で読み込み全体が止まらない
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath, ("Alpha", [], (0, 60, 0), (10, 70, 10)));
            var villager = TestMCA.CreateV1VillagerNbt(ResidentUUID, (5, 64, 5));
            villager["GeneSkin"] = new fNbt.NbtFloat("GeneSkin", float.NaN);
            villager["InfectionProgress"] = new fNbt.NbtFloat("InfectionProgress", float.PositiveInfinity);
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, villager)));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            Assert.Equal(0, generator.SkippedVillagerCount);
            var info = Assert.Single(generator.VillagerList);
            Assert.Equal(VillagerAppearance.DefaultGeneValue, info.Appearance.GetGene(VillagerAppearance.GeneSkin));
            Assert.Equal(0.0F, info.InfectionProgress);
            var entitiesList = CommonLib.ReadJson<Dictionary<string, string>>(Path.Combine(OutputBasePath, WorldName, "entities_list.json"));
            Assert.True(entitiesList.ContainsKey("r.0.0.mca"));
        }

        [Fact]
        public async Task StartGenerateInfoAll_ChunkWithoutPosition_ComputesWorldChunkPos()
        {
            // Position が無いチャンクは、リージョン座標 (1, 2) とリージョン内のチャンク座標 (3, 4) から (35, 68) を求める
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath, ("Alpha", [], (0, 60, 0), (10, 70, 10)));
            var villager = TestMCA.CreateV1VillagerNbt(ResidentUUID, ((35 * 16) + 1, 64, (68 * 16) + 1));
            var chunk = TestMCA.CreateEntityChunk(0, 0, villager);
            chunk.Remove("Position");
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.1.2.mca"), (3, 4, 2, chunk));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);

            await generator.StartGenerateInfoAll(new ProgressRecorder());

            var info = Assert.Single(generator.VillagerList);
            Assert.Equal((1, 2), (info.RegionPos.X, info.RegionPos.Z));
            Assert.Equal((3, 4), (info.ChunkPos.X, info.ChunkPos.Z));
            Assert.Equal((35, 68), (info.WorldChunkPos.X, info.WorldChunkPos.Z));
        }

        // ── FindVillage / FindVillageForTargetRange ───────────────────────────

        [Fact]
        public async Task FindVillage_ExistingName_ReturnsVillage()
        {
            using var generator = await CreateGeneratedAsync();

            Assert.Equal("Alpha", generator.FindVillage("Alpha")?.VillageName);
            Assert.Null(generator.FindVillage("None"));
        }

        [Fact]
        public async Task FindVillageForTargetRange_CornerInRange_ReturnsVillage()
        {
            using var generator = await CreateGeneratedAsync();

            var found = generator.FindVillageForTargetRange(new PointRange(-32, -32, 10));

            Assert.Equal("Alpha", Assert.Single(found).VillageName);
        }

        [Fact]
        public async Task FindVillageForTargetRange_PointInsideVillage_ReturnsVillage()
        {
            using var generator = await CreateGeneratedAsync();

            // 村の範囲（-32～42）の中心付近で、範囲が村の半径より小さくても見つかる
            var found = generator.FindVillageForTargetRange(new PointRange(5, 5, 1));

            Assert.Equal("Alpha", Assert.Single(found).VillageName);
        }

        [Fact]
        public async Task FindVillageForTargetRange_NearOtherCorner_ReturnsVillage()
        {
            using var generator = await CreateGeneratedAsync();

            // 右上の隅 (42, -32) から距離 5 の地点
            var found = generator.FindVillageForTargetRange(new PointRange(46, -35, 5));

            Assert.Equal("Alpha", Assert.Single(found).VillageName);
        }

        [Fact]
        public async Task FindVillageForTargetRange_OutOfRange_ReturnsEmpty()
        {
            using var generator = await CreateGeneratedAsync();

            var found = generator.FindVillageForTargetRange(new PointRange(100, 100, 10));

            Assert.Empty(found);
        }

        [Fact]
        public async Task FindVillageForTargetRange_DistanceDifferenceLessThanOne_SortsByDistance()
        {
            // 中心が (10, 3) の村 Alpha（距離 約 10.44）と (10, 0) の村 Beta（距離 10）。
            // VillageList は名前順（Alpha, Beta）なので、距離の差（1 未満）を切り捨てて比較すると順序が入れ替わらない
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath,
                ("Alpha", [], (10, 64, 3), (10, 64, 3)),
                ("Beta", [], (10, 64, 0), (10, 64, 0)));
            var villager = TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5), "minecraft:farmer");
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, villager)));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());
            Assert.Equal(["Alpha", "Beta"], generator.VillageList.Select(v => v.VillageName));

            var found = generator.FindVillageForTargetRange(new PointRange(0, 0, 100));

            Assert.Equal(["Beta", "Alpha"], found.Select(v => v.VillageName));
        }

        [Fact]
        public async Task FindVillageForTargetRange_SameDistance_KeepsVillageListOrder()
        {
            // 中心が (10, 0) の村 Alpha と (0, 10) の村 Beta は、どちらも距離 10。同じ距離の村は VillageList の順（名前順）のまま返す
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID);
            TestMCA.CreateVillagesDat(SavePath,
                ("Beta", [], (0, 64, 10), (0, 64, 10)),
                ("Alpha", [], (10, 64, 0), (10, 64, 0)));
            var villager = TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5), "minecraft:farmer");
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, villager)));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());

            var found = generator.FindVillageForTargetRange(new PointRange(0, 0, 100));

            Assert.Equal(["Alpha", "Beta"], found.Select(v => v.VillageName));
        }

        // ── SelectVillagers ───────────────────────────────────────────────────

        [Fact]
        public async Task SelectVillagers_Village_ReturnsResidentsAndVillagersInRange()
        {
            using var generator = await CreateGeneratedAsync();

            var villagers = generator.SelectVillagers(generator.FindVillage("Alpha"));

            Assert.Equal(
                new[] { TestMCA.ToUUIDString(ResidentUUID), TestMCA.ToUUIDString(WandererUUID) }.Order(),
                villagers.Select(v => v.UUID).Order());
        }

        [Fact]
        public async Task SelectVillagers_Null_ReturnsEmpty()
        {
            using var generator = await CreateGeneratedAsync();

            Assert.Empty(generator.SelectVillagers(null));
        }

        // ── OutputVillagerListCSV ─────────────────────────────────────────────

        [Fact]
        public async Task OutputVillagerListCSV_WritesVillagersWithHearts()
        {
            using var generator = await CreateGeneratedAsync();
            string outputPath = _temp.Combine("csv");

            generator.OutputVillagerListCSV(outputPath, "Alpha");

            string[] lines = File.ReadAllLines(Path.Combine(outputPath, "Alpha", "all_villagers.csv"));
            Assert.Equal(3, lines.Length);
            int heartsIndex = Array.IndexOf(lines[0].Split(','), "hearts");
            int uuidIndex = Array.IndexOf(lines[0].Split(','), "UUID");
            var hearts = lines.Skip(1).Select(l => l.Split(',')).ToDictionary(c => c[uuidIndex], c => c[heartsIndex]);
            Assert.Equal("20", hearts[TestMCA.ToUUIDString(ResidentUUID)]);
            Assert.Equal("0", hearts[TestMCA.ToUUIDString(WandererUUID)]);
        }

        [Fact]
        public async Task OutputVillagerListCSV_WritesGenerationFromFamilyTree()
        {
            // 住民は家系図の親の子（第2世代）。範囲内の村人は家系図にいないので空
            CreateWorld();
            int[] parentUUID = [7, 7, 7, 7];
            TestMCA.CreateFamilyTreeDat(SavePath,
                TestMCA.CreateFamilyTreeMemberNbt(parentUUID, "Parent", 1, children: [ResidentUUID]),
                TestMCA.CreateFamilyTreeMemberNbt(ResidentUUID, "Resident", 1, parentUUID));
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());
            string outputPath = _temp.Combine("csv");

            generator.OutputVillagerListCSV(outputPath, "Alpha");

            string[] lines = File.ReadAllLines(Path.Combine(outputPath, "Alpha", "all_villagers.csv"));
            int generationIndex = Array.IndexOf(lines[0].Split(','), "generation");
            int uuidIndex = Array.IndexOf(lines[0].Split(','), "UUID");
            var generations = lines.Skip(1).Select(l => l.Split(',')).ToDictionary(c => c[uuidIndex], c => c[generationIndex]);
            Assert.Equal("2", generations[TestMCA.ToUUIDString(ResidentUUID)]);
            Assert.Equal("", generations[TestMCA.ToUUIDString(WandererUUID)]);
        }

        [Fact]
        public async Task OutputVillagerListCSVForVillage_WithExtraColumns_WritesExtraColumns()
        {
            using var generator = await CreateGeneratedAsync();
            string outputPath = _temp.Combine("csv");
            VillageInfo village = generator.VillageList.Single(v => v.VillageName == "Alpha");
            var extra = new CsvExtraColumn<MCAVillagerInfo>("note", info => "note-" + info.Name);

            generator.OutputVillagerListCSVForVillage(outputPath, village, [extra]);

            string[] lines = File.ReadAllLines(Path.Combine(outputPath, generator.GetOutputFolderName(village), "all_villagers.csv"));
            string[] header = lines[0].Split(',');
            Assert.Equal("note", header[^1]);
            int nameIndex = Array.IndexOf(header, "villager_name");
            Assert.All(lines.Skip(1).Select(l => l.Split(',')), c => Assert.Equal("note-" + c[nameIndex], c[^1]));
        }

        [Fact]
        public async Task OutputVillagerListCSV_WithExtraColumns_WritesExtraColumns()
        {
            using var generator = await CreateGeneratedAsync();
            string outputPath = _temp.Combine("csv");

            generator.OutputVillagerListCSV(outputPath, "Alpha", [new CsvExtraColumn<MCAVillagerInfo>("note", info => "x")]);

            string[] lines = File.ReadAllLines(Path.Combine(outputPath, "Alpha", "all_villagers.csv"));
            Assert.Equal("note", lines[0].Split(',')[^1]);
            Assert.All(lines.Skip(1), l => Assert.EndsWith(",x", l));
        }

        // ── OutputVillageInfo ─────────────────────────────────────────────────

        [Fact]
        public async Task OutputVillageInfo_WithExtraColumns_WritesExtraColumns()
        {
            using var generator = await CreateGeneratedAsync();

            generator.OutputVillageInfo([new CsvExtraColumn<VillageInfo>("note", village => "note-" + village.VillageName)]);

            string[] lines = File.ReadAllLines(Path.Combine(OutputBasePath, WorldName, "all_village_info.csv"));
            Assert.Equal("note", lines[0].Split(',')[^1]);
            Assert.EndsWith(",note-Alpha", lines[1]);
        }

        [Fact]
        public async Task OutputVillageInfo_WritesVillages()
        {
            using var generator = await CreateGeneratedAsync();

            generator.OutputVillageInfo();

            string[] lines = File.ReadAllLines(Path.Combine(OutputBasePath, WorldName, "all_village_info.csv"));
            Assert.Equal(2, lines.Length);
            Assert.StartsWith("Alpha,", lines[1]);
        }

        [Fact]
        public async Task OutputVillageInfo_WritesNewColumnsWithPlayerReputation()
        {
            CreateWorldWithVillageItems();
            using var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());

            generator.OutputVillageInfo();

            string[] lines = File.ReadAllLines(Path.Combine(OutputBasePath, WorldName, "all_village_info.csv"));
            var row = lines[0].Split(',').Zip(lines[1].Split(',')).ToDictionary(p => p.First, p => p.Second);
            Assert.Equal("5", row["village_id"]);
            Assert.Equal("1", row["resident_count"]);
            Assert.Equal("4", row["beds"]);
            Assert.Equal("3", row["buildings"]);
            Assert.Equal("30", row["reputation"]);
        }

        // ── OutputSkin ────────────────────────────────────────────────────────

        [Fact]
        public async Task OutputSkin_WritesSkinOfEachVillager()
        {
            using var generator = await CreateGeneratedAsync();
            string outputPath = _temp.Combine("skins");

            generator.OutputSkin(outputPath, "Alpha");

            string skinDir = Path.Combine(outputPath, "Alpha", "skins");
            Assert.True(File.Exists(Path.Combine(skinDir, $"{TestMCA.ToUUIDString(ResidentUUID)}.png")));
            Assert.True(File.Exists(Path.Combine(skinDir, $"{TestMCA.ToUUIDString(WandererUUID)}.png")));
        }

        // ── 村を指定した出力・GetOutputFolderName ─────────────────────────────

        /// <summary>
        /// 指定した村の NBT で mca_villages.dat を作り、全エンティティ情報を生成した VillagerInfoGenerator を返す。
        /// 住民（ResidentUUID）は (5,64,5)、WandererUUID は (500,64,500) にいる。
        /// </summary>
        private async Task<VillagerInfoGenerator> CreateGeneratedWithVillagesAsync(params fNbt.NbtCompound[] villages)
        {
            TestMCA.CreateModJar(GameDirectory);
            TestMCA.CreateLevelDat(SavePath, PlayerUUID, "1.20.1");
            TestMCA.CreateVillagesDat(SavePath, villages);
            TestRegion.Create(Path.Combine(SavePath, "entities", "r.0.0.mca"),
                (0, 0, 2, TestMCA.CreateEntityChunk(0, 0, TestMCA.CreateVillagerNbt(ResidentUUID, (5, 64, 5), "mca:guard"))),
                (31, 31, 2, TestMCA.CreateEntityChunk(31, 31, TestMCA.CreateVillagerNbt(WandererUUID, (500, 64, 500), "minecraft:farmer"))));
            var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());
            return generator;
        }

        /// <summary>
        /// 同じ名前（"Same"）の村が2つあるワールドを作る。1つ目（村 ID firstId）の住民は ResidentUUID、2つ目（村 ID secondId）の住民は WandererUUID。
        /// </summary>
        private Task<VillagerInfoGenerator> CreateGeneratedDuplicateAsync(int firstId = 1, int secondId = 2)
        {
            return CreateGeneratedWithVillagesAsync(
                TestMCA.CreateVillageNbt(firstId, "Same", [TestMCA.ToUUIDString(ResidentUUID)], ("house", (0, 60, 0), (10, 70, 10))),
                TestMCA.CreateVillageNbt(secondId, "Same", [TestMCA.ToUUIDString(WandererUUID)], ("house", (495, 60, 495), (505, 70, 505))));
        }

        [Fact]
        public async Task GetOutputFolderName_UniqueName_ReturnsName()
        {
            using var generator = await CreateGeneratedAsync();

            Assert.Equal("Alpha", generator.GetOutputFolderName(generator.VillageList[0]));
        }

        [Fact]
        public async Task GetOutputFolderName_DuplicateNames_AppendsVillageId()
        {
            using var generator = await CreateGeneratedDuplicateAsync(5, 9);

            Assert.Equal("Same_5", generator.GetOutputFolderName(generator.VillageList[0]));
            Assert.Equal("Same_9", generator.GetOutputFolderName(generator.VillageList[1]));
        }

        [Fact]
        public async Task GetOutputFolderName_DuplicateNamesWithSameId_AppendsIndex()
        {
            using var generator = await CreateGeneratedDuplicateAsync(7, 7);

            Assert.Equal("Same_index0", generator.GetOutputFolderName(generator.VillageList[0]));
            Assert.Equal("Same_index1", generator.GetOutputFolderName(generator.VillageList[1]));
        }

        [Fact]
        public async Task GetOutputFolderName_DuplicateNamesWithoutId_AppendsIndex()
        {
            // 村 ID が無い（NoVillageId）村は、ID ではなく位置で分ける
            var first = TestMCA.CreateVillageNbt(1, "Same", [TestMCA.ToUUIDString(ResidentUUID)], ("house", (0, 60, 0), (10, 70, 10)));
            first.Remove("id");
            var second = TestMCA.CreateVillageNbt(2, "Same", [TestMCA.ToUUIDString(WandererUUID)], ("house", (495, 60, 495), (505, 70, 505)));
            using var generator = await CreateGeneratedWithVillagesAsync(first, second);

            Assert.Equal(VillageInfo.NoVillageId, generator.VillageList[0].VillageId);
            Assert.Equal("Same_index0", generator.GetOutputFolderName(generator.VillageList[0]));
            Assert.Equal("Same_2", generator.GetOutputFolderName(generator.VillageList[1]));
        }

        /// <summary>
        /// 住民のいない村の NBT を作る（フォルダ名のテスト用。建物は (2000,60,2000)～(2010,70,2010)）。
        /// </summary>
        private static fNbt.NbtCompound EmptyVillage(int id, string name)
        {
            return TestMCA.CreateVillageNbt(id, name, [], ("house", (2000, 60, 2000), (2010, 70, 2010)));
        }

        [Fact]
        public async Task GetOutputFolderName_NamesDifferOnlyInCase_AppendsVillageId()
        {
            // Windows では大文字・小文字だけが違うフォルダ名は同じフォルダになるので、同じ名前として扱う
            using var generator = await CreateGeneratedWithVillagesAsync(EmptyVillage(1, "Alpha"), EmptyVillage(2, "alpha"));

            var folders = generator.VillageList.Select(generator.GetOutputFolderName).ToList();

            Assert.Equal(["Alpha_1", "alpha_2"], folders.Order(StringComparer.Ordinal));
        }

        [Fact]
        public async Task GetOutputFolderName_IdSuffixCollidesWithOtherVillageName_FallsBackToIndex()
        {
            // Town（ID 1・2）と Town_1 があるとき、Town（ID 1）は Town_1 にせず位置で分ける
            using var generator = await CreateGeneratedWithVillagesAsync(EmptyVillage(1, "Town"), EmptyVillage(2, "Town"), EmptyVillage(3, "Town_1"));

            var folders = generator.VillageList.ToDictionary(v => v.VillageId, generator.GetOutputFolderName);

            int town1Index = generator.VillageList.FindIndex(v => v.VillageId == 1);
            Assert.Equal($"Town_index{town1Index}", folders[1]);
            Assert.Equal("Town_2", folders[2]);
            Assert.Equal("Town_1", folders[3]);
        }

        [Fact]
        public async Task GetOutputFolderName_IndexSuffixCollidesWithOtherVillageName_AppendsNumber()
        {
            // 位置で分けた名前もほかの村の名前と重なるときは、さらに後ろに番号を付ける
            using var generator = await CreateGeneratedWithVillagesAsync(EmptyVillage(7, "Town"), EmptyVillage(7, "Town"), EmptyVillage(3, "Town_index0"), EmptyVillage(4, "Town_index1"));

            var folders = generator.VillageList.Select(generator.GetOutputFolderName).ToList();

            Assert.Equal(folders.Count, folders.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            int first = generator.VillageList.FindIndex(v => v.VillageName == "Town");
            int second = generator.VillageList.FindLastIndex(v => v.VillageName == "Town");
            Assert.Equal($"Town_index{first}_2", folders[first]);
            Assert.Equal($"Town_index{second}_2", folders[second]);
        }

        [Fact]
        public async Task GetOutputFolderName_ManyDuplicates_AllFoldersAreDistinct()
        {
            using var generator = await CreateGeneratedWithVillagesAsync(
                EmptyVillage(1, "Town"), EmptyVillage(2, "TOWN"), EmptyVillage(1, "town"), EmptyVillage(9, "Town_2"),
                EmptyVillage(5, "Town_index0"), EmptyVillage(6, "Other"));

            var folders = generator.VillageList.Select(generator.GetOutputFolderName).ToList();

            Assert.Equal(folders.Count, folders.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal("Other", folders[generator.VillageList.FindIndex(v => v.VillageName == "Other")]);
        }

        [Theory]
        [InlineData("Alpha", "Alpha")]
        [InlineData(@"a/b\c:d*e?f""g<h>i|j", "a_b_c_d_e_f_g_h_i_j")]
        [InlineData("..", "_")]
        [InlineData(".", "_")]
        [InlineData("", "_")]
        [InlineData(@"..\..\evil", ".._.._evil")]
        [InlineData("Town. . ", "Town")]
        [InlineData(" Town", " Town")]
        [InlineData("CON", "_CON")]
        [InlineData("nul.txt", "_nul.txt")]
        [InlineData("Com1", "_Com1")]
        [InlineData("LPT9 .log", "_LPT9 .log")]
        [InlineData("CONSOLE", "CONSOLE")]
        [InlineData("COM0", "COM0")]
        public async Task GetOutputFolderName_UnsafeName_ConvertsToSafeFolderName(string villageName, string expected)
        {
            using var generator = await CreateGeneratedWithVillagesAsync(EmptyVillage(1, villageName));

            Assert.Equal(expected, generator.GetOutputFolderName(generator.VillageList[0]));
        }

        [Fact]
        public async Task GetOutputFolderName_NamesSameAfterConversion_AppendsVillageId()
        {
            // 変換後に同じ名前になる村（a/b と a_b、Town. と Town）は、同じ名前の村として分ける
            using var generator = await CreateGeneratedWithVillagesAsync(
                EmptyVillage(1, "a/b"), EmptyVillage(2, "a_b"), EmptyVillage(3, "Town."), EmptyVillage(4, "Town"));

            var folders = generator.VillageList.ToDictionary(v => v.VillageId, generator.GetOutputFolderName);

            Assert.Equal("a_b_1", folders[1]);
            Assert.Equal("a_b_2", folders[2]);
            Assert.Equal("Town_3", folders[3]);
            Assert.Equal("Town_4", folders[4]);
        }

        [Fact]
        public async Task GetOutputFolderName_VillageNotInList_ConvertsName()
        {
            using var generator = await CreateGeneratedDuplicateAsync();

            Assert.Equal("a_b", generator.GetOutputFolderName(new VillageInfo { VillageName = "a/b" }));
        }

        [Fact]
        public async Task OutputVillagerListCSVForVillage_ParentDirectoryName_WritesInsideOutputPath()
        {
            // 村の名前が .. や ..\x でも、出力先の外には書き込まない
            using var generator = await CreateGeneratedWithVillagesAsync(
                TestMCA.CreateVillageNbt(1, "..", [TestMCA.ToUUIDString(ResidentUUID)], ("house", (0, 60, 0), (10, 70, 10))),
                TestMCA.CreateVillageNbt(2, @"..\escape", [TestMCA.ToUUIDString(WandererUUID)], ("house", (495, 60, 495), (505, 70, 505))));
            string outputPath = _temp.Combine("out", "csv");

            foreach (VillageInfo village in generator.VillageList)
            {
                generator.OutputVillagerListCSVForVillage(outputPath, village);
            }

            Assert.True(File.Exists(Path.Combine(outputPath, "_", "all_villagers.csv")));
            Assert.True(File.Exists(Path.Combine(outputPath, ".._escape", "all_villagers.csv")));
            Assert.Equal([outputPath], Directory.GetDirectories(_temp.Combine("out")));
            Assert.False(File.Exists(_temp.Combine("out", "all_villagers.csv")));
        }

        [Fact]
        public async Task GetOutputFolderName_VillageNotInList_ReturnsName()
        {
            using var generator = await CreateGeneratedDuplicateAsync();

            Assert.Equal("Same", generator.GetOutputFolderName(new VillageInfo { VillageName = "Same" }));
        }

        [Fact]
        public async Task OutputVillagerListCSVForVillage_NamesDifferOnlyInCase_WritesEachVillageToItsOwnFolder()
        {
            using var generator = await CreateGeneratedWithVillagesAsync(
                TestMCA.CreateVillageNbt(1, "Alpha", [TestMCA.ToUUIDString(ResidentUUID)], ("house", (0, 60, 0), (10, 70, 10))),
                TestMCA.CreateVillageNbt(2, "alpha", [TestMCA.ToUUIDString(WandererUUID)], ("house", (495, 60, 495), (505, 70, 505))));
            string outputPath = _temp.Combine("csv");

            foreach (VillageInfo village in generator.VillageList)
            {
                generator.OutputVillagerListCSVForVillage(outputPath, village);
            }

            string upper = File.ReadAllText(Path.Combine(outputPath, "Alpha_1", "all_villagers.csv"));
            string lower = File.ReadAllText(Path.Combine(outputPath, "alpha_2", "all_villagers.csv"));
            Assert.Contains(TestMCA.ToUUIDString(ResidentUUID), upper);
            Assert.DoesNotContain(TestMCA.ToUUIDString(WandererUUID), upper);
            Assert.Contains(TestMCA.ToUUIDString(WandererUUID), lower);
            Assert.DoesNotContain(TestMCA.ToUUIDString(ResidentUUID), lower);
        }

        [Fact]
        public async Task OutputVillagerListCSVForVillage_UniqueName_WritesToNameFolder()
        {
            using var generator = await CreateGeneratedAsync();
            string outputPath = _temp.Combine("csv");

            generator.OutputVillagerListCSVForVillage(outputPath, generator.VillageList[0]);

            string[] lines = File.ReadAllLines(Path.Combine(outputPath, "Alpha", "all_villagers.csv"));
            Assert.Equal(3, lines.Length);
        }

        [Fact]
        public async Task OutputVillagerListCSVForVillage_DuplicateNames_WritesEachVillageToItsOwnFolder()
        {
            using var generator = await CreateGeneratedDuplicateAsync();
            string outputPath = _temp.Combine("csv");

            generator.OutputVillagerListCSVForVillage(outputPath, generator.VillageList[0]);
            generator.OutputVillagerListCSVForVillage(outputPath, generator.VillageList[1]);

            string first = File.ReadAllText(Path.Combine(outputPath, "Same_1", "all_villagers.csv"));
            string second = File.ReadAllText(Path.Combine(outputPath, "Same_2", "all_villagers.csv"));
            Assert.Contains(TestMCA.ToUUIDString(ResidentUUID), first);
            Assert.DoesNotContain(TestMCA.ToUUIDString(WandererUUID), first);
            Assert.Contains(TestMCA.ToUUIDString(WandererUUID), second);
            Assert.DoesNotContain(TestMCA.ToUUIDString(ResidentUUID), second);
            Assert.False(Directory.Exists(Path.Combine(outputPath, "Same")));
        }

        [Fact]
        public async Task OutputVillagerListCSV_NameOfDuplicateVillages_WritesFirstVillage()
        {
            // 名前で指定する従来の出力は、同じ名前の最初の村を村の名前のフォルダに出力する（従来どおり）
            using var generator = await CreateGeneratedDuplicateAsync();
            string outputPath = _temp.Combine("csv");

            generator.OutputVillagerListCSV(outputPath, "Same");

            string csv = File.ReadAllText(Path.Combine(outputPath, "Same", "all_villagers.csv"));
            Assert.Contains(TestMCA.ToUUIDString(ResidentUUID), csv);
            Assert.DoesNotContain(TestMCA.ToUUIDString(WandererUUID), csv);
        }

        [Fact]
        public async Task OutputSkinForVillage_UniqueName_WritesToNameFolder()
        {
            using var generator = await CreateGeneratedAsync();
            string outputPath = _temp.Combine("skins");

            generator.OutputSkinForVillage(outputPath, generator.VillageList[0]);

            string skinDir = Path.Combine(outputPath, "Alpha", "skins");
            Assert.True(File.Exists(Path.Combine(skinDir, $"{TestMCA.ToUUIDString(ResidentUUID)}.png")));
            Assert.True(File.Exists(Path.Combine(skinDir, $"{TestMCA.ToUUIDString(WandererUUID)}.png")));
        }

        [Fact]
        public async Task OutputSkinForVillage_DuplicateNames_WritesOnlyThatVillageToItsOwnFolder()
        {
            using var generator = await CreateGeneratedDuplicateAsync();
            string outputPath = _temp.Combine("skins");

            generator.OutputSkinForVillage(outputPath, generator.VillageList[1]);

            string skinDir = Path.Combine(outputPath, "Same_2", "skins");
            Assert.Equal([Path.Combine(skinDir, $"{TestMCA.ToUUIDString(WandererUUID)}.png")], Directory.GetFiles(skinDir));
            Assert.False(Directory.Exists(Path.Combine(outputPath, "Same_1")));
        }

        // ── 新しいスキンの jar ────────────────────────────────────────────────

        /// <summary>
        /// テスト用のワールドの MCA の jar を、指定したバージョンの jar に置き換えて、全エンティティ情報を生成する。
        /// </summary>
        private async Task<VillagerInfoGenerator> CreateGeneratedWithModVersionAsync(string modVersion)
        {
            CreateWorld();
            File.Delete(Path.Combine(GameDirectory, "mods", "mca.jar"));
            TestMCA.CreateModJar(GameDirectory, modVersion: modVersion);
            var generator = new VillagerInfoGenerator(GameDirectory, WorldName, OutputBasePath);
            await generator.StartGenerateInfoAll(new ProgressRecorder());
            return generator;
        }

        [Fact]
        public async Task OutputSkinForVillage_NewSkinVersion_WritesSkins()
        {
            // 7.6.28-beta.1 以降の jar でも、村人の読み込み・顔のサムネイル・スキンの出力ができる
            using var generator = await CreateGeneratedWithModVersionAsync("7.7.3+1.20.1");
            string outputPath = _temp.Combine("skins");
            Assert.Equal(3, generator.VillagerList.Count);

            generator.OutputSkinForVillage(outputPath, generator.VillageList[0]);

            string[] skins = Directory.GetFiles(Path.Combine(outputPath, generator.GetOutputFolderName(generator.VillageList[0]), "skins"));
            Assert.NotEmpty(skins);
            foreach (string skin in skins)
            {
                using var img = Cv2.ImRead(skin, ImreadModes.Unchanged);
                Assert.Equal(TestMCA.SkinSize, img.Width);
            }

            Assert.NotNull(generator.GenerateFaceThumb(generator.VillagerList[0]));
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        [Fact]
        public async Task Dispose_ClearsListsAndInitializedFlag()
        {
            var generator = await CreateGeneratedAsync();

            generator.Dispose();

            Assert.False(generator.IsInitialized);
            Assert.Empty(generator.VillagerList);
            Assert.Empty(generator.VillageList);
        }

        [Fact]
        public async Task Dispose_CalledTwice_DoesNotThrow()
        {
            var generator = await CreateGeneratedAsync();
            generator.Dispose();

            generator.Dispose();

            Assert.False(generator.IsInitialized);
        }

        [Fact]
        public void Dispose_DefaultConstructed_DoesNotThrow()
        {
            var generator = new VillagerInfoGenerator();

            generator.Dispose();

            Assert.False(generator.IsInitialized);
        }
    }
}
