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
                    builder.Append(FormatFloat(floatTag.Value)).Append('f');
                    break;

                case NbtDouble doubleTag:
                    builder.Append(FormatDouble(doubleTag.Value)).Append('d');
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
        /// float を、Minecraft（Java の <c>Float.toString</c>）と同じ形の文字列にする（接尾辞を除く）。
        /// </summary>
        /// <param name="value">値</param>
        /// <returns>SNBT の小数（接尾辞を除く）</returns>
        private static string FormatFloat(float value)
        {
            if (!float.IsFinite(value))
            {
                // 非数・無限大は Java と同じ NaN・Infinity・-Infinity
                return value.ToString(CultureInfo.InvariantCulture);
            }

            string twoDigits = value.ToString("E1", CultureInfo.InvariantCulture);
            bool isTwoDigitsExact = float.Parse(twoDigits, NumberStyles.Float, CultureInfo.InvariantCulture) == value;
            return FormatJavaStyle(value.ToString("R", CultureInfo.InvariantCulture), isTwoDigitsExact ? twoDigits : null);
        }

        /// <summary>
        /// double を、Minecraft（Java の <c>Double.toString</c>）と同じ形の文字列にする（接尾辞を除く）。
        /// </summary>
        /// <param name="value">値</param>
        /// <returns>SNBT の小数（接尾辞を除く）</returns>
        private static string FormatDouble(double value)
        {
            if (!double.IsFinite(value))
            {
                // 非数・無限大は Java と同じ NaN・Infinity・-Infinity
                return value.ToString(CultureInfo.InvariantCulture);
            }

            string twoDigits = value.ToString("E1", CultureInfo.InvariantCulture);
            bool isTwoDigitsExact = double.Parse(twoDigits, NumberStyles.Float, CultureInfo.InvariantCulture) == value;
            return FormatJavaStyle(value.ToString("R", CultureInfo.InvariantCulture), isTwoDigitsExact ? twoDigits : null);
        }

        /// <summary>
        /// 往復できる最短の桁の小数を、Java の <c>Double.toString</c>・<c>Float.toString</c> の形にする。
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item>10<sup>-3</sup> 以上 10<sup>7</sup> 未満は、指数を使わずに書き、小数点の後に1桁以上書く（<c>64.0</c>・<c>0.001</c>・<c>1234567.0</c>）。</item>
        /// <item>それ以外は、仮数部の小数点の後に1桁以上書き、指数には <c>+</c> も先頭の0も付けない（<c>1.0E-5</c>・<c>1.0E20</c>・<c>1.2345678E7</c>）。0 は <c>0.0</c>・<c>-0.0</c>。</item>
        /// <item>最短の桁が1桁のときは、Java（JDK 19 以降の規則）と同じく、値に近い2桁の小数があればそれを使う（<c>4.9E-324</c>）。</item>
        /// </list>
        /// Minecraft 1.20.1 が動く Java 17 の <c>Double.toString</c> には、まれに最短より長い桁を出す不具合（JDK 19 で修正）があり、そのときだけ桁が合いません。どちらの形も、読み込むと同じ値になります。
        /// </remarks>
        /// <param name="shortest">往復できる最短の桁の文字列（<c>R</c>。有限の値）</param>
        /// <param name="twoDigits">有効数字2桁の文字列（<c>E1</c>）。読み込むと元の値になるときだけ渡し、それ以外は null</param>
        /// <returns>Java の形の小数</returns>
        private static string FormatJavaStyle(string shortest, string? twoDigits)
        {
            (bool isNegative, string digits, int exponent) = ParseDecimal(shortest);
            if ((digits.Length == 1) && (twoDigits != null))
            {
                (_, digits, exponent) = ParseDecimal(twoDigits);
            }

            string sign = isNegative ? "-" : "";
            if (digits.Length == 0)
            {
                return sign + "0.0";
            }

            if ((exponent >= -3) && (exponent < 7))
            {
                if (exponent < 0)
                {
                    return sign + "0." + new string('0', -exponent - 1) + digits;
                }

                int integerLength = exponent + 1;
                if (digits.Length <= integerLength)
                {
                    return sign + digits.PadRight(integerLength, '0') + ".0";
                }

                return sign + digits[..integerLength] + "." + digits[integerLength..];
            }

            string fraction = (digits.Length > 1) ? digits[1..] : "0";
            return sign + digits[0] + "." + fraction + "E" + exponent.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 小数の文字列（<c>-12.5</c>・<c>1E-05</c>・<c>4.9E-324</c> の形）を、符号・有効数字・指数に分ける。
        /// </summary>
        /// <param name="text">小数の文字列（有限の値。小数点は <c>.</c>）</param>
        /// <returns>負か・有効数字（先頭と末尾の0を除く。値が0なら空）・指数（値 = 有効数字の1桁目の後に小数点を置いた数 × 10<sup>指数</sup>）</returns>
        private static (bool isNegative, string digits, int exponent) ParseDecimal(string text)
        {
            bool isNegative = text.StartsWith('-');
            string body = isNegative ? text[1..] : text;

            int exponent = 0;
            int exponentIndex = body.IndexOfAny(['E', 'e']);
            if (exponentIndex >= 0)
            {
                exponent = int.Parse(body[(exponentIndex + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                body = body[..exponentIndex];
            }

            int pointIndex = body.IndexOf('.');
            string integerPart = (pointIndex >= 0) ? body[..pointIndex] : body;
            string fractionPart = (pointIndex >= 0) ? body[(pointIndex + 1)..] : "";

            string digits = integerPart + fractionPart;
            exponent += integerPart.Length - 1;
            int leadingZeros = digits.Length - digits.TrimStart('0').Length;
            digits = digits[leadingZeros..].TrimEnd('0');
            exponent -= leadingZeros;
            return (isNegative, digits, exponent);
        }
    }
}
