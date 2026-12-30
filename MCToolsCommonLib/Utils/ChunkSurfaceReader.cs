using fNbt;
using fNbt.Tags;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;

namespace MCToolsCommonLib.Utils
{
    /// <summary>
    /// ブロックのリージョンファイル（region/r.&lt;x&gt;.&lt;z&gt;.mca）のチャンクから、上から見たときのブロックを読む（地図を描くため）
    /// </summary>
    /// <remarks>
    /// Minecraft 1.18 以降の形式だけを読む。チャンクの NBT は <see cref="MCRegion.TryGetChunkData"/> で取得する。
    /// </remarks>
    public static class ChunkSurfaceReader
    {
        /// <summary>
        /// 水のブロック（水面の列の <see cref="SurfaceColumn.Block"/> は、いつもこれにする）
        /// </summary>
        public static readonly BlockState Water = new BlockState("minecraft:water");

        /// <summary>
        /// section の1辺の長さ（ブロック）
        /// </summary>
        private const int SectionSize = 16;

        /// <summary>
        /// section のブロックの数
        /// </summary>
        private const int BlocksPerSection = SectionSize * SectionSize * SectionSize;

        /// <summary>
        /// section のバイオームの数（4×4×4 ブロックごとに1つ）
        /// </summary>
        private const int BiomesPerSection = 4 * 4 * 4;

        /// <summary>
        /// 空気のブロック
        /// </summary>
        private static readonly HashSet<string> AirBlocks = ["minecraft:air", "minecraft:cave_air", "minecraft:void_air"];

        /// <summary>
        /// 水の中にしか無く、プロパティが無くても水に浸かっているブロック
        /// </summary>
        private static readonly HashSet<string> WaterBlocks =
            ["minecraft:water", "minecraft:seagrass", "minecraft:tall_seagrass", "minecraft:kelp", "minecraft:kelp_plant", "minecraft:bubble_column"];

        /// <summary>
        /// ブロックの、地図での扱い
        /// </summary>
        private enum BlockKind
        {
            /// <summary>
            /// 出す
            /// </summary>
            Solid,

            /// <summary>
            /// 飛ばして、下のブロックを出す
            /// </summary>
            Transparent,

            /// <summary>
            /// 水
            /// </summary>
            Water,
        }

