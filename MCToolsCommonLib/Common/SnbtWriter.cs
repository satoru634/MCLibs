using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using fNbt;
using fNbt.Tags;

namespace MCToolsCommonLib.Common
{
    /// <summary>
    /// NBT を SNBT（文字列で書いた NBT）にする（fNbt には SNBT を書き出す機能が無いため）
    /// </summary>
    /// <remarks>
    /// 書き方は Minecraft の <c>/data get</c> の出力（1.20 の <c>StringTagVisitor</c>）に合わせる。
    /// <list type="bullet">
    /// <item>数値の接尾辞は、byte が <c>b</c>、short が <c>s</c>、long が <c>L</c>、float が <c>f</c>、double が <c>d</c>（int は付けない）。</item>
    /// <item>配列は <c>[B;1B,2B]</c>・<c>[I;1,2]</c>・<c>[L;1L,2L]</c>。</item>
    /// <item>compound は <c>{キー:値,キー:値}</c>、リストは <c>[値,値]</c>（空白を入れない）。キーの順は fNbt の compound の順。</item>
    /// <item>キーは英数字と <c>_</c>・<c>-</c>・<c>.</c>・<c>+</c> だけならそのまま書き、それ以外（空のキーを含む）は <c>"</c> で囲む。</item>
    /// <item>文字列はいつも <c>"</c> で囲み、<c>\</c> と <c>"</c> の前に <c>\</c> を付ける。改行などの制御文字はそのまま書く
    /// （Minecraft 1.20 の SNBT の読み込みは、ほかのエスケープを受け付けないため）。</item>
    /// </list>
    /// </remarks>
    public static class SnbtWriter
    {
        /// <summary>
        /// そのまま書けるキーの形（Minecraft の <c>SIMPLE_VALUE</c> と同じ）
        /// </summary>
        private static readonly Regex SimpleKeyPattern = new Regex("^[A-Za-z0-9._+-]+$", RegexOptions.CultureInvariant);

        /// <summary>
        /// NBT を SNBT の文字列にする。
        /// </summary>
        /// <param name="tag">NBT</param>
        /// <returns>SNBT（1行。文字列の値に改行があれば、その改行もそのまま入る）</returns>
        static public string Write(NbtTag tag)
        {
            ArgumentNullException.ThrowIfNull(tag);

            StringBuilder builder = new StringBuilder();
            AppendTag(builder, tag);
            return builder.ToString();
        }

        /// <summary>
        /// NBT の一覧を、1つの SNBT のリストとして書く（1行に1つ）。
        /// </summary>
        /// <remarks>
        /// <c>[</c> の行、1つずつの行（最後の行以外は末尾に <c>,</c>）、<c>]</c> の行の順に書く。改行は LF。
        /// 全体を1つの SNBT のリストとして読めて、行ごとに分けても（末尾の <c>,</c> を除けば）1つずつ読める。
        /// 一覧が空なら <c>[]</c> の1行だけを書く。
        /// </remarks>
        /// <param name="writer">書き込み先</param>
        /// <param name="tags">NBT の一覧</param>
        static public void WriteList(TextWriter writer, IEnumerable<NbtTag> tags)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(tags);

            bool isFirst = true;
            foreach (NbtTag tag in tags)
            {
                writer.Write(isFirst ? "[\n" : ",\n");
                writer.Write(Write(tag));
                isFirst = false;
            }

            writer.Write(isFirst ? "[]\n" : "\n]\n");
            return;
        }

        /// <summary>
        /// compound のキーを SNBT の形にする（そのまま書けなければ <c>"</c> で囲む）。
        /// </summary>
        /// <param name="key">キー</param>
        /// <returns>SNBT のキー</returns>
        static public string FormatKey(string key)
        {
            ArgumentNullException.ThrowIfNull(key);
            return SimpleKeyPattern.IsMatch(key) ? key : QuoteString(key);
        }

        /// <summary>
        /// 文字列を <c>"</c> で囲み、<c>\</c> と <c>"</c> をエスケープする。
        /// </summary>
        /// <param name="value">文字列</param>
        /// <returns>SNBT の文字列</returns>
        static public string QuoteString(string value)
        {
            ArgumentNullException.ThrowIfNull(value);

            StringBuilder builder = new StringBuilder(value.Length + 2);
            AppendQuotedString(builder, value);
            return builder.ToString();
        }

