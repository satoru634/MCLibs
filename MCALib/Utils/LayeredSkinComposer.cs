using MCALib.Data;
using MCToolsCommonLib.Common;
using OpenCvSharp;

namespace MCALib.Utils
{
    /// <summary>
    /// 7.6.28-beta.1 以降の MCA Reborn の jar（7.7.x など）の組み立て方でスキンを作る。
    /// </summary>
    /// <remarks>
    /// <para>
    /// MCA 7.7.3 の <c>SkinExporter.createSkin</c>（村人のスキンを 64×64 の画像に書き出す処理）と、
    /// 目の塗り分けの <c>EyeTextureLayers</c> を移植したもの。透明な 64×64 の画像に、肌 → 顔 → 服 → 髪の順に重ねる。
    /// </para>
    /// <list type="bullet">
    /// <item>肌: <see cref="VillagerAppearance.Skin"/>（空なら <c>mca:skins/skin/&lt;性別&gt;/&lt;0〜4&gt;.png</c>。遺伝子 Skin × 5）に肌の色を掛ける。
    /// 肌の色は <see cref="VillagerAppearance.SkinColor"/> が指定されていればそれ、そうでなければ肌のカラーマップの色（横 Hemoglobin、縦 Melanin）。</item>
    /// <item>顔: 顔の一覧（jar の <c>assets/mca/eyes/normal.json</c>）から遺伝子 Face で選ぶ。顔のテクスチャを強膜・細部・虹彩に分けて重ね、虹彩に目の色を掛ける。
    /// オッドアイなら、顔の真ん中で左右に分けて別の色を掛ける。</item>
    /// <item>服: <see cref="VillagerAppearance.Clothes"/>（空なら描かない）。</item>
    /// <item>髪: 髪の層（back → base → bangs → front → extra）に髪の色を掛けて重ねる。層がどれも空なら <see cref="VillagerAppearance.Hair"/> の1枚。
    /// 層のテクスチャに <c>_overlay.png</c> があれば、色を掛けずに重ねる。</item>
    /// </list>
    /// <para>
    /// ゲームでは時間で色が変わる特性（虹色の髪 <c>mca:rainbow</c>・虹色の目 <c>mca:rainbow_eyes</c>）は、
    /// 時刻 0・エンティティ ID 0 の時点の色（<see cref="RainbowColor"/>、オッドアイの左目は <see cref="RainbowShiftedColor"/>）にする。
    /// ゾンビ化の途中の村人の肌を緑がかった色にする処理（感染の進み具合）は行わない。
    /// </para>
    /// </remarks>
    public sealed class LayeredSkinComposer : ISkinComposer
    {
        /// <summary>
        /// スキンの大きさ（幅・高さ）
        /// </summary>
        public const int SkinSize = 64;

        /// <summary>
        /// 顔の一覧の種類（MCA の <c>normal</c>）
        /// </summary>
        public const string FaceVariant = "normal";

        /// <summary>
        /// アルビノの村人のカラーマップの参照位置に掛ける倍率（MCA 7.7.x も 0.1。<see cref="LegacySkinComposer.AlbinismColormapFactor"/> と同じ）
        /// </summary>
        public const float AlbinismColormapFactor = LegacySkinComposer.AlbinismColormapFactor;

        /// <summary>
        /// 色を変えない掛け合わせの色（ARGB の白）
        /// </summary>
        public const int NoTint = unchecked((int)0xFFFFFFFF);

        /// <summary>
        /// 目の細部（まつ毛など）に掛ける色（ARGB）
        /// </summary>
        public const int DetailsTint = unchecked((int)0xFF808080);

        /// <summary>
        /// アルビノの村人の目の色（ARGB）
        /// </summary>
        public const int AlbinismEyeColor = unchecked((int)0xFFE8A0A0);

        /// <summary>
        /// 遺伝子で決まる目の色：青（ARGB）
        /// </summary>
        public const int BlueEyeColor = unchecked((int)0xFF3A98E8);

        /// <summary>
        /// 遺伝子で決まる目の色：緑（ARGB）
        /// </summary>
        public const int GreenEyeColor = unchecked((int)0xFF4CB346);