        /// <summary>
        /// チャンクの各列の、いちばん上のブロックを読む。
        /// </summary>
        /// <remarks>
        /// <para>空気と透明なブロックは飛ばして、下のブロックを探す。水は透明にせず、水面と深さを返す。
        /// 透明なブロックが水に浸かっているとき（<c>waterlogged</c>）と、海草・昆布は、水とみなす。</para>
        /// <para>天井のあるディメンション（ネザーなど）では、そのまま読むと天井の岩盤になるので、<paramref name="maxY"/> で探し始める高さを決める。</para>
        /// </remarks>
        /// <param name="chunk">チャンクの NBT（<see cref="MCRegion.TryGetChunkData"/>）</param>
        /// <param name="isTransparent">透明なブロックか（ガラスなど、下のブロックを出すもの）。空気と水は渡さない。null なら空気だけを飛ばす</param>
        /// <param name="maxY">この高さから下を探す（null なら、いちばん上から）</param>
        /// <returns>チャンクの表面。チャンクが無い・生成が終わっていない・1.17 以前の形式・壊れているときは null</returns>
        public static ChunkSurface? Read(NbtTag? chunk, Func<BlockState, bool>? isTransparent = null, int? maxY = null)
        {
            // 生成が終わっていないチャンクは、地形がまだ途中
            if ((NbtValueReader.GetString(chunk, "Status") is not ("minecraft:full" or "full"))
                || (NbtValueReader.GetList(chunk, "sections") is not NbtList sectionTags)
                || !NbtValueReader.IsNumeric(chunk!["xPos"]) || !NbtValueReader.IsNumeric(chunk["zPos"]))
            {
                return null;
            }

            Dictionary<int, Section> sections = [];
            foreach (NbtTag tag in sectionTags)
            {
                // 壊れた section を空気とみなしたり、違う高さに置いたりすると、間違った地図になるので、チャンクごと読めないことにする
                if ((tag is not NbtCompound sectionTag) || !TryGetSectionY(sectionTag, "Y", out int sectionY))
                {
                    return null;
                }

                if (!sectionTag.Contains("block_states"))
                {
                    // 明るさの情報だけの section（ワールドの高さの外）
                    continue;
                }

                Section? section = ReadSection(NbtValueReader.GetCompound(sectionTag, "block_states"), NbtValueReader.GetCompound(sectionTag, "biomes"), isTransparent);
                if ((section == null) || !sections.TryAdd(sectionY, section))
                {
                    // 同じ高さの section が2つあるときも、どちらが正しいか分からない
                    return null;
                }
            }

            SurfaceColumn?[] columns = new SurfaceColumn?[ChunkSurface.Size * ChunkSurface.Size];
            if (sections.Count > 0)
            {
                int minY = sections.Keys.Min() * SectionSize;
                int topY = (sections.Keys.Max() * SectionSize) + SectionSize - 1;
                long[]? heights = (NbtValueReader.GetCompound(chunk, "Heightmaps")?["WORLD_SURFACE"] as NbtLongArray)?.Value;

                // ハイトマップの値は、ワールドのいちばん下（yPos）から数えた高さ。いちばん下が分からなければ使わない
                int heightBits = TryGetSectionY(chunk, "yPos", out int worldMinSectionY) ? GetHeightmapBits(heights?.Length ?? 0) : 0;
                int worldMinY = worldMinSectionY * SectionSize;
                for (int i = 0; i < columns.Length; i++)
                {
                    int startY = Math.Min(topY, maxY ?? topY);
                    if (heightBits > 0)
                    {
                        startY = Math.Min(startY, worldMinY + GetPackedValue(heights!, heightBits, i) - 1);
                    }

                    columns[i] = FindSurface(sections, i % ChunkSurface.Size, i / ChunkSurface.Size, startY, minY);
                }
            }

            return new ChunkSurface(NbtValueReader.GetInt(chunk, "xPos"), NbtValueReader.GetInt(chunk, "zPos"), columns);
        }

        /// <summary>
        /// section の Y（16 ブロック単位の高さ）を読む。
        /// </summary>
        /// <param name="tag">値の入った compound</param>
        /// <param name="key">キー</param>
        /// <param name="sectionY">section の Y（読めなければ 0）</param>
        /// <returns>読めたか（無い・数値でない・Minecraft で使える範囲（byte）の外なら false）</returns>
        private static bool TryGetSectionY(NbtTag? tag, string key, out int sectionY)
        {
            sectionY = NbtValueReader.GetInt(tag, key, int.MinValue);
            if (sectionY is >= sbyte.MinValue and <= sbyte.MaxValue)
            {
                return true;
            }

            sectionY = 0;
            return false;
        }

        /// <summary>
        /// 1列を上から下へ見て、出すブロックを探す。
        /// </summary>
        private static SurfaceColumn? FindSurface(Dictionary<int, Section> sections, int x, int z, int startY, int minY)
        {
            for (int y = startY; y >= minY; y--)
            {
                if (!sections.TryGetValue(y >> 4, out Section? section) || section.IsAllTransparent)
                {
                    // section のいちばん下まで飛ばす
                    y &= ~(SectionSize - 1);
                    continue;
                }

                int index = section.GetBlockIndex(x, y & (SectionSize - 1), z);
                switch (section.Kinds[index])
                {
                    case BlockKind.Solid:
                        return new SurfaceColumn(section.Blocks[index], y, section.GetBiome(x, y & (SectionSize - 1), z), 0);
                    case BlockKind.Water:
                        int depth = 1;
                        while ((y - depth >= minY) && IsWater(sections, x, y - depth, z))
                        {
                            depth++;
                        }

                        return new SurfaceColumn(Water, y, section.GetBiome(x, y & (SectionSize - 1), z), depth);
                }
            }

            return null;
        }

