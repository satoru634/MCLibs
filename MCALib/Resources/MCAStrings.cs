using System.Globalization;
using System.Resources;
using MCALib.Data;

namespace MCALib.Resources
{
    /// <summary>
    /// MCALib が作る表示文言（職業・性別・年齢の段階の名前、進捗、エラー）を、
    /// Strings.resx（既定・日本語）/ Strings.en.resx（英語）から取得する静的クラス。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 言語は <see cref="Culture"/> で指定する。未指定（null）のときは日本語（従来どおり）。英語（"en"、"en-US" など）以外は日本語。
    /// OS の言語には従わない（利用側ツールが表示言語を決めて設定する）。
    /// 取得はバックグラウンドのスレッド（村人情報の生成）からも行うため、スレッドの UI カルチャではなく静的なプロパティで持つ。
    /// </para>
    /// <para>
    /// 英語のリソースはサテライトアセンブリにせず MCALib 本体に埋め込んでいる（MCALib.csproj）。
    /// 利用側が Costura.Fody で MCALib を exe に埋め込むと、サテライトアセンブリが読めないため。
    /// そのため <see cref="ResourceManager"/> のカルチャによるフォールバックは使わず、言語ごとのリソースマネージャーを引き分ける。
    /// </para>
    /// </remarks>
    public static class MCAStrings
    {
        /// <summary>
        /// 日本語（既定）の文言のリソースマネージャー（リソースの一覧の確認用に公開する）
        /// </summary>
        public static readonly ResourceManager ResourceManager =
            new("MCALib.Resources.Strings", typeof(MCAStrings).Assembly);

        /// <summary>
        /// 英語の文言のリソースマネージャー（リソースの一覧の確認用に公開する）
        /// </summary>
        public static readonly ResourceManager EnglishResourceManager =
            new("MCALib.Resources.Strings.en", typeof(MCAStrings).Assembly);

        /// <summary>
        /// 職業名のリソースキーの接頭辞（後ろに職業 ID が付く）
        /// </summary>
        private const string ProfessionKeyPrefix = "Profession_";

        /// <summary>
        /// 表示言語。null のときは日本語。
        /// </summary>
        public static CultureInfo? Culture { get; set; }

        /// <summary>
        /// 表示言語が英語かどうか
        /// </summary>
        private static bool IsEnglish => Culture?.TwoLetterISOLanguageName == "en";

        /// <summary>
        /// 現在の表示言語に合う、Minecraft の言語ファイルの言語コードを返す（英語なら en_us、それ以外は ja_jp）。
        /// </summary>
        /// <remarks>
        /// jar の言語ファイルから名前を引くとき（<see cref="Utils.McaNameResolver"/>）に使う。表示言語の判定は文言と同じ。
        /// </remarks>
        /// <returns>言語コード</returns>
        public static string GetMinecraftLanguageCode()
        {
            return IsEnglish ? "en_us" : "ja_jp";
        }

        /// <summary>
        /// 指定したキーの文言を現在の表示言語で探す。英語に無いキーは日本語で探す。
        /// </summary>
        /// <param name="key">リソースのキー</param>
        /// <returns>文言（どちらにも無い場合は null）</returns>
        private static string? Find(string key)
        {
            if (IsEnglish && EnglishResourceManager.GetString(key, CultureInfo.InvariantCulture) is string english)
            {
                return english;
            }

            return ResourceManager.GetString(key, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 指定したキーの文言を現在の表示言語で取得する。キーが存在しない場合はキーそのものを返す。
        /// </summary>
        /// <param name="key">リソースのキー</param>
        /// <returns>文言</returns>
        public static string Get(string key)
        {
            return Find(key) ?? key;
        }

        /// <summary>
        /// 指定したキーの文言を書式文字列として、引数を埋め込んだ文字列を取得する。
        /// </summary>
        /// <param name="key">リソースのキー</param>
        /// <param name="args">埋め込む値</param>
        /// <returns>文言</returns>
        public static string Format(string key, params object[] args)
        {
            return string.Format(Culture ?? CultureInfo.InvariantCulture, Get(key), args);
        }

        /// <summary>
        /// 職業 ID の表示名を取得する。知らない職業 ID（空文字・null を含む）は「未知の職業」を返す。
        /// </summary>
        /// <param name="professionId">職業 ID（例: "mca:guard"）</param>
        /// <returns>職業の表示名</returns>
        public static string GetProfessionName(string? professionId)
        {
            if (!string.IsNullOrEmpty(professionId) && Find(ProfessionKeyPrefix + professionId) is string name)
            {
                return name;
            }

            return Get("Profession_Unknown");
        }

        /// <summary>
        /// 職業 ID が、表示名を持っている（知っている）職業かどうかを返す。
        /// </summary>
        /// <param name="professionId">職業 ID</param>
        /// <returns>知っている職業なら true</returns>
        public static bool IsKnownProfession(string? professionId)
        {
            return !string.IsNullOrEmpty(professionId)
                && ResourceManager.GetString(ProfessionKeyPrefix + professionId, CultureInfo.InvariantCulture) != null;
        }

        /// <summary>
        /// 性別（"male" / "female"）の表示名を取得する。それ以外の値はそのまま返す。
        /// </summary>
        /// <param name="gender">性別</param>
        /// <returns>性別の表示名</returns>
        public static string GetGenderName(string gender)
        {
            return Find("Gender_" + gender) ?? gender;
        }

        /// <summary>
        /// 年齢の段階の表示名を取得する。定義に無い値は数値の文字列を返す。
        /// </summary>
        /// <param name="age">年齢の段階</param>
        /// <returns>年齢の段階の表示名</returns>
        public static string GetAgeStateName(CommonDefine.AgeState age)
        {
            return Find("AgeState_" + age) ?? ((int)age).ToString(CultureInfo.InvariantCulture);
        }
    }
}
