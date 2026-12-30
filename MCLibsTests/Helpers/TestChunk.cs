using fNbt;
using fNbt.Tags;

namespace MCLibsTests.Helpers
{
    /// <summary>
    /// テスト用のブロックのチャンク（1.18 以降の形式）の NBT を作るヘルパー
    /// </summary>
    public static class TestChunk
    {
        /// <summary>
        /// チャンクを作る。
        /// </summary>
        /// <param name="sections">section（<see cref="Section"/>）</param>
        /// <param name="x">チャンクの X 座標</param>
        /// <param name="z">チャンクの Z 座標</param>
        /// <param name="minSectionY">いちばん下の section の Y</param>
        /// <param name="status">生成の状態</param>
        /// <param name="heights">WORLD_SURFACE の値（z * 16 + x の順に 256 個）とビット数（無ければハイトマップを入れない）</param>
        public static NbtCompound Create(NbtCompound[] sections, int x = 0, int z = 0, int minSectionY = -4, string status = "minecraft:full",
            (int[] Values, int Bits)? heights = null)
        {
            var chunk = new NbtCompound("")
            {
                new NbtInt("DataVersion", 3465),
                new NbtString("Status", status),
                new NbtInt("xPos", x),
                new NbtInt("yPos", minSectionY),
                new NbtInt("zPos", z),
                new NbtList("sections", sections, NbtTagType.Compound),
            };
            if (heights is (int[] values, int bits))
            {
                chunk.Add(new NbtCompound("Heightmaps") { new NbtLongArray("WORLD_SURFACE", Pack(values, bits)) });
            }

            return chunk;
        }

        /// <summary>
        /// section を作る。palette は、出てきた順に作る。
        /// </summary>
        /// <param name="y">section の Y</param>
        /// <param name="getBlock">section の中の位置（X・Y・Z。0～15）のブロック（例: minecraft:oak_slab[waterlogged=true]）</param>
        /// <param name="getBiome">4×4×4 ブロックごとの位置（X・Y・Z。0～3）のバイオーム（無ければすべて minecraft:plains）</param>
        /// <param name="extraPalette">使わないブロックを palette に足す数（ビット数を変えるため）</param>
        public static NbtCompound Section(int y, Func<int, int, int, string> getBlock, Func<int, int, int, string>? getBiome = null, int extraPalette = 0)
        {
            (List<string> blocks, int[] blockData) = CreatePalette(16, getBlock);
            blocks.AddRange(Enumerable.Range(0, extraPalette).Select(i => $"test:unused{i}"));
            (List<string> biomes, int[] biomeData) = CreatePalette(4, getBiome ?? ((_, _, _) => "minecraft:plains"));

            var blockStates = new NbtCompound("block_states") { new NbtList("palette", blocks.Select(BlockTag), NbtTagType.Compound) };
            if (blocks.Count > 1)
            {
                blockStates.Add(new NbtLongArray("data", Pack(blockData, Math.Max(4, BitCount(blocks.Count)))));
            }

            var biomeTag = new NbtCompound("biomes") { new NbtList("palette", biomes.Select(name => new NbtString(name)), NbtTagType.String) };
            if (biomes.Count > 1)
            {
                biomeTag.Add(new NbtLongArray("data", Pack(biomeData, BitCount(biomes.Count))));
            }

            return new NbtCompound { new NbtByte("Y", (byte)(sbyte)y), blockStates, biomeTag };
        }

        /// <summary>
        /// 値を、long をまたがずに詰める。
        /// </summary>
        public static long[] Pack(int[] values, int bits)
        {
            int perLong = 64 / bits;
            var data = new ulong[(values.Length + perLong - 1) / perLong];
            for (int i = 0; i < values.Length; i++)
            {
                data[i / perLong] |= (ulong)values[i] << (i % perLong * bits);
            }

            return data.Select(value => (long)value).ToArray();
        }

        private static int BitCount(int count) => (int)Math.Ceiling(Math.Log2(count));

        private static (List<string> Palette, int[] Data) CreatePalette(int size, Func<int, int, int, string> get)
        {
            var palette = new List<string>();
            var data = new int[size * size * size];
            for (int i = 0; i < data.Length; i++)
            {
                string value = get(i % size, i / (size * size), i / size % size);
                if (!palette.Contains(value))
                {
                    palette.Add(value);
                }

                data[i] = palette.IndexOf(value);
            }

            return (palette, data);
        }

        private static NbtCompound BlockTag(string text)
        {
            string[] parts = text.TrimEnd(']').Split('[');
            var tag = new NbtCompound { new NbtString("Name", parts[0]) };
            if (parts.Length > 1)
            {
                tag.Add(new NbtCompound("Properties", parts[1].Split(',').Select(pair => new NbtString(pair.Split('=')[0], pair.Split('=')[1]))));
            }

            return tag;
        }
    }
}
