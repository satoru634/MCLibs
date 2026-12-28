using MCALib.Data;
using MCALib.Utils;

namespace MCLibsTests.MCALib.Utils
{
    /// <summary>
    /// MarriageCandidateFinder のテスト
    /// </summary>
    public class MarriageCandidateFinderTests
    {
        private const int Male = CommonDefine.GenderMale;
        private const int Female = CommonDefine.GenderFemale;
        private const int Neutral = FamilyTreeMember.GenderNeutral;

        private const string Bi = CommonDefine.BisexualTraitId;
        private const string Homo = CommonDefine.HomosexualTraitId;
        private const string A = CommonDefine.AsexualTraitId;

        private static readonly McaModVersion OldVersion = McaModVersion.Parse("7.6.27+1.20.1");
        private static readonly McaModVersion NewVersion = McaModVersion.Parse("7.6.28-beta.1+1.20.1");

        private static MCAVillagerInfo Villager(string uuid, int gender = Male, CommonDefine.AgeState age = CommonDefine.AgeState.Adult, params string[] traits)
        {
            // 中性の村人は、読み込みで男女のどちらかになる
            return new MCAVillagerInfo { UUID = uuid, Gender = (gender == Female) ? "female" : "male", Age = age, TraitIds = [.. traits] };
        }

        private static FamilyTreeMember Member(string uuid, int gender = Male, string father = "", string mother = "",
            McaRelationshipState state = McaRelationshipState.Single, params string[] children)
        {
            return new FamilyTreeMember(uuid, uuid, gender, false, false, father, mother, "", state, children);
        }

        private static MarriageCandidateFinder Finder(McaModVersion? version, params FamilyTreeMember[] members)
        {
            return new MarriageCandidateFinder(new FamilyTree(members), version);
        }

        /// <summary>
        /// 男性 m と女性 f の組で、結婚できない理由を調べる。どちらから調べても同じことも確かめる。
        /// </summary>
        private static MarriageObstacle Check(MarriageCandidateFinder finder, MCAVillagerInfo m, MCAVillagerInfo f)
        {
            MarriageObstacle obstacle = finder.GetObstacles(m, [f]).Single().Obstacle;
            Assert.Equal(obstacle, finder.GetObstacles(f, [m]).Single().Obstacle);
            return obstacle;
        }

        // ── 本人の条件 ───────────────────────────────────────────────────────

        [Theory]
        [InlineData(CommonDefine.AgeState.Baby, MarriageObstacle.NotAdult)]
        [InlineData(CommonDefine.AgeState.Teen, MarriageObstacle.NotAdult)]
        [InlineData(CommonDefine.AgeState.Adult, MarriageObstacle.None)]
        public void GetObstacle_Age(CommonDefine.AgeState age, MarriageObstacle expected)
        {
            Assert.Equal(expected, Finder(null).GetObstacle(Villager("m", age: age))); // 家系図にいない人は未婚
        }

        [Theory]
        [InlineData(McaRelationshipState.Single, MarriageObstacle.None)]
        [InlineData(McaRelationshipState.Promised, MarriageObstacle.Promised)]
        [InlineData(McaRelationshipState.Engaged, MarriageObstacle.Engaged)]
        [InlineData(McaRelationshipState.MarriedToVillager, MarriageObstacle.Married)]
        [InlineData(McaRelationshipState.MarriedToPlayer, MarriageObstacle.Married)]
        [InlineData(McaRelationshipState.Widow, MarriageObstacle.None)]
        public void GetObstacle_RelationshipState(McaRelationshipState state, MarriageObstacle expected)
        {
            MarriageCandidateFinder finder = Finder(null, Member("m", state: state));

            Assert.Equal(expected, finder.GetObstacle(Villager("m")));
            Assert.Equal(expected, finder.GetObstacles(Villager("f", Female), [Villager("m")]).Single().Obstacle);
        }

        // ── 性別と好み ───────────────────────────────────────────────────────

