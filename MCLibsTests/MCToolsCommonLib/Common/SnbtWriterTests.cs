using System.Globalization;
using System.IO;
using fNbt;
using fNbt.Tags;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Common;

namespace MCLibsTests.MCToolsCommonLib.Common
{
    /// <summary>
    /// SnbtWriter のテスト
    /// </summary>
    public class SnbtWriterTests
    {
        // ── 数値 ─────────────────────────────────────────────────────────────

        public static TheoryData<NbtTag, string> Numbers => new()
        {
            { new NbtByte(1), "1b" },
            { new NbtByte(255), "-1b" },
            { new NbtByte(128), "-128b" },
            { new NbtShort(-300), "-300s" },
            { new NbtInt(int.MinValue), "-2147483648" },
            { new NbtLong(long.MaxValue), "9223372036854775807L" },
            { new NbtFloat(1.5F), "1.5f" },
            { new NbtFloat(64.0F), "64.0f" },
            { new NbtFloat(0.1F), "0.1f" },
            { new NbtDouble(12.5), "12.5d" },
            { new NbtDouble(64.0), "64.0d" },
            { new NbtDouble(-3.0), "-3.0d" },
            { new NbtDouble(0.0), "0.0d" },
            { new NbtDouble(-0.0), "-0.0d" },
            // Java の Double.toString と同じく、10^-3 以上 10^7 未満は指数を使わない
            { new NbtDouble(0.001), "0.001d" },
            { new NbtDouble(0.00123), "0.00123d" },
            { new NbtDouble(1234567.0), "1234567.0d" },
            { new NbtDouble(9999999.5), "9999999.5d" },
            // それ以外は指数の形（仮数部に小数点の後1桁以上、指数に + と先頭の0を付けない）
            { new NbtDouble(1E-05), "1.0E-5d" },
            { new NbtDouble(1E-04), "1.0E-4d" },
            { new NbtDouble(0.000999), "9.99E-4d" },
            { new NbtDouble(1E+07), "1.0E7d" },
            { new NbtDouble(12345678.0), "1.2345678E7d" },
            { new NbtDouble(1E+20), "1.0E20d" },
            { new NbtDouble(-2.5E-10), "-2.5E-10d" },
            { new NbtDouble(123456789012.5), "1.234567890125E11d" },
            { new NbtDouble(double.MaxValue), "1.7976931348623157E308d" },
            // 最短が1桁のときは、値に近い2桁を使う（Java と同じ）
            { new NbtDouble(double.Epsilon), "4.9E-324d" },
            { new NbtFloat(1E-30F), "1.0E-30f" },
            { new NbtFloat(1E+10F), "1.0E10f" },
            { new NbtFloat(float.MaxValue), "3.4028235E38f" },
            { new NbtFloat(float.Epsilon), "1.4E-45f" },
            { new NbtFloat(float.PositiveInfinity), "Infinityf" },
            { new NbtDouble(double.NaN), "NaNd" },
            { new NbtDouble(double.NegativeInfinity), "-Infinityd" },
        };

        [Theory]
        [MemberData(nameof(Numbers))]
        public void Write_Number_UsesSuffixOfType(NbtTag tag, string expected)
        {
            Assert.Equal(expected, SnbtWriter.Write(tag));
        }

        [Fact]
        public void Write_Double_IndependentOfCurrentCulture()
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");

                Assert.Equal("12.5d", SnbtWriter.Write(new NbtDouble(12.5)));
                Assert.Equal("-1234567", SnbtWriter.Write(new NbtInt(-1234567)));
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        // ── 配列 ─────────────────────────────────────────────────────────────

        [Fact]
        public void Write_Arrays_UseTypePrefix()
        {
            Assert.Equal("[B;1B,-1B,0B]", SnbtWriter.Write(new NbtByteArray([1, 255, 0])));
            Assert.Equal("[I;1,-2,3,4]", SnbtWriter.Write(new NbtIntArray([1, -2, 3, 4])));
            Assert.Equal("[L;1L,-2L]", SnbtWriter.Write(new NbtLongArray([1L, -2L])));
        }

        [Fact]
        public void Write_EmptyArrays_HaveOnlyPrefix()
        {
            Assert.Equal("[B;]", SnbtWriter.Write(new NbtByteArray([])));
            Assert.Equal("[I;]", SnbtWriter.Write(new NbtIntArray([])));
            Assert.Equal("[L;]", SnbtWriter.Write(new NbtLongArray([])));
        }

        // ── 文字列・キー ─────────────────────────────────────────────────────

        [Theory]
        [InlineData("abc", "\"abc\"")]
        [InlineData("", "\"\"")]
        [InlineData("a\"b", "\"a\\\"b\"")]
        [InlineData("a\\b", "\"a\\\\b\"")]
        [InlineData("It's", "\"It's\"")]
        [InlineData("村人", "\"村人\"")]
        [InlineData("1行目\n2行目", "\"1行目\n2行目\"")]
        public void Write_String_IsAlwaysQuotedAndEscaped(string value, string expected)
        {
            Assert.Equal(expected, SnbtWriter.Write(new NbtString(value)));
        }

        [Theory]
        [InlineData("id", "id")]
        [InlineData("UUID", "UUID")]
        [InlineData("a_b-c.d+e", "a_b-c.d+e")]
        [InlineData("123", "123")]
        [InlineData("minecraft:health", "\"minecraft:health\"")]
        [InlineData("a b", "\"a b\"")]
        [InlineData("", "\"\"")]
        [InlineData("名前", "\"名前\"")]
        [InlineData("a\"b", "\"a\\\"b\"")]
        public void FormatKey_QuotesOnlyWhenNeeded(string key, string expected)
        {
            Assert.Equal(expected, SnbtWriter.FormatKey(key));
        }

