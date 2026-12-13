using fNbt;
using MCALib.Data;
using MCALib.Utils.Format;
using MCLibsTests.Helpers;

namespace MCLibsTests.MCALib.Utils.Format
{
    /// <summary>
    /// McaEntityNormalizer のテスト
    /// </summary>
    public class McaEntityNormalizerTests
    {
        private static readonly int[] VillagerUUID = [11, 12, 13, 14];
        private const string Player = "00000001-0000-0002-0000-000300000004";

        /// <summary>
        /// 旧キー → C 形式のキーの対応表（MCA 7.7.3 の PersonalityAndTraitsFix.LEGACY_KEYS を書き写したもの）
        /// </summary>
        public static TheoryData<string, string> LegacyKeyPairs => new()
        {
            { "babyItem", "BabyItem" },
            { "wood", "Wood" },
            { "color", "Color" },
            { "isProcreating", "IsProcreating" },
            { "lastProcreation", "LastProcreation" },
            { "memories", "Memories" },
            { "personality", "Personality" },
            { "traits", "Traits" },
            { "mood", "Mood" },
            { "moveState", "MoveState" },
            { "activeChore", "ActiveChore" },
            { "choreAssigningPlayer", "ChoreAssigningPlayer" },
            { "isPanicking", "IsPanicking" },
            { "wearArmor", "WearArmor" },
            { "clothes", "Clothes" },
            { "hair", "Hair" },
            { "ageState", "AgeState" },
            { "infectionProgress", "InfectionProgress" },
            { "growthAmount", "GrowthAmount" },
            { "attackStage", "AttackStage" },
            { "hasBaby", "HasBaby" },
            { "isBabyMale", "IsBabyMale" },
            { "babyAge", "BabyAge" },
            { "buildings", "HomeVillage" },
            { "gender", "Gender" },
            { "gene_size", "GeneSize" },
            { "gene_width", "GeneWidth" },
            { "gene_breast", "GeneBreast" },
            { "gene_melanin", "GeneMelanin" },
            { "gene_hemoglobin", "GeneHemoglobin" },
            { "gene_eumelanin", "GeneEumelanin" },
            { "gene_pheomelanin", "GenePheomelanin" },
            { "gene_skin", "GeneSkin" },
            { "gene_face", "GeneFace" },
            { "gene_eyebrightness", "GeneEyeBrightness" },
            { "gene_voice", "GeneVoice" },
            { "gene_voice_tone", "GeneVoiceTone" },
        };

        /// <summary>
        /// 性格の順番 → C 形式の ID と、変換前の名前（mca-version-differences.md の 4.1）
        /// </summary>
        public static TheoryData<int, string, string> LegacyPersonalities => new()
        {
            { 0, "mca:unassigned", "unassigned" },
            { 1, "mca:unassigned", "athletic" },
            { 2, "mca:confident", "confident" },
            { 3, "mca:friendly", "friendly" },
            { 4, "mca:flirty", "flirty" },
            { 5, "mca:upbeat", "witty" },
            { 6, "mca:introverted", "shy" },
            { 7, "mca:gloomy", "gloomy" },
            { 8, "mca:sensitive", "sensitive" },
            { 9, "mca:greedy", "greedy" },
            { 10, "mca:odd", "odd" },
            { 11, "mca:relaxed", "lazy" },
            { 12, "mca:crabby", "grumpy" },
            { 13, "mca:peppy", "peppy" },
            { 14, "mca:unassigned", "unassigned" },
            { -1, "mca:unassigned", "unassigned" },
        };