        /// <summary>
        /// 遺伝子で決まる目の色：ヘーゼル（ARGB）
        /// </summary>
        public const int HazelEyeColor = unchecked((int)0xFFC29B35);

        /// <summary>
        /// 遺伝子で決まる目の色：茶（ARGB）
        /// </summary>
        public const int BrownEyeColor = unchecked((int)0xFF7C4825);

        /// <summary>
        /// オッドアイの左目の色を決めるときに、遺伝子 Face の値に足すずれ
        /// </summary>
        public const float HeterochromiaEyeShift = 0.43F;

        /// <summary>
        /// 虹色の特性の色（ARGB）。ゲームの時刻 0・エンティティ ID 0 の時点の色（白い羊毛の色 0.9019608）
        /// </summary>
        public const int RainbowColor = unchecked((int)0xFFE6E6E6);

        /// <summary>
        /// 虹色の目の特性で、オッドアイの左目の色（ARGB）。ゲームでは右目から 200 tick ずれるため、時刻 0 では薄灰色の羊毛の色（0x9D9D97 × 0.75）になる
        /// </summary>
        public const int RainbowShiftedColor = unchecked((int)0xFF767671);

        /// <summary>
        /// 強膜（白目）とみなす画素の、RGB の最小値の下限
        /// </summary>
        private const int ScleraMinChannel = 160;

        /// <summary>
        /// 強膜（白目）とみなす画素の、RGB の最大値と最小値の差の上限
        /// </summary>
        private const int ScleraMaxChannelSpread = 32;

        /// <summary>
        /// 虹彩とみなす画素の、RGB の最大値の下限（これより暗い画素は細部）
        /// </summary>
        private const int IrisMinChannel = 32;

        /// <summary>
        /// 顔の一覧が読めないときの顔の数（MCA が一覧を読む前の処理と同じく、性別のフォルダの 22 枚から選ぶ）
        /// </summary>
        private static readonly int LegacyFaceCount = CommonDefine.MCAFaceCount;

        /// <summary>
        /// 顔のテクスチャの層（MCA の <c>EyeTextureLayers.Layer</c>）
        /// </summary>
        internal enum EyeLayer
        {
            /// <summary>強膜（白目）</summary>
            Sclera,

            /// <summary>虹彩（目の色を掛ける）</summary>
            Iris,

            /// <summary>細部（まつ毛など）</summary>
            Details,
        }

        /// <summary>
        /// 顔のテクスチャのどちら側を描くか（MCA の <c>EyeTextureLayers.Side</c>）
        /// </summary>
        internal enum EyeSide
        {
            /// <summary>両方</summary>
            Full,

            /// <summary>左目（画像の右半分。x が分け目以上）</summary>
            Left,

            /// <summary>右目（画像の左半分。x が分け目より小さい）</summary>
            Right,
        }

        /// <summary>
        /// テクスチャとカラーマップ
        /// </summary>
        private readonly SkinTextureSource _textures;

        /// <summary>
        /// 顔の一覧（並べ替え済み）
        /// </summary>
        private readonly List<string> _faces;

        /// <summary>
        /// コンストラクタ。jar から顔の一覧を読む。
        /// </summary>
        /// <param name="textures">テクスチャとカラーマップ（破棄は呼び出し側で行う）</param>
        public LayeredSkinComposer(SkinTextureSource textures)
        {
            _textures = textures;
            _faces = SortFaceTextures(textures.ReadFaceTextures(FaceVariant));
        }

        /// <summary>
        /// 顔の一覧（MCA と同じ順に並べ替えたもの。読めなかったときは空）
        /// </summary>
        public IReadOnlyList<string> FaceTextures => _faces;

        /// <inheritdoc/>
        public Mat<Vec4b> ComposeSkin(in MCAVillagerInfo data)
        {
            Mat<Vec4b> img = new Mat<Vec4b>(SkinSize, SkinSize);
            try
            {
                img.SetTo(Scalar.All(0));
                using (ResourcesTracker tracker = new ResourcesTracker())
                {
                    VillagerAppearance appearance = data.Appearance;
                    Composite(img, _textures.TryGetTexture(tracker, GetSkinTextureId(data)), GetSkinColor(data));
                    CompositeFace(img, _textures.TryGetTexture(tracker, GetFaceTextureId(data)), data);
                    if (!IsBlank(appearance.Clothes))
                    {
                        Composite(img, _textures.TryGetTexture(tracker, ToResourceId(appearance.Clothes)), NoTint);
                    }

                    CompositeHair(tracker, img, data);
                }
            }
            catch
            {
                img.Dispose();
                throw;
            }

            return img;
        }