        // ── compound・リスト ────────────────────────────────────────────────

        [Fact]
        public void Write_Compound_KeepsOrderWithoutSpaces()
        {
            var compound = new NbtCompound("")
            {
                new NbtString("id", "minecraft:iron_golem"),
                new NbtIntArray("UUID", [1, 2, 3, 4]),
                new NbtList("Pos", NbtTagType.Double) { new NbtDouble(12.5), new NbtDouble(64.0), new NbtDouble(-3.5) },
                new NbtCompound("minecraft:brain"),
            };

            Assert.Equal("{id:\"minecraft:iron_golem\",UUID:[I;1,2,3,4],Pos:[12.5d,64.0d,-3.5d],\"minecraft:brain\":{}}", SnbtWriter.Write(compound));
        }

        [Fact]
        public void Write_EmptyListAndNestedLists()
        {
            var compound = new NbtCompound("")
            {
                new NbtList("Empty"),
                new NbtList("Nested", NbtTagType.List)
                {
                    new NbtList(NbtTagType.Int) { new NbtInt(1), new NbtInt(2) },
                    new NbtList(NbtTagType.String) { new NbtString("a") },
                },
                new NbtList("Items", NbtTagType.Compound)
                {
                    new NbtCompound { new NbtString("id", "minecraft:bread"), new NbtByte("Count", 12) },
                },
            };

            Assert.Equal("{Empty:[],Nested:[[1,2],[\"a\"]],Items:[{id:\"minecraft:bread\",Count:12b}]}", SnbtWriter.Write(compound));
        }

        // ── 読み戻し ─────────────────────────────────────────────────────────

        /// <summary>
        /// すべての型を含むエンティティらしい NBT
        /// </summary>
        private static NbtCompound CreateAllTypes()
        {
            return new NbtCompound("")
            {
                new NbtString("id", "mca:female_villager"),
                new NbtByte("OnGround", 1),
                new NbtByte("Negative", 200),
                new NbtShort("Air", 300),
                new NbtInt("Age", -24000),
                new NbtLong("WorldUUIDMost", -8821701914186040658L),
                new NbtFloat("Health", 19.25F),
                new NbtFloat("Tiny", 1.0E-30F),
                new NbtDouble("FallDistance", 0.1 + 0.2),
                new NbtByteArray("Bytes", [0, 127, 128, 255]),
                new NbtIntArray("UUID", [int.MinValue, -1, 0, int.MaxValue]),
                new NbtLongArray("Longs", [long.MinValue, 0L, long.MaxValue]),
                new NbtString("CustomName", "{\"text\":\"\\\"Bob\\\" \\\\ 村人\"}"),
                new NbtString("Multiline", "1行目\n2行目"),
                new NbtList("Pos", NbtTagType.Double) { new NbtDouble(-1820.5), new NbtDouble(70.0), new NbtDouble(-690.25) },
                new NbtList("Tags"),
                new NbtCompound("minecraft:brain")
                {
                    new NbtCompound("memories") { new NbtLong("minecraft:last_slept", 123L) },
                },
                new NbtList("Passengers", NbtTagType.Compound)
                {
                    new NbtCompound { new NbtString("id", "minecraft:chicken"), new NbtCompound("") },
                },
            };
        }

        [Fact]
        public void Write_AllTypes_ReadsBackToSameNbt()
        {
            NbtCompound original = CreateAllTypes();

            NbtTag parsed = TestSnbt.Parse(SnbtWriter.Write(original));

            TestSnbt.AssertEqual(original, parsed);
        }

        [Fact]
        public void WriteList_WritesOneValuePerLineInsideList()
        {
            var first = new NbtCompound("") { new NbtString("id", "minecraft:iron_golem") };
            var second = new NbtCompound("") { new NbtString("id", "minecraft:cat"), new NbtInt("CatType", 3) };
            using var writer = new StringWriter();

            SnbtWriter.WriteList(writer, [first, second]);

            Assert.Equal("[\n{id:\"minecraft:iron_golem\"},\n{id:\"minecraft:cat\",CatType:3}\n]\n", writer.ToString());
        }

        [Fact]
        public void WriteList_Empty_WritesEmptyList()
        {
            using var writer = new StringWriter();

            SnbtWriter.WriteList(writer, []);

            Assert.Equal("[]\n", writer.ToString());
            TestSnbt.AssertEqual(new NbtList(), TestSnbt.Parse(writer.ToString()));
        }

        [Fact]
        public void WriteList_ReadsBackAsWholeAndByLine()
        {
            NbtCompound first = CreateAllTypes();
            first.Remove("Multiline");   // 改行を含む文字列が無ければ、1行に1つになる
            var second = new NbtCompound("") { new NbtString("id", "minecraft:cat") };
            using var writer = new StringWriter();

            SnbtWriter.WriteList(writer, [first, second]);

            // 全体を1つのリストとして読める
            var whole = (NbtList)TestSnbt.Parse(writer.ToString());
            Assert.Equal(2, whole.Count);
            TestSnbt.AssertEqual(first, whole[0]);
            TestSnbt.AssertEqual(second, whole[1]);

            // 最初と最後の行を除き、行ごとに（末尾の「,」を除いて）読める
            string[] lines = writer.ToString().Split('\n');
            Assert.Equal(["[", "]", ""], [lines[0], lines[3], lines[4]]);
            TestSnbt.AssertEqual(first, TestSnbt.Parse(lines[1].TrimEnd(',')));
            TestSnbt.AssertEqual(second, TestSnbt.Parse(lines[2]));
        }

        [Fact]
        public void Write_Null_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => SnbtWriter.Write(null!));
            Assert.Throws<ArgumentNullException>(() => SnbtWriter.WriteList(new StringWriter(), null!));
        }
    }
}