        /// <summary>
        /// A・B 形式の特性の名前 → C 形式の ID（mca-version-differences.md の 4.2）
        /// </summary>
        public static TheoryData<string, string> LegacyTraits => new()
        {
            { "LEFT_HANDED", "mca:left_handed" },
            { "WEAK", "mca:weak" },
            { "TOUGH", "mca:tough" },
            { "COLOR_BLIND", "mca:color_blind" },
            { "HETEROCHROMIA", "mca:heterochromia" },
            { "LACTOSE_INTOLERANCE", "mca:lactose_intolerance" },
            { "COELIAC_DISEASE", "mca:coeliac_disease" },
            { "DIABETES", "mca:diabetes" },
            { "DWARFISM", "mca:dwarfism" },
            { "ALBINISM", "mca:albinism" },
            { "VEGETARIAN", "mca:vegetarian" },
            { "BISEXUAL", "mca:bisexual" },
            { "HOMOSEXUAL", "mca:homosexual" },
            { "ASEXUAL", "mca:asexual" },
            { "ELECTRIFIED", "mca:electrified" },
            { "SIRBEN", "mca:sirben" },
            { "RAINBOW", "mca:rainbow" },
            { "RAINBOW_EYES", "mca:rainbow_eyes" },
            { "INFERTILE", "mca:infertile" },
            { "NO_AGING", "mca:no_aging" },
        };

        /// <summary>
        /// 性格だけを持つ A 形式の村人を作る。
        /// </summary>
        private static NbtCompound CreateWithPersonality(NbtTag personality)
        {
            personality.Name = "personality";
            return new NbtCompound { personality };
        }

        /// <summary>
        /// 髪の色（float 3つ）だけを持つ A 形式の村人を作る。
        /// </summary>
        private static NbtCompound CreateWithHairColor(float red, float green, float blue)
        {
            return new NbtCompound
            {
                new NbtFloat("hair_color_red", red),
                new NbtFloat("hair_color_green", green),
                new NbtFloat("hair_color_blue", blue),
            };
        }

        /// <summary>
        /// 特性の compound を取得する。
        /// </summary>
        private static NbtCompound GetTraits(McaNormalizationResult result)
        {
            return Assert.IsType<NbtCompound>(result.Data["Traits"]);
        }

        // ── Normalize（形式ごとの全体の変換） ─────────────────────────────────

        [Fact]
        public void Normalize_LegacyVillager_MatchesV1Villager()
        {
            var legacy = TestMCA.CreateVillagerNbt(VillagerUUID, (1, 2, 3), "mca:guard", (Player, 20));
            var v1 = TestMCA.CreateV1VillagerNbt(VillagerUUID, (1, 2, 3), "mca:guard", (Player, 20));

            var result = McaEntityNormalizer.Normalize(legacy);

            Assert.Equal(McaDataFormat.Legacy, result.SourceFormat);
            Assert.Equal(TestMCA.LegacyPersonalityName, result.SourcePersonalityName);
            foreach (NbtTag tag in result.Data.Tags)
            {
                Assert.True(v1.Contains(tag.Name!), $"C 形式に無いキー: {tag.Name}");
                Assert.Equal(v1[tag.Name!].ToString(), tag.ToString());
            }
        }

        [Fact]
        public void Normalize_TransitionalVillager_MatchesV1Villager()
        {
            var transitional = TestMCA.CreateTransitionalVillagerNbt(VillagerUUID, (1, 2, 3), "mca:guard", (Player, 20));
            var v1 = TestMCA.CreateV1VillagerNbt(VillagerUUID, (1, 2, 3), "mca:guard", (Player, 20));

            var result = McaEntityNormalizer.Normalize(transitional);

            Assert.Equal(McaDataFormat.Transitional, result.SourceFormat);
            Assert.Equal(TestMCA.LegacyPersonalityName, result.SourcePersonalityName);
            // C 形式で増えた nicknames 以外のキーはすべてそろう
            Assert.Equal(v1.Names.Where(name => name != "nicknames").OrderBy(name => name), result.Data.Names.OrderBy(name => name));
            foreach (NbtTag tag in result.Data.Tags)
            {
                Assert.Equal(v1[tag.Name!].ToString(), tag.ToString());
            }
        }

        [Fact]
        public void Normalize_LegacyVillager_RemovesLegacyKeysAndAddsDataVersion()
        {
            var legacy = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));

            var data = McaEntityNormalizer.Normalize(legacy).Data;