        /// <summary>
        /// その位置が水か
        /// </summary>
        private static bool IsWater(Dictionary<int, Section> sections, int x, int y, int z)
        {
            return sections.TryGetValue(y >> 4, out Section? section)
                && (section.Kinds[section.GetBlockIndex(x, y & (SectionSize - 1), z)] == BlockKind.Water);
        }

        /// <summary>
        /// section を読む。
        /// </summary>
        /// <returns>section（壊れていれば null）</returns>
        private static Section? ReadSection(NbtCompound? blockStates, NbtCompound? biomes, Func<BlockState, bool>? isTransparent)
        {
            if (NbtValueReader.GetList(blockStates, "palette") is not { Count: > 0 } palette)
            {
                return null;
            }

            List<BlockState> blockList = [];
            foreach (NbtTag tag in palette)
            {
                if (ReadBlockState(tag) is not BlockState block)
                {
                    return null;
                }

                blockList.Add(block);
            }

            BlockState[] blocks = blockList.ToArray();
            int bits = (blocks.Length == 1) ? 0 : Math.Max(4, GetBitCount(blocks.Length));
            long[] data = (blockStates?["data"] as NbtLongArray)?.Value ?? [];
            if (!IsValidData(data, bits, BlocksPerSection, blocks.Length))
            {
                return null;
            }

            // バイオームは色付けにしか使わないので、読めなくても地形は出す
            string[] biomeNames = NbtValueReader.GetList(biomes, "palette")?.Select(tag => (tag as NbtString)?.Value ?? "").ToArray() ?? [];
            int biomeBits = (biomeNames.Length <= 1) ? 0 : GetBitCount(biomeNames.Length);
            long[] biomeData = (biomes?["data"] as NbtLongArray)?.Value ?? [];
            if (!IsValidData(biomeData, biomeBits, BiomesPerSection, biomeNames.Length))
            {
                biomeNames = [];
                biomeBits = 0;
            }

            return new Section(blocks, blocks.Select(block => GetKind(block, isTransparent)).ToArray(), data, bits, biomeNames, biomeData, biomeBits);
        }

        /// <summary>
        /// palette の要素からブロックの状態を読む。
        /// </summary>
        /// <returns>ブロックの状態（ID が無い・プロパティが文字列でないなど、壊れていれば null）</returns>
        private static BlockState? ReadBlockState(NbtTag tag)
        {
            string name = NbtValueReader.GetString(tag, "Name");
            if (name.Length == 0)
            {
                return null;
            }

            switch (tag["Properties"])
            {
                case null:
                    return new BlockState(name);
                case NbtCompound properties when properties.All(property => property is NbtString):
                    return new BlockState(name, properties.OfType<NbtString>().ToDictionary(property => property.Name!, property => property.Value));
                default:
                    return null;
            }
        }

        /// <summary>
        /// ブロックの、地図での扱いを決める。
        /// </summary>
        private static BlockKind GetKind(BlockState block, Func<BlockState, bool>? isTransparent)
        {
            if (AirBlocks.Contains(block.Name))
            {
                return BlockKind.Transparent;
            }

            if (WaterBlocks.Contains(block.Name))
            {
                return BlockKind.Water;
            }

            if (isTransparent?.Invoke(block) != true)
            {
                return BlockKind.Solid;
            }

            return (block.Properties.GetValueOrDefault("waterlogged") == "true") ? BlockKind.Water : BlockKind.Transparent;
        }

