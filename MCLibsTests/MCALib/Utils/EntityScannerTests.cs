using System.IO;
using fNbt;
using MCALib.Data;
using MCALib.Resources;
using MCALib.Utils;
using MCLibsTests.Helpers;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;

namespace MCLibsTests.MCALib.Utils
{
    /// <summary>
    /// EntityScanner のテスト
    /// </summary>
    [Collection(MCAStringsCultureCollection.Name)]
    public class EntityScannerTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory();

        /// <summary>
        /// エンティティファイルのフォルダ
        /// </summary>
        private string EntitiesDirectory => _temp.Combine("entities");

        public void Dispose()
        {
            _temp.Dispose();
        }

        /// <summary>
        /// エンティティの NBT を作る。
        /// </summary>
        private static NbtCompound Entity(string id, (double x, double y, double z) pos, int[]? uuid = null, string? customName = null, params NbtCompound[] passengers)
        {
            var entity = new NbtCompound
            {
                new NbtString("id", id),
                new NbtList("Pos", NbtTagType.Double) { new NbtDouble(pos.x), new NbtDouble(pos.y), new NbtDouble(pos.z) },
            };
            if (uuid != null)
            {
                entity.Add(new NbtIntArray("UUID", uuid));
            }

            if (customName != null)
            {
                entity.Add(new NbtString("CustomName", customName));
            }

            if (passengers.Length > 0)
            {
                var list = new NbtList("Passengers", NbtTagType.Compound);
                foreach (NbtCompound passenger in passengers)
                {
                    list.Add(passenger);
                }

                entity.Add(list);
            }

            return entity;
        }

        /// <summary>
        /// ワールドのチャンク座標に、エンティティのチャンクを書いたエンティティファイルを作る（同じリージョンのチャンクは1つのファイルにまとめる）。
        /// </summary>
        private void CreateEntityFiles(params (int chunkX, int chunkZ, NbtCompound[] entities)[] chunks)
        {
            foreach (var region in chunks.GroupBy(c => (x: Math.Floor(c.chunkX / 32.0), z: Math.Floor(c.chunkZ / 32.0))))
            {
                var regionChunks = region
                    .Select(c => ((((c.chunkX % 32) + 32) % 32), (((c.chunkZ % 32) + 32) % 32), (byte)2, TestMCA.CreateEntityChunk(c.chunkX, c.chunkZ, c.entities)))
                    .ToArray();
                TestRegion.Create(Path.Combine(EntitiesDirectory, $"r.{region.Key.x}.{region.Key.z}.mca"), regionChunks);
            }
        }

        /// <summary>
        /// 範囲 (0, 60, 0)～(31, 80, 31) を読む。
        /// </summary>
        private EntityScanResult ScanDefault(IProgress<ProgressInfo>? progress = null)
        {
            return EntityScanner.Scan(EntitiesDirectory, new Point3D(0, 60, 0), new Point3D(31, 80, 31), progress);
        }

        /// <summary>
        /// 知らせを受け取った順に記録する進捗（<see cref="Progress{T}"/> と違い、その場で記録する）
        /// </summary>
        private sealed class RecordingProgress(Action<int>? onReport = null) : IProgress<ProgressInfo>
        {
            public List<ProgressInfo> Reports { get; } = new List<ProgressInfo>();

            public void Report(ProgressInfo value)
            {
                Reports.Add(value);
                onReport?.Invoke(Reports.Count);
            }
        }

        // ── 範囲 ─────────────────────────────────────────────────────────────

