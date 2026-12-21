using fNbt;
using MCALib.Data;
using MCLibsTests.Helpers;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// FamilyTreeMember のテスト
    /// </summary>
    public class FamilyTreeMemberTests
    {
        private static readonly int[] SelfUUID = [1, 2, 3, 4];
        private static readonly int[] FatherUUID = [11, 12, 13, 14];
        private static readonly int[] MotherUUID = [21, 22, 23, 24];
        private static readonly int[] SpouseUUID = [31, 32, 33, 34];
        private static readonly int[] ChildUUID = [41, 42, 43, 44];

        [Fact]
        public void FromNbt_ReadsAllKeys()
        {
            NbtCompound nbt = TestMCA.CreateFamilyTreeMemberNbt(SelfUUID, "Ove", gender: 2, father: FatherUUID, mother: MotherUUID,
                spouse: SpouseUUID, marriageState: 3, isDeceased: true, isPlayer: false, ChildUUID);

            FamilyTreeMember member = FamilyTreeMember.FromNbt(nbt.Name!, nbt);

            Assert.Equal(TestMCA.ToUUIDString(SelfUUID), member.Uuid);
            Assert.Equal("Ove", member.Name);
            Assert.Equal(2, member.Gender);
            Assert.False(member.IsPlayer);
            Assert.True(member.IsDeceased);
            Assert.Equal(TestMCA.ToUUIDString(FatherUUID), member.FatherUuid);
            Assert.Equal(TestMCA.ToUUIDString(MotherUUID), member.MotherUuid);
            Assert.Equal(TestMCA.ToUUIDString(SpouseUUID), member.SpouseUuid);
            Assert.Equal(McaRelationshipState.MarriedToVillager, member.RelationshipState);
            Assert.True(member.IsMarried);
            Assert.Equal([TestMCA.ToUUIDString(ChildUUID)], member.ChildUuids);
        }

        [Fact]
        public void FromNbt_ZeroUuids_AreEmpty()
        {
            NbtCompound nbt = TestMCA.CreateFamilyTreeMemberNbt(SelfUUID, "Ove");

            FamilyTreeMember member = FamilyTreeMember.FromNbt(nbt.Name!, nbt);

            Assert.Equal("", member.FatherUuid);
            Assert.Equal("", member.MotherUuid);
            Assert.Equal("", member.SpouseUuid);
            Assert.Empty(member.ChildUuids);
            Assert.Equal(McaRelationshipState.Single, member.RelationshipState);
            Assert.False(member.IsMarried);
        }

        [Fact]
        public void FromNbt_MissingKeys_UsesDefaults()
        {
            FamilyTreeMember member = FamilyTreeMember.FromNbt(TestMCA.ToUUIDString(SelfUUID), new NbtCompound("x"));

            Assert.Equal("", member.Name);
            Assert.Equal(FamilyTreeMember.GenderUnassigned, member.Gender);
            Assert.False(member.IsPlayer);
            Assert.False(member.IsDeceased);
            Assert.Equal("", member.FatherUuid);
            Assert.Empty(member.ChildUuids);
        }

        [Fact]
        public void FromNbt_BrokenUuidAndChildren_AreSkipped()
        {
            // 長さが 4 でない UUID は読めないものとし、子どもの空・重なりは除く
            var nbt = new NbtCompound("x")
            {
                new NbtIntArray("father", [1, 2, 3]),
                new NbtList("children", NbtTagType.Compound)
                {
                    new NbtCompound { new NbtIntArray("uuid", ChildUUID) },
                    new NbtCompound { new NbtIntArray("uuid", [0, 0, 0, 0]) },
                    new NbtCompound(),
                    new NbtCompound { new NbtIntArray("uuid", ChildUUID) },
                },
            };

            FamilyTreeMember member = FamilyTreeMember.FromNbt(TestMCA.ToUUIDString(SelfUUID), nbt);

            Assert.Equal("", member.FatherUuid);
            Assert.Equal([TestMCA.ToUUIDString(ChildUUID)], member.ChildUuids);
        }

        [Theory]
        [InlineData(-1, McaRelationshipState.Single)]
        [InlineData(0, McaRelationshipState.Single)]
        [InlineData(1, McaRelationshipState.Promised)]
        [InlineData(2, McaRelationshipState.Engaged)]
        [InlineData(3, McaRelationshipState.MarriedToVillager)]
        [InlineData(4, McaRelationshipState.MarriedToPlayer)]
        [InlineData(5, McaRelationshipState.Widow)]
        [InlineData(6, McaRelationshipState.Single)]
        public void FromNbt_MarriageState_OutOfRangeIsSingle(int value, McaRelationshipState expected)
        {
            NbtCompound nbt = TestMCA.CreateFamilyTreeMemberNbt(SelfUUID, "Ove", marriageState: value);

            Assert.Equal(expected, FamilyTreeMember.FromNbt(nbt.Name!, nbt).RelationshipState);
        }

        [Theory]
        [InlineData(-1, 0)]
        [InlineData(0, 0)]
        [InlineData(1, 1)]
        [InlineData(2, 2)]
        [InlineData(3, 3)]
        [InlineData(4, 0)]
        public void Constructor_Gender_OutOfRangeIsUnassigned(int value, int expected)
        {
            var member = new FamilyTreeMember("a", "", value, false, false, "", "", "", McaRelationshipState.Single, []);

            Assert.Equal(expected, member.Gender);
        }

        [Fact]
        public void Constructor_NormalizesUuids()
        {
            var member = new FamilyTreeMember(" ABCDEF00-0000-0000-0000-000000000001 ", "", 1, false, false,
                "00000000-0000-0000-0000-000000000000", "AA", "", McaRelationshipState.Single, ["BB", "bb", ""]);

            Assert.Equal("abcdef00-0000-0000-0000-000000000001", member.Uuid);
            Assert.Equal("", member.FatherUuid);
            Assert.Equal("aa", member.MotherUuid);
            Assert.Equal(["bb"], member.ChildUuids);
        }

        [Fact]
        public void ChildUuids_CannotBeModified()
        {
            // 作った後は変わらない（List にキャストして書き換えられない）
            var member = new FamilyTreeMember("a", "", 1, false, false, "", "", "", McaRelationshipState.Single, ["b"]);

            Assert.IsNotType<List<string>>(member.ChildUuids);
            Assert.True(((ICollection<string>)member.ChildUuids).IsReadOnly);
            Assert.Throws<NotSupportedException>(() => ((IList<string>)member.ChildUuids)[0] = "c");
        }

        [Theory]
        [InlineData(McaRelationshipState.Single, false)]
        [InlineData(McaRelationshipState.Promised, false)]
        [InlineData(McaRelationshipState.Engaged, false)]
        [InlineData(McaRelationshipState.MarriedToVillager, true)]
        [InlineData(McaRelationshipState.MarriedToPlayer, true)]
        [InlineData(McaRelationshipState.Widow, false)]
        public void IsMarried_MarriedStatesOnly(McaRelationshipState state, bool expected)
        {
            var member = new FamilyTreeMember("a", "", 1, false, false, "", "", "b", state, []);

            Assert.Equal(expected, member.IsMarried);
        }
    }
}
