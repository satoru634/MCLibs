using fNbt;
using fNbt.Tags;
using MCLibsTests.Helpers;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Utils;

namespace MCLibsTests.MCToolsCommonLib.Utils
{
    /// <summary>
    /// ChunkSurfaceReader（チャンクの表面の読み込み）のテスト
    /// </summary>
    public class ChunkSurfaceReaderTests
    {
        private const string Air = "minecraft:air";
        private const string Stone = "minecraft:stone";

        /// <summary>
        /// 1列だけ（どの X・Z でも同じ）のチャンクを作る。blocks は、Y = 0 から上へ並べたブロック。それより上は空気
        /// </summary>
        private static NbtCompound Column(params string[] blocks)
        {
            return TestChunk.Create(Enumerable.Range(0, (blocks.Length / 16) + 1)
                .Select(sectionY => TestChunk.Section(sectionY, (_, y, _) => ((sectionY * 16) + y < blocks.Length) ? blocks[(sectionY * 16) + y] : Air))
                .ToArray(), minSectionY: 0);
        }

        private static bool IsGlass(BlockState block) => block.Name.Contains("glass") || block.Name.Contains("fence");

        [Fact]
        public void Read_ReturnsTopBlockOfEachColumn()
        {
            // 列ごとに高さとブロックを変える（section をまたぐ。負の Y も含む）
            static int Top(int x, int z) => -20 + x + (z * 2);
            NbtCompound[] sections = [.. Enumerable.Range(-4, 6).Select(sectionY => TestChunk.Section(sectionY, (x, y, z) =>
            {
                int worldY = (sectionY * 16) + y;
                return (worldY > Top(x, z)) ? Air : (worldY == Top(x, z)) ? $"test:top{x}_{z}" : Stone;
            }))];

            ChunkSurface surface = ChunkSurfaceReader.Read(TestChunk.Create(sections, x: -3, z: 7))!;

            Assert.Equal((-3, 7), (surface.ChunkX, surface.ChunkZ));
            for (int x = 0; x < 16; x++)
            {
                for (int z = 0; z < 16; z++)
                {
                    Assert.Equal(new SurfaceColumn(new BlockState($"test:top{x}_{z}"), Top(x, z), "minecraft:plains", 0), surface[x, z]);
                }
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => surface[16, 0]);
            Assert.Throws<ArgumentOutOfRangeException>(() => surface[0, -1]);
        }

        [Theory]
        [InlineData(0)] // 2種類（下限の 4 ビット）
        [InlineData(14)] // 16種類（4 ビット）
        [InlineData(15)] // 17種類（5 ビット。long に 12 個で、余りが出る）
        [InlineData(31)] // 33種類（6 ビット）
        public void Read_PaletteBits(int extraPalette)
        {
            NbtCompound section = TestChunk.Section(0, (x, y, z) => (y <= (x + z) / 2) ? Stone : Air, extraPalette: extraPalette);

            ChunkSurface surface = ChunkSurfaceReader.Read(TestChunk.Create([section], minSectionY: 0))!;

            Assert.All(from x in Enumerable.Range(0, 16) from z in Enumerable.Range(0, 16) select (x, z),
                pos => Assert.Equal((pos.x + pos.z) / 2, surface[pos.x, pos.z]!.Y));
        }

        [Fact]
        public void Read_SingleBlockSection_HasNoData()
        {
            ChunkSurface surface = ChunkSurfaceReader.Read(TestChunk.Create([TestChunk.Section(3, (_, _, _) => Stone), TestChunk.Section(4, (_, _, _) => Air)]))!;

            Assert.Equal(63, surface[5, 5]!.Y);
        }

        [Theory]
        [InlineData(9, true)] // バニラ（高さ 384）
        [InlineData(10, true)] // Tectonic（高さ 704）
        [InlineData(11, false)] // 12 ビットと同じ長さで区別できないので、使わない
        [InlineData(12, false)]
        public void Read_StartsFromHeightmap(int bits, bool isUsed)
        {
            // ハイトマップを使ったことが分かるよう、実際より低い高さ（Y = 5～20）を入れる
            int[] heights = Enumerable.Range(0, 256).Select(i => 64 + 5 + (i % 16) + 1).ToArray();
            NbtCompound chunk = TestChunk.Create([TestChunk.Section(0, (_, _, _) => Stone), TestChunk.Section(1, (_, _, _) => Stone)], heights: (heights, bits));

            ChunkSurface surface = ChunkSurfaceReader.Read(chunk)!;

            Assert.Equal(isUsed ? 5 : 31, surface[0, 9]!.Y);
            Assert.Equal(isUsed ? 20 : 31, surface[15, 15]!.Y);
        }

