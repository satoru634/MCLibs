using fNbt;
using MCToolsCommonLib.Common;

namespace MCLibsTests.MCToolsCommonLib.Common
{
    /// <summary>
    /// NbtValueReader のテスト
    /// </summary>
    public class NbtValueReaderTests
    {
        /// <summary>
        /// 各型の値を1つずつ持つ compound を作成する。
        /// </summary>
        private static NbtCompound CreateCompound()
        {
            return new NbtCompound("root")
            {
                new NbtByte("byte", 200),
                new NbtShort("short", -300),
                new NbtInt("int", 123456),
                new NbtLong("long", 0x1_0000_0005L),
                new NbtFloat("float", -1.5F),
                new NbtDouble("double", 2.75),
                new NbtString("string", "text"),
                new NbtIntArray("intArray", [1, 2, 3, 4]),
                new NbtCompound("compound") { new NbtInt("child", 1) },
                new NbtList("list", NbtTagType.Int) { new NbtInt(1) },
            };
        }

        // ── IsNumeric ────────────────────────────────────────────────────────

        [Theory]
        [InlineData("byte", true)]
        [InlineData("short", true)]
        [InlineData("int", true)]
        [InlineData("long", true)]
        [InlineData("float", true)]
        [InlineData("double", true)]
        [InlineData("string", false)]
        [InlineData("intArray", false)]
        [InlineData("compound", false)]
        [InlineData("list", false)]
        public void IsNumeric_EachTagType_ReturnsWhetherNumeric(string key, bool expected)
        {
            var compound = CreateCompound();

            bool actual = NbtValueReader.IsNumeric(compound[key]);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void IsNumeric_Null_ReturnsFalse()
        {
            Assert.False(NbtValueReader.IsNumeric(null));
        }

        // ── TryGetNumber ─────────────────────────────────────────────────────

        [Fact]
        public void TryGetNumber_Byte_ReturnsSignedValue()
        {
            bool found = NbtValueReader.TryGetNumber(new NbtByte(200), out double value);

            Assert.True(found);
            Assert.Equal(-56, value);
        }

        [Fact]
        public void TryGetNumber_String_ReturnsFalseAndZero()
        {
            bool found = NbtValueReader.TryGetNumber(new NbtString("1"), out double value);

            Assert.False(found);
            Assert.Equal(0, value);
        }

        // ── GetInt ───────────────────────────────────────────────────────────

        [Theory]
        [InlineData("byte", -56)]
        [InlineData("short", -300)]
        [InlineData("int", 123456)]
        [InlineData("long", 5)]
        [InlineData("float", -2)]
        [InlineData("double", 2)]
        public void GetInt_NumericTag_ReturnsConvertedValue(string key, int expected)
        {
            var compound = CreateCompound();

            int actual = NbtValueReader.GetInt(compound, key, -1);

            Assert.Equal(expected, actual);
        }

        [Theory]
        [InlineData("missing")]
        [InlineData("string")]
        [InlineData("compound")]
        public void GetInt_MissingOrNotNumeric_ReturnsDefault(string key)
        {
            var compound = CreateCompound();

            int actual = NbtValueReader.GetInt(compound, key, -1);

            Assert.Equal(-1, actual);
        }

        [Fact]
        public void GetInt_DefaultOmitted_ReturnsZero()
        {
            Assert.Equal(0, NbtValueReader.GetInt(new NbtCompound(), "missing"));
        }

        [Fact]
        public void GetInt_NotCompound_ReturnsDefault()
        {
            Assert.Equal(7, NbtValueReader.GetInt(new NbtInt("value", 1), "value", 7));
        }

        [Fact]
        public void GetInt_NullTag_ReturnsDefault()
        {
            Assert.Equal(7, NbtValueReader.GetInt(null, "value", 7));
        }

        [Theory]
        [InlineData(1e20, int.MaxValue)]
        [InlineData(-1e20, int.MinValue)]
        [InlineData(double.NaN, 0)]
        public void GetInt_DoubleOutOfRange_ClampsLikeJava(double value, int expected)
        {
            var compound = new NbtCompound { new NbtDouble("value", value) };

            int actual = NbtValueReader.GetInt(compound, "value", -1);

            Assert.Equal(expected, actual);
        }

        // ── GetLong ──────────────────────────────────────────────────────────

        [Theory]
        [InlineData("int", 123456L)]
        [InlineData("long", 0x1_0000_0005L)]
        [InlineData("float", -2L)]
        [InlineData("double", 2L)]
        public void GetLong_NumericTag_ReturnsConvertedValue(string key, long expected)
        {
            var compound = CreateCompound();

            long actual = NbtValueReader.GetLong(compound, key, -1);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void GetLong_Missing_ReturnsDefault()
        {
            Assert.Equal(-1L, NbtValueReader.GetLong(CreateCompound(), "missing", -1));
        }

        [Theory]
        [InlineData(1e30, long.MaxValue)]
        [InlineData(-1e30, long.MinValue)]
        [InlineData(double.NaN, 0L)]
        public void GetLong_DoubleOutOfRange_ClampsLikeJava(double value, long expected)
        {
            var compound = new NbtCompound { new NbtDouble("value", value) };

            long actual = NbtValueReader.GetLong(compound, "value", -1);

            Assert.Equal(expected, actual);
        }

        // ── GetFloat ─────────────────────────────────────────────────────────

        [Theory]
        [InlineData("int", 123456.0F)]
        [InlineData("float", -1.5F)]
        [InlineData("double", 2.75F)]
        public void GetFloat_NumericTag_ReturnsConvertedValue(string key, float expected)
        {
            var compound = CreateCompound();

            float actual = NbtValueReader.GetFloat(compound, key, -1.0F);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void GetFloat_MissingOrNotNumeric_ReturnsDefault()
        {
            var compound = CreateCompound();

            Assert.Equal(0.5F, NbtValueReader.GetFloat(compound, "missing", 0.5F));
            Assert.Equal(0.5F, NbtValueReader.GetFloat(compound, "string", 0.5F));
        }

        [Theory]
        [InlineData(float.NaN)]
        [InlineData(float.PositiveInfinity)]
        [InlineData(float.NegativeInfinity)]
        public void GetFloat_NonFiniteFloat_ReturnsDefault(float value)
        {
            var compound = new NbtCompound("root") { new NbtFloat("value", value) };

            Assert.Equal(0.5F, NbtValueReader.GetFloat(compound, "value", 0.5F));
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(1e300)]     // float に変換すると無限大になる
        [InlineData(-1e300)]
        public void GetFloat_NonFiniteOrOverflowDouble_ReturnsDefault(double value)
        {
            var compound = new NbtCompound("root") { new NbtDouble("value", value) };

            Assert.Equal(0.5F, NbtValueReader.GetFloat(compound, "value", 0.5F));
        }

        // ── GetDouble ────────────────────────────────────────────────────────

        [Fact]
        public void GetDouble_NumericTag_ReturnsValue()
        {
            var compound = CreateCompound();

            Assert.Equal(2.75, NbtValueReader.GetDouble(compound, "double"));
            Assert.Equal(-1.5, NbtValueReader.GetDouble(compound, "float"));
        }

        [Fact]
        public void GetDouble_Missing_ReturnsDefault()
        {
            Assert.Equal(0.25, NbtValueReader.GetDouble(CreateCompound(), "missing", 0.25));
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(double.NegativeInfinity)]
        public void GetDouble_NonFinite_ReturnsDefault(double value)
        {
            var compound = new NbtCompound("root") { new NbtDouble("value", value) };

            Assert.Equal(0.25, NbtValueReader.GetDouble(compound, "value", 0.25));
        }

        [Fact]
        public void GetDouble_NonFiniteFloatTag_ReturnsDefault()
        {
            var compound = new NbtCompound("root") { new NbtFloat("value", float.NaN) };

            Assert.Equal(0.25, NbtValueReader.GetDouble(compound, "value", 0.25));
        }

        // ── GetBool ──────────────────────────────────────────────────────────

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        public void GetBool_ByteTag_ReturnsWhetherNonZero(byte value, bool expected)
        {
            var compound = new NbtCompound { new NbtByte("flag", value) };

            bool actual = NbtValueReader.GetBool(compound, "flag", !expected);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void GetBool_IntTag_ReturnsWhetherNonZero()
        {
            var compound = new NbtCompound { new NbtInt("flag", 1) };

            Assert.True(NbtValueReader.GetBool(compound, "flag"));
        }

        [Fact]
        public void GetBool_MissingOrNotNumeric_ReturnsDefault()
        {
            var compound = CreateCompound();

            Assert.True(NbtValueReader.GetBool(compound, "missing", true));
            Assert.True(NbtValueReader.GetBool(compound, "string", true));
            Assert.False(NbtValueReader.GetBool(compound, "missing"));
        }

        // ── GetString ────────────────────────────────────────────────────────

        [Fact]
        public void GetString_StringTag_ReturnsValue()
        {
            Assert.Equal("text", NbtValueReader.GetString(CreateCompound(), "string", "default"));
        }

        [Theory]
        [InlineData("missing")]
        [InlineData("int")]
        public void GetString_MissingOrNotString_ReturnsDefault(string key)
        {
            Assert.Equal("default", NbtValueReader.GetString(CreateCompound(), key, "default"));
        }

        [Fact]
        public void GetString_DefaultOmitted_ReturnsEmpty()
        {
            Assert.Equal("", NbtValueReader.GetString(CreateCompound(), "missing"));
        }

        // ── GetIntArray ──────────────────────────────────────────────────────

        [Fact]
        public void GetIntArray_IntArrayTag_ReturnsValue()
        {
            Assert.Equal(new[] { 1, 2, 3, 4 }, NbtValueReader.GetIntArray(CreateCompound(), "intArray"));
        }

        [Theory]
        [InlineData("missing")]
        [InlineData("int")]
        public void GetIntArray_MissingOrNotIntArray_ReturnsEmpty(string key)
        {
            Assert.Empty(NbtValueReader.GetIntArray(CreateCompound(), key));
        }

        // ── GetCompound ──────────────────────────────────────────────────────

        [Fact]
        public void GetCompound_CompoundTag_ReturnsCompound()
        {
            NbtCompound? actual = NbtValueReader.GetCompound(CreateCompound(), "compound");

            Assert.NotNull(actual);
            Assert.Equal(1, NbtValueReader.GetInt(actual, "child"));
        }

        [Theory]
        [InlineData("missing")]
        [InlineData("list")]
        public void GetCompound_MissingOrNotCompound_ReturnsNull(string key)
        {
            Assert.Null(NbtValueReader.GetCompound(CreateCompound(), key));
        }

        // ── GetList ──────────────────────────────────────────────────────────

        [Fact]
        public void GetList_ListTag_ReturnsList()
        {
            NbtList? actual = NbtValueReader.GetList(CreateCompound(), "list");

            Assert.NotNull(actual);
            Assert.Single(actual);
        }

        [Theory]
        [InlineData("missing")]
        [InlineData("compound")]
        public void GetList_MissingOrNotList_ReturnsNull(string key)
        {
            Assert.Null(NbtValueReader.GetList(CreateCompound(), key));
        }
    }
}
