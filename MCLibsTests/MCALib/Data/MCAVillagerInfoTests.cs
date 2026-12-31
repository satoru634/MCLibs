using System.Text.Json;
using fNbt;
using MCALib.Data;
using MCLibsTests.Helpers;
using MCToolsCommonLib.BaseData;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// MCAVillagerInfo のテスト
    /// </summary>
    [Collection(MCAStringsCultureCollection.Name)]
    public class MCAVillagerInfoTests
    {
        private static readonly int[] PlayerUUID = [1, 2, 3, 4];
        private static readonly int[] OtherPlayerUUID = [5, 6, 7, 8];
        private static readonly int[] VillagerUUID = [11, 12, 13, 14];

        private static string Player => TestMCA.ToUUIDString(PlayerUUID);

        /// <summary>
        /// 村人 NBT から MCAVillagerInfo を作成する。
        /// </summary>
        private static MCAVillagerInfo Create(NbtCompound entity)
        {
            return new MCAVillagerInfo(entity, Player, new PointXZ(0, 0), new PointXZ(1, 2), new PointXZ(1, 2));
        }

        // ── コンストラクタ ────────────────────────────────────────────────────

        [Fact]
        public void Constructor_VillagerNbt_SetsBasicInfo()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (1.4, 64.0, -2.6), "mca:guard", (Player, 20));

            var info = Create(entity);

            Assert.Equal("Taro", info.Name);
            Assert.Equal("male", info.Gender);
            Assert.Equal(TestMCA.ToUUIDString(VillagerUUID), info.UUID);
            Assert.Equal(10, info.Mood);
            Assert.Equal(CommonDefine.AgeState.Adult, info.Age);
            Assert.Equal("衛兵", info.Profession);
            Assert.Equal(TestMCA.HairTexture, info.Appearance.Hair);
            Assert.Equal(TestMCA.ClothesTexture, info.Appearance.Clothes);
            Assert.Equal(1, info.CoordinatePos.X);
            Assert.Equal(64, info.CoordinatePos.Y);
            Assert.Equal(-3, info.CoordinatePos.Z);
        }

        [Fact]
        public void Constructor_UnknownProfession_SetsUnknownProfession()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "unknown:profession");

            var info = Create(entity);

            Assert.Equal("unknown:profession", info.ProfessionId);
            Assert.Equal("未知の職業", info.Profession);
        }

        [Fact]
        public void Constructor_VillagerNbt_SetsProfessionId()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard");

            var info = Create(entity);

            Assert.Equal("mca:guard", info.ProfessionId);
        }

        [Fact]
        public void Constructor_NoVillagerData_SetsEmptyProfessionId()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Remove("VillagerData");

            var info = Create(entity);

            Assert.Equal("", info.ProfessionId);
            Assert.Equal("未知の職業", info.Profession);
        }

        // ── Profession ───────────────────────────────────────────────────────

        [Theory]
        [InlineData(null, "衛兵")]
        [InlineData("ja", "衛兵")]
        [InlineData("en", "Guard")]
        public void Profession_FollowsCulture(string? culture, string expected)
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard"));
            using var scope = new MCAStringsCultureScope(culture);

            Assert.Equal(expected, info.Profession);
        }

        [Fact]
        public void Profession_IsNotWrittenToJson()
        {
            // 中間キャッシュには表示言語に依存しない職業 ID だけを保存する
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard"));

            string json = System.Text.Json.JsonSerializer.Serialize(info);
            var loaded = System.Text.Json.JsonSerializer.Deserialize<MCAVillagerInfo>(json)!;

            Assert.DoesNotContain("\"Profession\"", json);
            Assert.Equal("mca:guard", loaded.ProfessionId);
            Assert.Equal("衛兵", loaded.Profession);
        }

        [Fact]
        public void CopyConstructor_CopiesProfessionId()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:archer"));

            var copy = new MCAVillagerInfo(info);

            Assert.Equal("mca:archer", copy.ProfessionId);
        }

        // ── SearchKey ────────────────────────────────────────────────────────

        [Fact]
        public void SearchKey_IsLanguageIndependent()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard"));

            Assert.Equal("<Gender:male><Age:Adult><HasBaby:False><Traded:False><Profession:mca:guard>", info.SearchKey);
        }

        [Fact]
        public void Constructor_LegacyTraits_SetsTraitIdsAndAlbinoAndHeterochromia()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            var traits = (NbtCompound)entity["traits"];
            traits.Add(new NbtByte("ALBINISM", 1));
            traits.Add(new NbtByte("HETEROCHROMIA", 1));

            var info = Create(entity);

            Assert.Equal(new[] { "mca:albinism", "mca:heterochromia" }, info.TraitIds.OrderBy(id => id));
            Assert.True(info.IsAlbino);
            Assert.True(info.IsHeterochromia);
        }

        [Fact]
        public void Constructor_V1Traits_SetsAlbinoAndHeterochromia()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            var traits = (NbtCompound)entity["Traits"];
            traits.Add(new NbtByte("mca:albinism", 1));
            traits.Add(new NbtByte("mca:heterochromia", 1));
            traits.Add(new NbtByte("addon:strong", 1));

            var info = Create(entity);

            Assert.True(info.IsAlbino);
            Assert.True(info.IsHeterochromia);
            Assert.Contains("addon:strong", info.TraitIds);
        }

        [Fact]
        public void Constructor_NoTraits_IsNotAlbinoOrHeterochromia()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0)));

            Assert.Empty(info.TraitIds);
            Assert.False(info.IsAlbino);
            Assert.False(info.IsHeterochromia);
        }

        // ── コンストラクタ（形式ごと） ──────────────────────────────────────────

        /// <summary>
        /// A・B・C 形式の同じ村人の NBT
        /// </summary>
        public static TheoryData<string> Formats => new() { "Legacy", "Transitional", "V1" };

        /// <summary>
        /// 形式を指定して、同じ村人の NBT を作成する。
        /// </summary>
        private static NbtCompound CreateEntity(string format, params (string uuid, int hearts)[] memories)
        {
            return format switch
            {
                "Legacy" => TestMCA.CreateVillagerNbt(VillagerUUID, (1, 2, 3), "mca:guard", memories),
                "Transitional" => TestMCA.CreateTransitionalVillagerNbt(VillagerUUID, (1, 2, 3), "mca:guard", memories),
                _ => TestMCA.CreateV1VillagerNbt(VillagerUUID, (1, 2, 3), "mca:guard", memories),
            };
        }

        [Theory]
        [MemberData(nameof(Formats))]
        public void Constructor_EachFormat_ReadsSameValues(string format)
        {
            var info = Create(CreateEntity(format, (Player, 20)));

            Assert.Equal(Enum.Parse<McaDataFormat>(format), info.DataFormat);
            Assert.Equal("Taro", info.Name);
            Assert.Equal("male", info.Gender);
            Assert.Equal(TestMCA.ToUUIDString(VillagerUUID), info.UUID);
            Assert.Equal(20, info.GetHearts(Player));
            Assert.Equal(10, info.Mood);
            Assert.Equal(CommonDefine.AgeState.Adult, info.Age);
            Assert.False(info.HasBaby);
            Assert.Equal("mca:guard", info.ProfessionId);
            Assert.Equal(TestMCA.PersonalityId, info.PersonalityId);
            Assert.Equal(TestMCA.HairTexture, info.Appearance.Hair);
            Assert.Equal(TestMCA.ClothesTexture, info.Appearance.Clothes);
            Assert.Equal(VillagerAppearance.UndyedHairColor, info.Appearance.HairColor);
            Assert.Equal(0.0F, info.Appearance.GetGene(VillagerAppearance.GeneSkin));
            Assert.Equal(new Point3D(1, 2, 3).ToString(), info.CoordinatePos.ToString());
        }

        [Theory]
        [InlineData("Legacy", TestMCA.LegacyPersonalityName)]
        [InlineData("Transitional", TestMCA.LegacyPersonalityName)]
        [InlineData("V1", "")]
        public void Constructor_EachFormat_SetsPersonalitySourceName(string format, string expected)
        {
            var info = Create(CreateEntity(format));

            Assert.Equal(expected, info.PersonalitySourceName);
        }

        [Fact]
        public void Constructor_RenamedPersonality_SetsNewIdAndSourceName()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity["personality"] = new NbtInt("personality", 5);

            var info = Create(entity);

            Assert.Equal("mca:upbeat", info.PersonalityId);
            Assert.Equal("witty", info.PersonalitySourceName);
        }

        [Fact]
        public void Constructor_Source_IsNotModified()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            string before = entity.ToString();

            Create(entity);

            Assert.Equal(before, entity.ToString());
        }

        [Fact]
        public void Constructor_LegacyDyedHair_SetsHairColor()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity["hair_color_red"] = new NbtFloat("hair_color_red", 1.0F);
            entity["hair_color_blue"] = new NbtFloat("hair_color_blue", 0.5F);

            var info = Create(entity);

            Assert.Equal(unchecked((int)0xFFFF0080), info.Appearance.HairColor);
            Assert.True(info.Appearance.IsHairDyed);
        }

        [Fact]
        public void Constructor_V1Values_SetsNewItems()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            entity["HomeVillage"] = new NbtInt("HomeVillage", 7);
            entity["HasBaby"] = new NbtByte("HasBaby", 1);
            entity["IsBabyMale"] = new NbtByte("IsBabyMale", 1);
            entity["InfectionProgress"] = new NbtFloat("InfectionProgress", 0.25F);
            entity["Xp"] = new NbtInt("Xp", 3);
            entity["VillagerData"] = new NbtCompound("VillagerData") { new NbtString("profession", "mca:archer"), new NbtInt("level", 4) };
            ((NbtCompound)entity["nicknames"]).Add(new NbtString(Player, "Tarochan"));
            ((NbtCompound)entity["nicknames"]).Add(new NbtString(TestMCA.ToUUIDString(OtherPlayerUUID), "Other"));

            var info = Create(entity);

            Assert.Equal(7, info.VillageId);
            Assert.True(info.HasBaby);
            Assert.True(info.IsBabyMale);
            Assert.Equal(0.25F, info.InfectionProgress);
            Assert.True(info.Traded);
            Assert.Equal("mca:archer", info.ProfessionId);
            Assert.Equal(4, info.ProfessionLevel);
            Assert.Equal("Tarochan", info.GetNickname(Player));
            Assert.Equal(2, info.Nicknames.Count);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(new int[0])]
        [InlineData(new[] { 1, 64 })]
        [InlineData(new[] { 1, 64, 2 })]
        public void Constructor_HomeMemory_SetsHomePosition(int[]? pos)
        {
            MCAVillagerInfo info = Create(CreateVillagerWithMemories(("minecraft:last_slept", null), ("minecraft:home", pos)));

            VillagerMemoryPosition? expected = (pos?.Length == 3) ? new VillagerMemoryPosition(1, 64, 2, "minecraft:overworld") : null;
            Assert.Equal(expected, info.HomePosition);
            Assert.Equal(expected != null, info.HasHomeMemory);
            Assert.Null(info.JobSitePosition);
            Assert.Null(info.MeetingPointPosition);
        }

        [Fact]
        public void MemoryPositions_AreKeptByCopyAndCache()
        {
            MCAVillagerInfo info = Create(CreateVillagerWithMemories(
                ("minecraft:home", [1, 64, 2]), ("minecraft:job_site", [-3, 65, 4]), ("minecraft:meeting_point", [5, 66, -6])));

            foreach (MCAVillagerInfo actual in new[] { info, new MCAVillagerInfo(info), JsonSerializer.Deserialize<MCAVillagerInfo>(JsonSerializer.Serialize(info))! })
            {
                Assert.Equal(new VillagerMemoryPosition(1, 64, 2, "minecraft:overworld"), actual.HomePosition);
                Assert.Equal(new VillagerMemoryPosition(-3, 65, 4, "minecraft:overworld"), actual.JobSitePosition);
                Assert.Equal(new VillagerMemoryPosition(5, 66, -6, "minecraft:overworld"), actual.MeetingPointPosition);
                Assert.True(actual.HasHomeMemory);
            }
        }

        [Fact]
        public void Constructor_NoBrain_HasNoMemoryPositions()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Remove("Brain");

            MCAVillagerInfo info = Create(entity);

            Assert.False(info.HasHomeMemory);
            Assert.Null(info.JobSitePosition);
            Assert.Null(info.MeetingPointPosition);
        }

        /// <summary>
        /// 記憶（Brain.memories）を持つ村人を作る（位置が null の記憶は、時刻の記憶にする）。
        /// </summary>
        private static NbtCompound CreateVillagerWithMemories(params (string Key, int[]? Pos)[] positions)
        {
            var memories = new NbtCompound("memories");
            foreach ((string key, int[]? pos) in positions)
            {
                memories.Add((pos == null)
                    ? new NbtCompound(key) { new NbtLong("value", 1) }
                    : new NbtCompound(key) { new NbtCompound("value") { new NbtIntArray("pos", pos), new NbtString("dimension", "minecraft:overworld") } });
            }

            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Remove("Brain");
            entity.Add(new NbtCompound("Brain") { memories });
            return entity;
        }

        [Fact]
        public void Constructor_LegacyBuildings_SetsVillageId()
        {
            // A 形式の buildings（住んでいる村の ID）は HomeVillage に変換される
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Add(new NbtInt("buildings", 3));
            entity.Add(new NbtFloat("infectionProgress", 0.5F));
            entity.Add(new NbtByte("isBabyMale", 1));

            var info = Create(entity);

            Assert.Equal(3, info.VillageId);
            Assert.Equal(0.5F, info.InfectionProgress);
            Assert.True(info.IsBabyMale);
        }

        [Fact]
        public void Constructor_V1Appearance_SetsAppearance()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            entity["Hair"] = new NbtString("Hair", "");
            entity["HairBase"] = new NbtString("HairBase", "mca:skins/layered_hair/base/1.png");
            entity["HairBack"] = new NbtString("HairBack", "mca:skins/layered_hair/back/2.png");
            entity["Skin"] = new NbtString("Skin", "mca:skins/skin/male/1_classic.png");
            entity["SkinColor"] = new NbtInt("SkinColor", unchecked((int)0xFF112233));
            entity["HairColor"] = new NbtInt("HairColor", unchecked((int)0xFF445566));
            entity["EyeColor"] = new NbtInt("EyeColor", unchecked((int)0xFF0000FF));
            entity["EyeColorLeft"] = new NbtInt("EyeColorLeft", unchecked((int)0xFF00FF00));
            entity["GeneFace"] = new NbtFloat("GeneFace", 0.75F);

            var appearance = Create(entity).Appearance;

            Assert.Equal("", appearance.Hair);
            Assert.Equal(new[] { "mca:skins/layered_hair/back/2.png", "mca:skins/layered_hair/base/1.png" }, appearance.HairLayers.GetLayersInDrawOrder());
            Assert.Equal("mca:skins/skin/male/1_classic.png", appearance.Skin);
            Assert.Equal(unchecked((int)0xFF112233), appearance.SkinColor);
            Assert.Equal(unchecked((int)0xFF445566), appearance.HairColor);
            Assert.Equal(unchecked((int)0xFF0000FF), appearance.EyeColor);
            Assert.Equal(unchecked((int)0xFF00FF00), appearance.EyeColorLeft);
            Assert.Equal(0.75F, appearance.GetGene(VillagerAppearance.GeneFace));
            Assert.Equal(0.5F, appearance.GetGene("EyeBrightness"));
        }

        [Fact]
        public void Constructor_LegacyGenes_ReadsAllGenes()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity["gene_face"] = new NbtFloat("gene_face", 0.3F);
            entity.Add(new NbtFloat("gene_voice", 0.9F));

            var appearance = Create(entity).Appearance;

            Assert.Equal(0.3F, appearance.GetGene(VillagerAppearance.GeneFace));
            Assert.Equal(0.9F, appearance.GetGene("Voice"));
            Assert.Equal(7, appearance.Genes.Count);
        }

        [Fact]
        public void Constructor_MinimalNbt_UsesMcaDefaults()
        {
            // MCA のキーが無くても例外にせず、MCA の既定値にする
            var entity = new NbtCompound
            {
                new NbtString("id", "mca:male_villager"),
                new NbtList("Pos", NbtTagType.Double) { new NbtDouble(1), new NbtDouble(2), new NbtDouble(3) },
                new NbtIntArray("UUID", VillagerUUID),
            };

            var info = Create(entity);

            Assert.Equal("", info.Name);
            Assert.Equal(TestMCA.ToUUIDString(VillagerUUID), info.UUID);
            Assert.Empty(info.Hearts);
            Assert.Empty(info.Nicknames);
            Assert.Equal(0, info.Mood);
            Assert.Equal(CommonDefine.NoVillageId, info.VillageId);
            Assert.Equal(CommonDefine.UnassignedPersonalityId, info.PersonalityId);
            Assert.Equal("", info.PersonalitySourceName);
            Assert.Empty(info.TraitIds);
            Assert.Equal("", info.ProfessionId);
            Assert.Equal(0, info.ProfessionLevel);
            Assert.False(info.Traded);
            Assert.Empty(info.ItemInfo);
            Assert.Empty(info.Inventory);
            Assert.False(info.Equipment.HasAny());
            Assert.Equal(VillagerAppearance.UndyedHairColor, info.Appearance.HairColor);
            Assert.Equal(VillagerAppearance.DefaultSkinColor, info.Appearance.SkinColor);
            Assert.Equal(VillagerAppearance.DefaultEyeColor, info.Appearance.EyeColor);
            Assert.Equal(VillagerAppearance.DefaultEyeColor, info.Appearance.EyeColorLeft);
            Assert.Equal(VillagerAppearance.DefaultGeneValue, info.Appearance.GetGene(VillagerAppearance.GeneSkin));
            Assert.Equal("", info.Appearance.Hair);
            Assert.Equal("", info.Appearance.Clothes);
        }

        [Fact]
        public void Constructor_WrongValueTypes_UsesDefaults()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20));
            entity["Mood"] = new NbtString("Mood", "happy");
            entity["Memories"] = new NbtString("Memories", "broken");
            entity["Traits"] = new NbtInt("Traits", 1);
            entity["VillagerData"] = new NbtString("VillagerData", "broken");

            var info = Create(entity);

            Assert.Equal(0, info.Mood);
            Assert.Empty(info.Hearts);
            Assert.Empty(info.TraitIds);
            Assert.Equal("", info.ProfessionId);
        }

        [Fact]
        public void Constructor_UnknownFormat_ReadsAsV1()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20));
            entity["MCADataVersion"] = new NbtInt("MCADataVersion", 2);

            var info = Create(entity);

            Assert.Equal(McaDataFormat.Unknown, info.DataFormat);
            Assert.Equal(20, info.GetHearts(Player));
            Assert.Equal(TestMCA.PersonalityId, info.PersonalityId);
        }

        [Fact]
        public void Constructor_EmptyInventorySlot_IsSkipped()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity["Inventory"] = new NbtList("Inventory", NbtTagType.Compound)
            {
                new NbtCompound(),
                new NbtCompound { new NbtString("id", "minecraft:bread"), new NbtByte("Count", 3) },
            };

            var info = Create(entity);

            var item = Assert.Single(info.Inventory);
            Assert.Equal("minecraft:bread", item.Id);
            Assert.Equal(3, item.Count);
        }

        [Fact]
        public void Constructor_Inventory_ReadsItemStackInfoAndLeavesItemInfoEmpty()
        {
            // インベントリは Inventory に入れ、基底クラスの ItemInfo は使わない
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            var tag = new NbtCompound
            {
                new NbtInt("Damage", 7),
                new NbtList("Enchantments", NbtTagType.Compound) { new NbtCompound { new NbtString("id", "minecraft:sharpness"), new NbtShort("lvl", 2) } },
            };
            entity["Inventory"] = new NbtList("Inventory", NbtTagType.Compound)
            {
                TestMCA.CreateItemNbt("minecraft:iron_sword", 1, tag),
                TestMCA.CreateItemNbt("minecraft:bread", 5),
            };

            var info = Create(entity);

            Assert.Empty(info.ItemInfo);
            Assert.Equal(new[] { "minecraft:iron_sword", "minecraft:bread" }, info.Inventory.Select(i => i.Id));
            Assert.Equal(7, info.Inventory[0].Damage);
            Assert.Equal("minecraft:sharpness", Assert.Single(info.Inventory[0].Enchantments).Id);
            Assert.Equal(5, info.Inventory[1].Count);
        }

        [Theory]
        [InlineData("Legacy")]
        [InlineData("Transitional")]
        [InlineData("V1")]
        public void Constructor_EachFormat_ReadsEquipment(string format)
        {
            // HandItems・ArmorItems はバニラのキーなので、どの形式でも同じように読む
            var entity = CreateEntity(format);
            entity["HandItems"] = new NbtList("HandItems", NbtTagType.Compound) { TestMCA.CreateItemNbt("minecraft:iron_sword"), new NbtCompound() };
            entity["ArmorItems"] = new NbtList("ArmorItems", NbtTagType.Compound)
            {
                new NbtCompound(), new NbtCompound(), TestMCA.CreateItemNbt("minecraft:iron_chestplate"), TestMCA.CreateItemNbt("minecraft:iron_helmet"),
            };

            var info = Create(entity);

            Assert.Equal("minecraft:iron_sword", info.Equipment.MainHand?.Id);
            Assert.Null(info.Equipment.OffHand);
            Assert.Equal("minecraft:iron_chestplate", info.Equipment.Chest?.Id);
            Assert.Equal("minecraft:iron_helmet", info.Equipment.Head?.Id);
            Assert.Null(info.Equipment.Feet);
        }

        [Fact]
        public void Constructor_ItemReader_IsUsedForEquipmentAndInventory()
        {
            // 渡したアイテムの読み取りで、装備とインベントリを読む
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity["HandItems"] = new NbtList("HandItems", NbtTagType.Compound) { TestMCA.CreateItemNbt("minecraft:iron_sword"), new NbtCompound() };
            entity["Inventory"] = new NbtList("Inventory", NbtTagType.Compound) { TestMCA.CreateItemNbt("minecraft:bread", 2) };
            var reader = new FixedItemReader();

            var info = new MCAVillagerInfo(entity, Player, new PointXZ(0, 0), new PointXZ(1, 2), new PointXZ(1, 2), reader);

            Assert.Equal("fixed", info.Equipment.MainHand?.Id);
            Assert.Equal("fixed", Assert.Single(info.Inventory).Id);
        }

        /// <summary>
        /// compound なら必ず ID "fixed" のアイテムを返す（空のスロット {} は null）アイテムの読み取り
        /// </summary>
        private sealed class FixedItemReader : global::MCToolsCommonLib.Common.IItemStackReader
        {
            public ItemStackInfo? Read(NbtTag? item)
            {
                return (item is NbtCompound compound) && (compound.Count > 0) ? new ItemStackInfo("fixed", 1) : null;
            }
        }

        [Fact]
        public void Constructor_NotCompound_ThrowsInvalidDataException()
        {
            Assert.Throws<System.IO.InvalidDataException>(() =>
                new MCAVillagerInfo(new NbtInt("entity", 1), Player, new PointXZ(0, 0), new PointXZ(1, 2), new PointXZ(1, 2)));
        }

        [Fact]
        public void Constructor_NoPosition_ThrowsInvalidDataException()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Remove("Pos");

            Assert.Throws<System.IO.InvalidDataException>(() => Create(entity));
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(1e300)]
        public void Constructor_PositionNotFiniteOrOutOfRange_ThrowsInvalidDataException(double x)
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity["Pos"] = new NbtList("Pos", NbtTagType.Double) { new NbtDouble(x), new NbtDouble(0), new NbtDouble(0) };

            Assert.Throws<System.IO.InvalidDataException>(() => Create(entity));
        }

        [Theory]
        [InlineData(1, "mca:female_villager", "male")]       // Gender が男性ならエンティティ ID より優先
        [InlineData(2, "mca:male_villager", "female")]       // Gender が女性ならエンティティ ID より優先
        [InlineData(0, "mca:male_villager", "male")]         // 未設定はエンティティ ID から
        [InlineData(0, "mca:female_villager", "female")]
        [InlineData(3, "mca:male_villager", "male")]         // 中性もエンティティ ID から
        public void Constructor_GenderValue_DeterminesGender(int gender, string entityId, string expected)
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            entity["Gender"] = new NbtInt("Gender", gender);
            entity["id"] = new NbtString("id", entityId);

            Assert.Equal(expected, Create(entity).Gender);
        }

        [Theory]
        [InlineData("mca:male_villager", "male")]
        [InlineData("mca:female_villager", "female")]
        public void Constructor_GenderMissing_UsesEntityId(string entityId, string expected)
        {
            // Gender が無いときに一律 female にせず、エンティティ ID から求める
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Remove("Gender");
            entity["id"] = new NbtString("id", entityId);

            Assert.Equal(expected, Create(entity).Gender);
        }

        [Fact]
        public void Constructor_GenderWrongType_UsesEntityId()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            entity["Gender"] = new NbtString("Gender", "female");
            entity["id"] = new NbtString("id", "mca:male_villager");

            Assert.Equal("male", Create(entity).Gender);
        }

        [Fact]
        public void Constructor_LegacyGenderMissing_UsesEntityId()
        {
            // A 形式（gender）でも同じ
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Remove("gender");

            Assert.Equal("male", Create(entity).Gender);
        }

        [Fact]
        public void Constructor_NoUUID_ThrowsInvalidDataException()
        {
            // UUID は村人を見分ける必須の情報なので、無ければ空文字の UUID で登録せず、無効なデータとする
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));
            entity.Remove("UUID");

            Assert.Throws<System.IO.InvalidDataException>(() => Create(entity));
        }

        [Fact]
        public void Constructor_UUIDNotFourInts_ThrowsInvalidDataException()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            entity["UUID"] = new NbtIntArray("UUID", [1, 2, 3]);

            Assert.Throws<System.IO.InvalidDataException>(() => Create(entity));
        }

        [Fact]
        public void Constructor_UUIDWrongType_ThrowsInvalidDataException()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            entity["UUID"] = new NbtString("UUID", TestMCA.ToUUIDString(VillagerUUID));

            Assert.Throws<System.IO.InvalidDataException>(() => Create(entity));
        }

        [Fact]
        public void Constructor_NonFiniteGenesAndInfection_UseDefaultsAndCanBeSerialized()
        {
            // NaN・無限大は既定値にする（そのままだと中間キャッシュの JSON に書けない）
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            entity["GeneSkin"] = new NbtFloat("GeneSkin", float.NaN);
            entity["GeneFace"] = new NbtFloat("GeneFace", float.PositiveInfinity);
            entity["GeneMelanin"] = new NbtDouble("GeneMelanin", 1e300);
            entity["InfectionProgress"] = new NbtFloat("InfectionProgress", float.NegativeInfinity);

            var info = Create(entity);

            Assert.Equal(VillagerAppearance.DefaultGeneValue, info.Appearance.GetGene(VillagerAppearance.GeneSkin));
            Assert.Equal(VillagerAppearance.DefaultGeneValue, info.Appearance.GetGene(VillagerAppearance.GeneFace));
            Assert.Equal(VillagerAppearance.DefaultGeneValue, info.Appearance.GetGene(VillagerAppearance.GeneMelanin));
            Assert.Equal(0.0F, info.InfectionProgress);
            string json = System.Text.Json.JsonSerializer.Serialize(info);
            Assert.NotNull(System.Text.Json.JsonSerializer.Deserialize<MCAVillagerInfo>(json));
        }

        [Fact]
        public void Constructor_InventoryWithLowercaseCount_ReadsItems()
        {
            // 1.20.5 以降のアイテムは count（小文字・int）で、1 個のときは省略されることがある
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0));
            entity["Inventory"] = new NbtList("Inventory", NbtTagType.Compound)
            {
                new NbtCompound { new NbtString("id", "minecraft:bread"), new NbtInt("count", 3) },
                new NbtCompound { new NbtString("id", "minecraft:apple") },
            };

            var info = Create(entity);

            Assert.Equal(2, info.Inventory.Count);
            Assert.Equal(("minecraft:bread", 3), (info.Inventory[0].Id, info.Inventory[0].Count));
            Assert.Equal(("minecraft:apple", 1), (info.Inventory[1].Id, info.Inventory[1].Count));
        }

        // ── HasTrait / GetNickname ───────────────────────────────────────────

        [Fact]
        public void HasTrait_ReturnsWhetherTraitIdExists()
        {
            var info = new MCAVillagerInfo { TraitIds = ["mca:weak"] };

            Assert.True(info.HasTrait("mca:weak"));
            Assert.False(info.HasTrait("mca:tough"));
        }

        [Fact]
        public void GetNickname_NoNickname_ReturnsEmpty()
        {
            Assert.Equal("", new MCAVillagerInfo().GetNickname(Player));
        }

        // ── JSON（中間キャッシュ） ──────────────────────────────────────────────

        [Fact]
        public void Json_RoundTrip_KeepsNewItems()
        {
            var entity = TestMCA.CreateV1VillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20));
            ((NbtCompound)entity["Traits"]).Add(new NbtByte("mca:albinism", 1));
            ((NbtCompound)entity["nicknames"]).Add(new NbtString(Player, "Tarochan"));
            entity["HairBase"] = new NbtString("HairBase", "mca:skins/layered_hair/base/1.png");
            entity["HomeVillage"] = new NbtInt("HomeVillage", 5);
            entity["HandItems"] = new NbtList("HandItems", NbtTagType.Compound) { TestMCA.CreateItemNbt("minecraft:iron_sword"), new NbtCompound() };
            entity["Inventory"] = new NbtList("Inventory", NbtTagType.Compound) { TestMCA.CreateItemNbt("minecraft:bread", 4) };
            var info = Create(entity);

            string json = System.Text.Json.JsonSerializer.Serialize(info);
            var loaded = System.Text.Json.JsonSerializer.Deserialize<MCAVillagerInfo>(json)!;

            Assert.DoesNotContain("\"IsAlbino\"", json);
            Assert.DoesNotContain("\"IsHairDyed\"", json);
            Assert.Equal(McaDataFormat.V1, loaded.DataFormat);
            Assert.Equal(5, loaded.VillageId);
            Assert.True(loaded.IsAlbino);
            Assert.Equal("Tarochan", loaded.GetNickname(Player));
            Assert.Equal("mca:skins/layered_hair/base/1.png", loaded.Appearance.HairLayers.Base);
            Assert.Equal(info.Appearance.Genes, loaded.Appearance.Genes);
            Assert.Equal("minecraft:iron_sword", loaded.Equipment.MainHand?.Id);
            Assert.Null(loaded.Equipment.OffHand);
            Assert.Equal(("minecraft:bread", 4), (Assert.Single(loaded.Inventory).Id, loaded.Inventory[0].Count));
        }

        [Fact]
        public void Constructor_PlayerMemory_SetsHearts()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20));

            var info = Create(entity);

            Assert.Equal(20, info.Hearts[Player]);
        }

        [Fact]
        public void Constructor_EmptyMemories_DoesNotSetHearts()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0));

            var info = Create(entity);

            Assert.Empty(info.Hearts);
        }

        [Fact]
        public void Constructor_OtherPlayerMemoryOnly_DoesNotThrow()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (TestMCA.ToUUIDString(OtherPlayerUUID), 30));

            var info = Create(entity);

            Assert.False(info.Hearts.ContainsKey(Player));
        }

        [Fact]
        public void Constructor_Copy_CopiesValues()
        {
            var entity = TestMCA.CreateVillagerNbt(VillagerUUID, (1, 2, 3), "mca:guard", (Player, 20));
            entity["HandItems"] = new NbtList("HandItems", NbtTagType.Compound) { TestMCA.CreateItemNbt("minecraft:iron_sword"), new NbtCompound() };
            entity["Inventory"] = new NbtList("Inventory", NbtTagType.Compound) { TestMCA.CreateItemNbt("minecraft:bread", 4) };
            var original = Create(entity);

            var copy = new MCAVillagerInfo(original);

            Assert.Equal(original.UUID, copy.UUID);
            Assert.Equal(20, copy.Hearts[Player]);
            Assert.NotSame(original.Hearts, copy.Hearts);
            Assert.NotSame(original.CoordinatePos, copy.CoordinatePos);
            Assert.Equal(original.PersonalityId, copy.PersonalityId);
            Assert.Equal(original.DataFormat, copy.DataFormat);
            Assert.NotSame(original.TraitIds, copy.TraitIds);
            Assert.NotSame(original.Nicknames, copy.Nicknames);
            Assert.NotSame(original.Appearance, copy.Appearance);
            Assert.NotSame(original.Appearance.Genes, copy.Appearance.Genes);
            Assert.NotSame(original.Appearance.HairLayers, copy.Appearance.HairLayers);
            Assert.Equal(original.Appearance.Hair, copy.Appearance.Hair);
            Assert.NotSame(original.Equipment, copy.Equipment);
            Assert.NotSame(original.Equipment.MainHand, copy.Equipment.MainHand);
            Assert.Equal("minecraft:iron_sword", copy.Equipment.MainHand?.Id);
            Assert.NotSame(original.Inventory, copy.Inventory);
            Assert.NotSame(original.Inventory[0], copy.Inventory[0]);
            Assert.Equal("minecraft:bread", copy.Inventory[0].Id);
        }

        // ── GetHearts ─────────────────────────────────────────────────────────

        [Fact]
        public void GetHearts_PlayerMemory_ReturnsHearts()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20)));

            Assert.Equal(20, info.GetHearts(Player));
        }

        [Fact]
        public void GetHearts_NoMemory_ReturnsZero()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0)));

            Assert.Equal(0, info.GetHearts(Player));
        }

        // ── RecordResidenceVillageName ────────────────────────────────────────

        [Fact]
        public void RecordResidenceVillageName_Resident_SetsVillageName()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0)));

            info.RecordResidenceVillageName(new Dictionary<string, string> { { info.UUID, "Alpha" } });

            Assert.Equal("Alpha", info.ResidenceVillageName);
        }

        [Fact]
        public void RecordResidenceVillageName_NotResident_KeepsDefault()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0)));

            info.RecordResidenceVillageName(new Dictionary<string, string>());

            Assert.Equal("-", info.ResidenceVillageName);
        }

        // ── GetSummary ────────────────────────────────────────────────────────

        [Fact]
        public void GetSummary_PlayerMemory_ReturnsHearts()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20)));

            var summary = info.GetSummary(Player);

            Assert.Equal("Taro", summary["VillagerName"]);
            Assert.Equal("男", summary["Gender"]);
            Assert.Equal("20", summary["Hearts"]);
            Assert.Equal("衛兵", summary["Profession"]);
        }

        [Fact]
        public void GetSummary_English_ReturnsEnglishGenderAndProfession()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0), "mca:guard", (Player, 20)));
            using var scope = new MCAStringsCultureScope("en");

            var summary = info.GetSummary(Player);

            Assert.Equal("Male", summary["Gender"]);
            Assert.Equal("Guard", summary["Profession"]);
        }

        [Fact]
        public void GetSummary_NoMemory_ReturnsZeroHearts()
        {
            var info = Create(TestMCA.CreateVillagerNbt(VillagerUUID, (0, 0, 0)));

            var summary = info.GetSummary(Player);

            Assert.Equal("0", summary["Hearts"]);
        }
    }
}