        [Theory]
        [InlineData(Male, "", Female, "", true)]
        [InlineData(Male, "", Male, "", false)]
        [InlineData(Male, Homo, Male, Homo, true)]
        [InlineData(Male, Homo, Male, "", false)] // 片方だけでは合わない
        [InlineData(Male, Homo, Female, "", false)]
        [InlineData(Male, Bi, Male, Homo, true)]
        [InlineData(Male, Bi, Female, "", true)]
        [InlineData(Male, Bi, Male, Bi, true)]
        [InlineData(Male, A, Female, "", false)]
        [InlineData(Male, A, Female, A, false)]
        [InlineData(Neutral, A, Neutral, A, true)]
        [InlineData(Neutral, "", Female, "", true)]
        [InlineData(Neutral, "", Male, "", false)] // 中性の反対の性別は女性なので、中性の側が男性を好まない
        [InlineData(Neutral, Homo, Male, "", false)]
        [InlineData(Neutral, "", Neutral, "", true)]
        [InlineData(Neutral, Bi, Male, A, true)]
        public void Attraction(int genderA, string traitA, int genderB, string traitB, bool expected)
        {
            MarriageCandidateFinder finder = Finder(null, Member("a", genderA), Member("b", genderB));
            MarriageObstacle obstacle = Check(finder, Villager("a", genderA, traits: traitA), Villager("b", genderB, traits: traitB));

            Assert.Equal(expected ? MarriageObstacle.None : MarriageObstacle.NotAttracted, obstacle);
        }

        // ── 親族 ─────────────────────────────────────────────────────────────

        private static MarriageObstacle CheckRelative(McaModVersion? version, params FamilyTreeMember[] members)
        {
            return Check(Finder(version, members), Villager("m"), Villager("f", Female));
        }

        [Fact]
        public void HalfSiblings_AreRelatives()
        {
            FamilyTreeMember[] members =
            [
                Member("dad", children: ["m", "f"]),
                Member("m", father: "dad", mother: "mom1"),
                Member("f", Female, father: "dad", mother: "mom2"),
            ];

            Assert.All([null, OldVersion, NewVersion], version => Assert.Equal(MarriageObstacle.Relative, CheckRelative(version, members)));
        }

        [Fact]
        public void Unrelated_AreNotRelatives()
        {
            FamilyTreeMember[] members =
            [
                Member("dad1", children: ["m"]), Member("dad2", children: ["f"]),
                Member("m", father: "dad1"), Member("f", Female, father: "dad2"),
            ];

            Assert.All([null, OldVersion, NewVersion], version => Assert.Equal(MarriageObstacle.None, CheckRelative(version, members)));
        }

        [Fact]
        public void ParentsOfSameChild_AreRelativesOnlyInOldVersion()
        {
            FamilyTreeMember[] members =
            [
                Member("m", children: ["child"]), Member("f", Female, children: ["child"]),
                Member("child", father: "m", mother: "f"),
            ];

            Assert.Equal(MarriageObstacle.Relative, CheckRelative(null, members)); // 分からないときは古い版と同じ
            Assert.Equal(MarriageObstacle.Relative, CheckRelative(OldVersion, members));
            Assert.Equal(MarriageObstacle.None, CheckRelative(NewVersion, members));
        }

        [Theory]
        [InlineData(8, MarriageObstacle.Relative)]
        [InlineData(9, MarriageObstacle.None)]
        public void DistantAncestor_IsLimitedOnlyInOldVersion(int steps, MarriageObstacle oldExpected)
        {
            // m の steps 代前の先祖が f
            string Id(int index) => (index == 0) ? "m" : (index == steps) ? "f" : $"p{index}";
            FamilyTreeMember[] members = Enumerable.Range(0, steps + 1)
                .Select(i => Member(Id(i), father: (i < steps) ? Id(i + 1) : "", children: (i > 0) ? [Id(i - 1)] : []))
                .ToArray();

            Assert.Equal(oldExpected, CheckRelative(OldVersion, members));
            Assert.Equal(MarriageObstacle.Relative, CheckRelative(NewVersion, members));
        }

