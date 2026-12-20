using System.Text.Json.Serialization;
using fNbt;
using MCToolsCommonLib.Common;

namespace MCALib.Data
{
    /// <summary>
    /// MCA 村人の見た目（スキン生成に使う値。C 形式のキーと値）
    /// </summary>
    /// <remarks>
    /// A 形式の髪の色（<c>hair_color_*</c>）は、読み込み時の変換で <see cref="HairColor"/>（ARGB）になる。
    /// </remarks>
    public class VillagerAppearance
    {
        /// <summary>
        /// 肌の色の既定値（指定なし。遺伝子で決める）
        /// </summary>
        public const int DefaultSkinColor = unchecked((int)0xFF000000);

        /// <summary>
        /// 髪の色の既定値（染めていない）
        /// </summary>
        public const int UndyedHairColor = unchecked((int)0xFF000000);

        /// <summary>
        /// 目の色の既定値（指定なし。遺伝子で決める）
        /// </summary>
        public const int DefaultEyeColor = unchecked((int)0xFFFFFFFF);

        /// <summary>
        /// 遺伝子の既定値（MCA と同じ）
        /// </summary>
        public const float DefaultGeneValue = 0.5F;

        /// <summary>
        /// 遺伝子のキーの接頭辞（C 形式。<c>GeneSkin</c> など）
        /// </summary>
        public const string GeneKeyPrefix = "Gene";

        /// <summary>
        /// 遺伝子の名前：素体のスキン
        /// </summary>
        public const string GeneSkin = "Skin";

        /// <summary>
        /// 遺伝子の名前：顔
        /// </summary>
        public const string GeneFace = "Face";

        /// <summary>
        /// 遺伝子の名前：メラニン（肌の色）
        /// </summary>
        public const string GeneMelanin = "Melanin";

        /// <summary>
        /// 遺伝子の名前：ヘモグロビン（肌の色）
        /// </summary>
        public const string GeneHemoglobin = "Hemoglobin";

        /// <summary>
        /// 遺伝子の名前：ユーメラニン（髪の色）
        /// </summary>
        public const string GeneEumelanin = "Eumelanin";

        /// <summary>
        /// 遺伝子の名前：フェオメラニン（髪の色）
        /// </summary>
        public const string GenePheomelanin = "Pheomelanin";

        /// <summary>
        /// 遺伝子の名前：目の明るさ（7.6.28-beta.1 以降のスキンの目の色。0.5 でそのまま）
        /// </summary>
        public const string GeneEyeBrightness = "EyeBrightness";

        /// <summary>
        /// 服のテクスチャ（Clothes）
        /// </summary>
        public string Clothes { get; set; }

        /// <summary>
        /// 髪のテクスチャ（Hair）。C 形式では、髪型の移行の後は空文字になる
        /// </summary>
        public string Hair { get; set; }

        /// <summary>
        /// 髪の層（B・C 形式のみ）
        /// </summary>
        public VillagerHairLayers HairLayers { get; set; }

        /// <summary>
        /// 肌のテクスチャ（Skin。B・C 形式のみ。空なら遺伝子で決める）
        /// </summary>
        public string Skin { get; set; }

        /// <summary>
        /// 肌の色（SkinColor。ARGB。<see cref="DefaultSkinColor"/> なら遺伝子で決める）
        /// </summary>
        public int SkinColor { get; set; }

        /// <summary>
        /// 髪の色（HairColor。ARGB。<see cref="UndyedHairColor"/> なら染めていない）
        /// </summary>
        public int HairColor { get; set; }

        /// <summary>
        /// 目の色（EyeColor。ARGB。<see cref="DefaultEyeColor"/> なら遺伝子で決める）
        /// </summary>
        public int EyeColor { get; set; }

        /// <summary>
        /// 左目の色（EyeColorLeft。ARGB。<see cref="DefaultEyeColor"/> なら遺伝子で決める）
        /// </summary>
        public int EyeColorLeft { get; set; }

        /// <summary>
        /// 遺伝子（遺伝子の名前 → 値）。名前は C 形式のキーから <c>Gene</c> を除いたもの（<c>Skin</c>、<c>Face</c> など）
        /// </summary>
        public Dictionary<string, float> Genes { get; set; }

        /// <summary>
        /// 髪を染めているかどうか（MCA と同じく、<see cref="HairColor"/> が <see cref="UndyedHairColor"/> 以外なら染めている）
        /// </summary>
        [JsonIgnore]
        public bool IsHairDyed => HairColor != UndyedHairColor;

        /// <summary>
        /// デフォルトコンストラクタ（すべて既定値）
        /// </summary>
        public VillagerAppearance()
        {
            Clothes = "";
            Hair = "";
            HairLayers = new VillagerHairLayers();
            Skin = "";
            SkinColor = DefaultSkinColor;
            HairColor = UndyedHairColor;
            EyeColor = DefaultEyeColor;
            EyeColorLeft = DefaultEyeColor;
            Genes = new Dictionary<string, float>();
        }

        /// <summary>
        /// コピーコンストラクタ
        /// </summary>
        /// <param name="appearance">コピー元</param>
        public VillagerAppearance(VillagerAppearance appearance)
        {
            Clothes = appearance.Clothes;
            Hair = appearance.Hair;
            HairLayers = new VillagerHairLayers(appearance.HairLayers);
            Skin = appearance.Skin;
            SkinColor = appearance.SkinColor;
            HairColor = appearance.HairColor;
            EyeColor = appearance.EyeColor;
            EyeColorLeft = appearance.EyeColorLeft;
            Genes = new Dictionary<string, float>(appearance.Genes);
        }

        /// <summary>
        /// C 形式の村人の NBT から見た目を読む。キーが無いときは MCA の既定値にする。
        /// </summary>
        /// <param name="data">C 形式の村人の NBT</param>
        public VillagerAppearance(NbtCompound data)
        {
            Clothes = NbtValueReader.GetString(data, "Clothes");
            Hair = NbtValueReader.GetString(data, "Hair");
            HairLayers = new VillagerHairLayers(data);
            Skin = NbtValueReader.GetString(data, "Skin");
            SkinColor = NbtValueReader.GetInt(data, "SkinColor", DefaultSkinColor);
            HairColor = NbtValueReader.GetInt(data, "HairColor", UndyedHairColor);
            EyeColor = NbtValueReader.GetInt(data, "EyeColor", DefaultEyeColor);
            EyeColorLeft = NbtValueReader.GetInt(data, "EyeColorLeft", DefaultEyeColor);

            // Gene<名前> の数値のキーをすべて読む（アドオンの遺伝子も含む）
            Genes = new Dictionary<string, float>();
            foreach (NbtTag tag in data.Tags)
            {
                string key = tag.Name ?? "";
                if (key.StartsWith(GeneKeyPrefix, StringComparison.Ordinal) && (key.Length > GeneKeyPrefix.Length) && NbtValueReader.IsNumeric(tag))
                {
                    Genes[key[GeneKeyPrefix.Length..]] = NbtValueReader.GetFloat(data, key, DefaultGeneValue);
                }
            }
        }

        /// <summary>
        /// 遺伝子の値を取得する。
        /// </summary>
        /// <param name="name">遺伝子の名前（<see cref="GeneSkin"/> など）</param>
        /// <returns>遺伝子の値。記録が無いときは <see cref="DefaultGeneValue"/></returns>
        public float GetGene(string name)
        {
            return Genes.TryGetValue(name, out float value) ? value : DefaultGeneValue;
        }
    }
}
