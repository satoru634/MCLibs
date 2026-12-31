using System.Globalization;
using System.IO;
using fNbt;
using MCALib.Data;
using MCALib.Resources;
using MCALib.Utils.Format;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;
using MCToolsCommonLib.Utils;

namespace MCALib.Utils
{
    /// <summary>
    /// エンティティファイル（<c>entities/r.&lt;X&gt;.&lt;Z&gt;.mca</c>）から、箱の範囲にいるすべてのエンティティを読む
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>範囲にかかるリージョンファイルの、範囲にかかるチャンクだけを読む。結果は保存しない（キャッシュを作らない）。</item>
    /// <item>範囲の判定は、村人の読み込み（<see cref="VillagerInfoGenerator.SelectVillagers"/>）と同じく、座標（<c>Pos</c>）を四捨五入した整数が
    /// X・Y・Z とも範囲の両端を含む内側にあるかで決める。</item>
    /// <item>キャンセルは結果で知らせる（別のスレッドの処理から例外を出すと、デバッガーがそこで止まるため）。</item>
    /// <item>乗り物に乗っているエンティティ（<c>Passengers</c>）も、乗り物の種類を問わず入れ子までたどり、1体ずつ自分の座標で判定する。</item>
    /// </list>
    /// </remarks>
    public static class EntityScanner
    {
        /// <summary>
        /// 1リージョンのチャンクの数（1辺）
        /// </summary>
        private const int ChunksPerRegion = 32;

        /// <summary>
        /// 1チャンクのブロックの数（1辺）
        /// </summary>
        private const int BlocksPerChunk = 16;

        /// <summary>
        /// たどる乗り物の入れ子の深さの上限（壊れたデータでスタックが溢れないようにする）
        /// </summary>
        public const int MaxPassengerDepth = 64;

        /// <summary>
        /// 村の範囲にいるエンティティを読む。
        /// </summary>
        /// <param name="entitiesDirectory">エンティティファイルのフォルダ（読み込んでいるディメンションの <c>entities</c>）</param>
        /// <param name="village">村（範囲が無い村は、エンティティなしの結果を返す）</param>
        /// <param name="progress">進捗（リージョンファイルを1つ読むごとに知らせる）</param>
        /// <param name="cancellationToken">キャンセル</param>
        /// <returns>範囲内のエンティティ。キャンセルされたときは、例外にせず <see cref="EntityScanResult.IsCanceled"/> で知らせる</returns>
        static public async Task<EntityScanResult> ScanVillageAsync(string entitiesDirectory, VillageInfo village, IProgress<ProgressInfo>? progress = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(village);
            if (!village.HasRange)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    progress?.Report(new ProgressInfo(100, MCAStrings.Get("Progress_Completed")));
                }

                return new EntityScanResult([], 0, []) { IsCanceled = cancellationToken.IsCancellationRequested };
            }

