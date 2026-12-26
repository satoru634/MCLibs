using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCToolsCommonLib.Common
{
    /// <summary>
    /// Minecraft の JSON テキスト（アイテムの名前 <c>display.Name</c> など）を扱う補助
    /// </summary>
    public static partial class JsonTextComponent
    {
        /// <summary>
        /// 入れ子の深さの上限（壊れたデータで処理が終わらないようにする）
        /// </summary>
        private const int MaxDepth = 64;

        /// <summary>
        /// JSON テキストを読むときの設定（入れ子の深さは、配列とオブジェクトを1段ずつ数えるので <see cref="MaxDepth"/> の2倍まで読む）
        /// </summary>
        public static JsonDocumentOptions DocumentOptions => new JsonDocumentOptions { MaxDepth = MaxDepth * 2 };

        /// <summary>
        /// 翻訳文の埋め込み（<c>%s</c>・<c>%1$s</c>・<c>%%</c>）
        /// </summary>
        [GeneratedRegex(@"%(?:(?:([0-9]+)\$)?s|%)")]
        private static partial Regex PlaceholderRegex();

        /// <summary>
        /// JSON テキストを、装飾を除いた文字列にする。
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item>文字列・数値・真偽値はそのまま、配列は要素をつなげる。</item>
        /// <item>オブジェクトは <c>text</c>（無ければ <c>translate</c> の <c>fallback</c>、それも無ければ翻訳キー、または <c>keybind</c>）に <c>extra</c> をつなげる。</item>
        /// <item>翻訳キーの引数（<c>with</c>）の埋め込み、スコア・セレクター・NBT の値は扱わない（空文字）。</item>
        /// </list>
        /// JSON として読めないときは空文字を返す（Minecraft も読めない名前は表示しない）。
        /// </remarks>
        /// <param name="json">JSON テキスト</param>
        /// <returns>文字列</returns>
        public static string ToPlainText(string? json)
        {
            return ToPlainText(json, null);
        }

        /// <summary>
        /// JSON テキストを、翻訳キーを訳しながら、装飾を除いた文字列にする。
        /// </summary>
        /// <remarks>
        /// 翻訳キーは <see cref="GetTemplate"/> の文にし、引数（<c>with</c>）を埋め込む（引数の中の翻訳キーも訳す）。それ以外は <see cref="ToPlainText(string?)"/> と同じ。
        /// </remarks>
        /// <param name="json">JSON テキスト</param>
        /// <param name="translate">翻訳キーから翻訳文を引く処理（無ければ null を返す）。null なら <see cref="ToPlainText(string?)"/> と同じく訳さない</param>
        /// <returns>文字列（JSON として読めないときは空文字）</returns>
        public static string ToPlainText(string? json, Func<string, string?>? translate)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return "";
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(json, DocumentOptions);
                return ToPlainText(document.RootElement, translate);
            }
            catch (JsonException)
            {
                return "";
            }
        }

        /// <summary>
        /// 読み込み済みの JSON テキストの要素を、装飾を除いた文字列にする。
        /// </summary>
        /// <param name="element">要素</param>
        /// <param name="translate">翻訳キーから翻訳文を引く処理（null なら訳さない）</param>
        /// <returns>文字列</returns>
        public static string ToPlainText(JsonElement element, Func<string, string?>? translate)
        {
            StringBuilder builder = new StringBuilder();
            AppendPlainText(element, translate, builder, 0);
            return builder.ToString();
        }

        /// <summary>
        /// 本文として使われる翻訳キー（<c>translate</c>）を取得する。
        /// </summary>
        /// <remarks>
        /// <c>text</c> があるときは、Minecraft と同じく <c>text</c> が本文になり、翻訳キーは使われないので、空文字を返す。
        /// </remarks>
        /// <param name="element">要素</param>
        /// <returns>翻訳キー（無い・使われないときは空文字）</returns>
        public static string GetTranslationKey(JsonElement element)
        {
            return (element.ValueKind == JsonValueKind.Object) && !TryGetString(element, "text", out _) && TryGetString(element, "translate", out string key) ? key : "";
        }

        /// <summary>
        /// 翻訳キーを持つオブジェクトの翻訳文（引数を埋め込む前の文）を決める。
        /// </summary>
        /// <remarks>
        /// 訳が無ければ <c>fallback</c>、それも無ければ「&lt;翻訳キー&gt; (&lt;引数&gt;, &lt;引数&gt;)」になる文を返す。
        /// Minecraft は翻訳キーだけを表示するが、それでは誰のことか分からないので、引数も並べる。
        /// </remarks>
        /// <param name="element">オブジェクトの要素</param>
        /// <param name="translate">翻訳キーから翻訳文を引く処理</param>
        /// <returns>翻訳文。翻訳キーが無い・使われない（<see cref="GetTranslationKey"/> が空）ときは null</returns>
        public static string? GetTemplate(JsonElement element, Func<string, string?> translate)
        {
            ArgumentNullException.ThrowIfNull(translate);
            string key = GetTranslationKey(element);
            if (key.Length == 0)
            {
                return null;
            }

            if (translate(key) is string translated)
            {
                return translated;
            }

            if (TryGetString(element, "fallback", out string fallback))
            {
                return fallback;
            }

            string escapedKey = key.Replace("%", "%%");
            int argumentCount = GetArguments(element).Count;
            return (argumentCount == 0) ? escapedKey : $"{escapedKey} ({string.Join(", ", Enumerable.Repeat("%s", argumentCount))})";
        }

        /// <summary>
        /// 翻訳キーを持つオブジェクトの引数（<c>with</c>）を取得する。
        /// </summary>
        /// <param name="element">オブジェクトの要素</param>
        /// <returns>引数（無ければ空）</returns>
        public static IReadOnlyList<JsonElement> GetArguments(JsonElement element)
        {
            return (element.ValueKind == JsonValueKind.Object) && element.TryGetProperty("with", out JsonElement with) && (with.ValueKind == JsonValueKind.Array)
                ? with.EnumerateArray().ToList()
                : [];
        }

        /// <summary>
        /// 翻訳文を、文字の部分と引数の部分に分ける。
        /// </summary>
        /// <remarks>
        /// <c>%s</c> は前から順の引数、<c>%1$s</c> は番号の引数（1から）、<c>%%</c> は % の文字にする。
        /// 引数の数を超える番号と、それ以外の書式は、文字としてそのまま残す。
        /// </remarks>
        /// <param name="template">翻訳文</param>
        /// <param name="argumentCount">引数の数</param>
        /// <returns>前から順の部分（空の文字の部分は含めない）</returns>
        public static IReadOnlyList<TextTemplatePart> SplitTemplate(string template, int argumentCount)
        {
            List<TextTemplatePart> parts = new List<TextTemplatePart>();
            StringBuilder literal = new StringBuilder();
            int position = 0;
            int nextArgument = 0;
            foreach (Match match in PlaceholderRegex().Matches(template))
            {
                literal.Append(template, position, match.Index - position);
                position = match.Index + match.Length;
                if (match.Value == "%%")
                {
                    literal.Append('%');
                    continue;
                }

                int index;
                if (!match.Groups[1].Success)
                {
                    index = nextArgument++;
                }
                else if (int.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
                {
                    index = number - 1;
                }
                else
                {
                    index = -1;
                }

                if ((index < 0) || (index >= argumentCount))
                {
                    literal.Append(match.Value);
                    continue;
                }

                AddLiteral(parts, literal);
                parts.Add(new TextTemplatePart("", index));
            }

            literal.Append(template, position, template.Length - position);
            AddLiteral(parts, literal);
            return parts;
        }

        /// <summary>
        /// ためた文字を、文字の部分として足す（空なら何もしない）。
        /// </summary>
        /// <param name="parts">追加先</param>
        /// <param name="literal">ためた文字（足した後は空にする）</param>
        private static void AddLiteral(List<TextTemplatePart> parts, StringBuilder literal)
        {
            if (literal.Length > 0)
            {
                parts.Add(new TextTemplatePart(literal.ToString(), null));
                literal.Clear();
            }
        }

        /// <summary>
        /// JSON テキストの要素の文字列を追加する。
        /// </summary>
        /// <param name="element">要素</param>
        /// <param name="translate">翻訳キーから翻訳文を引く処理（null なら訳さない）</param>
        /// <param name="builder">追加先</param>
        /// <param name="depth">入れ子の深さ</param>
        private static void AppendPlainText(JsonElement element, Func<string, string?>? translate, StringBuilder builder, int depth)
        {
            if (depth > MaxDepth)
            {
                return;
            }

            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    builder.Append(element.GetString());
                    break;

                case JsonValueKind.Number:
                case JsonValueKind.True:
                case JsonValueKind.False:
                    builder.Append(element.GetRawText());
                    break;

                case JsonValueKind.Array:
                    foreach (JsonElement child in element.EnumerateArray())
                    {
                        AppendPlainText(child, translate, builder, depth + 1);
                    }

                    break;

                case JsonValueKind.Object:
                    builder.Append(GetContent(element, translate, depth));
                    if (element.TryGetProperty("extra", out JsonElement extra) && (extra.ValueKind == JsonValueKind.Array))
                    {
                        foreach (JsonElement child in extra.EnumerateArray())
                        {
                            AppendPlainText(child, translate, builder, depth + 1);
                        }
                    }

                    break;
            }
        }

        /// <summary>
        /// オブジェクトの要素の本文（extra を除く）を取得する。
        /// </summary>
        /// <param name="element">オブジェクトの要素</param>
        /// <param name="translate">翻訳キーから翻訳文を引く処理（null なら訳さない）</param>
        /// <param name="depth">入れ子の深さ</param>
        /// <returns>本文</returns>
        private static string GetContent(JsonElement element, Func<string, string?>? translate, int depth)
        {
            if (TryGetString(element, "text", out string text))
            {
                return text;
            }

            if (TryGetString(element, "translate", out string key))
            {
                if (translate != null)
                {
                    return FormatTranslation(element, translate, depth);
                }

                return TryGetString(element, "fallback", out string fallback) ? fallback : key;
            }

            return TryGetString(element, "keybind", out string keybind) ? keybind : "";
        }

        /// <summary>
        /// 翻訳キーを持つオブジェクトを、引数を埋め込んだ翻訳文にする。
        /// </summary>
        /// <param name="element">オブジェクトの要素</param>
        /// <param name="translate">翻訳キーから翻訳文を引く処理</param>
        /// <param name="depth">入れ子の深さ</param>
        /// <returns>翻訳文</returns>
        private static string FormatTranslation(JsonElement element, Func<string, string?> translate, int depth)
        {
            IReadOnlyList<JsonElement> arguments = GetArguments(element);
            StringBuilder builder = new StringBuilder();
            foreach (TextTemplatePart part in SplitTemplate(GetTemplate(element, translate) ?? "", arguments.Count))
            {
                if (part.ArgumentIndex is int index)
                {
                    AppendPlainText(arguments[index], translate, builder, depth + 1);
                }
                else
                {
                    builder.Append(part.Text);
                }
            }

            return builder.ToString();
        }

        /// <summary>
        /// オブジェクトの文字列（数値・真偽値も文字列にする）の値を取得する。
        /// </summary>
        /// <param name="element">オブジェクトの要素</param>
        /// <param name="name">名前</param>
        /// <param name="value">値</param>
        /// <returns>値があれば true</returns>
        private static bool TryGetString(JsonElement element, string name, out string value)
        {
            value = "";
            if (!element.TryGetProperty(name, out JsonElement property))
            {
                return false;
            }

            switch (property.ValueKind)
            {
                case JsonValueKind.String:
                    value = property.GetString() ?? "";
                    return true;

                case JsonValueKind.Number:
                case JsonValueKind.True:
                case JsonValueKind.False:
                    value = property.GetRawText();
                    return true;

                default:
                    return false;
            }
        }
    }
}
