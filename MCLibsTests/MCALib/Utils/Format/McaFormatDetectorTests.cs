using fNbt;
using MCALib.Data;
using MCALib.Utils.Format;
using MCLibsTests.Helpers;

namespace MCLibsTests.MCALib.Utils.Format
{
    /// <summary>
    /// McaFormatDetector のテスト
    /// </summary>
    public class McaFormatDetectorTests
    {
        private static readonly int[] VillagerUUID = [11, 12, 13, 14];

        // ── Detect ───────────────────────────────────────────────────────────

        [Fact]
        public void Detect_LegacyVillager_ReturnsLegacy()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));

            Assert.Equal(McaDataFormat.Legacy, McaFormatDetector.Detect(entity));
        }

        [Fact]
        public void Detect_TransitionalVillager_ReturnsTransitional()
        {
            var entity = TestMCA.CreateTransitionalVillagerNbt(VillagerUUID, (0, 0, 0));

            Assert.Equal(McaDataFormat.Transitional, McaFormatDetector.Detect(entity));
        }

        [Fact]
        public void Detect_V1Villager_ReturnsV1()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));

            Assert.Equal(McaDataFormat.V1, McaFormatDetector.Detect(entity));
        }

        [Fact]
        public void Detect_EmptyCompound_ReturnsLegacy()
        {
            Assert.Equal(McaDataFormat.Legacy, McaFormatDetector.Detect(new NbtCompound()));
        }

        [Theory]
        [InlineData("HairColor")]
        [InlineData("HairStyle")]
        [InlineData("Skin")]
        public void Detect_OneTransitionalKeyWithoutDataVersion_ReturnsTransitional(string key)
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Add(key == "HairColor" ? new NbtInt(key, 0) : new NbtString(key, ""));

            Assert.Equal(McaDataFormat.Transitional, McaFormatDetector.Detect(entity));
        }

        [Fact]
        public void Detect_OtherAppearanceKeyOnly_ReturnsLegacy()
        {
            // 判定に使うのは HairColor・HairStyle・Skin だけ
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Add(new NbtInt("EyeColor", -1));

            Assert.Equal(McaDataFormat.Legacy, McaFormatDetector.Detect(entity));
        }

        [Theory]
        [InlineData(2)]
        [InlineData(100)]
        public void Detect_DataVersionTwoOrMore_ReturnsUnknown(int version)
        {
            var entity = new NbtCompound { new NbtInt("MCADataVersion", version) };

            Assert.Equal(McaDataFormat.Unknown, McaFormatDetector.Detect(entity));
        }

        [Fact]
        public void Detect_DataVersionOneWithTransitionalKeys_ReturnsV1()
        {
            // MCADataVersion があれば、見た目のキーより優先する
            var entity = TestMCA.CreateTransitionalVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Add(new NbtInt("MCADataVersion", 1));

            Assert.Equal(McaDataFormat.V1, McaFormatDetector.Detect(entity));
        }

        [Fact]
        public void Detect_DataVersionAsByte_ReadsAsNumber()
        {
            var entity = new NbtCompound { new NbtByte("MCADataVersion", 1) };

            Assert.Equal(McaDataFormat.V1, McaFormatDetector.Detect(entity));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void Detect_DataVersionZeroOrLess_TreatedAsMissing(int version)
        {
            var legacy = new NbtCompound { new NbtInt("MCADataVersion", version) };
            var transitional = new NbtCompound { new NbtInt("MCADataVersion", version), new NbtString("Skin", "") };

            Assert.Equal(McaDataFormat.Legacy, McaFormatDetector.Detect(legacy));
            Assert.Equal(McaDataFormat.Transitional, McaFormatDetector.Detect(transitional));
        }

        [Fact]
        public void Detect_DataVersionNotNumeric_TreatedAsMissing()
        {
            // MCA 自身も、数値でない MCADataVersion は無いものとして扱う
            var entity = new NbtCompound { new NbtString("MCADataVersion", "1") };

            Assert.Equal(McaDataFormat.Legacy, McaFormatDetector.Detect(entity));
        }

        // ── GetDataVersion ───────────────────────────────────────────────────

        [Fact]
        public void GetDataVersion_Present_ReturnsValue()
        {
            var entity = new NbtCompound { new NbtInt("MCADataVersion", 1) };

            Assert.Equal(1, McaFormatDetector.GetDataVersion(entity));
        }

        [Fact]
        public void GetDataVersion_Missing_ReturnsZero()
        {
            Assert.Equal(0, McaFormatDetector.GetDataVersion(new NbtCompound()));
        }
    }
}