        /// <summary>
        /// ハイトマップの1個あたりのビット数を、配列の長さ（256 個を、long をまたがずに詰めた長さ）から求める。
        /// </summary>
        /// <remarks>
        /// ビット数はワールドの高さで変わる（高さ 384 なら 9、704 なら 10）。11 ビットと 12 ビットは同じ長さになり区別できないので、
        /// 1つに決まる 10 ビットまでにする（それより高いワールドは、ハイトマップを使わずに上から探す）。
        /// </remarks>
        /// <param name="length">配列の長さ</param>
        /// <returns>ビット数（決められなければ 0）</returns>
        private static int GetHeightmapBits(int length)
        {
            for (int bits = 5; bits <= 10; bits++)
            {
                if (length == GetPackedLength(bits, ChunkSurface.Size * ChunkSurface.Size))
                {
                    return bits;
                }
            }

            return 0;
        }

        /// <summary>
        /// count 種類を区別するのに要るビット数（⌈log₂(count)⌉）
        /// </summary>
        private static int GetBitCount(int count) => 32 - int.LeadingZeroCount(count - 1);

        /// <summary>
        /// count 個を、long をまたがずに詰めたときの配列の長さ
        /// </summary>
        private static int GetPackedLength(int bits, int count)
        {
            int valuesPerLong = 64 / bits;
            return (count + valuesPerLong - 1) / valuesPerLong;
        }

        /// <summary>
        /// long をまたがずに詰めた配列から、index 番目の値を取り出す。
        /// </summary>
        private static int GetPackedValue(long[] data, int bits, int index)
        {
            int valuesPerLong = 64 / bits;
            return (int)(((ulong)data[index / valuesPerLong] >> ((index % valuesPerLong) * bits)) & ((1UL << bits) - 1));
        }

        /// <summary>
        /// 詰めた配列の長さが合い、どの値も palette の中を指しているか（1種類だけのとき（0 ビット）は、配列を使わない）
        /// </summary>
        private static bool IsValidData(long[] data, int bits, int count, int paletteCount)
        {
            if (bits == 0)
            {
                return true;
            }

            if (data.Length != GetPackedLength(bits, count))
            {
                return false;
            }

            // 1つの section に 4096 個あるので、LINQ を使わずに調べる
            for (int i = 0; i < count; i++)
            {
                if (GetPackedValue(data, bits, i) >= paletteCount)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 1つの section（16×16×16 ブロック）
        /// </summary>
        /// <param name="Blocks">ブロックの palette</param>
        /// <param name="Kinds">palette の要素ごとの、地図での扱い</param>
        /// <param name="Data">ブロックの palette の番号を詰めた配列</param>
        /// <param name="Bits">ブロック1個あたりのビット数（1種類だけなら 0）</param>
        /// <param name="Biomes">バイオームの palette（分からなければ空）</param>
        /// <param name="BiomeData">バイオームの palette の番号を詰めた配列</param>
        /// <param name="BiomeBits">バイオーム1個あたりのビット数（1種類だけなら 0）</param>
        private sealed record Section(BlockState[] Blocks, BlockKind[] Kinds, long[] Data, int Bits, string[] Biomes, long[] BiomeData, int BiomeBits)
        {
            /// <summary>
            /// 飛ばすブロックだけか
            /// </summary>
            public bool IsAllTransparent { get; } = Kinds.All(kind => kind == BlockKind.Transparent);

            /// <summary>
            /// section の中の位置（0～15）のブロックの、palette の番号
            /// </summary>
            public int GetBlockIndex(int x, int y, int z) => (Bits == 0) ? 0 : GetPackedValue(Data, Bits, (((y * SectionSize) + z) * SectionSize) + x);

            /// <summary>
            /// section の中の位置（0～15）のバイオーム（分からなければ空文字）
            /// </summary>
            public string GetBiome(int x, int y, int z)
            {
                if (Biomes.Length == 0)
                {
                    return "";
                }

                return Biomes[(BiomeBits == 0) ? 0 : GetPackedValue(BiomeData, BiomeBits, ((((y / 4) * 4) + (z / 4)) * 4) + (x / 4))];
            }
        }
    }
}