        [Fact]
        public void Read_MaxY_SkipsCeiling()
        {
            // ネザーのように、天井がある
            static string Block(int y) => (y >= 120) ? "minecraft:bedrock" : (y > 40) ? Air : "minecraft:netherrack";
            NbtCompound chunk = TestChunk.Create(
                [.. Enumerable.Range(0, 8).Select(sectionY => TestChunk.Section(sectionY, (_, y, _) => Block((sectionY * 16) + y)))],
                minSectionY: 0, heights: (Enumerable.Repeat(128, 256).ToArray(), 9));

            Assert.Equal(127, ChunkSurfaceReader.Read(chunk)![0, 0]!.Y);
            Assert.Equal(new SurfaceColumn(new BlockState("minecraft:netherrack"), 40, "minecraft:plains", 0), ChunkSurfaceReader.Read(chunk, maxY: 100)![0, 0]);
            Assert.Null(ChunkSurfaceReader.Read(chunk, maxY: -1)![0, 0]);
            Assert.Equal(127, ChunkSurfaceReader.Read(chunk, maxY: 1000)![0, 0]!.Y);
        }

        [Fact]
        public void Read_SkipsAirAndTransparentBlocks()
        {
            NbtCompound chunk = Column(Stone, "minecraft:cave_air", "minecraft:glass", "minecraft:void_air");

            Assert.Equal(("minecraft:glass", 2), Top(ChunkSurfaceReader.Read(chunk)));
            Assert.Equal((Stone, 0), Top(ChunkSurfaceReader.Read(chunk, IsGlass)));
            Assert.Null(ChunkSurfaceReader.Read(Column("minecraft:glass"), IsGlass)![0, 0]);
        }

        [Fact]
        public void Read_PassesPropertiesToTransparentCheck_WithoutAirAndWater()
        {
            List<string> asked = [];
            ChunkSurfaceReader.Read(Column("minecraft:snow[layers=2]", "minecraft:water[level=0]"), block =>
            {
                asked.Add(block.ToString());
                return false;
            });

            Assert.Equal(["minecraft:snow[layers=2]"], asked);
        }

        [Fact]
        public void Read_Water_ReturnsSurfaceAndDepth()
        {
            // 水底 → 昆布・海草・透明で水に浸かったブロックは水とみなす → 水面 → ガラス。section もまたぐ
            string[] blocks = [Stone, "minecraft:kelp_plant", "minecraft:kelp[age=3]", "minecraft:oak_fence[waterlogged=true]",
                .. Enumerable.Repeat("minecraft:water[level=0]", 16), "minecraft:glass"];

            SurfaceColumn column = ChunkSurfaceReader.Read(Column(blocks), IsGlass)![3, 4]!;

            Assert.Equal(new SurfaceColumn(ChunkSurfaceReader.Water, 19, "minecraft:plains", 19), column);
        }

        [Fact]
        public void Read_WaterloggedBlocks()
        {
            // 透明でないブロックは、水に浸かっていてもそのブロックを出し、水底にもなる
            const string Slab = "minecraft:oak_slab[waterlogged=true]";
            Assert.Equal(("minecraft:oak_slab", 1), Top(ChunkSurfaceReader.Read(Column(Stone, Slab), IsGlass)));
            Assert.Equal(1, ChunkSurfaceReader.Read(Column(Slab, "minecraft:water"), IsGlass)![0, 0]!.WaterDepth);

            // 水に浸かっていない透明なブロックは飛ばす
            Assert.Equal((Stone, 0), Top(ChunkSurfaceReader.Read(Column(Stone, "minecraft:oak_fence[waterlogged=false]"), IsGlass)));

            // 水の下が空気でも、奈落でも終わる
            Assert.Equal(1, ChunkSurfaceReader.Read(Column(Air, "minecraft:water"))![0, 0]!.WaterDepth);
            Assert.Equal(2, ChunkSurfaceReader.Read(Column("minecraft:water", "minecraft:water"))![0, 0]!.WaterDepth);
        }