        [Fact]
        public void Scan_Boundaries_UseRoundedPositionIncludingBothEnds()
        {
            // 四捨五入して両端を含む内側にあるものだけ（村人の読み込みと同じ判定）
            CreateEntityFiles(
                (-1, 0, [Entity("in:min_x", (-0.4, 70, 5)), Entity("out:min_x", (-0.6, 70, 5))]),
                (0, 0, [Entity("in:min_y", (5, 59.6, 5)), Entity("out:min_y", (5, 59.4, 5)), Entity("in:max_y", (5, 80.4, 5)), Entity("out:max_y", (5, 80.6, 5))]),
                (0, -1, [Entity("in:min_z", (5, 70, -0.4)), Entity("out:min_z", (5, 70, -0.6))]),
                (1, 1, [Entity("in:max_xz", (31.4, 70, 31.4)), Entity("out:max_x", (31.6, 70, 20))]),
                (2, 1, [Entity("out:far", (40, 70, 20))]));

            EntityScanResult result = ScanDefault();

            Assert.Equal(["in:min_x", "in:min_z", "in:min_y", "in:max_y", "in:max_xz"], result.Entities.Select(e => e.Id));
            Assert.Equal(0, result.SkippedEntityCount);
            Assert.Empty(result.FailedRegionFiles);
        }

        [Fact]
        public void Scan_RegionBoundary_ReadsNeighborRegionOnlyWhenRoundingCanReachRange()
        {
            // 範囲の最小の X が 512（リージョン 1 の始まり）なら、リージョン 0 の端（511.5 → 512）も範囲に入る
            CreateEntityFiles(
                (31, 0, [Entity("edge", (511.5, 70, 5))]),
                (32, 0, [Entity("start", (512.0, 70, 5))]),
                (-1, 0, [Entity("far", (-0.4, 70, 5))]));

            EntityScanResult result = EntityScanner.Scan(EntitiesDirectory, new Point3D(512, 60, 0), new Point3D(600, 80, 31));

            Assert.Equal(["edge", "start"], result.Entities.Select(e => e.Id));
        }

        [Fact]
        public void Scan_CornersInAnyOrder_SameResult()
        {
            CreateEntityFiles((0, 0, [Entity("minecraft:cow", (5, 70, 5))]));

            EntityScanResult result = EntityScanner.Scan(EntitiesDirectory, new Point3D(31, 80, 31), new Point3D(0, 60, 0));

            Assert.Equal("minecraft:cow", Assert.Single(result.Entities).Id);
        }

        [Fact]
        public void Scan_RegionFilesOutsideRange_AreNotOpened()
        {
            CreateEntityFiles((0, 0, [Entity("minecraft:cow", (5, 70, 5))]));
            string far = Path.Combine(EntitiesDirectory, "r.5.5.mca");
            File.WriteAllBytes(far, [1, 2, 3]);

            using (new FileStream(far, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                EntityScanResult result = ScanDefault();

                Assert.Single(result.Entities);
                Assert.Empty(result.FailedRegionFiles);
            }
        }

        [Fact]
        public void Scan_NoEntitiesDirectory_ReturnsEmpty()
        {
            EntityScanResult result = ScanDefault();

            Assert.Empty(result.Entities);
            Assert.Equal(0, result.SkippedEntityCount);
            Assert.Empty(result.FailedRegionFiles);
        }

        [Fact]
        public void Scan_OtherFilesInDirectory_AreIgnored()
        {
            CreateEntityFiles((0, 0, [Entity("minecraft:cow", (5, 70, 5))]));
            File.Copy(Path.Combine(EntitiesDirectory, "r.0.0.mca"), Path.Combine(EntitiesDirectory, "r.a.0.mca"));
            File.Copy(Path.Combine(EntitiesDirectory, "r.0.0.mca"), Path.Combine(EntitiesDirectory, "r.0.0.mca.bak"));

            Assert.Single(ScanDefault().Entities);
        }

        [Fact]
        public void Scan_RegionFileCannotBeOpened_RecordsItAndReadsOthers()
        {
            CreateEntityFiles(
                (0, 0, [Entity("minecraft:cow", (5, 70, 5))]),
                (-1, 0, [Entity("minecraft:pig", (-0.4, 70, 5))]));
            string locked = Path.Combine(EntitiesDirectory, "r.-1.0.mca");

            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                EntityScanResult result = ScanDefault();

                Assert.Equal("minecraft:cow", Assert.Single(result.Entities).Id);
                Assert.Equal([locked], result.FailedRegionFiles);
            }
        }