        [Fact]
        public void SharedParentMissingFromTree_IsRelativeOnlyInNewVersion()
        {
            FamilyTreeMember[] members = [Member("m", father: "lost"), Member("f", Female, father: "lost")];

            Assert.Equal(MarriageObstacle.None, CheckRelative(OldVersion, members));
            Assert.Equal(MarriageObstacle.Relative, CheckRelative(NewVersion, members));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RelativeMissingFromTree_IsRelativeOnlyInNewVersion(bool isParent)
        {
            // m の親か子が f だが、f は家系図にいない。子は、新しい判定でも f の側から親をたどれないので親族にならない
            FamilyTreeMember[] members = [isParent ? Member("m", mother: "f") : Member("m", children: ["f"])];

            Assert.All([null, OldVersion], version => Assert.Equal(MarriageObstacle.None, CheckRelative(version, members)));
            Assert.Equal(isParent ? MarriageObstacle.Relative : MarriageObstacle.None, CheckRelative(NewVersion, members));
        }

        [Fact]
        public void Self_IsRelative_EvenWhenMissingFromTree()
        {
            MCAVillagerInfo villager = Villager("m", traits: Bi);

            Assert.All([OldVersion, NewVersion], version =>
                Assert.Equal(MarriageObstacle.Relative, Finder(version).GetObstacles(villager, [villager]).Single().Obstacle));
        }

        [Fact]
        public void LoopedTree_Ends()
        {
            FamilyTreeMember[] members = [Member("m", father: "x", children: ["x"]), Member("x", father: "m", children: ["m"]), Member("f", Female)];

            Assert.All([OldVersion, NewVersion], version => Assert.Equal(MarriageObstacle.None, CheckRelative(version, members)));
        }

        // ── Find ─────────────────────────────────────────────────────────────

        [Fact]
        public void Find_ReturnsCandidatesInOrder()
        {
            MarriageCandidateFinder finder = Finder(NewVersion,
                Member("dad", children: ["m", "sister"]),
                Member("m", father: "dad"),
                Member("sister", Female, father: "dad"),
                Member("wife", Female, state: McaRelationshipState.MarriedToVillager),
                Member("widow", Female, state: McaRelationshipState.Widow));
            MCAVillagerInfo m = Villager("M"); // UUID の大文字・小文字は区別しない
            MCAVillagerInfo[] all =
            [
                Villager("widow", Female), m, Villager("sister", Female), Villager("wife", Female),
                Villager("girl", Female, CommonDefine.AgeState.Teen), Villager("man"), Villager("stranger", Female),
            ];

            Assert.Equal(["widow", "stranger"], finder.Find(m, all).Select(villager => villager.UUID));
            Assert.Equal(
                [
                    MarriageObstacle.None, MarriageObstacle.NotAttracted, MarriageObstacle.Relative, MarriageObstacle.Married,
                    MarriageObstacle.NotAdult, MarriageObstacle.NotAttracted, MarriageObstacle.None,
                ],
                finder.GetObstacles(m, all).Select(pair => pair.Obstacle));
        }

        [Fact]
        public void Find_ExcludesSelf_EvenWhenBisexual()
        {
            MCAVillagerInfo m = Villager("m", traits: Bi);

            Assert.All([OldVersion, NewVersion], version => Assert.Empty(Finder(version).Find(m, [m])));
        }

        [Fact]
        public void Find_VillagerCannotMarry_ReturnsEmpty()
        {
            MarriageCandidateFinder finder = Finder(NewVersion, Member("husband", state: McaRelationshipState.MarriedToVillager));

            Assert.Empty(finder.Find(Villager("husband"), [Villager("f", Female)]));
            Assert.Empty(finder.Find(Villager("boy", age: CommonDefine.AgeState.Child), [Villager("f", Female)]));
        }
    }
}