        /// <summary>
        /// 肌のテクスチャを取得する（MCA の <c>SkinExporter.getSkin</c>）。
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <returns>テクスチャのリソース ID</returns>
        public static string GetSkinTextureId(in MCAVillagerInfo data)
        {
            VillagerAppearance appearance = data.Appearance;
            if (!IsBlank(appearance.Skin))
            {
                return ToResourceId(appearance.Skin);
            }

            int skin = (int)Math.Min(4.0F, Math.Max(0.0F, appearance.GetGene(VillagerAppearance.GeneSkin) * 5));
            return $"mca:skins/skin/{data.Gender}/{skin}.png";
        }

        /// <summary>
        /// 顔のテクスチャを取得する（MCA の <c>SkinExporter.getFace</c>・<c>FaceList.pick</c>）。
        /// </summary>
        /// <remarks>
        /// 顔の一覧の件数 × 遺伝子 Face で選ぶ。一覧には目を閉じた顔（<c>blink.png</c>）も入っているため、MCA と同じく、遺伝子の値が大きい村人は目を閉じた顔になる。
        /// 一覧が読めないときは、MCA と同じく性別のフォルダの顔（22 枚）から選ぶ。
        /// </remarks>
        /// <param name="data">村人データ</param>
        /// <returns>テクスチャのリソース ID</returns>
        public string GetFaceTextureId(in MCAVillagerInfo data)
        {
            float gene = data.Appearance.GetGene(VillagerAppearance.GeneFace);
            if (_faces.Count == 0)
            {
                int legacyIndex = (int)Math.Min(LegacyFaceCount - 1, Math.Max(0.0F, gene * LegacyFaceCount));
                return $"mca:skins/face/normal/{data.Gender}/{legacyIndex}.png";
            }

            int index = (int)Math.Min(_faces.Count - 1, Math.Max(0.0F, gene * _faces.Count));
            return ToResourceId(_faces[index]);
        }

        /// <summary>
        /// 肌の色を取得する（MCA の <c>SkinExporter.getSkinColor</c>）。
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <returns>肌の色（ARGB）</returns>
        public int GetSkinColor(in MCAVillagerInfo data)
        {
            VillagerAppearance appearance = data.Appearance;
            if (appearance.SkinColor != VillagerAppearance.DefaultSkinColor)
            {
                return appearance.SkinColor;
            }

            float factor = data.IsAlbino ? AlbinismColormapFactor : 1.0F;
            return GetColormapColor(_textures.SkinColormap,
                appearance.GetGene(VillagerAppearance.GeneMelanin) * factor,
                appearance.GetGene(VillagerAppearance.GeneHemoglobin) * factor);
        }

        /// <summary>
        /// 髪の色を取得する（MCA の <c>SkinExporter.getHairColor</c>）。
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <returns>髪の色（ARGB）。虹色の特性なら <see cref="RainbowColor"/>、染めていれば <see cref="VillagerAppearance.HairColor"/>、そうでなければ髪のカラーマップの色（横 Pheomelanin、縦 Eumelanin）</returns>
        public int GetHairColor(in MCAVillagerInfo data)
        {
            if (data.HasTrait(CommonDefine.RainbowTraitId))
            {
                return RainbowColor;
            }

            VillagerAppearance appearance = data.Appearance;
            if (appearance.IsHairDyed)
            {
                return appearance.HairColor;
            }

            float factor = data.IsAlbino ? AlbinismColormapFactor : 1.0F;
            return GetColormapColor(_textures.HairColormap,
                appearance.GetGene(VillagerAppearance.GeneEumelanin) * factor,
                appearance.GetGene(VillagerAppearance.GenePheomelanin) * factor);
        }