        [Fact]
        public void Read_Biome_IsTakenEveryFourBlocksAtSurface()
        {
            NbtCompound section = TestChunk.Section(0, (x, y, z) => (y <= x) ? Stone : Air, (x, y, z) => $"test:b{x}_{y}_{z}"); // 64種類（6 ビット）
            ChunkSurface surface = ChunkSurfaceReader.Read(TestChunk.Create([section], minSectionY: 0))!;

            Assert.Equal("test:b0_0_0", surface[3, 3]!.Biome);
            Assert.Equal("test:b1_1_2", surface[4, 8]!.Biome);
            Assert.Equal("test:b3_3_3", surface[15, 15]!.Biome);

            // 5種類（3 ビット）
            section = TestChunk.Section(0, (_, _, _) => Stone, (x, y, z) => (y == 3) ? $"test:top{x}" : "test:low");
            Assert.Equal("test:top2", ChunkSurfaceReader.Read(TestChunk.Create([section], minSectionY: 0))![8, 0]!.Biome);
        }

        [Fact]
        public void Read_BiomeUnreadable_KeepsTerrain()
        {
            NbtCompound section = TestChunk.Section(0, (_, _, _) => Stone, (x, _, _) => $"test:b{x}");
            section.Get<NbtCompound>("biomes")!.Remove("data");
            NbtCompound chunk = TestChunk.Create([section], minSectionY: 0);
            Assert.Equal(new SurfaceColumn(new BlockState(Stone), 15, "", 0), ChunkSurfaceReader.Read(chunk)![0, 0]);

            section.Remove("biomes");
            Assert.Equal("", ChunkSurfaceReader.Read(chunk)![0, 0]!.Biome);
        }

        [Fact]
        public void Read_SectionsWithoutBlocks_AreAir()
        {
            // 明るさだけの section と、抜けている section
            NbtCompound chunk = TestChunk.Create(
                [new NbtCompound { new NbtByte("Y", unchecked((byte)-5)) }, TestChunk.Section(-4, (_, _, _) => Stone), TestChunk.Section(2, (_, _, _) => Air)]);

            Assert.Equal(-49, ChunkSurfaceReader.Read(chunk)![0, 0]!.Y);
            Assert.Null(ChunkSurfaceReader.Read(TestChunk.Create([]))![0, 0]);
        }

        [Fact]
        public void Read_NotFinishedOrUnsupportedOrBroken_ReturnsNull()
        {
            NbtCompound Section() => TestChunk.Section(0, (_, y, _) => (y == 0) ? Stone : Air);
            Assert.NotNull(ChunkSurfaceReader.Read(TestChunk.Create([Section()], status: "full")));

            Assert.Null(ChunkSurfaceReader.Read(null));
            Assert.Null(ChunkSurfaceReader.Read(TestChunk.Create([Section()], status: "minecraft:features")));
            Assert.Null(ChunkSurfaceReader.Read(new NbtCompound("") { new NbtCompound("Level") { new NbtString("Status", "full") } })); // 1.17 以前

            NbtCompound noData = Section();
            noData.Get<NbtCompound>("block_states")!.Remove("data");
            NbtCompound shortData = Section();
            shortData.Get<NbtCompound>("block_states")!["data"] = new NbtLongArray("data", new long[255]);
            NbtCompound outOfPalette = Section();
            outOfPalette.Get<NbtCompound>("block_states")!["data"] = new NbtLongArray("data", Enumerable.Repeat(-1L, 256).ToArray());
            NbtCompound noPalette = Section();
            noPalette.Get<NbtCompound>("block_states")!.Remove("palette");
            Assert.All([noData, shortData, outOfPalette, noPalette], section => Assert.Null(ChunkSurfaceReader.Read(TestChunk.Create([section]))));
        }

