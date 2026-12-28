using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MCALib.Data
{
    /// <summary>
    /// MCA用共通定義クラス
    /// </summary>
    public class CommonDefine
    {
        /// <summary>
        /// 衛兵として数える職業 ID（村の衛兵数・衛兵率の集計に使う）
        /// </summary>
        /// <remarks>
        /// 職業の表示名は表示言語で変わるため、集計には職業 ID を使う。表示名は <see cref="Resources.MCAStrings.GetProfessionName"/> で取得する。
        /// </remarks>
        public static readonly IReadOnlySet<string> GuardProfessionIds = new HashSet<string> { "mca:guard", "mca:archer" };

        /// <summary>
        /// 村の人口に数えない職業 ID（無法者）
        /// </summary>
        public static readonly IReadOnlySet<string> NonResidentProfessionIds = new HashSet<string> { "mca:outlaw" };

        /// <summary>
        /// MCA の男性の村人のエンティティ ID
        /// </summary>
        public const string MaleVillagerEntityId = "mca:male_villager";

        /// <summary>
        /// MCA の女性の村人のエンティティ ID
        /// </summary>
        public const string FemaleVillagerEntityId = "mca:female_villager";

        /// <summary>
        /// MCA の性別の値（Gender）：男性。0 は未設定、3 は中性
        /// </summary>
        public const int GenderMale = 1;

        /// <summary>
        /// MCA の性別の値（Gender）：女性
        /// </summary>
        public const int GenderFemale = 2;

        /// <summary>
        /// 特性の ID：アルビノ（C 形式。A・B 形式の ALBINISM）
        /// </summary>
        public const string AlbinismTraitId = "mca:albinism";

        /// <summary>
        /// 特性の ID：オッドアイ（C 形式。A・B 形式の HETEROCHROMIA）
        /// </summary>
        public const string HeterochromiaTraitId = "mca:heterochromia";

        /// <summary>
        /// 特性の ID：虹色の髪（C 形式。A・B 形式の RAINBOW）
        /// </summary>
        public const string RainbowTraitId = "mca:rainbow";

        /// <summary>
        /// 特性の ID：虹色の目（C 形式。7.6.28-beta.1 以降の特性）
        /// </summary>
        public const string RainbowEyesTraitId = "mca:rainbow_eyes";

        /// <summary>
        /// 特性の ID：両性愛（C 形式。A・B 形式の BISEXUAL）
        /// </summary>
        public const string BisexualTraitId = "mca:bisexual";

        /// <summary>
        /// 特性の ID：同性愛（C 形式。A・B 形式の HOMOSEXUAL）
        /// </summary>
        public const string HomosexualTraitId = "mca:homosexual";

        /// <summary>
        /// 特性の ID：無性愛（C 形式。A・B 形式の ASEXUAL）
        /// </summary>
        public const string AsexualTraitId = "mca:asexual";

        /// <summary>
        /// 性格の ID の既定値（未設定）
        /// </summary>
        public const string UnassignedPersonalityId = "mca:unassigned";

        /// <summary>
        /// 住んでいる村の ID の既定値（どの村にも属していない）
        /// </summary>
        public const int NoVillageId = -1;

        /// <summary>
        /// エンティティの種類定義
        /// </summary>
        public enum EntityType
        {
            MCAVillager = 0,
            OtherEntity = 1
        }

        /// <summary>
        /// 年齢状態定義
        /// </summary>
        public enum AgeState
        {
            Baby = 1,
            Toddler = 2,
            Child = 3,
            Teen = 4,
            Adult = 5
        }

        /// <summary>
        /// スキンの各部位の位置定義
        /// </summary>
        public static readonly Dictionary<string, OpenCvSharp.Rect> SkinFrontPositions = new Dictionary<string, OpenCvSharp.Rect>
        {
            {"head", new OpenCvSharp.Rect(8, 8, 8, 8)},
            {"head_armor", new OpenCvSharp.Rect(40, 8, 8, 8)},
            {"body", new OpenCvSharp.Rect(20, 20, 8, 12)},
            {"body_armor", new OpenCvSharp.Rect(20, 36, 8, 12)},
            {"right_arm", new OpenCvSharp.Rect(48, 32, 4, 12)},
            {"right_arm_armor", new OpenCvSharp.Rect(48, 48, 4, 12)},
            {"left_arm", new OpenCvSharp.Rect(36, 52, 4, 12)},
            {"left_arm_armor", new OpenCvSharp.Rect(52, 52, 4, 12)},
            {"right_leg", new OpenCvSharp.Rect(4, 20, 4, 12)},
            {"right_leg_armor", new OpenCvSharp.Rect(4, 36, 4, 12)},
            {"left_leg", new OpenCvSharp.Rect(20, 52, 4, 12)},
            {"left_leg_armor", new OpenCvSharp.Rect(4, 52, 4, 12)},
        };

        /// <summary>
        /// MCA村人のインベントリサイズ定義
        /// </summary>
        public static readonly int MaxInventorySize = 27;

        /// <summary>
        /// MCA村人の顔のパーツ数定義
        /// </summary>
        public static readonly int MCAFaceCount = 22;
    }
}