        [Fact]
        public void Scan_BrokenChunkInRange_RecordsFileAndReadsOtherChunks()
        {
            CreateEntityFiles(
                (0, 0, [Entity("minecraft:cow", (5, 70, 5))]),
                (1, 0, [Entity("minecraft:pig", (20, 70, 5))]),
                (-1, 0, [Entity("minecraft:sheep", (-0.4, 70, 5))]));
            string path = Path.Combine(EntitiesDirectory, "r.0.0.mca");
            TestRegion.CorruptChunk(path, 1, 0);

            EntityScanResult result = ScanDefault();

            // 壊れたチャンクのほかは読む（同じファイルのほかのチャンクと、ほかのファイル）
            Assert.Equal(["minecraft:sheep", "minecraft:cow"], result.Entities.Select(e => e.Id));
            Assert.Equal([path], result.FailedRegionFiles);
        }

        [Fact]
        public void Scan_BrokenChunkOutOfRange_IsNotRecorded()
        {
            CreateEntityFiles(
                (0, 0, [Entity("minecraft:cow", (5, 70, 5))]),
                (5, 0, [Entity("minecraft:pig", (90, 70, 5))]));
            TestRegion.CorruptChunk(Path.Combine(EntitiesDirectory, "r.0.0.mca"), 5, 0);

            EntityScanResult result = ScanDefault();

            // 範囲にかからないチャンクは読まない
            Assert.Equal("minecraft:cow", Assert.Single(result.Entities).Id);
            Assert.Empty(result.FailedRegionFiles);
        }

        [Fact]
        public void Scan_TruncatedRegionFile_IsRecordedButEmptyFileIsNot()
        {
            CreateEntityFiles((0, 0, [Entity("minecraft:cow", (5, 70, 5))]));
            string truncated = Path.Combine(EntitiesDirectory, "r.-1.0.mca");
            File.WriteAllBytes(truncated, new byte[100]);
            File.WriteAllBytes(Path.Combine(EntitiesDirectory, "r.0.-1.mca"), []);

            EntityScanResult result = ScanDefault();

            // ヘッダーが途中で切れたファイルは記録し、0 バイトのファイルは空のリージョンとして扱う
            Assert.Equal("minecraft:cow", Assert.Single(result.Entities).Id);
            Assert.Equal([truncated], result.FailedRegionFiles);
        }

        // ── 1体分の値 ────────────────────────────────────────────────────────

        [Fact]
        public void Scan_Entity_HasIdUuidPositionAndRawNbt()
        {
            NbtCompound golem = Entity("minecraft:iron_golem", (12.5, 64.0, 3.25), uuid: [1, 2, 3, -4]);
            CreateEntityFiles((0, 0, [golem]));

            ScannedEntity entity = Assert.Single(ScanDefault().Entities);

            Assert.Equal("minecraft:iron_golem", entity.Id);
            Assert.Equal("00000001-0000-0002-0000-0003fffffffc", entity.Uuid);
            Assert.Equal((12.5, 64.0, 3.25), (entity.X, entity.Y, entity.Z));
            Assert.Equal("", entity.Name);
            Assert.False(entity.IsPassenger);
            Assert.Equal("", entity.VehicleId);
            Assert.Null(entity.Vehicle);
            TestSnbt.AssertEqual(golem, entity.Nbt);
        }

        [Fact]
        public void Scan_EntityWithoutUuid_HasEmptyUuid()
        {
            CreateEntityFiles((0, 0, [Entity("minecraft:item", (5, 70, 5))]));

            Assert.Equal("", Assert.Single(ScanDefault().Entities).Uuid);
        }

