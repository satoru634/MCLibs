using MCALib.Data;

namespace MCALib.Utils
{
    /// <summary>
    /// 村人と結婚できる村人を探す。条件は、MCA が村人どうしを自動で結婚させるとき（<c>VillageMarriageManager.marry</c>）と同じ
    /// </summary>
    /// <remarks>
    /// <para>
    /// 双方が大人で、結婚・婚約・約束をしておらず（死別した人は結婚できる）、互いの性別が好みに合い、親族ではないこと。
    /// 親族の判定は MCA のバージョンで違う（<see cref="McaModVersion.AncestorBasedRelatives"/>）。
    /// </para>
    /// <para>
    /// MCA が結婚させるのは同じ村の住民どうしだけだが、村はここでは調べない（探す範囲は、渡す村人で決める）。
    /// 村の未婚の人の割合などの、村の側の条件も調べない。
    /// </para>
    /// <para>
    /// 家系図にいない村人は、未婚で親族もいないものとする。家系図を読めなかったときは、正しく判定できない
    /// （<see cref="VillagerInfoGenerator.IsFamilyTreeReadFailed"/> を呼び出し側で確かめる）。
    /// </para>
    /// </remarks>
    public sealed class MarriageCandidateFinder
    {
        /// <summary>
        /// 古い版の親族の判定で、親子をたどる回数の上限（MCA の <c>getAllRelatives(9)</c>。1回目は本人を調べるので、着くのは 8 回先まで）
        /// </summary>
        private const int MaxRelativeSteps = 8;

        /// <summary>
        /// 家系図
        /// </summary>
        private readonly FamilyTree _familyTree;

        /// <summary>
        /// 共通の先祖がいるかで親族を判定するか（false なら、親子をたどって着くかで判定する）
        /// </summary>
        private readonly bool _usesAncestors;

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="familyTree">家系図</param>
        /// <param name="modVersion">MCA のバージョン（分からないときは null。古い版と同じに判定する）</param>
        public MarriageCandidateFinder(FamilyTree familyTree, McaModVersion? modVersion)
        {
            _familyTree = familyTree;
            _usesAncestors = modVersion >= McaModVersion.AncestorBasedRelatives;
        }

        /// <summary>
        /// 相手によらない、村人が結婚できない理由を返す（年齢と、結婚の状態）。
        /// </summary>
        /// <param name="villager">村人</param>
        /// <returns>結婚できない理由（無ければ <see cref="MarriageObstacle.None"/>）</returns>
        public MarriageObstacle GetObstacle(MCAVillagerInfo villager)
        {
            if (villager.Age != CommonDefine.AgeState.Adult)
            {
                return MarriageObstacle.NotAdult;
            }

            return _familyTree.Find(villager.UUID)?.RelationshipState switch
            {
                McaRelationshipState.MarriedToVillager or McaRelationshipState.MarriedToPlayer => MarriageObstacle.Married,
                McaRelationshipState.Engaged => MarriageObstacle.Engaged,
                McaRelationshipState.Promised => MarriageObstacle.Promised,
                _ => MarriageObstacle.None,
            };
        }

        /// <summary>
        /// 結婚できる相手を探す。
        /// </summary>
        /// <param name="villager">村人</param>
        /// <param name="others">相手を探す村人（本人がいてもよい）</param>
        /// <returns>結婚できる相手（渡した順。本人が結婚できないときは空）</returns>
        public IReadOnlyList<MCAVillagerInfo> Find(MCAVillagerInfo villager, IEnumerable<MCAVillagerInfo> others)
        {
            if (GetObstacle(villager) != MarriageObstacle.None)
            {
                return Array.Empty<MCAVillagerInfo>();
            }

            return GetObstacles(villager, others)
                .Where(pair => pair.Obstacle == MarriageObstacle.None)
                .Select(pair => pair.Villager)
                .ToList();
        }

        /// <summary>
        /// 相手ごとに、村人と結婚できない理由を返す（村人本人の年齢・結婚の状態は含まない。<see cref="GetObstacle"/> で調べる）。
        /// </summary>
        /// <param name="villager">村人</param>
        /// <param name="others">相手の村人（本人がいてもよい。本人は親族とする）</param>
        /// <returns>相手と、結婚できない理由（渡した順）</returns>
        public IEnumerable<(MCAVillagerInfo Villager, MarriageObstacle Obstacle)> GetObstacles(MCAVillagerInfo villager, IEnumerable<MCAVillagerInfo> others)
        {
            // 村人の側の先祖・親族は、相手が何人いても1回だけ求める
            string uuid = FamilyTreeMember.NormalizeUuid(villager.UUID);
            HashSet<string> relatives = _usesAncestors ? GetAncestors(uuid) : GetRelatives(uuid);
            foreach (MCAVillagerInfo other in others)
            {
                MarriageObstacle obstacle = GetObstacle(other);
                if (obstacle == MarriageObstacle.None)
                {
                    string otherUuid = FamilyTreeMember.NormalizeUuid(other.UUID);
                    obstacle = !IsMutuallyAttracted(villager, other) ? MarriageObstacle.NotAttracted
                        : (_usesAncestors ? relatives.Overlaps(GetAncestors(otherUuid)) : relatives.Contains(otherUuid)) ? MarriageObstacle.Relative
                        : MarriageObstacle.None;
                }

                yield return (other, obstacle);
            }
        }

