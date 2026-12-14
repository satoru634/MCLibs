using System.Text;
using System.Text.Json;

namespace MCToolsCommonLib.Common
{
    /// <summary>
    /// Minecraft の JSON テキスト（アイテムの名前 <c>display.Name</c> など）を扱う補助
    /// </summary>
    public static class JsonTextComponent
    {
        /// <summary>
        /// 入れ子の深さの上限（壊れたデータで処理が終わらないようにする）
        /// </summary>
        private const int MaxDepth = 64;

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
            if (string.IsNullOrWhiteSpace(json))
            {
                return "";
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxDepth * 2 });
                StringBuilder builder = new StringBuilder();
                AppendPlainText(document.RootElement, builder, 0);
                return builder.ToString();
            }
            catch (JsonException)
            {
                return "";
            }
        }

        /// <summary>
        /// JSON テキストの要素の文字列を追加する。
        /// </summary>
        /// <param name="element">要素</param>
        /// <param name="builder">追加先</param>
        /// <param name="depth">入れ子の深さ</param>
        private static void AppendPlainText(JsonElement element, StringBuilder builder, int depth)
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
                        AppendPlainText(child, builder, depth + 1);
                    }

                    break;

                case JsonValueKind.Object:
                    builder.Append(GetContent(element));
                    if (element.TryGetProperty("extra", out JsonElement extra) && (extra.ValueKind == JsonValueKind.Array))
                    {
                        foreach (JsonElement child in extra.EnumerateArray())
                        {
                            AppendPlainText(child, builder, depth + 1);
                        }
                    }

                    break;
            }
        }

        /// <summary>
        /// オブジェクトの要素の本文（extra を除く）を取得する。
        /// </summary>
        /// <param name="element">オブジェクトの要素</param>
        /// <returns>本文</returns>
        private static string GetContent(JsonElement element)
        {
            if (TryGetString(element, "text", out string text))
            {
                return text;
            }

            if (TryGetString(element, "translate", out string translate))
            {
                return TryGetString(element, "fallback", out string fallback) ? fallback : translate;
            }

            return TryGetString(element, "keybind", out string keybind) ? keybind : "";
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