        [Fact]
        public void Read_BrokenSectionList_ReturnsNull()
        {
            // sections の要素が compound でない
            NbtCompound chunk = TestChunk.Create([]);
            chunk["sections"] = new NbtList("sections", [new NbtString("broken")], NbtTagType.String);
            Assert.Null(ChunkSurfaceReader.Read(chunk));

            // Y が無い・数値でない
            NbtCompound section = TestChunk.Section(0, (_, _, _) => Stone);
            chunk = TestChunk.Create([section]);
            Assert.NotNull(ChunkSurfaceReader.Read(chunk));
            section["Y"] = new NbtString("Y", "0");
            Assert.Null(ChunkSurfaceReader.Read(chunk));
            section.Remove("Y");
            Assert.Null(ChunkSurfaceReader.Read(chunk));

            // block_states が compound でない（無いときは明るさだけの section なので、読める）
            section.Add(new NbtInt("Y", 0));
            section["block_states"] = new NbtString("block_states", "broken");
            Assert.Null(ChunkSurfaceReader.Read(chunk));
            section.Remove("block_states");
            Assert.NotNull(ChunkSurfaceReader.Read(chunk));
        }

        [Fact]
        public void Read_DuplicateSection_ReturnsNull()
        {
            Assert.Null(ChunkSurfaceReader.Read(TestChunk.Create([TestChunk.Section(1, (_, _, _) => Stone), TestChunk.Section(1, (_, _, _) => Air)])));
        }

        [Theory]
        [InlineData(100_000_000)]
        [InlineData(-100_000_000)]
        [InlineData(128)]
        [InlineData(-129)]
        public void Read_SectionYOutOfRange_ReturnsNull(int sectionY)
        {
            NbtCompound section = TestChunk.Section(0, (_, _, _) => Air);
            section["Y"] = new NbtInt("Y", sectionY);

            Assert.Null(ChunkSurfaceReader.Read(TestChunk.Create([section, TestChunk.Section(0, (_, _, _) => Air)])));
        }

        [Theory]
        [InlineData("xPos")]
        [InlineData("zPos")]
        public void Read_ChunkPositionUnreadable_ReturnsNull(string name)
        {
            NbtCompound chunk = TestChunk.Create([TestChunk.Section(0, (_, _, _) => Stone)]);
            chunk[name] = new NbtString(name, "1");
            Assert.Null(ChunkSurfaceReader.Read(chunk));

            chunk.Remove(name);
            Assert.Null(ChunkSurfaceReader.Read(chunk));
        }

        [Fact]
        public void Read_BrokenProperties_ReturnsNull()
        {
            NbtCompound section = TestChunk.Section(0, (_, _, _) => "minecraft:oak_fence[waterlogged=true]");
            NbtCompound chunk = TestChunk.Create([section]);
            Assert.NotNull(ChunkSurfaceReader.Read(chunk));
            NbtCompound block = section.Get<NbtCompound>("block_states")!.Get<NbtList>("palette")!.Get<NbtCompound>(0);

            block.Get<NbtCompound>("Properties")!["waterlogged"] = new NbtByte("waterlogged", 1);
            Assert.Null(ChunkSurfaceReader.Read(chunk));

            block["Properties"] = new NbtString("Properties", "broken");
            Assert.Null(ChunkSurfaceReader.Read(chunk));
        }

        [Fact]
        public void Read_WorldBottomUnreadable_DoesNotUseHeightmap()
        {
            // いちばん下の section が抜けていると、yPos が無ければハイトマップの高さの基準が分からない
            NbtCompound chunk = TestChunk.Create([TestChunk.Section(0, (_, y, _) => (y <= 9) ? Stone : Air)], heights: (Enumerable.Repeat(64 + 10, 256).ToArray(), 9));
            Assert.Equal(9, ChunkSurfaceReader.Read(chunk)![0, 0]!.Y);
            ((NbtLongArray)chunk.Get<NbtCompound>("Heightmaps")!["WORLD_SURFACE"]!).Value.AsSpan().Fill(0);
            Assert.Null(ChunkSurfaceReader.Read(chunk)![0, 0]);

            chunk.Remove("yPos");
            Assert.Equal(9, ChunkSurfaceReader.Read(chunk)![0, 0]!.Y);
        }

        private static (string Name, int Y) Top(ChunkSurface? surface) => (surface![0, 0]!.Block.Name, surface[0, 0]!.Y);
    }
}