        [Theory]
        [InlineData("\"Bob\"", "Bob")]
        [InlineData("{\"text\":\"Bob\",\"color\":\"red\"}", "Bob")]
        [InlineData("[{\"text\":\"Bo\"},\"b\"]", "Bob")]
        [InlineData("{\"text\":\"\",\"extra\":[{\"text\":\"Bob\",\"bold\":true}]}", "Bob")]
        [InlineData("not json", "")]
        [InlineData("", "")]
        public void Scan_CustomName_IsPlainText(string customName, string expected)
        {
            CreateEntityFiles((0, 0, [Entity("minecraft:wolf", (5, 70, 5), customName: customName)]));

            Assert.Equal(expected, Assert.Single(ScanDefault().Entities).Name);
        }

        [Fact]
        public void Scan_McaVillagers_NameIsVillagerNameInEveryFormat()
        {
            NbtCompound legacy = TestMCA.CreateVillagerNbt([1, 1, 1, 1], (5, 70, 5));
            NbtCompound transitional = TestMCA.CreateTransitionalVillagerNbt([2, 2, 2, 2], (6, 70, 5));
            NbtCompound v1 = TestMCA.CreateV1VillagerNbt([3, 3, 3, 3], (7, 70, 5));
            v1.Add(new NbtString("CustomName", "\"名札\""));
            NbtCompound noName = TestMCA.CreateVillagerNbt([4, 4, 4, 4], (8, 70, 5));
            noName.Remove("villagerName");
            noName.Add(new NbtString("CustomName", "\"名札\""));
            CreateEntityFiles((0, 0, [legacy, transitional, v1, noName]));

            EntityScanResult result = ScanDefault();

            // 村人の名前を優先し、無ければ固有名
            Assert.Equal(["Taro", "Taro", "Taro", "名札"], result.Entities.Select(e => e.Name));
            // 読むために形式をそろえても、NBT は元のまま
            Assert.True(result.Entities[0].Nbt.Contains("hair_color_red"));
        }

        // ── 乗り物 ───────────────────────────────────────────────────────────

        [Fact]
        public void Scan_Passengers_FollowsAnyVehicleNested()
        {
            NbtCompound chicken = Entity("minecraft:chicken", (5, 71, 5), uuid: [3, 3, 3, 3]);
            NbtCompound zombie = Entity("minecraft:zombie", (5, 70.5, 5), [2, 2, 2, 2], null, chicken);
            NbtCompound minecart = Entity("minecraft:minecart", (5, 70, 5), [1, 1, 1, 1], null, zombie);
            CreateEntityFiles((0, 0, [minecart]));

            EntityScanResult result = ScanDefault();

            Assert.Equal(["minecraft:minecart", "minecraft:zombie", "minecraft:chicken"], result.Entities.Select(e => e.Id));
            ScannedEntity cart = result.Entities[0];
            ScannedEntity rider = result.Entities[1];
            ScannedEntity top = result.Entities[2];
            Assert.Null(cart.Vehicle);
            Assert.Same(cart, rider.Vehicle);
            Assert.Equal("minecraft:minecart", rider.VehicleId);
            Assert.Equal(cart.Uuid, rider.VehicleUuid);
            Assert.True(rider.IsPassenger);
            Assert.Same(rider, top.Vehicle);
            Assert.Equal("minecraft:zombie", top.VehicleId);
            // 乗り物の NBT には、乗客が Passengers の中に入ったまま
            TestSnbt.AssertEqual(zombie, cart.Nbt.Get<NbtList>("Passengers")![0]);
        }

        [Fact]
        public void Scan_VehicleOutOfRange_PassengerInRangeHasVehicleIdOnly()
        {
            NbtCompound villager = Entity("minecraft:villager", (0.2, 70, 5), uuid: [2, 2, 2, 2]);
            NbtCompound boat = Entity("minecraft:boat", (-0.8, 70, 5), [1, 1, 1, 1], null, villager);
            CreateEntityFiles((-1, 0, [boat]));

            ScannedEntity entity = Assert.Single(ScanDefault().Entities);

            Assert.Equal("minecraft:villager", entity.Id);
            Assert.Equal("minecraft:boat", entity.VehicleId);
            Assert.Equal("00000001-0000-0001-0000-000100000001", entity.VehicleUuid);
            Assert.Null(entity.Vehicle);
            Assert.True(entity.IsPassenger);
        }

