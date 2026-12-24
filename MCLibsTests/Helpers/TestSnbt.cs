using System.Globalization;
using System.Text;
using fNbt;
using fNbt.Tags;

namespace MCLibsTests.Helpers
{
    /// <summary>
    /// テストの中だけで使う、簡単な SNBT の読み込みと NBT の比較
    /// </summary>
    /// <remarks>
    /// <see cref="MCToolsCommonLib.Common.SnbtWriter"/> が書く形（Minecraft 1.20 の SNBT の書き方）だけを読む。
    /// 文字列は <c>"</c> で囲んだものだけ、エスケープは <c>\</c> の次の1文字をそのまま使う。
    /// </remarks>
    public static class TestSnbt
    {
        /// <summary>
        /// SNBT を読んで NBT にする（全体が1つの値でなければ例外）。
        /// </summary>
        /// <param name="snbt">SNBT</param>
        /// <returns>NBT（名前なし）</returns>
        public static NbtTag Parse(string snbt)
        {
            var reader = new Reader(snbt);
            NbtTag tag = reader.ReadValue(null);
            reader.SkipWhitespace();
            if (!reader.IsEnd)
            {
                throw new FormatException($"値の後ろに文字があります（位置 {reader.Position}）。");
            }

            return tag;
        }

        /// <summary>
        /// 2つの NBT が同じ（型・値・compound のキーと値・リストの順と値）であることを確かめる。名前（キー）は compound の中で比べる。
        /// </summary>
        /// <param name="expected">期待する NBT</param>
        /// <param name="actual">比べる NBT</param>
        public static void AssertEqual(NbtTag expected, NbtTag actual)
        {
            Assert.Equal(expected.TagType, actual.TagType);
            switch (expected)
            {
                case NbtCompound compound:
                    var actualCompound = (NbtCompound)actual;
                    Assert.Equal(compound.Count, actualCompound.Count);
                    foreach (NbtTag child in compound)
                    {
                        Assert.True(actualCompound.TryGet(child.Name!, out NbtTag? actualChild), $"キー {child.Name} がありません。");
                        AssertEqual(child, actualChild!);
                    }

                    break;

                case NbtList list:
                    var actualList = (NbtList)actual;
                    Assert.Equal(list.Count, actualList.Count);
                    for (int i = 0; i < list.Count; i++)
                    {
                        AssertEqual(list[i], actualList[i]);
                    }

                    break;

                case NbtFloat floatTag:
                    Assert.Equal(BitConverter.SingleToInt32Bits(floatTag.Value), BitConverter.SingleToInt32Bits(((NbtFloat)actual).Value));
                    break;

                case NbtDouble doubleTag:
                    Assert.Equal(BitConverter.DoubleToInt64Bits(doubleTag.Value), BitConverter.DoubleToInt64Bits(((NbtDouble)actual).Value));
                    break;

                case NbtByteArray byteArray:
                    Assert.Equal(byteArray.Value, ((NbtByteArray)actual).Value);
                    break;

                case NbtIntArray intArray:
                    Assert.Equal(intArray.Value, ((NbtIntArray)actual).Value);
                    break;

                case NbtLongArray longArray:
                    Assert.Equal(longArray.Value, ((NbtLongArray)actual).Value);
                    break;

                case NbtByte byteTag:
                    Assert.Equal(byteTag.Value, ((NbtByte)actual).Value);
                    break;

                case NbtShort shortTag:
                    Assert.Equal(shortTag.Value, ((NbtShort)actual).Value);
                    break;

                case NbtInt intTag:
                    Assert.Equal(intTag.Value, ((NbtInt)actual).Value);
                    break;

                case NbtLong longTag:
                    Assert.Equal(longTag.Value, ((NbtLong)actual).Value);
                    break;

                case NbtString stringTag:
                    Assert.Equal(stringTag.Value, ((NbtString)actual).Value);
                    break;

                default:
                    throw new NotSupportedException(expected.TagType.ToString());
            }
        }

        /// <summary>
        /// SNBT を前から読む
        /// </summary>
        private sealed class Reader(string text)
        {
            /// <summary>
            /// 読んでいる位置
            /// </summary>
            public int Position { get; private set; }

            /// <summary>
            /// 最後まで読んだか
            /// </summary>
            public bool IsEnd => Position >= text.Length;

            /// <summary>
            /// 空白・改行を読み飛ばす
            /// </summary>
            public void SkipWhitespace()
            {
                while (!IsEnd && char.IsWhiteSpace(text[Position]))
                {
                    Position++;
                }
            }

