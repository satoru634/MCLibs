using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using MCToolsCommonLib.BaseData;
using OpenCvSharp;

namespace MCModelRenderer.Utils
{
    /// <summary>
    /// 地図に描くための、ブロックの色を求める（バニラと MOD の jar のテクスチャの、上の面の平均の色）
    /// </summary>
    /// <remarks>
    /// <para>求めた色は <see cref="Save"/> でファイルに保存し、次に使うときに読む。jar を足したり更新したりすると、保存した色は使わずに求め直す。</para>
    /// <para>複数のスレッドから同時に使える。</para>
    /// </remarks>
    public sealed class BlockColorProvider : IDisposable
    {
        /// <summary>
        /// テクスチャが見つからないブロックの色（灰色）
        /// </summary>
        public const int UnknownColor = 0x808080;

        /// <summary>
        /// 保存するファイルの形式のバージョン（色の求め方を変えたときも増やす）
        /// </summary>
        private const int SchemaVersion = 2;

        /// <summary>
        /// 不透明とみなすアルファの最小値
        /// </summary>
        private const int OpaqueAlpha = 128;

        /// <summary>
        /// 灰色とみなす、色の成分の差の最大値（MOD のブロックに色を付けるかを決めるため）
        /// </summary>
        private const int GrayTolerance = 16;

        /// <summary>
        /// ゲームでは見えないブロック（テクスチャはアイテムのもの）
        /// </summary>
        private static readonly HashSet<string> InvisibleBlocks =
            ["minecraft:air", "minecraft:cave_air", "minecraft:void_air", "minecraft:barrier", "minecraft:light", "minecraft:structure_void"];

        /// <summary>
        /// 液体と、液体の入った大釜（テクスチャが半透明でも、透明にはしない）
        /// </summary>
        private static readonly HashSet<string> LiquidBlocks =
            ["minecraft:water", "minecraft:bubble_column", "minecraft:lava", "minecraft:water_cauldron", "minecraft:lava_cauldron"];

        /// <summary>
        /// ゲームがバイオームの色を付けるバニラのブロック
        /// </summary>
        private static readonly Dictionary<string, BlockTint> VanillaTints = new()
        {
            ["minecraft:grass_block"] = BlockTint.Grass,
            ["minecraft:grass"] = BlockTint.Grass,
            ["minecraft:short_grass"] = BlockTint.Grass,
            ["minecraft:tall_grass"] = BlockTint.Grass,
            ["minecraft:fern"] = BlockTint.Grass,
            ["minecraft:large_fern"] = BlockTint.Grass,
            ["minecraft:potted_fern"] = BlockTint.Grass,
            ["minecraft:sugar_cane"] = BlockTint.Grass,
            ["minecraft:oak_leaves"] = BlockTint.Foliage,
            ["minecraft:jungle_leaves"] = BlockTint.Foliage,
            ["minecraft:acacia_leaves"] = BlockTint.Foliage,
            ["minecraft:dark_oak_leaves"] = BlockTint.Foliage,
            ["minecraft:mangrove_leaves"] = BlockTint.Foliage,
            ["minecraft:vine"] = BlockTint.Foliage,
            ["minecraft:water"] = BlockTint.Water,
            ["minecraft:bubble_column"] = BlockTint.Water,
            ["minecraft:water_cauldron"] = BlockTint.Water,
        };

        /// <summary>
        /// ゲームがいつも同じ色を付けるバニラのブロック
        /// </summary>
        private static readonly Dictionary<string, int> VanillaFixedTints = new()
        {
            ["minecraft:spruce_leaves"] = 0x619961,
            ["minecraft:birch_leaves"] = 0x80A755,
            ["minecraft:lily_pad"] = 0x208030,
        };

        /// <summary>
        /// 色を求めている間のロック
        /// </summary>
        private readonly object _lock = new object();

        /// <summary>
        /// バニラの jar のパス
        /// </summary>
        private readonly string _vanillaJarPath;

        /// <summary>
        /// MOD のフォルダ
        /// </summary>
        private readonly string _modsPath;

        /// <summary>
        /// 色を保存するファイル
        /// </summary>
        private readonly string _cachePath;

        /// <summary>
        /// ブロックの状態 → 色
        /// </summary>
        private readonly Dictionary<string, BlockColor> _blocks = [];

        /// <summary>
        /// バイオーム → 色
        /// </summary>
        private readonly Dictionary<string, BiomeColors> _biomes = [];