        /// <summary>
        /// 目の色を取得する（MCA の <c>SkinExporter.getEyeColor</c>）。
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <param name="left">左目か（オッドアイのときだけ右目と色が変わる）</param>
        /// <returns>目の色（ARGB）。遺伝子 EyeBrightness で明るさを変えたもの</returns>
        public static int GetEyeColor(in MCAVillagerInfo data, bool left)
        {
            int color;
            if (data.HasTrait(CommonDefine.RainbowEyesTraitId))
            {
                color = (left && data.IsHeterochromia) ? RainbowShiftedColor : RainbowColor;
            }
            else
            {
                color = GetStaticEyeColor(data, left);
            }

            return ApplyBrightness(color, data.Appearance.GetGene(VillagerAppearance.GeneEyeBrightness));
        }

        /// <summary>
        /// 明るさを変える前の目の色を取得する（MCA の <c>EyeTextureLayers.getStaticEyeColor</c>）。
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <param name="left">左目か</param>
        /// <returns>目の色（ARGB）。指定された色（オッドアイの左目は <see cref="VillagerAppearance.EyeColorLeft"/>）があればそれ、そうでなければ遺伝子で決まる色</returns>
        internal static int GetStaticEyeColor(in MCAVillagerInfo data, bool left)
        {
            bool shifted = left && data.IsHeterochromia;
            int dye = shifted ? data.Appearance.EyeColorLeft : data.Appearance.EyeColor;
            if (dye != VillagerAppearance.DefaultEyeColor)
            {
                return dye;
            }

            if (data.IsAlbino)
            {
                return AlbinismEyeColor;
            }

            // 遺伝子 Face の値（オッドアイの左目はずらす）の小数部で、青 → 緑 → ヘーゼル → 茶の間の色にする
            float gene = data.Appearance.GetGene(VillagerAppearance.GeneFace) + (shifted ? HeterochromiaEyeShift : 0.0F);
            float eyeColor = gene - MathF.Floor(gene);
            if (eyeColor < 0.35F)
            {
                return LerpArgb(eyeColor / 0.35F, BlueEyeColor, GreenEyeColor);
            }

            if (eyeColor < 0.70F)
            {
                return LerpArgb((eyeColor - 0.35F) / 0.35F, GreenEyeColor, HazelEyeColor);
            }

            return LerpArgb((eyeColor - 0.70F) / 0.30F, HazelEyeColor, BrownEyeColor);
        }

        /// <summary>
        /// 目の色の明るさを変える（MCA の <c>EyeTextureLayers.applyBrightness</c>）。
        /// </summary>
        /// <param name="argb">目の色（ARGB）</param>
        /// <param name="brightness">遺伝子 EyeBrightness の値（0 で暗く、0.5 でそのまま、1 で明るく）</param>
        /// <returns>明るさを変えた色（ARGB。不透明度は変えない）</returns>
        internal static int ApplyBrightness(int argb, float brightness)
        {
            float factor = 0.5F + Math.Clamp(brightness, 0.0F, 1.0F);
            int a = (argb >>> 24) & 0xFF;
            int r = ScaleChannel((argb >>> 16) & 0xFF, factor);
            int g = ScaleChannel((argb >>> 8) & 0xFF, factor);
            int b = ScaleChannel(argb & 0xFF, factor);
            return (a << 24) | (r << 16) | (g << 8) | b;
        }

        /// <summary>
        /// 2つの色の間の色を求める（Minecraft の <c>FastColor.ARGB32.lerp</c>）。
        /// </summary>
        /// <param name="delta">割合（0 で <paramref name="start"/>、1 で <paramref name="end"/>）</param>
        /// <param name="start">始めの色（ARGB）</param>
        /// <param name="end">終わりの色（ARGB）</param>
        /// <returns>間の色（ARGB）</returns>
        internal static int LerpArgb(float delta, int start, int end)
        {
            int a = LerpInt(delta, (start >>> 24) & 0xFF, (end >>> 24) & 0xFF);
            int r = LerpInt(delta, (start >> 16) & 0xFF, (end >> 16) & 0xFF);
            int g = LerpInt(delta, (start >> 8) & 0xFF, (end >> 8) & 0xFF);
            int b = LerpInt(delta, start & 0xFF, end & 0xFF);
            return (a << 24) | (r << 16) | (g << 8) | b;
        }