        [Fact]
        public void Scan_PositionUnreadable_CountsSkippedAndFollowsPassengers()
        {
            NbtCompound cat = Entity("minecraft:cat", (5, 70, 5));
            NbtCompound broken = Entity("minecraft:boat", (5, 70, 5), null, null, cat);
            broken.Remove("Pos");
            NbtCompound nan = Entity("minecraft:pig", (double.NaN, 70, 5));
            NbtCompound text = Entity("minecraft:cow", (5, 70, 5));
            text.Remove("Pos");
            text.Add(new NbtList("Pos", NbtTagType.String) { new NbtString("5"), new NbtString("70"), new NbtString("5") });
            CreateEntityFiles((0, 0, [broken, nan, text]));

            EntityScanResult result = ScanDefault();

            ScannedEntity entity = Assert.Single(result.Entities);
            Assert.Equal("minecraft:cat", entity.Id);
            Assert.Equal("minecraft:boat", entity.VehicleId);
            Assert.Null(entity.Vehicle);
            Assert.Equal(3, result.SkippedEntityCount);
        }

        [Fact]
        public void Scan_DeepPassengers_StopsAtMaxDepth()
        {
            // 壊れたデータでも、入れ子の深さの上限でたどるのをやめる
            NbtCompound top = Entity("minecraft:chicken", (5, 70, 5));
            for (int i = 0; i < 100; i++)
            {
                top = Entity("minecraft:chicken", (5, 70, 5), null, null, top);
            }

            CreateEntityFiles((0, 0, [top]));

            Assert.Equal(EntityScanner.MaxPassengerDepth + 1, ScanDefault().Entities.Count);
        }

        // ── 進捗・キャンセル ─────────────────────────────────────────────────

        [Fact]
        public void Scan_Progress_ReportsEachRegionFileAndCompletion()
        {
            using var scope = new MCAStringsCultureScope("en");
            CreateEntityFiles(
                (0, 0, [Entity("minecraft:cow", (5, 70, 5))]),
                (-1, 0, [Entity("minecraft:pig", (-0.4, 70, 5))]));
            var progress = new RecordingProgress();

            ScanDefault(progress);

            Assert.Equal([50, 100, 100], progress.Reports.Select(r => r.ProgressValue));
            Assert.StartsWith("Checking entities... 1 / 2", progress.Reports[0].ProgressText);
            Assert.StartsWith("Checking entities... 2 / 2", progress.Reports[1].ProgressText);
            Assert.Equal(MCAStrings.Get("Progress_Completed"), progress.Reports[2].ProgressText);
        }

        [Fact]
        public void Scan_Canceled_ReturnsCanceled()
        {
            CreateEntityFiles((0, 0, [Entity("minecraft:cow", (5, 70, 5))]));
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            EntityScanResult result = EntityScanner.Scan(EntitiesDirectory, new Point3D(0, 60, 0), new Point3D(31, 80, 31), null, cancellation.Token);

            Assert.True(result.IsCanceled);
            Assert.Empty(result.Entities);
            Assert.Empty(result.FailedRegionFiles);
        }

