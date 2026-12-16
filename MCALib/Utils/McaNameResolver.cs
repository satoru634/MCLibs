using System.IO;
using MCALib.Data;
using MCALib.Resources;
using MCToolsCommonLib.Utils;

namespace MCALib.Utils
{
    /// <summary>
    /// MCA の ID（性格・特性・気分の段階・建物の種類・職業）を、表示言語の名前にする。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 性格・特性・気分・建物の種類は、導入されている MCA の jar の言語ファイルから引く（jar のバージョンに合った名前になり、アドオンの名前も引ける）。
    /// 言語は <see cref="MCAStrings.Culture"/>（英語なら en_us、それ以外は ja_jp）で、呼び出すたびに決めるので、表示言語を変えれば名前も変わる。
    /// 選んだ言語に無いキーは en_us で引き、それでも無ければ ID をそのまま返す（MCA の jar が無いときも同じ）。
    /// </para>
    /// <para>
    /// 職業は MCALib のリソース（<see cref="MCAStrings.GetProfessionName"/>）から引く。
    /// </para>
    /// </remarks>
    public class McaNameResolver
    {
        /// <summary>
        /// MCA の名前空間
        /// </summary>
        public const string ModNameSpace = "mca";

        /// <summary>
        /// 気分の段階の名前（段階 0〜6。言語キーは mood.&lt;名前&gt;）。MCA の MoodGroup と同じ
        /// </summary>
        public static readonly IReadOnlyList<string> MoodLevelNames = new[]
        {
            "depressed", "sad", "unhappy", "passive", "fine", "happy", "overjoyed",
        };

        /// <summary>
        /// MCA の jar（無ければ null）
        /// </summary>
        private readonly JarLoader? _modJar;

        /// <summary>
        /// MCA の jar のバージョン（jar が無い・バージョンが読めないときは null）
        /// </summary>
        public McaModVersion? ModVersion { get; }

        /// <summary>
        /// MCA の jar が見つかったかどうか
        /// </summary>
        public bool HasModJar => _modJar != null;

        /// <summary>
        /// 性格の名前を、変換後の ID（C 形式）から先に引くかどうか。
        /// jar が新しい形式の版（<see cref="McaModVersion.V1DataFormat"/> 以降）なら true。バージョンが分からないときは false（古い jar と同じ順）
        /// </summary>
        public bool UsesV1PersonalityNames => (ModVersion != null) && (ModVersion >= McaModVersion.V1DataFormat);

        /// <summary>
        /// ゲームディレクトリの mods フォルダから MCA の jar を探して作る。
        /// </summary>
        /// <remarks>
        /// MCA の jar が無い・mods フォルダの jar が読めないときも例外にせず、jar が無いもの（名前は ID のまま）とする。
        /// </remarks>
        /// <param name="gameDirectory">ゲームディレクトリ（mods フォルダがある場所）</param>
        public McaNameResolver(string gameDirectory)
            : this(OpenModJar(FindModJarPath(gameDirectory)))
        {
        }

        /// <summary>
        /// MCA の jar から作る。
        /// </summary>
        /// <param name="modJar">MCA の jar（無ければ null）</param>
        private McaNameResolver(JarLoader? modJar)
        {
            _modJar = modJar;
            ModVersion = (modJar != null) && McaModVersion.TryParse(modJar.GetModVersion(), out McaModVersion? version) ? version : null;
        }

        /// <summary>
        /// MCA の jar のパスを指定して作る。
        /// </summary>
        /// <param name="modJarPath">MCA の jar のパス（null・空・ファイルが無いときは、jar が無いものとする）</param>
        /// <returns>名前の解決</returns>
        static public McaNameResolver FromModJar(string? modJarPath)
        {
            return new McaNameResolver(OpenModJar(modJarPath));
        }

