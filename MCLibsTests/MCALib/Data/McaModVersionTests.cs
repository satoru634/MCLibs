using MCALib.Data;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// McaModVersion のテスト
    /// </summary>
    public class McaModVersionTests
    {
        // ── TryParse / Parse ──────────────────────────────────────────────────

        [Fact]
        public void TryParse_ReleaseWithBuildMetadata_ReadsAllParts()
        {
            Assert.True(McaModVersion.TryParse("7.6.12+1.20.1", out McaModVersion? version));

            Assert.Equal(7, version.Major);
            Assert.Equal(6, version.Minor);
            Assert.Equal(12, version.Patch);
            Assert.Empty(version.PreRelease);
            Assert.False(version.IsPreRelease);
            Assert.Equal("1.20.1", version.BuildMetadata);
            Assert.Equal("7.6.12+1.20.1", version.Text);
            Assert.Equal("7.6.12+1.20.1", version.ToString());
        }

        [Fact]
        public void TryParse_PreRelease_ReadsIdentifiers()
        {
            Assert.True(McaModVersion.TryParse(" 7.7.0-beta.1+1.20.1 ", out McaModVersion? version));

            Assert.Equal((7, 7, 0), (version.Major, version.Minor, version.Patch));
            Assert.Equal(new[] { "beta", "1" }, version.PreRelease);
            Assert.True(version.IsPreRelease);
            Assert.Equal("1.20.1", version.BuildMetadata);
            Assert.Equal("7.7.0-beta.1+1.20.1", version.Text);
        }

        [Theory]
        [InlineData("7", 7, 0, 0)]
        [InlineData("7.7", 7, 7, 0)]
        [InlineData("7.6.12", 7, 6, 12)]
        public void TryParse_MissingMinorOrPatch_IsZero(string text, int major, int minor, int patch)
        {
            Assert.True(McaModVersion.TryParse(text, out McaModVersion? version));

            Assert.Equal((major, minor, patch), (version.Major, version.Minor, version.Patch));
            Assert.Equal("", version.BuildMetadata);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("abc")]
        [InlineData("7.6.12.1")]
        [InlineData("7..12")]
        [InlineData("7.6.x")]
        [InlineData("-7.6.12")]
        [InlineData("+7.6.12")]
        [InlineData("7.6.12-")]
        [InlineData("7.6.12-beta..1")]
        [InlineData("${file.jarVersion}")]
        [InlineData("99999999999.0.0")]
        [InlineData("７.6.12")]
        [InlineData("7.7.0+")]
        [InlineData("7.7.0+1+2")]
        [InlineData("7.7.0+1..20")]
        [InlineData("7.7.0+1.20.1.")]
        [InlineData("7.7.0+1 20")]
        [InlineData("7.7.0+1_20")]
        [InlineData("7.7.0-beta_1")]
        [InlineData("7.7.0-be ta.1")]
        [InlineData("7.7.0-beta.")]
        [InlineData("7.7.0-+1.20.1")]
        public void TryParse_InvalidText_ReturnsFalse(string? text)
        {
            Assert.False(McaModVersion.TryParse(text, out McaModVersion? version));
            Assert.Null(version);
        }

        [Fact]
        public void TryParse_HyphenInIdentifiers_IsAllowed()
        {
            Assert.True(McaModVersion.TryParse("7.7.0-rc-1.2+1.20.1-forge", out McaModVersion? version));

            Assert.Equal(new[] { "rc-1", "2" }, version.PreRelease);
            Assert.Equal("1.20.1-forge", version.BuildMetadata);
        }

        [Fact]
        public void Parse_InvalidText_ThrowsFormatException()
        {
            Assert.Throws<FormatException>(() => McaModVersion.Parse("invalid"));
        }

        // ── CompareTo ─────────────────────────────────────────────────────────

        [Theory]
        [InlineData("7.6.12", "7.6.13")]
        [InlineData("7.6.12", "7.7.0")]
        [InlineData("7.6.12", "8.0.0")]
        [InlineData("7.6.9", "7.6.12")]
        [InlineData("7.6.27", "7.6.28-beta.1")]
        [InlineData("7.6.28-beta.1", "7.6.28-beta.2")]
        [InlineData("7.6.28-beta.2", "7.6.28-beta.10")]
        [InlineData("7.7.0-alpha.5", "7.7.0-beta.1")]
        [InlineData("7.7.0-beta", "7.7.0-beta.1")]
        [InlineData("7.7.0-beta.1", "7.7.0-beta.rc")]
        [InlineData("7.7.0-beta.10", "7.7.0")]
        [InlineData("7.7.0-beta.1+1.20.1", "7.7.0+1.20.1")]
        [InlineData("1.0.0-1", "1.0.0-01a")]
        [InlineData("1.0.0-9", "1.0.0-99999999999999999999")]
        public void CompareTo_OlderVersion_IsLess(string older, string newer)
        {
            McaModVersion a = McaModVersion.Parse(older);
            McaModVersion b = McaModVersion.Parse(newer);

            Assert.True(a.CompareTo(b) < 0);
            Assert.True(b.CompareTo(a) > 0);
            Assert.True(a < b);
            Assert.True(a <= b);
            Assert.True(b > a);
            Assert.True(b >= a);
            Assert.False(a == b);
            Assert.True(a != b);
        }

        [Theory]
        [InlineData("7.6.12+1.20.1", "7.6.12+1.21.1")]
        [InlineData("7.6.12", "7.6.12+1.20.1")]
        [InlineData("7.7", "7.7.0")]
        [InlineData("7.7.0-beta.01", "7.7.0-beta.1")]
        public void CompareTo_SameVersionIgnoringBuildMetadata_IsEqual(string left, string right)
        {
            McaModVersion a = McaModVersion.Parse(left);
            McaModVersion b = McaModVersion.Parse(right);

            Assert.Equal(0, a.CompareTo(b));
            Assert.True(a == b);
            Assert.True(a.Equals(b));
            Assert.True(a.Equals((object)b));
            Assert.Equal(a.GetHashCode(), b.GetHashCode());
            Assert.True(a <= b);
            Assert.True(a >= b);
        }

        [Fact]
        public void CompareTo_Null_IsGreater()
        {
            McaModVersion version = McaModVersion.Parse("7.6.12");
            McaModVersion? none = null;

            Assert.True(version.CompareTo(null) > 0);
            Assert.True(version > none);
            Assert.True(none < version);
            Assert.False(version == none);
            Assert.False(version.Equals(null));
            Assert.False(version.Equals("7.6.12"));
        }

        [Fact]
        public void Operators_BothNull_AreEqual()
        {
            McaModVersion? a = null;
            McaModVersion? b = null;

            Assert.True(a == b);
            Assert.False(a != b);
            Assert.False(a < b);
            Assert.True(a <= b);
        }

        // ── V1DataFormat ──────────────────────────────────────────────────────

        [Theory]
        [InlineData("7.6.12+1.20.1", false)]
        [InlineData("7.6.28-beta.10+1.20.1", false)]
        [InlineData("7.7.0-beta.1+1.20.1", true)]
        [InlineData("7.7.0+1.20.1", true)]
        [InlineData("7.7.3+1.20.1", true)]
        public void V1DataFormat_IsFirstVersionOfNewFormat(string text, bool expectedNewFormat)
        {
            Assert.Equal(expectedNewFormat, McaModVersion.Parse(text) >= McaModVersion.V1DataFormat);
        }

        // ── LayeredSkin ───────────────────────────────────────────────────────

        [Theory]
        [InlineData("7.6.12+1.20.1", false)]
        [InlineData("7.6.27+1.20.1", false)]
        [InlineData("7.6.28-alpha.1+1.20.1", false)]   // alpha は beta より前
        [InlineData("7.6.28-beta.1+1.20.1", true)]
        [InlineData("7.6.28-beta.10+1.20.1", true)]
        [InlineData("7.6.28+1.20.1", true)]
        [InlineData("7.7.3+1.20.1", true)]
        public void LayeredSkin_IsFirstVersionOfNewSkin(string text, bool expected)
        {
            Assert.Equal(expected, McaModVersion.Parse(text) >= McaModVersion.LayeredSkin);
        }
    }
}