        /// <summary>
        /// 顔のテクスチャの画素が、指定した層に入るか調べる（MCA の <c>EyeTextureLayers.isPixelForLayer</c>）。
        /// </summary>
        /// <remarks>
        /// 不透明度がちょうど 1 の画素は、色に関係なく強膜として扱う（MCA の顔のテクスチャの目印）。
        /// </remarks>
        /// <param name="layer">層</param>
        /// <param name="alpha">不透明度</param>
        /// <param name="red">赤</param>
        /// <param name="green">緑</param>
        /// <param name="blue">青</param>
        /// <returns>層に入るなら true</returns>
        internal static bool IsPixelForLayer(EyeLayer layer, int alpha, int red, int green, int blue)
        {
            if (alpha == 0)
            {
                return false;
            }

            bool sclera = IsScleraPixel(alpha, red, green, blue);
            int max = Math.Max(red, Math.Max(green, blue));
            return layer switch
            {
                EyeLayer.Sclera => sclera,
                EyeLayer.Iris => !sclera && (max >= IrisMinChannel),
                _ => !sclera && (max < IrisMinChannel),
            };
        }

        /// <summary>
        /// 下の画素に、色を掛けた上の画素を重ねる（MCA の <c>SkinExporter.compositePixel</c>）。
        /// </summary>
        /// <remarks>
        /// 上の画素の RGB と不透明度に掛ける色の成分を掛け（整数で 255 で割る）、不透明なら置き換え、半透明なら下の画素と混ぜる。
        /// </remarks>
        /// <param name="basePixel">下の画素（BGRA）</param>
        /// <param name="overPixel">上の画素（BGRA）</param>
        /// <param name="tint">掛ける色（ARGB）</param>
        /// <returns>重ねた画素（BGRA）</returns>
        internal static Vec4b BlendPixel(Vec4b basePixel, Vec4b overPixel, int tint)
        {
            int tr = (tint >> 16) & 0xFF;
            int tg = (tint >> 8) & 0xFF;
            int tb = tint & 0xFF;
            int ta = (tint >> 24) & 0xFF;

            int overAlpha = overPixel.Item3;
            if (overAlpha == 0)
            {
                return basePixel;
            }

            int overR = (overPixel.Item2 * tr) / 255;
            int overG = (overPixel.Item1 * tg) / 255;
            int overB = (overPixel.Item0 * tb) / 255;
            int overA = (overAlpha * ta) / 255;
            if (overA == 0)
            {
                return basePixel;
            }

            if (overA == 255)
            {
                return new Vec4b((byte)overB, (byte)overG, (byte)overR, 255);
            }

            int baseAlpha = basePixel.Item3;
            int outAlpha = overA + (baseAlpha * (255 - overA)) / 255;
            if (outAlpha <= 0)
            {
                return basePixel;
            }

            int outR = ((overR * overA) + (basePixel.Item2 * baseAlpha * (255 - overA) / 255)) / outAlpha;
            int outG = ((overG * overA) + (basePixel.Item1 * baseAlpha * (255 - overA) / 255)) / outAlpha;
            int outB = ((overB * overA) + (basePixel.Item0 * baseAlpha * (255 - overA) / 255)) / outAlpha;
            return new Vec4b((byte)outB, (byte)outG, (byte)outR, (byte)outAlpha);
        }

        /// <summary>
        /// 顔の一覧を、MCA と同じ順に並べ替える（MCA の <c>FaceList</c>）。
        /// </summary>
        /// <remarks>
        /// パスが <c>skins/face/</c> で始まらないものは除く。並べ替えは <see cref="CompareIdentifiers"/> の順で、同じ順位のものは元の順を保つ。
        /// </remarks>
        /// <param name="identifiers">顔のテクスチャのリソース ID</param>
        /// <returns>並べ替えた一覧</returns>
        internal static List<string> SortFaceTextures(IEnumerable<string> identifiers)
        {
            return identifiers
                .Where(identifier => GetResourcePath(identifier).StartsWith("skins/face/", StringComparison.Ordinal))
                .Order(Comparer<string>.Create(CompareIdentifiers))
                .ToList();
        }