        /// <summary>
        /// mods フォルダから MCA の jar のパスを探す。
        /// </summary>
        /// <param name="gameDirectory">ゲームディレクトリ</param>
        /// <returns>jar のパス。無い・mods フォルダの jar が読めないときは空文字</returns>
        static private string FindModJarPath(string gameDirectory)
        {
            try
            {
                using var modCollector = new ModCollector(Path.Combine(gameDirectory, "mods"), JarLoader.DefaultTranslationLanguage);
                return modCollector.GetModPath(ModNameSpace);
            }
            catch (Exception)
            {
                // ModCollector は mods フォルダのすべての jar の mods.toml を読むので、壊れた jar・名前空間が重なる jar があると例外になる。
                // 名前の解決は表示だけに使うので、jar が無いもの（ID のまま表示）として扱う
                return "";
            }
        }

        /// <summary>
        /// jar を開く。
        /// </summary>
        /// <param name="modJarPath">jar のパス</param>
        /// <returns>jar。パスが空・ファイルが無い・jar が開けないときは null</returns>
        static private JarLoader? OpenModJar(string? modJarPath)
        {
            if (string.IsNullOrEmpty(modJarPath) || !File.Exists(modJarPath))
            {
                return null;
            }

            try
            {
                return new JarLoader(modJarPath, JarLoader.DefaultTranslationLanguage);
            }
            catch (Exception)
            {
                // JarLoader のコンストラクタは mods.toml を解析するので、壊れた jar は例外になる（型は決まっていない）。jar が無いものとして扱う
                return null;
            }
        }

        /// <summary>
        /// ID から、言語キーの後ろの部分を作る（MCA が言語キーを作る規則。7.6.12・7.7.3 で同じ）。
        /// </summary>
        /// <remarks>
        /// 名前空間が mca なら名前空間を除いたパス、それ以外なら「&lt;名前空間&gt;.&lt;パス&gt;」（パスの / は . にする）。
        /// 名前空間の無い ID（変換前の性格の名前 witty など）は、名前空間 mca とみなす。
        /// </remarks>
        /// <param name="id">ID（例: mca:upbeat、addon:foo/bar、witty）</param>
        /// <returns>言語キーの後ろの部分（例: upbeat、addon.foo.bar、witty）</returns>
        static public string ToLanguageKeySuffix(string id)
        {
            int colon = id.IndexOf(':');
            string nameSpace = colon >= 0 ? id.Substring(0, colon) : ModNameSpace;
            string path = colon >= 0 ? id.Substring(colon + 1) : id;
            return nameSpace == ModNameSpace ? path : $"{nameSpace}.{path.Replace('/', '.')}";
        }

        /// <summary>
        /// MCA の jar の言語ファイルから、言語キーの翻訳を今の表示言語で引く（無ければ en_us）。
        /// </summary>
        /// <param name="key">言語キー</param>
        /// <returns>翻訳。jar が無い・キーが無いときは null</returns>
        public string? GetTranslation(string key)
        {
            return _modJar?.GetTranslation(key, MCAStrings.GetMinecraftLanguageCode());
        }

        /// <summary>
        /// 性格の表示名を取得する。
        /// </summary>
        /// <remarks>
        /// <para>
        /// A・B 形式から変換すると ID が変わる性格がある（witty → mca:upbeat など）ので、ゲーム内の表示に合わせ、jar のバージョンで引く順番を変える。
        /// 古い jar（<see cref="UsesV1PersonalityNames"/> が false）は、変換前の名前（personality.witty）→ 変換後の ID（personality.upbeat）の順。
        /// 新しい jar は逆の順。
        /// </para>
        /// <para>
        /// 新しい jar では、性格が mca:unassigned の村人は、ゲームに読み込まれた時点で性格がランダムに決め直される（A 形式で ATHLETIC だった村人など）。
        /// そのため「不明（次に読み込まれたときに決まる）」を返す。
        /// </para>
        /// </remarks>
        /// <param name="personalityId">性格の ID（C 形式。例: mca:upbeat）</param>
        /// <param name="sourceName">変換前の性格の名前（例: witty。C 形式で読んだ村人は空文字）</param>
        /// <returns>性格の表示名。どちらの言語キーも無いときは ID（ID が空なら変換前の名前）</returns>
        public string GetPersonalityName(string personalityId, string sourceName = "")
        {
            if (UsesV1PersonalityNames && (personalityId == CommonDefine.UnassignedPersonalityId))
            {
                return MCAStrings.Get("Personality_PendingRandom");
            }

            string[] candidates = UsesV1PersonalityNames
                ? new[] { personalityId, sourceName }
                : new[] { sourceName, personalityId };
            foreach (string candidate in candidates)
            {
                if (!string.IsNullOrEmpty(candidate) && (GetTranslation("personality." + ToLanguageKeySuffix(candidate)) is string name))
                {
                    return name;
                }
            }

            return !string.IsNullOrEmpty(personalityId) ? personalityId : sourceName;
        }