            /// <summary>
            /// 値を1つ読む
            /// </summary>
            /// <param name="name">値の名前（compound の中ならキー、それ以外は null）</param>
            /// <returns>NBT</returns>
            public NbtTag ReadValue(string? name)
            {
                SkipWhitespace();
                char c = Peek();
                if (c == '{')
                {
                    return ReadCompound(name);
                }

                if (c == '[')
                {
                    return ReadListOrArray(name);
                }

                if (c == '"')
                {
                    return new NbtString(name, ReadQuotedString());
                }

                return ParseNumber(name, ReadToken());
            }

            private NbtCompound ReadCompound(string? name)
            {
                Expect('{');
                var compound = new NbtCompound(name);
                SkipWhitespace();
                if (Peek() == '}')
                {
                    Position++;
                    return compound;
                }

                while (true)
                {
                    SkipWhitespace();
                    string key = (Peek() == '"') ? ReadQuotedString() : ReadToken();
                    SkipWhitespace();
                    Expect(':');
                    compound.Add(ReadValue(key));
                    SkipWhitespace();
                    if (Peek() == ',')
                    {
                        Position++;
                        continue;
                    }

                    Expect('}');
                    return compound;
                }
            }

            private NbtTag ReadListOrArray(string? name)
            {
                Expect('[');
                if ((Position + 1 < text.Length) && (text[Position + 1] == ';') && ("BIL".Contains(text[Position])))
                {
                    char type = text[Position];
                    Position += 2;
                    List<string> tokens = ReadArrayTokens();
                    return type switch
                    {
                        'B' => new NbtByteArray(name, tokens.Select(t => (byte)sbyte.Parse(TrimSuffix(t, 'B'), CultureInfo.InvariantCulture)).ToArray()),
                        'I' => new NbtIntArray(name, tokens.Select(t => int.Parse(t, CultureInfo.InvariantCulture)).ToArray()),
                        _ => new NbtLongArray(name, tokens.Select(t => long.Parse(TrimSuffix(t, 'L'), CultureInfo.InvariantCulture)).ToArray()),
                    };
                }

                var values = new List<NbtTag>();
                SkipWhitespace();
                if (Peek() != ']')
                {
                    while (true)
                    {
                        values.Add(ReadValue(null));
                        SkipWhitespace();
                        if (Peek() == ',')
                        {
                            Position++;
                            continue;
                        }

                        break;
                    }
                }

                Expect(']');
                var list = new NbtList(name);
                foreach (NbtTag value in values)
                {
                    list.Add(value);
                }

                return list;
            }

            private List<string> ReadArrayTokens()
            {
                var tokens = new List<string>();
                SkipWhitespace();
                while (Peek() != ']')
                {
                    tokens.Add(ReadToken());
                    SkipWhitespace();
                    if (Peek() == ',')
                    {
                        Position++;
                        SkipWhitespace();
                    }
                }

                Position++;
                return tokens;
            }

            private static string TrimSuffix(string token, char suffix)
            {
                Assert.EndsWith(suffix.ToString(), token);
                return token[..^1];
            }

            private string ReadQuotedString()
            {
                Expect('"');
                var builder = new StringBuilder();
                while (true)
                {
                    char c = Peek();
                    Position++;
                    if (c == '"')
                    {
                        return builder.ToString();
                    }

                    if (c == '\\')
                    {
                        c = Peek();
                        Position++;
                    }

                    builder.Append(c);
                }
            }

            private string ReadToken()
            {
                int start = Position;
                while (!IsEnd && (char.IsAsciiLetterOrDigit(text[Position]) || "._+-".Contains(text[Position])))
                {
                    Position++;
                }

                if (Position == start)
                {
                    throw new FormatException($"値がありません（位置 {Position}）。");
                }

                return text[start..Position];
            }

            private static NbtTag ParseNumber(string? name, string token)
            {
                string body = token[..^1];
                return token[^1] switch
                {
                    'b' => new NbtByte(name, (byte)sbyte.Parse(body, CultureInfo.InvariantCulture)),
                    's' => new NbtShort(name, short.Parse(body, CultureInfo.InvariantCulture)),
                    'L' => new NbtLong(name, long.Parse(body, CultureInfo.InvariantCulture)),
                    'f' => new NbtFloat(name, float.Parse(body, NumberStyles.Float, CultureInfo.InvariantCulture)),
                    'd' => new NbtDouble(name, double.Parse(body, NumberStyles.Float, CultureInfo.InvariantCulture)),
                    _ => new NbtInt(name, int.Parse(token, CultureInfo.InvariantCulture)),
                };
            }

            private char Peek()
            {
                if (IsEnd)
                {
                    throw new FormatException("途中で終わっています。");
                }

                return text[Position];
            }

            private void Expect(char c)
            {
                if (Peek() != c)
                {
                    throw new FormatException($"'{c}' がありません（位置 {Position}、'{text[Position]}'）。");
                }

                Position++;
            }
        }
    }
}