        /// <summary>
        /// 互いの性別が好みに合うか（MCA の <c>VillagerLike.canBeAttractedTo</c>）
        /// </summary>
        private bool IsMutuallyAttracted(MCAVillagerInfo a, MCAVillagerInfo b)
        {
            int genderA = GetGender(a);
            int genderB = GetGender(b);
            return IsAttractedTo(a, genderA, genderB) && IsAttractedTo(b, genderB, genderA);
        }

        /// <summary>
        /// 村人が相手の性別を好むか（MCA の <c>VillagerLike.getAttractedGenderSet</c>）
        /// </summary>
        /// <remarks>
        /// 中性の相手は、どの村人も好む。特性が重なるときは、両性愛・同性愛・無性愛の順に先のものを使う。
        /// 中性の村人（特性なし）が好むのは、女性と中性（MCA の <c>Gender.opposite</c> が、女性以外の反対を女性とするため）。
        /// </remarks>
        private static bool IsAttractedTo(MCAVillagerInfo villager, int gender, int otherGender)
        {
            if ((otherGender == FamilyTreeMember.GenderNeutral) || villager.HasTrait(CommonDefine.BisexualTraitId))
            {
                return true;
            }

            if (villager.HasTrait(CommonDefine.HomosexualTraitId))
            {
                return otherGender == gender;
            }

            if (villager.HasTrait(CommonDefine.AsexualTraitId))
            {
                return false;
            }

            return otherGender == ((gender == CommonDefine.GenderFemale) ? CommonDefine.GenderMale : CommonDefine.GenderFemale);
        }

        /// <summary>
        /// MCA の性別の値を返す。<see cref="MCAVillagerInfo.Gender"/> は中性を男女のどちらかにしているので、中性かは家系図で調べる。
        /// </summary>
        private int GetGender(MCAVillagerInfo villager)
        {
            if (_familyTree.Find(villager.UUID)?.Gender == FamilyTreeMember.GenderNeutral)
            {
                return FamilyTreeMember.GenderNeutral;
            }

            return (villager.Gender == "male") ? CommonDefine.GenderMale : CommonDefine.GenderFemale;
        }

        /// <summary>
        /// 本人とすべての先祖の UUID を返す（7.6.28-beta.1 以降の判定。MCA の <c>gatherAncestors</c>）。
        /// </summary>
        /// <remarks>
        /// 家系図にいない親も、UUID が分かれば含める（MCA と同じ）。
        /// </remarks>
        private HashSet<string> GetAncestors(string uuid)
        {
            return Traverse(uuid, int.MaxValue, member => [member.FatherUuid, member.MotherUuid]);
        }

        /// <summary>
        /// 本人と、親子を <see cref="MaxRelativeSteps"/> 回までたどって着く人の UUID を返す（7.6.28-beta.1 より前の判定。MCA の <c>getAllRelatives</c>）。
        /// </summary>
        /// <remarks>
        /// 血のつながりが無くても、子どもをもうけた相手とその親族（子どもからたどれる人）も含む（MCA と同じ）。
        /// 先祖の判定と違い、家系図にいない人は、UUID が分かっても含めない（MCA と同じ。本人だけは、いなくても含める）。
        /// </remarks>
        private HashSet<string> GetRelatives(string uuid)
        {
            HashSet<string> relatives = Traverse(uuid, MaxRelativeSteps, member => [member.FatherUuid, member.MotherUuid, .. member.ChildUuids]);
            relatives.RemoveWhere(relative => (relative != uuid) && (_familyTree.Find(relative) == null));
            return relatives;
        }

        /// <summary>
        /// 家系図を、近い人から順にたどる。
        /// </summary>
        /// <param name="uuid">本人の UUID</param>
        /// <param name="maxSteps">たどる回数の上限</param>
        /// <param name="getNext">次にたどる人の UUID（いなければ空文字でもよい）</param>
        /// <returns>本人と、着いた人の UUID（家系図にいない人も含む）</returns>
        private HashSet<string> Traverse(string uuid, int maxSteps, Func<FamilyTreeMember, IEnumerable<string>> getNext)
        {
            HashSet<string> found = new HashSet<string> { uuid };
            List<string> current = [uuid];
            for (int step = 0; (step < maxSteps) && (current.Count > 0); step++)
            {
                current = current
                    .Select(_familyTree.Find)
                    .OfType<FamilyTreeMember>()
                    .SelectMany(getNext)
                    .Where(next => (next.Length > 0) && found.Add(next))
                    .ToList();
            }

            return found;
        }
    }
}