        /// <summary>
        /// テクスチャのリソース ID を比べる（MCA の <c>SkinListEntry.compareIdentifiers</c>）。
        /// </summary>
        /// <remarks>
        /// 最後の <c>/</c> より後の数字を数として比べる（<c>2.png</c> は <c>10.png</c> より前）。どちらかに数字が無ければ、文字列として比べる。
        /// </remarks>
        /// <param name="a">リソース ID</param>
        /// <param name="b">リソース ID</param>
        /// <returns>a が前なら負、後なら正、同じなら 0</returns>
        internal static int CompareIdentifiers(string a, string b)
        {
            string numA = GetDigits(a);
            string numB = GetDigits(b);
            if ((numA.Length == 0) || (numB.Length == 0))
            {
                return string.CompareOrdinal(a, b);
            }

            string normalizedA = StripLeadingZeroes(numA);
            string normalizedB = StripLeadingZeroes(numB);
            int lengthCompare = normalizedA.Length.CompareTo(normalizedB.Length);
            if (lengthCompare != 0)
            {
                return lengthCompare;
            }

            int numberCompare = string.CompareOrdinal(normalizedA, normalizedB);
            return (numberCompare != 0) ? numberCompare : string.CompareOrdinal(a, b);
        }

        /// <summary>
        /// 髪の層に重ねる上塗りのテクスチャを取得する（MCA の <c>SkinExporter.getOverlayIdentifier</c>）。
        /// </summary>
        /// <param name="identifier">髪の層のテクスチャ</param>
        /// <returns>上塗りのテクスチャ（<c>.png</c> を <c>_overlay.png</c> にしたもの）。Immersive Library のテクスチャや、<c>.png</c> で終わらないときは null</returns>
        internal static string? GetOverlayTextureId(string identifier)
        {
            if (identifier.StartsWith("immersive_library:", StringComparison.Ordinal) || !identifier.EndsWith(".png", StringComparison.Ordinal))
            {
                return null;
            }

            return ToResourceId(identifier).Replace(".png", "_overlay.png");
        }

        /// <summary>
        /// 名前空間の無いリソース ID に <c>minecraft:</c> を付ける（Minecraft の <c>ResourceLocation</c> と同じ）。
        /// </summary>
        /// <param name="identifier">リソース ID</param>
        /// <returns>名前空間付きのリソース ID</returns>
        internal static string ToResourceId(string identifier)
        {
            return identifier.Contains(':') ? identifier : $"minecraft:{identifier}";
        }

        /// <summary>
        /// 空か空白だけか調べる（MCA の <c>isBlankString</c>）。
        /// </summary>
        private static bool IsBlank(string? value)
        {
            return string.IsNullOrWhiteSpace(value);
        }

        /// <summary>
        /// リソース ID のパス（名前空間を除いた部分）を取得する。
        /// </summary>
        private static string GetResourcePath(string identifier)
        {
            int index = identifier.IndexOf(':');
            return (index >= 0) ? identifier[(index + 1)..] : identifier;
        }

        /// <summary>
        /// 最後の <c>/</c> から後の数字だけを取り出す。
        /// </summary>
        private static string GetDigits(string identifier)
        {
            int index = identifier.LastIndexOf('/');
            string name = (index >= 0) ? identifier[index..] : identifier;
            return new string(name.Where(char.IsAsciiDigit).ToArray());
        }

        /// <summary>
        /// 先頭の 0 を除く（最後の1桁は残す）。
        /// </summary>
        private static string StripLeadingZeroes(string value)
        {
            int index = 0;
            while ((index < value.Length - 1) && (value[index] == '0'))
            {
                index++;
            }

            return value[index..];
        }

        /// <summary>
        /// 色の成分に倍率を掛ける（四捨五入して 0〜255 に収める）。
        /// </summary>
        private static int ScaleChannel(int channel, float factor)
        {
            // Java の Math.round(float) と同じく、0.5 を足して切り捨てる
            return Math.Clamp((int)MathF.Floor((channel * factor) + 0.5F), 0, 255);
        }