        /// <summary>
        /// テクスチャ → 平均の色（読めないときは null）
        /// </summary>
        private readonly Dictionary<string, TextureColor?> _textures = [];

        /// <summary>
        /// ブロックの状態とバイオーム → 色を付けた後の色（列ごとに呼ばれるので、文字列を作らずに引けるようにする）
        /// </summary>
        private readonly Dictionary<(BlockState, string), int?> _colors = [];

        /// <summary>
        /// jar の読み込み部品
        /// </summary>
        private ResourceJars _jars;

        /// <summary>
        /// 上の面のテクスチャを探す部品
        /// </summary>
        private BlockTextureResolver _resolver;

        /// <summary>
        /// バイオームの色を求める部品
        /// </summary>
        private BiomeColorReader _biomeReader;

        /// <summary>
        /// 保存していない色があるか
        /// </summary>
        private bool _isDirty;

        /// <summary>
        /// 破棄したか
        /// </summary>
        private bool _disposed;

        /// <summary>
        /// ブロックに付ける色の種類
        /// </summary>
        private enum BlockTint
        {
            /// <summary>
            /// 付けない
            /// </summary>
            None,

            /// <summary>
            /// バイオームの草の色
            /// </summary>
            Grass,

            /// <summary>
            /// バイオームの葉の色
            /// </summary>
            Foliage,

            /// <summary>
            /// バイオームの水の色
            /// </summary>
            Water,
        }

        /// <summary>
        /// コンストラクタ（保存した色があれば読む）
        /// </summary>
        /// <param name="vanillaJarPath">バニラの jar のパス（無ければ null か空文字）</param>
        /// <param name="modsPath">MOD のフォルダ（無ければ null か空文字）</param>
        /// <param name="cachePath">色を保存するファイル</param>
        public BlockColorProvider(string? vanillaJarPath, string? modsPath, string cachePath)
        {
            _vanillaJarPath = vanillaJarPath ?? "";
            _modsPath = modsPath ?? "";
            _cachePath = cachePath;
            OpenJars();
            LoadCache();
        }

        /// <summary>
        /// 色を求めたもと（jar の一覧と、色の求め方）を表す値。変わったら、色を使って作ったものを作り直す
        /// </summary>
        internal string Fingerprint
        {
            get
            {
                lock (_lock)
                {
                    return $"{SchemaVersion}:{_jars.Fingerprint}";
                }
            }
        }

        /// <summary>
        /// 使用中などで読めない jar があり、色が正しくないかもしれないか
        /// </summary>
        internal bool HasReadError
        {
            get
            {
                lock (_lock)
                {
                    return _jars.HasReadError;
                }
            }
        }

        /// <summary>
        /// 地図に描かない（下のブロックを描く）ブロックか調べる。
        /// </summary>
        /// <param name="block">ブロックの状態</param>
        /// <returns>見えないブロック、テクスチャの不透明な画素が半分未満のブロック（ガラス・たいまつなど）、立っている板だけのブロック（草・花・つるなど）は true</returns>
        /// <exception cref="ObjectDisposedException">破棄した後に呼んだ</exception>
        public bool IsTransparent(BlockState block)
        {
            return GetColor(block, "") == null;
        }

        /// <summary>
        /// ブロックの色を取得する。
        /// </summary>
        /// <param name="block">ブロックの状態</param>
        /// <param name="biome">バイオームの ID（草・葉・水などに色を付けるため。分からなければ空文字）</param>
        /// <returns>色（0xRRGGBB）。透明なブロックは null。テクスチャが見つからないブロックは <see cref="UnknownColor"/></returns>
        /// <exception cref="ObjectDisposedException">破棄した後に呼んだ</exception>
        public int? GetColor(BlockState block, string biome)
        {
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (!_colors.TryGetValue((block, biome), out int? color))
                {
                    BlockColor blockColor = GetBlockColor(block);
                    color = blockColor.Tint switch
                    {
                        BlockTint.Grass => Multiply(blockColor.Color, GetBiomeColors(biome).Grass),
                        BlockTint.Foliage => Multiply(blockColor.Color, GetBiomeColors(biome).Foliage),
                        BlockTint.Water => Multiply(blockColor.Color, GetBiomeColors(biome).Water),
                        _ => blockColor.Color,
                    };
                    _colors[(block, biome)] = color;
                }

                return color;
            }
        }