        /// <remarks>
        /// リージョンファイル2つでは、進捗を3回（1つ目・2つ目・完了）知らせる。
        /// </remarks>
        [Theory]
        [InlineData(1, 1)]
        [InlineData(2, 2)]
        [InlineData(3, 2)]
        public void Scan_CanceledOnProgress_StopsAndReturnsCanceled(int cancelAt, int expectedEntities)
        {
            CreateEntityFiles(
                (0, 0, [Entity("minecraft:cow", (5, 70, 5))]),
                (-1, 0, [Entity("minecraft:pig", (-0.4, 70, 5))]));
            using var cancellation = new CancellationTokenSource();
            var progress = new RecordingProgress(count =>
            {
                if (count == cancelAt)
                {
                    cancellation.Cancel();
                }
            });

            EntityScanResult result = EntityScanner.Scan(EntitiesDirectory, new Point3D(-16, 60, 0), new Point3D(31, 80, 31), progress, cancellation.Token);

            Assert.True(result.IsCanceled);
            Assert.Equal(expectedEntities, result.Entities.Count);
            Assert.Equal(cancelAt, progress.Reports.Count);
            Assert.Empty(result.FailedRegionFiles);
        }

        [Fact]
        public void Scan_CanceledWithoutRegionFiles_ReturnsCanceled()
        {
            // 読むリージョンファイルが無くても、キャンセル済みならキャンセルとして返す
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            Assert.True(EntityScanner.Scan(_temp.Combine("none"), new Point3D(0, 60, 0), new Point3D(31, 80, 31), null, cancellation.Token).IsCanceled);
        }

        [Fact]
        public async Task ScanAsync_ReadsOnOtherThreadAndCanBeCanceled()
        {
            CreateEntityFiles((0, 0, [Entity("minecraft:cow", (5, 70, 5))]));

            EntityScanResult result = await EntityScanner.ScanAsync(EntitiesDirectory, new Point3D(0, 60, 0), new Point3D(31, 80, 31), cancellationToken: TestContext.Current.CancellationToken);
            Assert.Single(result.Entities);
            Assert.False(result.IsCanceled);

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Assert.True((await EntityScanner.ScanAsync(EntitiesDirectory, new Point3D(0, 60, 0), new Point3D(31, 80, 31), null, cancellation.Token)).IsCanceled);
        }

        // ── 村 ───────────────────────────────────────────────────────────────

        [Fact]
        public async Task ScanVillageAsync_UsesVillageRange()
        {
            // 建物 (10,60,10)～(20,70,20) に余白 32 を足した範囲 (-22,28,-22)～(52,102,52)
            var village = new VillageInfo(TestMCA.CreateVillageNbt(1, "Alpha", [], ("house", (10, 60, 10), (20, 70, 20))));
            CreateEntityFiles(
                (-2, -2, [Entity("in", (-22, 28, -22))]),
                (3, 3, [Entity("in2", (52, 102, 52)), Entity("out", (53, 102, 52))]));

            EntityScanResult result = await EntityScanner.ScanVillageAsync(EntitiesDirectory, village, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(["in", "in2"], result.Entities.Select(e => e.Id));
        }

        [Fact]
        public async Task ScanVillageAsync_VillageWithoutRange_ReturnsEmptyAndReportsCompletion()
        {
            CreateEntityFiles((0, 0, [Entity("minecraft:cow", (0, 0, 0))]));
            var progress = new RecordingProgress();

            // 建物の無い村は範囲が決まらない
            var village = new VillageInfo(TestMCA.CreateVillageNbt(1, "NoBuildings", []));
            Assert.False(village.HasRange);

            EntityScanResult result = await EntityScanner.ScanVillageAsync(EntitiesDirectory, village, progress, TestContext.Current.CancellationToken);

            Assert.Empty(result.Entities);
            Assert.Equal(100, Assert.Single(progress.Reports).ProgressValue);
        }

        [Fact]
        public async Task ScanVillageAsync_CanceledVillageWithoutRange_ReturnsCanceled()
        {
            var village = new VillageInfo(TestMCA.CreateVillageNbt(1, "NoBuildings", []));
            var progress = new RecordingProgress();
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            // 範囲が無い村でも、キャンセル済みならキャンセルとして返す（完了は知らせない）
            Assert.True((await EntityScanner.ScanVillageAsync(EntitiesDirectory, village, progress, cancellation.Token)).IsCanceled);
            Assert.Empty(progress.Reports);
        }
    }
}