            Assert.Equal(1, data["MCADataVersion"].IntValue);
            Assert.Equal(TestMCA.UndyedHairColor, data["HairColor"].IntValue);
            Assert.Equal(TestMCA.PersonalityId, data["Personality"].StringValue);
            string[] removed = ["gender", "memories", "mood", "ageState", "hasBaby", "personality", "clothes", "hair", "traits", "hair_color_red", "hair_color_green", "hair_color_blue", "gene_face"];
            Assert.All(removed, key => Assert.False(data.Contains(key), $"旧キーが残っている: {key}"));
        }

        [Fact]
        public void Normalize_LegacyVillager_KeepsVanillaKeys()
        {
            var legacy = TestMCA.CreateVillagerNbt(VillagerUUID, (1, 2, 3), "mca:archer");

            var data = McaEntityNormalizer.Normalize(legacy).Data;

            Assert.Equal("mca:male_villager", data["id"].StringValue);
            Assert.Equal("Taro", data["villagerName"].StringValue);
            Assert.Equal(VillagerUUID, data["UUID"].IntArrayValue);
            Assert.Equal("mca:archer", data["VillagerData"]["profession"].StringValue);
            Assert.Equal(3.0, data["Pos"][2].DoubleValue);
            Assert.IsType<NbtList>(data["Inventory"]);
        }

        [Fact]
        public void Normalize_V1Villager_ReturnsUnchangedCopy()
        {
            var v1 = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 5));

            var result = McaEntityNormalizer.Normalize(v1);

            Assert.Equal(McaDataFormat.V1, result.SourceFormat);
            Assert.Equal("", result.SourcePersonalityName);
            Assert.NotSame(v1, result.Data);
            Assert.Equal(v1.ToString(), result.Data.ToString());
        }

        [Fact]
        public void Normalize_UnknownFormat_ReturnsUnchangedCopy()
        {
            // 未知の新しい形式は、旧キーがあっても変換しない
            var entity = new NbtCompound
            {
                new NbtInt("MCADataVersion", 2),
                new NbtInt("gender", 1),
                new NbtInt("personality", 5),
            };

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal(McaDataFormat.Unknown, result.SourceFormat);
            Assert.Equal("", result.SourcePersonalityName);
            Assert.NotSame(entity, result.Data);
            Assert.Equal(entity.ToString(), result.Data.ToString());
        }

        [Fact]
        public void Normalize_DataVersionZero_ConvertsAndSetsOne()
        {
            var entity = new NbtCompound { new NbtInt("MCADataVersion", 0), new NbtInt("gender", 2) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(1, data["MCADataVersion"].IntValue);
            Assert.Equal(2, data["Gender"].IntValue);
        }

        [Fact]
        public void Normalize_Source_IsNotModified()
        {
            var legacy = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20));
            legacy["traits"] = new NbtCompound("traits") { new NbtByte("ALBINISM", 1) };
            string before = legacy.ToString();

            var result = McaEntityNormalizer.Normalize(legacy);
            ((NbtCompound)result.Data["Memories"]).Add(new NbtInt("changed", 1));

            Assert.Equal(before, legacy.ToString());
        }

        [Fact]
        public void Normalize_KeepsRootName()
        {
            var entity = new NbtCompound("entity") { new NbtInt("gender", 1) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal("entity", data.Name);
        }

        // ── Normalize（キー名の変換） ─────────────────────────────────────────

        [Fact]
        public void LegacyKeys_MatchesMcaTable()
        {
            var expected = LegacyKeyPairs.Select(row => (row.Data.Item1, row.Data.Item2)).OrderBy(pair => pair.Item1);

            var actual = McaEntityNormalizer.LegacyKeys.Select(pair => (pair.Key, pair.Value)).OrderBy(pair => pair.Key);

            Assert.Equal(expected, actual);
        }

        [Theory]
        [MemberData(nameof(LegacyKeyPairs))]
        public void Normalize_LegacyKey_RenamedToCanonicalKey(string legacyKey, string canonicalKey)
        {
            // 性格・特性は値も変わるため、名前の変換だけを見るために変換の対象にならない値（byte の配列）を入れる
            var entity = new NbtCompound { new NbtByteArray(legacyKey, [1, 2, 3]) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.False(data.Contains(legacyKey));
            Assert.Equal(new byte[] { 1, 2, 3 }, data[canonicalKey].ByteArrayValue);
        }

        [Fact]
        public void Normalize_LegacyKeyBeforeCanonicalKey_KeepsCanonicalValue()
        {
            var entity = new NbtCompound { new NbtInt("mood", 1), new NbtInt("Mood", 2) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(2, data["Mood"].IntValue);
            Assert.False(data.Contains("mood"));
        }

        [Fact]
        public void Normalize_CanonicalKeyBeforeLegacyKey_KeepsCanonicalValue()
        {
            var entity = new NbtCompound { new NbtInt("Mood", 2), new NbtInt("mood", 1) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(2, data["Mood"].IntValue);
            Assert.False(data.Contains("mood"));
        }

        [Fact]
        public void Normalize_UnlistedKeys_KeptAsIs()
        {
            // 対応表に無いキー（gene_ の未知の遺伝子、custom_skin など）はそのまま残す
            var entity = new NbtCompound
            {
                new NbtFloat("gene_unknown", 0.25F),
                new NbtString("custom_skin", "skin"),
                new NbtInt("longTermMemory", 3),
            };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(0.25F, data["gene_unknown"].FloatValue);
            Assert.Equal("skin", data["custom_skin"].StringValue);
            Assert.Equal(3, data["longTermMemory"].IntValue);
        }

        // ── Normalize（性格） ─────────────────────────────────────────────────

        [Theory]
        [MemberData(nameof(LegacyPersonalities))]
        public void Normalize_PersonalityOrdinal_ConvertedToId(int ordinal, string expectedId, string expectedSourceName)
        {
            var entity = CreateWithPersonality(new NbtInt(ordinal));

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal(expectedId, result.Data["Personality"].StringValue);
            Assert.Equal(expectedSourceName, result.SourcePersonalityName);
        }

        [Fact]
        public void Normalize_PersonalityAsByte_ConvertedToId()
        {
            var entity = CreateWithPersonality(new NbtByte(5));

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal("mca:upbeat", result.Data["Personality"].StringValue);
            Assert.Equal("witty", result.SourcePersonalityName);
        }

        [Theory]
        [InlineData("witty", "mca:upbeat", "witty")]
        [InlineData("mca:witty", "mca:upbeat", "witty")]
        [InlineData("WITTY", "mca:upbeat", "witty")]
        [InlineData("shy", "mca:introverted", "shy")]
        [InlineData("lazy", "mca:relaxed", "lazy")]
        [InlineData("grumpy", "mca:crabby", "grumpy")]
        [InlineData("athletic", "mca:unassigned", "athletic")]
        [InlineData("confident", "mca:confident", "confident")]
        [InlineData("mca:upbeat", "mca:upbeat", "upbeat")]
        [InlineData("addon:witty", "addon:witty", "addon:witty")]
        [InlineData("Addon:Calm", "addon:calm", "addon:calm")]
        [InlineData("", "mca:unassigned", "unassigned")]
        [InlineData("mca:", "mca:unassigned", "unassigned")]
        public void Normalize_PersonalityString_ConvertedToId(string value, string expectedId, string expectedSourceName)
        {
            var entity = CreateWithPersonality(new NbtString(value));

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal(expectedId, result.Data["Personality"].StringValue);
            Assert.Equal(expectedSourceName, result.SourcePersonalityName);
        }

        [Fact]
        public void Normalize_PersonalityNotNumberOrString_KeptAsIs()
        {
            var entity = CreateWithPersonality(new NbtCompound { new NbtInt("value", 5) });

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal(5, result.Data["Personality"]["value"].IntValue);
            Assert.Equal("", result.SourcePersonalityName);
        }

        [Fact]
        public void Normalize_NoPersonality_NoPersonalityKeyAndEmptySourceName()
        {
            var entity = new NbtCompound { new NbtInt("gender", 1) };

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.False(result.Data.Contains("Personality"));
            Assert.Equal("", result.SourcePersonalityName);
        }

        [Fact]
        public void Normalize_AthleticOrdinal_AddsAthleticTraitAndKeepsOtherTraits()
        {
            var entity = new NbtCompound
            {
                new NbtInt("personality", 1),
                new NbtCompound("traits") { new NbtByte("WEAK", 1) },
            };

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal("mca:unassigned", result.Data["Personality"].StringValue);
            var traits = GetTraits(result);
            Assert.Equal(2, traits.Count);
            Assert.Equal(1, traits["mca:athletic"].ByteValue);
            Assert.Equal(NbtTagType.Byte, traits["mca:athletic"].TagType);
            Assert.Equal(1, traits["mca:weak"].ByteValue);
        }

        [Theory]
        [InlineData("athletic")]
        [InlineData("mca:athletic")]
        [InlineData("ATHLETIC")]
        public void Normalize_AthleticString_AddsAthleticTrait(string value)
        {
            var entity = new NbtCompound { new NbtString("personality", value), new NbtCompound("traits") };

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal("mca:unassigned", result.Data["Personality"].StringValue);
            Assert.Equal(1, GetTraits(result)["mca:athletic"].ByteValue);
        }

        [Fact]
        public void Normalize_AthleticWithoutTraits_CreatesTraitsWithAthleticOnly()
        {
            var entity = new NbtCompound { new NbtInt("personality", 1) };

            var traits = GetTraits(McaEntityNormalizer.Normalize(entity));

            Assert.Equal(new[] { "mca:athletic" }, traits.Names);
        }

        [Fact]
        public void Normalize_AthleticWithTraitsNotCompound_KeepsTraitsAsIs()
        {
            // 特性が compound でないときは、MCA と同じく変換せず、mca:athletic も足さない
            var entity = new NbtCompound { new NbtInt("personality", 1), new NbtInt("traits", 7) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(7, data["Traits"].IntValue);
        }

        [Fact]
        public void Normalize_NotAthletic_DoesNotAddAthleticTrait()
        {
            var entity = new NbtCompound { new NbtInt("personality", 2) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.False(data.Contains("Traits"));
        }

        // ── Normalize（特性） ─────────────────────────────────────────────────

        [Theory]
        [MemberData(nameof(LegacyTraits))]
        public void Normalize_LegacyTrait_ConvertedToId(string legacyName, string expectedId)
        {
            var entity = new NbtCompound { new NbtCompound("traits") { new NbtByte(legacyName, 1) } };

            var traits = GetTraits(McaEntityNormalizer.Normalize(entity));

            Assert.Equal(new[] { expectedId }, traits.Names);
            Assert.Equal(1, traits[expectedId].ByteValue);
        }

        [Fact]
        public void Normalize_TraitWithNamespace_LowercasedOnly()
        {
            var entity = new NbtCompound { new NbtCompound("traits") { new NbtByte("Addon:Strong", 1) } };

            var traits = GetTraits(McaEntityNormalizer.Normalize(entity));

            Assert.Equal(new[] { "addon:strong" }, traits.Names);
        }

        [Fact]
        public void Normalize_TraitValue_KeptAsIs()
        {
            var entity = new NbtCompound { new NbtCompound("traits") { new NbtByte("WEAK", 0) } };

            var traits = GetTraits(McaEntityNormalizer.Normalize(entity));

            Assert.Equal(0, traits["mca:weak"].ByteValue);
        }

        [Fact]
        public void Normalize_NamespacedTraitBeforePlain_NamespacedWins()
        {
            var entity = new NbtCompound
            {
                new NbtCompound("traits") { new NbtByte("mca:albinism", 1), new NbtByte("ALBINISM", 0) },
            };

            var traits = GetTraits(McaEntityNormalizer.Normalize(entity));

            Assert.Equal(new[] { "mca:albinism" }, traits.Names);
            Assert.Equal(1, traits["mca:albinism"].ByteValue);
        }

        [Fact]
        public void Normalize_PlainTraitBeforeNamespaced_NamespacedWins()
        {
            var entity = new NbtCompound
            {
                new NbtCompound("traits") { new NbtByte("ALBINISM", 0), new NbtByte("mca:albinism", 1) },
            };

            var traits = GetTraits(McaEntityNormalizer.Normalize(entity));

            Assert.Equal(1, traits["mca:albinism"].ByteValue);
        }

        [Fact]
        public void Normalize_TransitionalTraitsAlreadyCanonical_ConvertedOnlyKeys()
        {
            // B 形式でも特性は A 形式と同じ大文字の名前
            var entity = TestMCA.CreateTransitionalVillagerNbt(VillagerUUID, (0, 0, 0));
            entity["traits"] = new NbtCompound("traits") { new NbtByte("HETEROCHROMIA", 1), new NbtByte("RAINBOW_EYES", 1) };

            var traits = GetTraits(McaEntityNormalizer.Normalize(entity));

            Assert.Equal(new[] { "mca:heterochromia", "mca:rainbow_eyes" }, traits.Names.OrderBy(name => name));
        }

        // ── Normalize（髪の色） ───────────────────────────────────────────────

        [Theory]
        [InlineData(0.0F, 0.0F, 0.0F, 0xFF000000u)]
        [InlineData(1.0F, 1.0F, 1.0F, 0xFFFFFFFFu)]
        [InlineData(1.0F, 0.0F, 0.0F, 0xFFFF0000u)]
        [InlineData(0.0F, 1.0F, 0.0F, 0xFF00FF00u)]
        [InlineData(0.0F, 0.0F, 1.0F, 0xFF0000FFu)]
        [InlineData(0.5F, 0.25F, 0.0F, 0xFF804000u)]
        [InlineData(2.0F, -1.0F, 0.0F, 0xFFFF0000u)]
        [InlineData(-1.0F, -1.0F, -1.0F, 0xFF000000u)]
        [InlineData(0.001F, 0.0F, 0.0F, 0xFF000000u)]
        public void Normalize_LegacyHairColor_ConvertedToArgb(float red, float green, float blue, uint expected)
        {
            var entity = CreateWithHairColor(red, green, blue);

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(unchecked((int)expected), data["HairColor"].IntValue);
            Assert.False(data.Contains("hair_color_red"));
            Assert.False(data.Contains("hair_color_green"));
            Assert.False(data.Contains("hair_color_blue"));
        }

        [Fact]
        public void Normalize_OnlyRedHairColor_OthersTreatedAsZero()
        {
            var entity = new NbtCompound { new NbtFloat("hair_color_red", 1.0F) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(unchecked((int)0xFFFF0000), data["HairColor"].IntValue);
        }

        [Fact]
        public void Normalize_HairColorAlreadyPresent_KeepsItAndDropsLegacyKeys()
        {
            var entity = CreateWithHairColor(1.0F, 1.0F, 1.0F);
            entity.Add(new NbtInt("HairColor", 0x123456));

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(0x123456, data["HairColor"].IntValue);
            Assert.False(data.Contains("hair_color_red"));
        }

        [Fact]
        public void Normalize_NoHairColorKeys_DoesNotAddHairColor()
        {
            var entity = new NbtCompound { new NbtInt("gender", 1) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.False(data.Contains("HairColor"));
        }

        [Fact]
        public void ConvertLegacyHairColor_HalfValue_RoundsHalfUp()
        {
            // 0.5 * 255 = 127.5 は Java の Math.round と同じく 128 になる
            int actual = McaEntityNormalizer.ConvertLegacyHairColor(0.5F, 0.0F, 0.0F);

            Assert.Equal(unchecked((int)0xFF800000), actual);
        }

        [Fact]
        public void ConvertLegacyHairColor_NaN_TreatedAsZero()
        {
            int actual = McaEntityNormalizer.ConvertLegacyHairColor(float.NaN, 1.0F, 0.0F);

            Assert.Equal(unchecked((int)0xFF00FF00), actual);
        }

        // ── Normalize（入れ子の MCAData） ─────────────────────────────────────

        [Fact]
        public void Normalize_NestedMcaData_ConvertedAndFlattened()
        {
            var entity = new NbtCompound
            {
                new NbtString("id", "mca:female_villager"),
                new NbtCompound("MCAData")
                {
                    new NbtInt("gender", 2),
                    new NbtInt("personality", 5),
                    new NbtCompound("traits") { new NbtByte("ALBINISM", 1) },
                },
            };

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal(McaDataFormat.Legacy, result.SourceFormat);
            Assert.Equal("witty", result.SourcePersonalityName);
            Assert.False(result.Data.Contains("MCAData"));
            Assert.Equal("mca:female_villager", result.Data["id"].StringValue);
            Assert.Equal(2, result.Data["Gender"].IntValue);
            Assert.Equal("mca:upbeat", result.Data["Personality"].StringValue);
            Assert.Equal(new[] { "mca:albinism" }, GetTraits(result).Names);
            Assert.Equal(1, result.Data["MCADataVersion"].IntValue);
        }

        [Fact]
        public void Normalize_NestedMcaData_NestedValuesOverwriteTopLevel()
        {
            var entity = new NbtCompound
            {
                new NbtInt("gender", 1),
                new NbtCompound("MCAData") { new NbtInt("gender", 2) },
            };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(2, data["Gender"].IntValue);
        }

        [Fact]
        public void Normalize_NestedMcaDataWithoutPersonality_KeepsTopLevelPersonalityName()
        {
            var entity = new NbtCompound
            {
                new NbtInt("personality", 6),
                new NbtCompound("MCAData") { new NbtInt("gender", 2) },
            };

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal("shy", result.SourcePersonalityName);
            Assert.Equal("mca:introverted", result.Data["Personality"].StringValue);
        }

        [Fact]
        public void Normalize_NestedMcaDataUnknownFormat_KeptNested()
        {
            var entity = new NbtCompound
            {
                new NbtInt("gender", 1),
                new NbtCompound("MCAData") { new NbtInt("MCADataVersion", 2), new NbtInt("gender", 2) },
            };

            var result = McaEntityNormalizer.Normalize(entity);

            Assert.Equal(McaDataFormat.Legacy, result.SourceFormat);
            Assert.Equal(1, result.Data["Gender"].IntValue);
            Assert.Equal(2, result.Data["MCAData"]["gender"].IntValue);
        }

        [Fact]
        public void Normalize_NestedMcaDataNotCompound_KeptAsIs()
        {
            var entity = new NbtCompound { new NbtInt("MCAData", 3), new NbtInt("gender", 1) };

            var data = McaEntityNormalizer.Normalize(entity).Data;

            Assert.Equal(3, data["MCAData"].IntValue);
            Assert.Equal(1, data["Gender"].IntValue);
        }

        // ── Normalize（形式の混在） ───────────────────────────────────────────

        [Fact]
        public void Normalize_LegacyAndV1Villagers_BothReadableWithSameKeys()
        {
            // 1つのワールドに A と C の村人がいても、変換後は同じキーで読める
            var legacy = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20));
            var v1 = TestMCA.CreateV1VillagerNbt([21, 22, 23, 24], (0, 0, 0), "mca:guard", (Player, 30));

            var results = new[] { legacy, v1 }.Select(McaEntityNormalizer.Normalize).ToList();

            Assert.Equal(new[] { McaDataFormat.Legacy, McaDataFormat.V1 }, results.Select(result => result.SourceFormat));
            Assert.Equal(new[] { 20, 30 }, results.Select(result => result.Data["Memories"][Player]["hearts"].IntValue));
            Assert.All(results, result => Assert.Equal(1, result.Data["Gender"].IntValue));
        }

        // ── ConvertLegacyPersonality / ConvertPersonalityName / ConvertTraitId ─

        [Theory]
        [MemberData(nameof(LegacyPersonalities))]
        public void ConvertLegacyPersonality_EachOrdinal_ReturnsId(int ordinal, string expectedId, string _)
        {
            Assert.Equal(expectedId, McaEntityNormalizer.ConvertLegacyPersonality(ordinal));
        }

        [Theory]
        [InlineData("WITTY", "mca:upbeat")]
        [InlineData("addon:shy", "addon:shy")]
        [InlineData("  ", "mca:unassigned")]
        public void ConvertPersonalityName_Value_ReturnsId(string value, string expected)
        {
            Assert.Equal(expected, McaEntityNormalizer.ConvertPersonalityName(value));
        }

        [Theory]
        [InlineData("ALBINISM", "mca:albinism")]
        [InlineData("mca:albinism", "mca:albinism")]
        [InlineData("Addon:Strong", "addon:strong")]
        public void ConvertTraitId_Value_ReturnsId(string value, string expected)
        {
            Assert.Equal(expected, McaEntityNormalizer.ConvertTraitId(value));
        }
    }
}
