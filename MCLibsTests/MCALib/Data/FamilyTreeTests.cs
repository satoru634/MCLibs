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

        // ── 架空の親・世代 ───────────────────────────────────────────────────

        /// <summary>
        /// 家系図の1人分を作る（テストで使う項目だけを指定する）。
        /// </summary>
        private static FamilyTreeMember Member(string uuid, string father = "", string mother = "", bool isDeceased = false,
            bool isPlayer = false, string spouse = "", params string[] children)
        {
            McaRelationshipState state = spouse.Length > 0 ? McaRelationshipState.MarriedToVillager : McaRelationshipState.Single;
            return new FamilyTreeMember(uuid, uuid, 1, isPlayer, isDeceased, father, mother, spouse, state, children);
        }

        /// <summary>
        /// MCA が村人を生み出したときに作る架空の親（死亡・親なし・配偶者なし・子ども1人）を作る。
        /// </summary>
        private static FamilyTreeMember GeneratedParent(string uuid, string child) => Member(uuid, isDeceased: true, children: [child]);

        [Fact]
        public void IsGeneratedParent_MatchesMcaGeneratedParent()
        {
            var tree = new FamilyTree([GeneratedParent("f", "c"), GeneratedParent("m", "c"), Member("c", "f", "m")]);

            Assert.True(tree.IsGeneratedParent(tree.Find("f")!));
            Assert.True(tree.IsGeneratedParent(tree.Find("m")!));
            Assert.False(tree.IsGeneratedParent(tree.Find("c")!));
        }

        [Fact]
        public void IsGeneratedParent_ParentsNotInTree_IsTreatedAsNoParents()
        {
            // 親の UUID があっても、家系図で見つからなければ「親なし」とする
            var tree = new FamilyTree([Member("f", "missing-father", "missing-mother", isDeceased: true, children: ["c"]), Member("c", "f")]);

            Assert.True(tree.IsGeneratedParent(tree.Find("f")!));
        }

        [Theory]
        [InlineData("alive")]
        [InlineData("player")]
        [InlineData("hasParent")]
        [InlineData("hasSpouse")]
        [InlineData("noChildren")]
        [InlineData("twoChildren")]
        public void IsGeneratedParent_AnyConditionNotMet_ReturnsFalse(string broken)
        {
            FamilyTreeMember target = broken switch
            {
                "alive" => Member("t", children: ["c"]),
                "player" => Member("t", isDeceased: true, isPlayer: true, children: ["c"]),
                "hasParent" => Member("t", "g", isDeceased: true, children: ["c"]),
                "hasSpouse" => Member("t", isDeceased: true, spouse: "s", children: ["c"]),
                "noChildren" => Member("t", isDeceased: true),
                "twoChildren" => Member("t", isDeceased: true, children: ["c", "c2"]),
                _ => throw new ArgumentException(broken),
            };
            var tree = new FamilyTree([target, Member("g", children: ["t"]), Member("s", spouse: "t"), Member("c", "t"), Member("c2", "t")]);

            Assert.False(tree.IsGeneratedParent(tree.Find("t")!));
        }

        [Fact]
        public void GetGeneration_CountsFromAncestors()
        {
            // 祖父母は故人だが夫婦なので架空の親ではなく、第1世代として数える
            FamilyTree tree = CreateTree();

            Assert.Equal(1, tree.GetGeneration(Id(GrandfatherUUID)));
            Assert.Equal(1, tree.GetGeneration(Id(GrandmotherUUID)));
            Assert.Equal(2, tree.GetGeneration(Id(FatherUUID)));
            Assert.Equal(1, tree.GetGeneration(Id(MotherUUID)));
            Assert.Equal(3, tree.GetGeneration(Id(SelfUUID)));
            Assert.Equal(3, tree.GetGeneration(Id(BrotherUUID)));
            Assert.Equal(3, tree.GetGeneration(Id(HalfSisterUUID)));
            Assert.Equal(1, tree.GetGeneration(Id(SpouseUUID)));
            Assert.Equal(4, tree.GetGeneration(Id(SonUUID)));
            Assert.Equal(4, tree.GetGeneration(Id(DaughterUUID)));
            Assert.Equal(5, tree.GetGeneration(Id(GrandsonUUID)));
        }

        [Fact]
        public void GetGeneration_LoadedFromFile_SameAsFromNbt()
        {
            TestMCA.CreateFamilyTreeDat(_temp.Path, CreateFamilyNbt());

            FamilyTree tree = FamilyTree.Load(Path.Combine(_temp.Path, "data", FamilyTree.FileName));

            Assert.Equal(5, tree.GetGeneration(Id(GrandsonUUID)));
            Assert.Equal(5, tree.GetGeneration(Id(GrandsonUUID).ToUpperInvariant()));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("unknown")]
        public void GetGeneration_NotInTree_ReturnsNull(string? uuid)
        {
            Assert.Null(CreateTree().GetGeneration(uuid));
            Assert.Null(FamilyTree.Empty.GetGeneration(uuid));
        }

        [Fact]
        public void GetGeneration_GeneratedParents_AreNotCounted()
        {
            // 自然に湧いた村人（架空の両親がいる）は第1世代。その子は第2世代
            var tree = new FamilyTree(
            [
                GeneratedParent("f", "c"),
                GeneratedParent("m", "c"),
                Member("c", "f", "m", spouse: "w", children: ["k"]),
                Member("w", spouse: "c", children: ["k"]),
                Member("k", "c", "w"),
            ]);

            Assert.Equal(1, tree.GetGeneration("c"));
            Assert.Equal(2, tree.GetGeneration("k"));
            Assert.Equal(1, tree.GetGeneration("f"));
        }

        [Fact]
        public void GetGeneration_DeceasedRealParents_AreCounted()
        {
            // 親が故人でも、架空の親でなければ（子どもが2人いる、配偶者がいる）数える
            var tree = new FamilyTree(
            [
                Member("p1", isDeceased: true, children: ["a", "b"]),
                Member("a", "p1"),
                Member("b", "p1"),
                Member("p2", isDeceased: true, spouse: "x", children: ["c"]),
                Member("x", spouse: "p2", children: ["c"]),
                Member("c", "p2", "x"),
            ]);

            Assert.Equal(2, tree.GetGeneration("a"));
            Assert.Equal(2, tree.GetGeneration("b"));
            Assert.Equal(2, tree.GetGeneration("c"));
        }

        [Fact]
        public void GetGeneration_OneRealParentAndOneGeneratedParent_UsesRealParent()
        {
            var tree = new FamilyTree(
            [
                Member("g", children: ["p"]),
                Member("p", "g", children: ["c"]),
                GeneratedParent("m", "c"),
                Member("c", "p", "m"),
            ]);

            Assert.Equal(3, tree.GetGeneration("c"));
        }

        [Fact]
        public void GetGeneration_Player_IsFirstGenerationAndChildIsSecond()
        {
            var tree = new FamilyTree(
            [
                Member("player", isPlayer: true, spouse: "v", children: ["c"]),
                Member("v", "vf", "vm", spouse: "player", children: ["c"]),
                GeneratedParent("vf", "v"),
                GeneratedParent("vm", "v"),
                Member("c", "player", "v"),
            ]);

            Assert.Equal(1, tree.GetGeneration("player"));
            Assert.Equal(1, tree.GetGeneration("v"));
            Assert.Equal(2, tree.GetGeneration("c"));
        }

        [Fact]
        public void GetGeneration_ParentsOfDifferentGenerations_UsesLarger()
        {
            var tree = new FamilyTree(
            [
                Member("g", children: ["f"]),
                Member("f", "g", children: ["c"]),
                Member("m", children: ["c"]),
                Member("c", "f", "m"),
            ]);

            Assert.Equal(3, tree.GetGeneration("c"));
        }

        [Fact]
        public void GetGeneration_ParentNotInTree_IsNotCounted()
        {
            var tree = new FamilyTree([Member("c", "missing-father", "missing-mother")]);

            Assert.Equal(1, tree.GetGeneration("c"));
        }

        [Fact]
        public void GetGeneration_SelfReference_IsFirstGeneration()
        {
            var tree = new FamilyTree([Member("a", "a", "a")]);

            Assert.Equal(1, tree.GetGeneration("a"));
        }

        [Fact]
        public void GetGeneration_Cycle_DoesNotThrowAndStopsAtCycle()
        {
            // a の父が b、b の父が a という壊れた家系図。輪を閉じる親を数えないので、片方が第1世代、もう片方が第2世代
            var tree = new FamilyTree([Member("a", "b", children: ["b"]), Member("b", "a", children: ["a"]), Member("c", "a")]);

            int?[] generations = [tree.GetGeneration("a"), tree.GetGeneration("b")];

            Assert.Equal(new int?[] { 1, 2 }, generations.Order().ToArray());
            Assert.Equal(tree.GetGeneration("a") + 1, tree.GetGeneration("c"));
        }

        [Fact]
        public void GetGeneration_DeepLineage_DoesNotOverflowStack()
        {
            // 再帰でたどるとスタックが溢れる深さ。親は生きているので架空の親にはならない
            const int depth = 100_000;
            List<FamilyTreeMember> members = new List<FamilyTreeMember>(depth);
            for (int i = 0; i < depth; i++)
            {
                string father = i == 0 ? "" : $"p{i - 1}";
                members.Add(Member($"p{i}", father, children: i == depth - 1 ? [] : [$"p{i + 1}"]));
            }

            // 子孫から先に並べ、いちばん深い人から求め始めるようにする
            members.Reverse();
            var tree = new FamilyTree(members);

            Assert.Equal(depth, tree.GetGeneration($"p{depth - 1}"));
            Assert.Equal(1, tree.GetGeneration("p0"));
        }

        [Fact]
        public void GetGeneration_CalledFromManyThreads_ReturnsSameValues()
        {
            FamilyTree tree = CreateTree();
            string[] uuids = tree.Members.Select(member => member.Uuid).ToArray();

            int?[][] results = Enumerable.Range(0, 8)
                .AsParallel()
                .Select(_ => uuids.Select(tree.GetGeneration).ToArray())
                .ToArray();

            Assert.All(results, result => Assert.Equal(results[0], result));
        }
    }
}
