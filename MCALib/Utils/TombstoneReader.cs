using System.IO;
using fNbt;
using fNbt.Tags;
using MCALib.Data;
using MCToolsCommonLib.Common;
using MCToolsCommonLib.Utils;

namespace MCALib.Utils
{
    /// <summary>
    /// ワールドの墓石を読む
    /// </summary>
    /// <remarks>
    /// 位置と、埋まっているか・空いているかは <c>data/mca_graveyard.dat</c> にある。だれが眠っているかは、
    /// ブロックのリージョンファイル（<c>region/r.&lt;x&gt;.&lt;z&gt;.mca</c>）の墓石のブロックエンティティ（<c>mca:tombstone</c>）にだけある。
    /// </remarks>
    public static class TombstoneReader
    {
        /// <summary>
        /// 墓の一覧のファイル名（ワールドの data フォルダの中）
        /// </summary>
        public const string FileName = "mca_graveyard.dat";

        /// <summary>
        /// 墓石のブロックエンティティの ID
        /// </summary>
        private const string BlockEntityId = "mca:tombstone";

        /// <summary>
        /// 1 つのリージョンの 1 辺のブロック数の、2 の累乗の指数
        /// </summary>
        private const int RegionShift = 9;

        /// <summary>
        /// 1 つのチャンクの 1 辺のブロック数の、2 の累乗の指数
        /// </summary>
        private const int ChunkShift = 4;

        /// <summary>
        /// 墓石を読む。
        /// </summary>
        /// <remarks>
        /// 眠っている人を読めない墓石（リージョンファイルが無い・壊れている・ゲームがブロックを書き出す前など）は、<see cref="Tombstone.Uuid"/> と <see cref="Tombstone.Name"/> を空文字にして返す。
        /// </remarks>
        /// <param name="savePath">ワールドのセーブデータのパス</param>
        /// <returns>墓石（埋まっているものが先。ファイルが無ければ空）</returns>
        /// <exception cref="InvalidDataException"><c>mca_graveyard.dat</c> を NBT として読めないとき</exception>
        /// <exception cref="IOException"><c>mca_graveyard.dat</c> を開けないとき（ほかのプロセスが開いているなど）</exception>
        /// <exception cref="UnauthorizedAccessException"><c>mca_graveyard.dat</c> へのアクセスを拒否されたとき</exception>
        public static IReadOnlyList<Tombstone> Read(string savePath)
        {
            string path = Path.Combine(savePath, "data", FileName);
            NbtFile nbt = new NbtFile();
            try
            {
                nbt.LoadFromFile(path);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return [];
            }
            catch (Exception ex) when (ex is NbtFormatException or EndOfStreamException or InvalidCastException)
            {
                throw new InvalidDataException($"墓の一覧を読めません: {path}", ex);
            }

            NbtCompound? data = NbtValueReader.GetCompound(nbt.RootTag, "data");
            List<Tombstone> filled = ReadPositions(data, "FILLED", true);
            return [.. filled
                .GroupBy(tombstone => (X: tombstone.X >> RegionShift, Z: tombstone.Z >> RegionShift))
                .SelectMany(region => ReadOccupants(Path.Combine(savePath, "region", $"r.{region.Key.X}.{region.Key.Z}.mca"), region)),
                .. ReadPositions(data, "EMPTY", false)];
        }

        /// <summary>
        /// 墓石の位置を読む（<c>data.&lt;状態&gt;.&lt;チャンクの座標を詰めた数&gt;</c> の、座標を詰めた long の並び）。
        /// </summary>
        private static List<Tombstone> ReadPositions(NbtCompound? data, string state, bool isFilled)
        {
            return (NbtValueReader.GetCompound(data, state) ?? new NbtCompound())
                .SelectMany(chunk => chunk switch
                {
                    NbtLongArray array => array.Value,
                    NbtList list => list.OfType<NbtLong>().Select(item => item.Value),
                    _ => [],
                })
                .Distinct()
                .Select(value => new Tombstone((int)(value >> 38), (int)(value << 52 >> 52), (int)(value << 26 >> 38), isFilled))
                .ToList();
        }

        /// <summary>
        /// 1つのリージョンファイルから、墓石に眠っている人を読む。
        /// </summary>
        private static List<Tombstone> ReadOccupants(string regionPath, IEnumerable<Tombstone> tombstones)
        {
            List<Tombstone> result = tombstones.ToList();
            using MCRegion region = new MCRegion();
            try
            {
                region.ReadFile(regionPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 位置は分かっているので、だれの墓か分からないまま返す
                return result;
            }

            Dictionary<(int X, int Z), Dictionary<(int X, int Y, int Z), NbtCompound>> chunks = [];
            for (int i = 0; i < result.Count; i++)
            {
                Tombstone tombstone = result[i];
                (int X, int Z) key = (tombstone.X >> ChunkShift, tombstone.Z >> ChunkShift);
                if (!chunks.TryGetValue(key, out Dictionary<(int X, int Y, int Z), NbtCompound>? occupants))
                {
                    occupants = ReadChunk(region, key.X, key.Z);
                    chunks.Add(key, occupants);
                }

                if (occupants.TryGetValue((tombstone.X, tombstone.Y, tombstone.Z), out NbtCompound? blockEntity))
                {
                    result[i] = tombstone with
                    {
                        Uuid = CommonLib.ConvertUUID(NbtValueReader.GetIntArray(NbtValueReader.GetCompound(blockEntity, "entityData"), "UUID")),
                        Name = JsonTextComponent.ToPlainText(NbtValueReader.GetString(blockEntity, "entityName")),
                    };
                }
            }

            return result;
        }

        /// <summary>
        /// 1つのチャンクにある墓石のブロックエンティティを、位置ごとに返す（読めないチャンクなら空）。
        /// </summary>
        private static Dictionary<(int X, int Y, int Z), NbtCompound> ReadChunk(MCRegion region, int chunkX, int chunkZ)
        {
            Dictionary<(int X, int Y, int Z), NbtCompound> occupants = [];
            region.TryGetChunkData(chunkX, chunkZ, out NbtTag? chunk);
            foreach (NbtCompound blockEntity in (NbtValueReader.GetList(chunk, "block_entities") ?? new NbtList()).OfType<NbtCompound>())
            {
                if (NbtValueReader.GetString(blockEntity, "id") == BlockEntityId)
                {
                    occupants.TryAdd((NbtValueReader.GetInt(blockEntity, "x"), NbtValueReader.GetInt(blockEntity, "y"), NbtValueReader.GetInt(blockEntity, "z")), blockEntity);
                }
            }

            return occupants;
        }
    }
}