        /// <summary>
        /// 整数の間の値を求める（Minecraft の <c>Mth.lerpInt</c>）。
        /// </summary>
        private static int LerpInt(float delta, int start, int end)
        {
            return start + (int)MathF.Floor(delta * (end - start));
        }

        /// <summary>
        /// カラーマップの色を取得する（MCA の <c>ColorPalette.getColor</c>）。
        /// </summary>
        /// <param name="colormap">カラーマップ（空なら白）</param>
        /// <param name="vertical">縦の位置（0〜1）</param>
        /// <param name="horizontal">横の位置（0〜1）</param>
        /// <returns>色（ARGB。不透明）</returns>
        private static int GetColormapColor(Mat<Vec4b> colormap, float vertical, float horizontal)
        {
            if (colormap.Empty())
            {
                return NoTint;
            }

            int x = ClampFloor(horizontal, colormap.Width - 1);
            int y = ClampFloor(vertical, colormap.Height - 1);
            Vec4b color = colormap.GetIndexer()[y, x];
            return unchecked((int)0xFF000000) | (color.Item2 << 16) | (color.Item1 << 8) | color.Item0;
        }

        /// <summary>
        /// 0〜1 の値をカラーマップの位置にする（MCA の <c>ColorPalette.clampFloor</c>）。
        /// </summary>
        private static int ClampFloor(float value, int max)
        {
            return (int)MathF.Floor(Math.Clamp(value * max, 0, max));
        }

        /// <summary>
        /// 画像に、色を掛けたテクスチャを重ねる（MCA の <c>SkinExporter.composite</c>）。
        /// </summary>
        /// <param name="img">重ね先の画像</param>
        /// <param name="overlay">重ねるテクスチャ（null なら何もしない）。画像より大きい部分は使わない</param>
        /// <param name="tint">掛ける色（ARGB）</param>
        private static void Composite(Mat<Vec4b> img, Mat<Vec4b>? overlay, int tint)
        {
            if (overlay == null)
            {
                return;
            }

            int width = Math.Min(img.Width, overlay.Width);
            int height = Math.Min(img.Height, overlay.Height);
            var baseIndexer = img.GetIndexer();
            var overIndexer = overlay.GetIndexer();
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    baseIndexer[y, x] = BlendPixel(baseIndexer[y, x], overIndexer[y, x], tint);
                }
            }