            return await ScanAsync(entitiesDirectory, village.LeftTop, village.RightBottom, progress, cancellationToken);
        }

        /// <summary>
        /// 箱の範囲にいるエンティティを、別のスレッドで読む。
        /// </summary>
        /// <param name="entitiesDirectory">エンティティファイルのフォルダ</param>
        /// <param name="corner1">範囲の角の1つ（ブロック座標）</param>
        /// <param name="corner2">範囲の対角の角（ブロック座標。<paramref name="corner1"/> との大小は問わない）</param>
        /// <param name="progress">進捗</param>
        /// <param name="cancellationToken">キャンセル</param>
        /// <returns>範囲内のエンティティ。キャンセルされたときは、例外にせず <see cref="EntityScanResult.IsCanceled"/> で知らせる</returns>
        static public async Task<EntityScanResult> ScanAsync(string entitiesDirectory, Point3D corner1, Point3D corner2, IProgress<ProgressInfo>? progress = null, CancellationToken cancellationToken = default)
        {
            return await Task.Run(() => Scan(entitiesDirectory, corner1, corner2, progress, cancellationToken), CancellationToken.None);
        }

        /// <summary>
        /// 箱の範囲にいるエンティティを読む。
        /// </summary>
        /// <remarks>
        /// フォルダが無ければ、エンティティなしの結果を返す。開けない・壊れているリージョンファイル（範囲にかかるチャンクが1つでも読めないもの）は <see cref="EntityScanResult.FailedRegionFiles"/> に入れて、ほかのファイル・チャンクを読む
        /// （そのファイルで途中まで見つけたエンティティは結果に残る）。
        /// </remarks>
        /// <param name="entitiesDirectory">エンティティファイルのフォルダ</param>
        /// <param name="corner1">範囲の角の1つ（ブロック座標）</param>
        /// <param name="corner2">範囲の対角の角（ブロック座標。<paramref name="corner1"/> との大小は問わない）</param>
        /// <param name="progress">進捗（リージョンファイルを1つ読むごとと、終わったときに知らせる）</param>
        /// <param name="cancellationToken">キャンセル（チャンクを1つ読むごとに確かめる）</param>
        /// <returns>範囲内のエンティティ。キャンセルされたときは、例外にせず <see cref="EntityScanResult.IsCanceled"/> で知らせる</returns>
        static public EntityScanResult Scan(string entitiesDirectory, Point3D corner1, Point3D corner2, IProgress<ProgressInfo>? progress = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(entitiesDirectory);
            ArgumentNullException.ThrowIfNull(corner1);
            ArgumentNullException.ThrowIfNull(corner2);

            ScanContext context = new ScanContext(
                new Point3D(Math.Min(corner1.X, corner2.X), Math.Min(corner1.Y, corner2.Y), Math.Min(corner1.Z, corner2.Z)),
                new Point3D(Math.Max(corner1.X, corner2.X), Math.Max(corner1.Y, corner2.Y), Math.Max(corner1.Z, corner2.Z)),
                cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return context.CreateResult();
            }

            List<(string path, PointXZ regionPos)> regionFiles = GetRegionFiles(entitiesDirectory, context.Min, context.Max);
            for (int i = 0; i < regionFiles.Count; i++)
            {
                bool isCompleted;
                try
                {
                    isCompleted = ScanRegionFile(regionFiles[i].path, regionFiles[i].regionPos, context);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
                {
                    isCompleted = false;
                }

                if (!isCompleted)
                {
                    context.FailedRegionFiles.Add(regionFiles[i].path);
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    return context.CreateResult();
                }

                float percentage = (i + 1) / (float)regionFiles.Count;
                progress?.Report(new ProgressInfo((int)(percentage * 100.0F),
                    MCAStrings.Format("Progress_ScanEntities", i + 1, regionFiles.Count, percentage.ToString("P", CultureInfo.CurrentCulture))));
                if (cancellationToken.IsCancellationRequested)
                {
                    return context.CreateResult();
                }
            }

            progress?.Report(new ProgressInfo(100, MCAStrings.Get("Progress_Completed")));
            return context.CreateResult();
        }

        /// <summary>
        /// 範囲にかかるリージョンファイルを、リージョン座標の順（X、Z の順）に返す。
        /// </summary>
        /// <remarks>
        /// 判定に使う座標は四捨五入するので、範囲の最小の座標のちょうど1つ手前のリージョン・チャンクにいるエンティティも範囲に入り得る。そのため最小の側を1ブロック広げて探す。
        /// </remarks>
        /// <param name="entitiesDirectory">エンティティファイルのフォルダ</param>
        /// <param name="min">範囲の最小の角</param>
        /// <param name="max">範囲の最大の角</param>
        /// <returns>リージョンファイルのパスとリージョン座標</returns>
        private static List<(string path, PointXZ regionPos)> GetRegionFiles(string entitiesDirectory, Point3D min, Point3D max)
        {
            List<(string path, PointXZ regionPos)> files = new List<(string path, PointXZ regionPos)>();
            if (!Directory.Exists(entitiesDirectory))
            {
                return files;
            }

            int regionMinX = FloorDiv(min.X - 1, ChunksPerRegion * BlocksPerChunk);
            int regionMaxX = FloorDiv(max.X, ChunksPerRegion * BlocksPerChunk);
            int regionMinZ = FloorDiv(min.Z - 1, ChunksPerRegion * BlocksPerChunk);
            int regionMaxZ = FloorDiv(max.Z, ChunksPerRegion * BlocksPerChunk);
            foreach (string path in Directory.EnumerateFiles(entitiesDirectory, "r.*.*.mca", SearchOption.TopDirectoryOnly))
            {
                if (TryParseRegionFileName(path, out PointXZ regionPos) &&
                    (regionPos.X >= regionMinX) && (regionPos.X <= regionMaxX) &&
                    (regionPos.Z >= regionMinZ) && (regionPos.Z <= regionMaxZ))
                {
                    files.Add((path, regionPos));
                }
            }

            return files.OrderBy(file => file.regionPos.X).ThenBy(file => file.regionPos.Z).ToList();
        }

        /// <summary>
        /// リージョンファイルの名前（<c>r.&lt;X&gt;.&lt;Z&gt;.mca</c>）からリージョン座標を読む。
        /// </summary>
        /// <param name="path">リージョンファイルのパス</param>
        /// <param name="regionPos">リージョン座標</param>
        /// <returns>読めれば true</returns>
        private static bool TryParseRegionFileName(string path, out PointXZ regionPos)
        {
            regionPos = new PointXZ();
            string[] parts = Path.GetFileName(path).Split('.');
            if ((parts.Length != 4) || (parts[0] != "r") || (parts[3] != "mca") ||
                !int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int x) ||
                !int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int z))
            {
                return false;
            }

            regionPos = new PointXZ(x, z);
            return true;
        }

        /// <summary>
        /// リージョンファイルの、範囲にかかるチャンクのエンティティを読む。
        /// </summary>
        /// <param name="path">リージョンファイルのパス</param>
        /// <param name="regionPos">リージョン座標</param>
        /// <param name="context">読み込みの状態</param>
        /// <returns>範囲にかかるチャンクをすべて読めたときは true。読めない（壊れている）チャンクがあったときは false（ほかのチャンクは読む）。キャンセルされたら、そこまでに読んだチャンクの結果を返す</returns>
        private static bool ScanRegionFile(string path, PointXZ regionPos, ScanContext context)
        {
            int chunkMinX = FloorDiv(context.Min.X - 1, BlocksPerChunk);
            int chunkMaxX = FloorDiv(context.Max.X, BlocksPerChunk);
            int chunkMinZ = FloorDiv(context.Min.Z - 1, BlocksPerChunk);
            int chunkMaxZ = FloorDiv(context.Max.Z, BlocksPerChunk);

            bool isCompleted = true;
            using MCRegion region = new MCRegion();
            region.ReadFile(path);
            for (int localX = 0; localX < ChunksPerRegion; localX++)
            {
                int chunkX = (regionPos.X * ChunksPerRegion) + localX;
                if ((chunkX < chunkMinX) || (chunkX > chunkMaxX))
                {
                    continue;
                }

                for (int localZ = 0; localZ < ChunksPerRegion; localZ++)
                {
                    int chunkZ = (regionPos.Z * ChunksPerRegion) + localZ;
                    if ((chunkZ < chunkMinZ) || (chunkZ > chunkMaxZ))
                    {
                        continue;
                    }

                    if (context.CancellationToken.IsCancellationRequested)
                    {
                        return isCompleted;
                    }

                    if (!region.TryGetChunkData(localX, localZ, out NbtTag? chunk))
                    {
                        isCompleted = false;
                        continue;
                    }

                    AddEntities(NbtValueReader.GetList(chunk, "Entities"), null, null, 0, context);
                }
            }

            return isCompleted;
        }

        /// <summary>
        /// エンティティの一覧のうち、範囲にいるものを結果に足す（乗客も入れ子までたどる）。
        /// </summary>
        /// <param name="entities">エンティティの一覧（チャンクの <c>Entities</c>、または乗り物の <c>Passengers</c>）</param>
        /// <param name="vehicleNbt">乗り物の NBT（チャンクの直下なら null）</param>
        /// <param name="vehicle">乗り物（範囲にいて結果に入れたときだけ。それ以外は null）</param>
        /// <param name="depth">乗り物の入れ子の深さ（チャンクの直下は 0）</param>
        /// <param name="context">読み込みの状態</param>
        private static void AddEntities(NbtList? entities, NbtCompound? vehicleNbt, ScannedEntity? vehicle, int depth, ScanContext context)
        {
            if ((entities == null) || (depth > MaxPassengerDepth))
            {
                return;
            }

            foreach (NbtCompound entity in entities.OfType<NbtCompound>())
            {
                ScannedEntity? scanned = null;
                if (TryReadPosition(entity, out double x, out double y, out double z))
                {
                    if (context.IsInRange(x, y, z))
                    {
                        scanned = CreateEntity(entity, x, y, z, vehicleNbt, vehicle);
                        context.Entities.Add(scanned);
                    }
                }
                else
                {
                    context.SkippedEntityCount++;
                }

                AddEntities(NbtValueReader.GetList(entity, "Passengers"), entity, scanned, depth + 1, context);
            }

            return;
        }

        /// <summary>
        /// 見つけたエンティティを作る。
        /// </summary>
        /// <param name="entity">エンティティの NBT</param>
        /// <param name="x">X 座標</param>
        /// <param name="y">Y 座標</param>
        /// <param name="z">Z 座標</param>
        /// <param name="vehicleNbt">乗り物の NBT（乗っていなければ null）</param>
        /// <param name="vehicle">乗り物（結果にいるときだけ）</param>
        /// <returns>見つけたエンティティ</returns>
        private static ScannedEntity CreateEntity(NbtCompound entity, double x, double y, double z, NbtCompound? vehicleNbt, ScannedEntity? vehicle)
        {
            string id = NbtValueReader.GetString(entity, "id");
            return new ScannedEntity
            {
                Id = id,
                Uuid = ReadUuid(entity),
                Name = ReadName(entity, id),
                X = x,
                Y = y,
                Z = z,
                VehicleId = (vehicleNbt != null) ? NbtValueReader.GetString(vehicleNbt, "id") : "",
                VehicleUuid = (vehicleNbt != null) ? ReadUuid(vehicleNbt) : "",
                Vehicle = vehicle,
                Nbt = entity,
            };
        }

        /// <summary>
        /// エンティティの UUID（int[4]）をハイフン区切りの文字列にする（読めなければ空）。
        /// </summary>
        /// <param name="entity">エンティティの NBT</param>
        /// <returns>UUID</returns>
        private static string ReadUuid(NbtCompound entity)
        {
            return CommonLib.ConvertUUID(NbtValueReader.GetIntArray(entity, "UUID"));
        }

        /// <summary>
        /// エンティティの名前を読む（MCA の村人は村人の名前、無ければ固有名）。
        /// </summary>
        /// <param name="entity">エンティティの NBT</param>
        /// <param name="id">エンティティ ID</param>
        /// <returns>名前（無ければ空）</returns>
        private static string ReadName(NbtCompound entity, string id)
        {
            if ((id == CommonDefine.MaleVillagerEntityId) || (id == CommonDefine.FemaleVillagerEntityId))
            {
                string villagerName = ReadMcaVillagerName(entity);
                if (villagerName.Length > 0)
                {
                    return villagerName;
                }
            }

            return JsonTextComponent.ToPlainText(NbtValueReader.GetString(entity, "CustomName"));
        }

        /// <summary>
        /// MCA の村人の名前を読む（古い形式の村人も、C 形式にそろえてから読む）。
        /// </summary>
        /// <param name="entity">村人の NBT</param>
        /// <returns>村人の名前（読めなければ空）</returns>
        private static string ReadMcaVillagerName(NbtCompound entity)
        {
            try
            {
                return NbtValueReader.GetString(McaEntityNormalizer.Normalize(entity).Data, "villagerName");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 形式をそろえられない村人は、名前なし（固有名があればそれ）にする
                return "";
            }
        }

        /// <summary>
        /// エンティティの座標（<c>Pos</c>。数値3つ）を読む。
        /// </summary>
        /// <param name="entity">エンティティの NBT</param>
        /// <param name="x">X 座標</param>
        /// <param name="y">Y 座標</param>
        /// <param name="z">Z 座標</param>
        /// <returns>読めれば true（数値でない・3つ無い・非数や無限大のときは false）</returns>
        private static bool TryReadPosition(NbtCompound entity, out double x, out double y, out double z)
        {
            x = 0;
            y = 0;
            z = 0;
            NbtList? pos = NbtValueReader.GetList(entity, "Pos");
            return (pos != null) && (pos.Count >= 3) &&
                NbtValueReader.TryGetNumber(pos[0], out x) && double.IsFinite(x) &&
                NbtValueReader.TryGetNumber(pos[1], out y) && double.IsFinite(y) &&
                NbtValueReader.TryGetNumber(pos[2], out z) && double.IsFinite(z);
        }

        /// <summary>
        /// 負の数も切り捨てる割り算（例: -1 / 16 → -1）
        /// </summary>
        /// <param name="value">割られる数</param>
        /// <param name="divisor">割る数（正の数）</param>
        /// <returns>商</returns>
        private static int FloorDiv(int value, int divisor)
        {
            return (int)Math.Floor(value / (double)divisor);
        }

        /// <summary>
        /// 読み込みの状態（範囲と結果）
        /// </summary>
        private sealed class ScanContext(Point3D min, Point3D max, CancellationToken cancellationToken)
        {
            /// <summary>
            /// 範囲の最小の角
            /// </summary>
            public Point3D Min { get; } = min;

            /// <summary>
            /// 範囲の最大の角
            /// </summary>
            public Point3D Max { get; } = max;

            /// <summary>
            /// キャンセル
            /// </summary>
            public CancellationToken CancellationToken { get; } = cancellationToken;

            /// <summary>
            /// 範囲内のエンティティ
            /// </summary>
            public List<ScannedEntity> Entities { get; } = new List<ScannedEntity>();

            /// <summary>
            /// 座標が読めなかったエンティティの数
            /// </summary>
            public int SkippedEntityCount { get; set; }

            /// <summary>
            /// 開けなかったリージョンファイル
            /// </summary>
            public List<string> FailedRegionFiles { get; } = new List<string>();

            /// <summary>
            /// 今までに読んだ分の結果を作る。
            /// </summary>
            /// <returns>結果</returns>
            public EntityScanResult CreateResult()
            {
                return new EntityScanResult(Entities, SkippedEntityCount, FailedRegionFiles) { IsCanceled = CancellationToken.IsCancellationRequested };
            }

            /// <summary>
            /// 座標が範囲内か（村人の読み込みと同じく、四捨五入した整数で、両端を含めて比べる）
            /// </summary>
            /// <param name="x">X 座標</param>
            /// <param name="y">Y 座標</param>
            /// <param name="z">Z 座標</param>
            /// <returns>範囲内なら true</returns>
            public bool IsInRange(double x, double y, double z)
            {
                return IsInRange(x, Min.X, Max.X) && IsInRange(y, Min.Y, Max.Y) && IsInRange(z, Min.Z, Max.Z);
            }

            /// <summary>
            /// 1つの軸の座標が範囲内か
            /// </summary>
            /// <param name="value">座標</param>
            /// <param name="min">最小</param>
            /// <param name="max">最大</param>
            /// <returns>範囲内なら true</returns>
            private static bool IsInRange(double value, int min, int max)
            {
                double rounded = Math.Round(value);
                return (rounded >= min) && (rounded <= max);
            }
        }
    }
}
