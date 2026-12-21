using System.IO;
using fNbt;
using MCALib.Data;
using MCLibsTests.Helpers;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// FamilyTree のテスト
    /// </summary>
    public class FamilyTreeTests : IDisposable
    {
        // 祖父母 → 父・母 → 本人・兄・異母妹 → 子ども → 孫
        private static readonly int[] GrandfatherUUID = [1, 0, 0, 1];
        private static readonly int[] GrandmotherUUID = [1, 0, 0, 2];
        private static readonly int[] FatherUUID = [2, 0, 0, 1];
        private static readonly int[] MotherUUID = [2, 0, 0, 2];
        private static readonly int[] StepmotherUUID = [2, 0, 0, 3];
        private static readonly int[] SelfUUID = [3, 0, 0, 1];
        private static readonly int[] BrotherUUID = [3, 0, 0, 2];
        private static readonly int[] HalfSisterUUID = [3, 0, 0, 3];
        private static readonly int[] SpouseUUID = [3, 0, 0, 4];
        private static readonly int[] SonUUID = [4, 0, 0, 1];
        private static readonly int[] DaughterUUID = [4, 0, 0, 2];
        private static readonly int[] GrandsonUUID = [5, 0, 0, 1];
        private static readonly int[] MissingUUID = [9, 9, 9, 9];

        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        private static string Id(int[] uuid) => TestMCA.ToUUIDString(uuid);

        /// <summary>
        /// テスト用の家系図の NBT（1人分ずつ）を作る。
        /// </summary>
        private static NbtCompound[] CreateFamilyNbt()
        {
            return
            [
                TestMCA.CreateFamilyTreeMemberNbt(GrandfatherUUID, "Grandfather", 1, spouse: GrandmotherUUID, marriageState: 3, isDeceased: true, children: [FatherUUID]),
                TestMCA.CreateFamilyTreeMemberNbt(GrandmotherUUID, "Grandmother", 2, spouse: GrandfatherUUID, marriageState: 3, isDeceased: true, children: [FatherUUID]),
                TestMCA.CreateFamilyTreeMemberNbt(FatherUUID, "Father", 1, GrandfatherUUID, GrandmotherUUID, children: [BrotherUUID, SelfUUID, HalfSisterUUID]),
                TestMCA.CreateFamilyTreeMemberNbt(MotherUUID, "Mother", 2, children: [SelfUUID, BrotherUUID]),
                TestMCA.CreateFamilyTreeMemberNbt(StepmotherUUID, "Stepmother", 2, children: [HalfSisterUUID]),
                TestMCA.CreateFamilyTreeMemberNbt(SelfUUID, "Self", 1, FatherUUID, MotherUUID, SpouseUUID, 3, children: [SonUUID, MissingUUID, DaughterUUID]),
                TestMCA.CreateFamilyTreeMemberNbt(BrotherUUID, "Brother", 1, FatherUUID, MotherUUID),
                TestMCA.CreateFamilyTreeMemberNbt(HalfSisterUUID, "HalfSister", 2, FatherUUID, StepmotherUUID),
                TestMCA.CreateFamilyTreeMemberNbt(SpouseUUID, "Spouse", 2, spouse: SelfUUID, marriageState: 3, children: [SonUUID, DaughterUUID]),
                TestMCA.CreateFamilyTreeMemberNbt(SonUUID, "Son", 1, SelfUUID, SpouseUUID, children: [GrandsonUUID]),
                TestMCA.CreateFamilyTreeMemberNbt(DaughterUUID, "Daughter", 2, SelfUUID, SpouseUUID),
                TestMCA.CreateFamilyTreeMemberNbt(GrandsonUUID, "Grandson", 1, SonUUID),
            ];
        }

        private static FamilyTree CreateTree()
        {
            return FamilyTree.FromNbt(new NbtCompound("") { new NbtCompound("data", CreateFamilyNbt()) });
        }

        private static string[] Names(IEnumerable<FamilyTreeMember> members) => members.Select(member => member.Name).ToArray();

        // ── Load / FromNbt ───────────────────────────────────────────────────

        [Fact]
        public void Load_ReadsFile()
        {
            TestMCA.CreateFamilyTreeDat(_temp.Path, CreateFamilyNbt());

            FamilyTree tree = FamilyTree.Load(Path.Combine(_temp.Path, "data", FamilyTree.FileName));

            Assert.Equal(12, tree.Count);
            Assert.Equal("Self", tree.Find(Id(SelfUUID))?.Name);
        }

        [Fact]
        public void Load_NoFile_ReturnsEmpty()
        {
            FamilyTree tree = FamilyTree.Load(Path.Combine(_temp.Path, "data", FamilyTree.FileName));

            Assert.Same(FamilyTree.Empty, tree);
            Assert.Equal(0, tree.Count);
        }

        [Fact]
        public void Load_NoFileInExistingFolder_ReturnsEmpty()
        {
            Directory.CreateDirectory(_temp.Combine("data"));

            Assert.Same(FamilyTree.Empty, FamilyTree.Load(Path.Combine(_temp.Path, "data", FamilyTree.FileName)));
        }

        [Fact]
        public void Load_PathIsFolder_ThrowsInsteadOfReturningEmpty()
        {
            // 開けないパスを「無い」と取り違えない（File.Exists はフォルダやアクセスを拒否されたパスで false を返す）
            string path = _temp.Combine("data", FamilyTree.FileName);
            Directory.CreateDirectory(path);

            Assert.Throws<UnauthorizedAccessException>(() => FamilyTree.Load(path));
        }

        [Fact]
        public void Load_FileLockedByOtherProcess_ThrowsIOException()
        {
            TestMCA.CreateFamilyTreeDat(_temp.Path, CreateFamilyNbt());
            string path = Path.Combine(_temp.Path, "data", FamilyTree.FileName);
            using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

            Assert.Throws<IOException>(() => FamilyTree.Load(path));
        }

        [Fact]
        public void Load_BrokenFile_ThrowsInvalidDataException()
        {
            string path = _temp.Combine("broken.dat");
            File.WriteAllBytes(path, [0x0A, 0x00, 0x05, 0x41]);

            Assert.Throws<InvalidDataException>(() => FamilyTree.Load(path));
        }

        [Fact]
        public void FromNbt_NoData_ReturnsEmptyTree()
        {
            Assert.Equal(0, FamilyTree.FromNbt(new NbtCompound("")).Count);
            Assert.Equal(0, FamilyTree.FromNbt(null).Count);
        }

        [Fact]
        public void FromNbt_SkipsNonCompoundEntries()
        {
            var root = new NbtCompound("")
            {
                new NbtCompound("data")
                {
                    TestMCA.CreateFamilyTreeMemberNbt(SelfUUID, "Self"),
                    new NbtString(Id(BrotherUUID), "broken"),
                },
            };

            FamilyTree tree = FamilyTree.FromNbt(root);

            Assert.Equal(1, tree.Count);
        }

        [Fact]
        public void Constructor_DuplicateUuid_KeepsFirst()
        {
            var tree = new FamilyTree(
            [
                new FamilyTreeMember("a", "First", 1, false, false, "", "", "", McaRelationshipState.Single, []),
                new FamilyTreeMember("A", "Second", 1, false, false, "", "", "", McaRelationshipState.Single, []),
                new FamilyTreeMember("", "NoUuid", 1, false, false, "", "", "", McaRelationshipState.Single, []),
            ]);

            Assert.Equal(1, tree.Count);
            Assert.Equal("First", tree.Find("a")?.Name);
        }

        // ── Find ─────────────────────────────────────────────────────────────

        [Fact]
        public void Find_IgnoresCase()
        {
            FamilyTree tree = CreateTree();

            Assert.Equal("Self", tree.Find(Id(SelfUUID).ToUpperInvariant())?.Name);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("00000000-0000-0000-0000-000000000000")]
        [InlineData("09090909-0000-0000-0000-000000000000")]
        public void Find_UnknownOrEmpty_ReturnsNull(string? uuid)
        {
            Assert.Null(CreateTree().Find(uuid));
        }

        // ── 関係 ─────────────────────────────────────────────────────────────

        [Fact]
        public void GetParentsAndSpouse_ReturnsMembers()
        {
            FamilyTree tree = CreateTree();

            Assert.Equal("Father", tree.GetFather(Id(SelfUUID))?.Name);
            Assert.Equal("Mother", tree.GetMother(Id(SelfUUID))?.Name);
            Assert.Equal("Spouse", tree.GetSpouse(Id(SelfUUID))?.Name);
            Assert.Equal("Grandfather", tree.GetFather(Id(FatherUUID))?.Name);
        }

        [Fact]
        public void GetParentsAndSpouse_NoneOrUnknown_ReturnsNull()
        {
            FamilyTree tree = CreateTree();

            Assert.Null(tree.GetFather(Id(MotherUUID)));
            Assert.Null(tree.GetMother(Id(GrandsonUUID)));
            Assert.Null(tree.GetSpouse(Id(BrotherUUID)));
            Assert.Null(tree.GetFather(Id(MissingUUID)));
        }

        [Fact]
        public void GetChildren_SkipsMissingChildren()
        {
            FamilyTree tree = CreateTree();

            Assert.Equal(["Son", "Daughter"], Names(tree.GetChildren(Id(SelfUUID))));
            Assert.Empty(tree.GetChildren(Id(BrotherUUID)));
            Assert.Empty(tree.GetChildren(Id(MissingUUID)));
        }

        [Fact]
        public void GetSiblings_IncludesHalfSiblings()
        {
            // 父の子ども（兄・本人・異母妹）、母の子ども（本人・兄）の順に並べ、本人と重なりを除く
            FamilyTree tree = CreateTree();

            Assert.Equal(["Brother", "HalfSister"], Names(tree.GetSiblings(Id(SelfUUID))));
            Assert.Equal(["Brother", "Self"], Names(tree.GetSiblings(Id(HalfSisterUUID))));
            Assert.Empty(tree.GetSiblings(Id(GrandfatherUUID)));
            Assert.Empty(tree.GetSiblings(Id(MissingUUID)));
        }

        [Fact]
        public void GetGrandchildren_ReturnsChildrenOfChildren()
        {
            FamilyTree tree = CreateTree();

            Assert.Equal(["Grandson"], Names(tree.GetGrandchildren(Id(SelfUUID))));
            Assert.Equal(["Brother", "Self", "HalfSister"], Names(tree.GetGrandchildren(Id(GrandfatherUUID))));
            Assert.Empty(tree.GetGrandchildren(Id(MissingUUID)));
        }

        [Fact]
        public void Relations_SelfReference_IsIgnored()
        {
            // データの誤りで本人を親・配偶者・子どもに指していても、本人は返さない
            var tree = new FamilyTree(
            [
                new FamilyTreeMember("a", "Self", 1, false, false, "a", "a", "a", McaRelationshipState.MarriedToVillager, ["a"]),
            ]);

            Assert.Null(tree.GetFather("a"));
            Assert.Null(tree.GetMother("a"));
            Assert.Null(tree.GetSpouse("a"));
            Assert.Empty(tree.GetChildren("a"));
            Assert.Empty(tree.GetSiblings("a"));
            Assert.Empty(tree.GetGrandchildren("a"));
        }
    }
}
