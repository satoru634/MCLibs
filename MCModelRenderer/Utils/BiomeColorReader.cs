using System.Text.Json;
using OpenCvSharp;

namespace MCModelRenderer.Utils
{
    /// <summary>
    /// バイオームの色（0xRRGGBB）
    /// </summary>
    /// <param name="Grass">草の色</param>
    /// <param name="Foliage">葉の色</param>
    /// <param name="Water">水の色</param>
    internal sealed record BiomeColors(int Grass, int Foliage, int Water)
    {
        /// <summary>
        /// バイオームが分からないときの色（平原と同じ）
        /// </summary>
        public static readonly BiomeColors Default = new BiomeColors(0x91BD59, 0x77AB2F, 0x3F76E4);
    }

    /// <summary>
    /// バイオームの定義（data/&lt;名前空間&gt;/worldgen/biome）から、草・葉・水の色を求める
    /// </summary>
    /// <remarks>
    /// スレッドセーフではない。
    /// </remarks>
    /// <param name="jars">jar の読み込み部品</param>
    internal sealed class BiomeColorReader(ResourceJars jars)
    {
        /// <summary>
        /// カラーマップの1辺の長さ
        /// </summary>
        private const int ColormapSize = 256;

        /// <summary>
        /// カラーマップの画素（0xRRGGBB。ファイル名 → 画素。無い・読めないときは null）
        /// </summary>
        private readonly Dictionary<string, int[]?> _colormaps = [];

        /// <summary>
        /// バイオームの色を求める。
        /// </summary>
        /// <param name="biome">バイオームの ID（例: minecraft:plains）</param>
        /// <returns>色。定義が無い（データパックのバイオームなど）ときは <see cref="BiomeColors.Default"/></returns>
        public BiomeColors Read(string biome)
        {
            int colon = biome.IndexOf(':');
            string nameSpace = (colon <= 0) ? "minecraft" : biome[..colon];
            byte[]? data = (biome.Length > 0) ? jars.Read($"data/{nameSpace}/worldgen/biome/{biome[(colon + 1)..]}.json") : null;
            if (BlockTextureResolver.ParseObject(data) is not JsonElement root)
            {
                return BiomeColors.Default;
            }

            JsonElement? effects = BlockTextureResolver.Get(root, "effects", JsonValueKind.Object);
            double temperature = GetNumber(root, "temperature", 0.8);
            double downfall = GetNumber(root, "downfall", 0.4);
            int grass = GetColor(effects, "grass_color") ?? ReadColormap("grass", temperature, downfall) ?? BiomeColors.Default.Grass;
            int foliage = GetColor(effects, "foliage_color") ?? ReadColormap("foliage", temperature, downfall) ?? BiomeColors.Default.Foliage;
            int water = GetColor(effects, "water_color") ?? BiomeColors.Default.Water;

            grass = BlockTextureResolver.Get(effects, "grass_color_modifier", JsonValueKind.String)?.GetString() switch
            {
                // ゲームでは場所によって2色のどちらかになる。広いほうの色にする
                "swamp" => 0x6A7039,
                "dark_forest" => ((grass & 0xFEFEFE) + 0x28340A) >> 1,
                _ => grass,
            };
            return new BiomeColors(grass, foliage, water);
        }

        /// <summary>
        /// 気温と降水量から、カラーマップの色を引く。
        /// </summary>
        /// <returns>色。カラーマップが読めないときは null</returns>
        private int? ReadColormap(string name, double temperature, double downfall)
        {
            if (!_colormaps.TryGetValue(name, out int[]? pixels))
            {
                using Mat<Vec4b>? image = BlockColorProvider.DecodeImage(jars.Read($"assets/minecraft/textures/colormap/{name}.png"));
                if ((image != null) && (image.Width == ColormapSize) && (image.Height == ColormapSize))
                {
                    image.GetArray(out Vec4b[] bgra);
                    pixels = Array.ConvertAll(bgra, pixel => (pixel.Item2 << 16) | (pixel.Item1 << 8) | pixel.Item0);
                }

                _colormaps[name] = pixels;
            }

            temperature = Math.Clamp(temperature, 0, 1);
            downfall = Math.Clamp(downfall, 0, 1) * temperature;
            int x = (int)((1 - temperature) * (ColormapSize - 1));
            int y = (int)((1 - downfall) * (ColormapSize - 1));
            return pixels?[(y * ColormapSize) + x];
        }

        /// <summary>
        /// 色（整数）を読む。
        /// </summary>
        private static int? GetColor(JsonElement? effects, string key)
        {
            return (BlockTextureResolver.Get(effects, key, JsonValueKind.Number) is JsonElement value) && value.TryGetInt32(out int color) ? (color & 0xFFFFFF) : null;
        }

        /// <summary>
        /// 数を読む。
        /// </summary>
        private static double GetNumber(JsonElement root, string key, double defaultValue)
        {
            return (BlockTextureResolver.Get(root, key, JsonValueKind.Number) is JsonElement value) && value.TryGetDouble(out double number) ? number : defaultValue;
        }
    }
}