        /// <summary>
        /// 求めた色をファイルに保存する（新しく求めた色が無ければ何もしない）。
        /// </summary>
        /// <returns>保存できない（ファイルに書けない・使用中で読めない jar があり、色が正しくないかもしれない）ときは false</returns>
        /// <exception cref="ObjectDisposedException">破棄した後に呼んだ</exception>
        public bool Save()
        {
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (!_isDirty)
                {
                    return true;
                }

                if (_jars.HasReadError)
                {
                    return false;
                }

                try
                {
                    var cache = new CacheFile { SchemaVersion = SchemaVersion, Fingerprint = _jars.Fingerprint, Blocks = _blocks, Biomes = _biomes };
                    SafeFileWriter.Write(_cachePath, JsonSerializer.SerializeToUtf8Bytes(cache));
                    _isDirty = false;
                    return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// 覚えている色と保存したファイルを消し、jar を読み直して求め直すようにする。
        /// </summary>
        /// <returns>ファイルを消せなかったときは false</returns>
        /// <exception cref="ObjectDisposedException">破棄した後に呼んだ</exception>
        public bool ClearCache()
        {
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _blocks.Clear();
                _biomes.Clear();
                _textures.Clear();
                _colors.Clear();
                _isDirty = false;
                _jars.Dispose();
                OpenJars();
                return DeleteCacheFile(_cachePath);
            }
        }

        /// <summary>
        /// 保存したファイルを消す。
        /// </summary>
        /// <param name="cachePath">色を保存したファイル</param>
        /// <returns>消した・無かったときは true</returns>
        public static bool DeleteCacheFile(string cachePath)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Delete(cachePath);
                    return true;
                }
                catch (DirectoryNotFoundException)
                {
                    return true;
                }
                catch (IOException ex) when (SafeFileWriter.IsFileInUse(ex) && (attempt < SafeFileWriter.Attempts))
                {
                    SafeFileWriter.WaitForRetry([cachePath]);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// 開いている jar を閉じる（求めた色は保存しない。残すときは先に <see cref="Save"/> を呼ぶ）。
        /// </summary>
        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                _jars.Dispose();
            }
        }

        /// <summary>
        /// PNG を BGRA の画像にする。
        /// </summary>
        /// <param name="data">PNG（null なら null を返す）</param>
        /// <returns>画像。読めないときは null</returns>
        internal static Mat<Vec4b>? DecodeImage(byte[]? data)
        {
            if ((data == null) || (data.Length == 0))
            {
                return null;
            }

            try
            {
                using Mat image = Cv2.ImDecode(data, ImreadModes.Unchanged);
                if (image.Empty())
                {
                    return null;
                }

                using var bytes = new Mat();
                image.ConvertTo(bytes, MatType.CV_8U, (image.Depth() == MatType.CV_16U) ? (1 / 257.0) : 1);
                using var bgra = new Mat();
                switch (bytes.Channels())
                {
                    case 1:
                        Cv2.CvtColor(bytes, bgra, ColorConversionCodes.GRAY2BGRA);
                        if (FindTransparentGray(data) is int gray)
                        {
                            // OpenCV は、グレーの画像の透明色を無視する
                            using var mask = new Mat();
                            Cv2.Compare(image, new Scalar(gray), mask, CmpType.EQ);
                            bgra.SetTo(Scalar.All(0), mask);
                        }

                        break;
                    case 3:
                        Cv2.CvtColor(bytes, bgra, ColorConversionCodes.BGR2BGRA);
                        break;
                    default:
                        bytes.CopyTo(bgra);
                        break;
                }

                return new Mat<Vec4b>(bgra.Clone());
            }
            catch (OpenCVException)
            {
                return null;
            }
        }

        /// <summary>
        /// グレーの PNG の、透明色（<c>tRNS</c> チャンク）を探す。
        /// </summary>
        /// <param name="png">PNG</param>
        /// <returns>OpenCV で読んだ画素での値（8 ビット未満の画像は 0～255 に広げた値）。透明色が無ければ null</returns>
        private static int? FindTransparentGray(ReadOnlySpan<byte> png)
        {
            const int SignatureLength = 8;
            const int BitDepthOffset = 24;
            for (int offset = SignatureLength; offset + 10 <= png.Length;)
            {
                // チャンク：長さ（4 バイト）・名前（4 バイト）・内容・CRC（4 バイト）
                int length = BinaryPrimitives.ReadInt32BigEndian(png[offset..]);
                ReadOnlySpan<byte> type = png.Slice(offset + 4, 4);
                if (type.SequenceEqual("tRNS"u8))
                {
                    int value = BinaryPrimitives.ReadUInt16BigEndian(png[(offset + 8)..]);
                    int bitDepth = png[BitDepthOffset];
                    return (bitDepth < 8) ? (value * 255 / ((1 << bitDepth) - 1)) : value;
                }

                if ((length < 0) || (length > png.Length - offset) || type.SequenceEqual("IDAT"u8))
                {
                    return null;
                }

                offset += length + 12;
            }

            return null;
        }

        /// <summary>
        /// 色を掛ける。
        /// </summary>
        /// <param name="color">元の色（透明なら null）</param>
        /// <param name="tint">掛ける色</param>
        /// <returns>掛けた色。元の色が null なら null</returns>
        internal static int? Multiply(int? color, int tint)
        {
            if (color is not int value)
            {
                return null;
            }

            int Channel(int shift) => (((value >> shift) & 0xFF) * ((tint >> shift) & 0xFF) / 255) << shift;
            return Channel(16) | Channel(8) | Channel(0);
        }

        /// <summary>
        /// jar の読み込み部品を作る。
        /// </summary>
        [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_jars), nameof(_resolver), nameof(_biomeReader))]
        private void OpenJars()
        {
            _jars = new ResourceJars(_vanillaJarPath, _modsPath);
            _resolver = new BlockTextureResolver(_jars);
            _biomeReader = new BiomeColorReader(_jars);
        }

        /// <summary>
        /// 保存した色を読む。無い・壊れている・jar が変わったときは何もしない。
        /// </summary>
        private void LoadCache()
        {
            try
            {
                using var stream = new FileStream(_cachePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                CacheFile? cache = JsonSerializer.Deserialize<CacheFile>(stream);
                if ((cache?.SchemaVersion != SchemaVersion) || (cache.Fingerprint != _jars.Fingerprint) || (cache.Blocks == null) || (cache.Biomes == null)
                    || cache.Biomes.Values.Contains(null!))
                {
                    return;
                }

                foreach ((string block, BlockColor color) in cache.Blocks)
                {
                    _blocks[block] = color;
                }

                foreach ((string biome, BiomeColors colors) in cache.Biomes)
                {
                    _biomes[biome] = colors;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // 読めなければ、求め直す
            }
        }

        /// <summary>
        /// バイオームの色を取得する（初めてのバイオームなら求める）。
        /// </summary>
        private BiomeColors GetBiomeColors(string biome)
        {
            if (!_biomes.TryGetValue(biome, out BiomeColors? colors))
            {
                colors = _biomeReader.Read(biome);
                _biomes[biome] = colors;
                _isDirty = true;
            }

            return colors;
        }

        /// <summary>
        /// ブロックの色（バイオームの色を付ける前）を取得する（初めての状態なら求める）。
        /// </summary>
        private BlockColor GetBlockColor(BlockState block)
        {
            string key = block.ToString();
            if (!_blocks.TryGetValue(key, out BlockColor color))
            {
                color = CreateBlockColor(block);
                _blocks[key] = color;
                _isDirty = true;
            }

            return color;
        }

        /// <summary>
        /// ブロックの色（バイオームの色を付ける前）を求める。
        /// </summary>
        private BlockColor CreateBlockColor(BlockState block)
        {
            if (InvisibleBlocks.Contains(block.Name))
            {
                return new BlockColor(null, BlockTint.None);
            }

            if ((_resolver.Find(block) is not TopTexture top) || (GetTextureColor(top.Texture) is not TextureColor texture))
            {
                return new BlockColor(UnknownColor, BlockTint.None);
            }

            if ((!texture.IsOpaque || top.IsUpright) && !LiquidBlocks.Contains(block.Name))
            {
                // 立っている板だけのブロック（草など）を描くと、地面が1ブロックごとにでこぼこに見えるので、下のブロックを描く
                return new BlockColor(null, BlockTint.None);
            }

            if (!top.IsTinted)
            {
                return new BlockColor(texture.Color, BlockTint.None);
            }

            if (VanillaFixedTints.TryGetValue(block.Name, out int tint))
            {
                return new BlockColor(Multiply(texture.Color, tint), BlockTint.None);
            }

            return new BlockColor(texture.Color, GetTint(block.Name, top.Texture, texture.Color));
        }

        /// <summary>
        /// ブロックに付ける色の種類を決める。
        /// </summary>
        /// <remarks>
        /// MOD のブロックは、付ける色がプログラムの中にあって分からないので、テクスチャが灰色のときだけ、ブロックとテクスチャの名前から推測する
        /// （紅葉などのように、テクスチャに色が付いているブロックには付けない）。
        /// </remarks>
        private static BlockTint GetTint(string blockName, string texture, int color)
        {
            if (blockName.StartsWith("minecraft:", StringComparison.Ordinal))
            {
                return VanillaTints.GetValueOrDefault(blockName);
            }

            int red = (color >> 16) & 0xFF;
            int green = (color >> 8) & 0xFF;
            int blue = color & 0xFF;
            if (Math.Max(red, Math.Max(green, blue)) - Math.Min(red, Math.Min(green, blue)) > GrayTolerance)
            {
                return BlockTint.None;
            }

            bool Contains(string word) => blockName.Contains(word, StringComparison.Ordinal) || texture.Contains(word, StringComparison.Ordinal);
            if (Contains("leaves") || Contains("vine"))
            {
                return BlockTint.Foliage;
            }

            return (Contains("grass") || Contains("fern")) ? BlockTint.Grass : BlockTint.None;
        }

        /// <summary>
        /// テクスチャの平均の色を取得する。
        /// </summary>
        /// <param name="texture">テクスチャの場所</param>
        /// <returns>平均の色。テクスチャが無い・読めないときは null</returns>
        private TextureColor? GetTextureColor(string texture)
        {
            if (!_textures.TryGetValue(texture, out TextureColor? color))
            {
                using Mat<Vec4b>? image = DecodeImage(_jars.Read(BlockTextureResolver.GetPath(texture, "textures", ".png")));
                color = (image != null) ? Average(image) : null;
                _textures[texture] = color;
            }

            return color;
        }

        /// <summary>
        /// 不透明な画素の平均の色を求める。
        /// </summary>
        /// <param name="image">画像</param>
        /// <returns>平均の色（全体が半透明なら、完全に透明な画素だけを除いた平均。水のテクスチャのため）と、画素の半分以上が不透明か</returns>
        private static TextureColor Average(Mat<Vec4b> image)
        {
            image.GetArray(out Vec4b[] pixels);
            int minAlpha = pixels.Any(pixel => pixel.Item3 >= OpaqueAlpha) ? OpaqueAlpha : 1;
            long red = 0;
            long green = 0;
            long blue = 0;
            long count = 0;
            foreach (Vec4b pixel in pixels)
            {
                if (pixel.Item3 >= minAlpha)
                {
                    blue += pixel.Item0;
                    green += pixel.Item1;
                    red += pixel.Item2;
                    count++;
                }
            }

            long divisor = Math.Max(1, count);
            return new TextureColor((int)(((red / divisor) << 16) | ((green / divisor) << 8) | (blue / divisor)), (minAlpha == OpaqueAlpha) && (count * 2 >= pixels.Length));
        }

        /// <summary>
        /// ブロックの色
        /// </summary>
        /// <param name="Color">色（0xRRGGBB。透明なら null）</param>
        /// <param name="Tint">付ける色の種類</param>
        private readonly record struct BlockColor(int? Color, BlockTint Tint);

        /// <summary>
        /// テクスチャの平均の色
        /// </summary>
        /// <param name="Color">平均の色（0xRRGGBB）</param>
        /// <param name="IsOpaque">画素の半分以上が不透明か</param>
        private sealed record TextureColor(int Color, bool IsOpaque);

        /// <summary>
        /// 保存するファイルの内容
        /// </summary>
        private sealed class CacheFile
        {
            /// <summary>
            /// 形式のバージョン
            /// </summary>
            public int SchemaVersion { get; set; }

            /// <summary>
            /// 色を求めた jar の一覧を表す値（<see cref="ResourceJars.Fingerprint"/>）
            /// </summary>
            public string Fingerprint { get; set; } = "";

            /// <summary>
            /// ブロックの状態 → 色
            /// </summary>
            public Dictionary<string, BlockColor>? Blocks { get; set; }

            /// <summary>
            /// バイオーム → 色
            /// </summary>
            public Dictionary<string, BiomeColors>? Biomes { get; set; }
        }
    }
}