        /// <summary>
        /// 特性の表示名を取得する（言語キー trait.&lt;ID の接尾辞&gt;）。
        /// </summary>
        /// <param name="traitId">特性の ID（例: mca:albinism）</param>
        /// <returns>特性の表示名。言語キーが無いときは ID</returns>
        public string GetTraitName(string traitId)
        {
            if (string.IsNullOrEmpty(traitId))
            {
                return traitId;
            }

            return GetTranslation("trait." + ToLanguageKeySuffix(traitId)) ?? traitId;
        }

        /// <summary>
        /// 気分の値から、気分の段階（0〜6）を求める（MCA の MoodGroup.getLevel と同じ計算）。
        /// </summary>
        /// <remarks>
        /// 段階 = clamp((気分 + 15) × 7 ÷ 30, 0, 6)（整数の割り算）。int があふれないように long で計算する。
        /// </remarks>
        /// <param name="mood">気分の値</param>
        /// <returns>気分の段階（0: depressed 〜 6: overjoyed）</returns>
        static public int GetMoodLevel(int mood)
        {
            return (int)Math.Clamp(((long)mood + 15) * 7 / 30, 0, MoodLevelNames.Count - 1);
        }

        /// <summary>
        /// 気分の値から、気分の段階の表示名を取得する（言語キー mood.&lt;段階名&gt;）。
        /// </summary>
        /// <param name="mood">気分の値</param>
        /// <returns>気分の段階の表示名。言語キーが無いときは段階名（例: happy）</returns>
        public string GetMoodName(int mood)
        {
            string levelName = MoodLevelNames[GetMoodLevel(mood)];
            return GetTranslation("mood." + levelName) ?? levelName;
        }

        /// <summary>
        /// 気分の表示（段階名と値を並べたもの。例: 幸せ（12））を取得する。
        /// </summary>
        /// <param name="mood">気分の値</param>
        /// <returns>気分の表示</returns>
        public string GetMoodText(int mood)
        {
            return MCAStrings.Format("Mood_Format", GetMoodName(mood), mood);
        }

        /// <summary>
        /// 建物の種類の表示名を取得する（言語キー buildingType.&lt;種類&gt;）。
        /// </summary>
        /// <param name="buildingType">建物の種類（例: house）</param>
        /// <returns>建物の種類の表示名。言語キーが無いときは種類をそのまま返す</returns>
        public string GetBuildingTypeName(string buildingType)
        {
            if (string.IsNullOrEmpty(buildingType))
            {
                return buildingType;
            }

            return GetTranslation("buildingType." + buildingType) ?? buildingType;
        }

        /// <summary>
        /// 職業の表示名を取得する（MCALib のリソースから引く）。
        /// </summary>
        /// <param name="professionId">職業 ID（例: mca:guard）</param>
        /// <returns>職業の表示名。知らない職業 ID は「未知の職業(&lt;職業 ID&gt;)」、ID が空なら「未知の職業」</returns>
        public string GetProfessionName(string? professionId)
        {
            if (!string.IsNullOrEmpty(professionId) && !MCAStrings.IsKnownProfession(professionId))
            {
                return MCAStrings.Format("Profession_UnknownWithId", professionId);
            }

            return MCAStrings.GetProfessionName(professionId);
        }
    }
}