        /// <summary>
        /// NBT を SNBT にして追加する。
        /// </summary>
        /// <param name="builder">追加先</param>
        /// <param name="tag">NBT</param>
        private static void AppendTag(StringBuilder builder, NbtTag tag)
        {
            switch (tag)
            {
                case NbtByte byteTag:
                    // fNbt の byte は符号なしだが、Minecraft の byte は符号付き（-128～127）
                    builder.Append(((sbyte)byteTag.Value).ToString(CultureInfo.InvariantCulture)).Append('b');
                    break;

                case NbtShort shortTag:
                    builder.Append(shortTag.Value.ToString(CultureInfo.InvariantCulture)).Append('s');
                    break;

                case NbtInt intTag:
                    builder.Append(intTag.Value.ToString(CultureInfo.InvariantCulture));
                    break;

                case NbtLong longTag:
                    builder.Append(longTag.Value.ToString(CultureInfo.InvariantCulture)).Append('L');
                    break;

                case NbtFloat floatTag:
                    builder.Append(FormatFloating(floatTag.Value.ToString("R", CultureInfo.InvariantCulture))).Append('f');
                    break;

                case NbtDouble doubleTag:
                    builder.Append(FormatFloating(doubleTag.Value.ToString("R", CultureInfo.InvariantCulture))).Append('d');
                    break;

                case NbtString stringTag:
                    AppendQuotedString(builder, stringTag.Value);
                    break;

                case NbtByteArray byteArrayTag:
                    // Minecraft の byte の配列は符号付き（-128～127）
                    AppendArray(builder, 'B', byteArrayTag.Value.Select(value => ((sbyte)value).ToString(CultureInfo.InvariantCulture) + "B"));
                    break;

                case NbtIntArray intArrayTag:
                    AppendArray(builder, 'I', intArrayTag.Value.Select(value => value.ToString(CultureInfo.InvariantCulture)));
                    break;

                case NbtLongArray longArrayTag:
                    AppendArray(builder, 'L', longArrayTag.Value.Select(value => value.ToString(CultureInfo.InvariantCulture) + "L"));
                    break;

                case NbtList listTag:
                    builder.Append('[');
                    for (int i = 0; i < listTag.Count; i++)
                    {
                        if (i > 0)
                        {
                            builder.Append(',');
                        }

                        AppendTag(builder, listTag[i]);
                    }

                    builder.Append(']');
                    break;

                case NbtCompound compoundTag:
                    builder.Append('{');
                    bool isFirst = true;
                    foreach (NbtTag child in compoundTag)
                    {
                        if (!isFirst)
                        {
                            builder.Append(',');
                        }

                        builder.Append(FormatKey(child.Name ?? "")).Append(':');
                        AppendTag(builder, child);
                        isFirst = false;
                    }

                    builder.Append('}');
                    break;

                default:
                    throw new NotSupportedException($"SNBT にできない NBT の型です: {tag.TagType}");
            }

            return;
        }

        /// <summary>
        /// 配列を <c>[型;値,値]</c> の形で追加する。
        /// </summary>
        /// <param name="builder">追加先</param>
        /// <param name="type">型の文字（<c>B</c>・<c>I</c>・<c>L</c>）</param>
        /// <param name="values">値（接尾辞を付けた文字列）</param>
        private static void AppendArray(StringBuilder builder, char type, IEnumerable<string> values)
        {
            builder.Append('[').Append(type).Append(';');
            builder.AppendJoin(',', values);
            builder.Append(']');
            return;
        }

        /// <summary>
        /// 文字列を <c>"</c> で囲み、<c>\</c> と <c>"</c> をエスケープして追加する。
        /// </summary>
        /// <param name="builder">追加先</param>
        /// <param name="value">文字列</param>
        private static void AppendQuotedString(StringBuilder builder, string value)
        {
            builder.Append('"');
            foreach (char c in value)
            {
                if ((c == '\\') || (c == '"'))
                {
                    builder.Append('\\');
                }

                builder.Append(c);
            }

            builder.Append('"');
            return;
        }

        /// <summary>
        /// 小数の文字列を、Minecraft と同じく整数に見えるときは <c>.0</c> を付けた形にする（例: <c>64</c> → <c>64.0</c>）。
        /// </summary>
        /// <remarks>
        /// 指数の形（<c>1E-05</c>）と、非数・無限大（<c>NaN</c>・<c>Infinity</c>。Minecraft も同じ文字で書く）はそのままにする。
        /// </remarks>
        /// <param name="text">往復できる形（<c>R</c>）の小数の文字列</param>
        /// <returns>SNBT の小数（接尾辞を除く）</returns>
        private static string FormatFloating(string text)
        {
            bool isIntegral = text.All(c => char.IsAsciiDigit(c) || (c == '-'));
            return isIntegral ? text + ".0" : text;
        }
    }
}
