using MCALib.Data;
using MCALib.Resources;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// CommonDefine のテスト
    /// </summary>
    public class CommonDefineTests
    {
        [Fact]
        public void GuardProfessionIds_IsGuardAndArcher()
        {
            Assert.Equal(["mca:archer", "mca:guard"], CommonDefine.GuardProfessionIds.Order());
        }

        [Fact]
        public void NonResidentProfessionIds_IsOutlaw()
        {
            Assert.Equal(["mca:outlaw"], CommonDefine.NonResidentProfessionIds);
        }

        [Fact]
        public void ProfessionIdSets_AreKnownProfessions()
        {
            Assert.All(CommonDefine.GuardProfessionIds.Concat(CommonDefine.NonResidentProfessionIds),
                id => Assert.True(MCAStrings.IsKnownProfession(id), id));
        }
    }
}