            return;
        }

        /// <summary>
        /// 顔を重ねる（MCA の <c>SkinExporter.compositeFace</c>）。強膜 → 細部 → 虹彩の順に重ね、虹彩に目の色を掛ける。
        /// </summary>
        /// <remarks>
        /// 顔のテクスチャに見える画素が無いときは、顔を描かない（MCA ではスキンの書き出しが失敗する）。
        /// </remarks>
        /// <param name="img">重ね先の画像</param>
        /// <param name="face">顔のテクスチャ（null なら何もしない）</param>
        /// <param name="data">村人データ</param>
        private static void CompositeFace(Mat<Vec4b> img, Mat<Vec4b>? face, in MCAVillagerInfo data)
        {
            if ((face == null) || !TryFindVisibleColumns(face, out int minX, out int maxX))
            {
                return;
            }

            // 見える画素の左端と右端の真ん中で、左右の目に分ける
            int splitX = minX + ((maxX - minX + 1) / 2);
            CompositeEyeLayer(img, face, EyeLayer.Sclera, EyeSide.Full, splitX, NoTint);
            CompositeEyeLayer(img, face, EyeLayer.Details, EyeSide.Full, splitX, DetailsTint);
            if (data.IsHeterochromia)
            {
                CompositeEyeLayer(img, face, EyeLayer.Iris, EyeSide.Left, splitX, GetEyeColor(data, true));
                CompositeEyeLayer(img, face, EyeLayer.Iris, EyeSide.Right, splitX, GetEyeColor(data, false));
            }
            else
            {
                CompositeEyeLayer(img, face, EyeLayer.Iris, EyeSide.Full, splitX, GetEyeColor(data, false));
            }

            return;
        }

        /// <summary>
        /// 顔のテクスチャの1つの層を重ねる（MCA の <c>SkinExporter.compositeEyeLayer</c>）。
        /// </summary>
        private static void CompositeEyeLayer(Mat<Vec4b> img, Mat<Vec4b> face, EyeLayer layer, EyeSide side, int splitX, int tint)
        {
            int width = Math.Min(img.Width, face.Width);
            int height = Math.Min(img.Height, face.Height);
            var baseIndexer = img.GetIndexer();
            var faceIndexer = face.GetIndexer();
            for (int x = 0; x < width; x++)
            {
                bool inSide = side switch
                {
                    EyeSide.Left => x >= splitX,
                    EyeSide.Right => x < splitX,
                    _ => true,
                };
                if (!inSide)
                {
                    continue;
                }

                for (int y = 0; y < height; y++)
                {
                    Vec4b pixel = faceIndexer[y, x];
                    if (IsPixelForLayer(layer, pixel.Item3, pixel.Item2, pixel.Item1, pixel.Item0))
                    {
                        baseIndexer[y, x] = BlendPixel(baseIndexer[y, x], pixel, tint);
                    }
                }
            }

            return;
        }

        /// <summary>
        /// 見える画素（不透明度が 0 でない画素）のある列の、左端と右端を求める（MCA の <c>EyeTextureLayers.findBounds</c>）。
        /// </summary>
        /// <returns>見える画素があれば true</returns>
        private static bool TryFindVisibleColumns(Mat<Vec4b> face, out int minX, out int maxX)
        {
            minX = face.Width;
            maxX = -1;
            var indexer = face.GetIndexer();
            for (int y = 0; y < face.Height; y++)
            {
                for (int x = 0; x < face.Width; x++)
                {
                    if (indexer[y, x].Item3 != 0)
                    {
                        minX = Math.Min(minX, x);
                        maxX = Math.Max(maxX, x);
                    }
                }
            }

            return maxX >= minX;
        }

        /// <summary>
        /// 強膜（白目）の画素か調べる（MCA の <c>EyeTextureLayers.isScleraPixel</c>）。
        /// </summary>
        private static bool IsScleraPixel(int alpha, int red, int green, int blue)
        {
            if (alpha == 1)
            {
                return true;
            }

            if (alpha != 255)
            {
                return false;
            }

            int min = Math.Min(red, Math.Min(green, blue));
            int max = Math.Max(red, Math.Max(green, blue));
            return (min >= ScleraMinChannel) && (max - min <= ScleraMaxChannelSpread);
        }

        /// <summary>
        /// 髪を重ねる（MCA の <c>SkinExporter.compositeHair</c>）。
        /// </summary>
        /// <param name="tracker">リソーストラッカー</param>
        /// <param name="img">重ね先の画像</param>
        /// <param name="data">村人データ</param>
        private void CompositeHair(in ResourcesTracker tracker, Mat<Vec4b> img, in MCAVillagerInfo data)
        {
            VillagerAppearance appearance = data.Appearance;
            int hairColor = GetHairColor(data);
            VillagerHairLayers layers = appearance.HairLayers;
            bool renderedLayeredHair = false;
            foreach (string layer in new[] { layers.Back, layers.Base, layers.Bangs, layers.Front, layers.Extra })
            {
                if (IsBlank(layer))
                {
                    continue;
                }

                renderedLayeredHair = true;
                CompositeHairLayer(tracker, img, layer, hairColor);
            }

            // 層がどれも空なら、髪型の移行を通っていない村人の Hair を1枚だけ描く
            if (!renderedLayeredHair && !IsBlank(appearance.Hair))
            {
                CompositeHairLayer(tracker, img, appearance.Hair, hairColor);
            }

            return;
        }

        /// <summary>
        /// 髪の1つの層を、髪の色を掛けて重ね、上塗りがあれば色を掛けずに重ねる（MCA の <c>SkinExporter.compositeHairLayer</c>）。
        /// </summary>
        private void CompositeHairLayer(in ResourcesTracker tracker, Mat<Vec4b> img, string identifier, int hairColor)
        {
            Composite(img, _textures.TryGetTexture(tracker, ToResourceId(identifier)), hairColor);
            string? overlay = GetOverlayTextureId(identifier);
            if (overlay != null)
            {
                Composite(img, _textures.TryGetTexture(tracker, overlay), NoTint);
            }

            return;
        }
    }
}
