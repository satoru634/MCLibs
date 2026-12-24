using CsvHelper;
using CsvHelper.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MCALib.Data
{
    /// <summary>
    /// VillageInfoクラスのCSVマッピングを定義するクラス
    /// </summary>
    /// <remarks>
    /// 既存の列（0〜12）は変えず、新しい列は末尾に足す。
    /// 利用側が持つデータの列（<see cref="CsvExtraColumn{T}"/>）は、決まった列（<see cref="ColumnCount"/> 列）の後ろに足す。
    /// </remarks>
    public class VillageInfoMap : ClassMap<VillageInfo>
    {
        /// <summary>
        /// 決まった列の数（追加の列は、この番号から並ぶ）
        /// </summary>
        public const int ColumnCount = 20;

        /// <summary>
        /// コンストラクタ（総好感度の列はプレイヤーなし＝0 になる）
        /// </summary>
        public VillageInfoMap() : this("")
        {
        }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="playerUUID">総好感度の列に出力するプレイヤーのUUID</param>
        /// <param name="extraColumns">決まった列の後ろに足す列（null なら足さない）</param>
        public VillageInfoMap(string playerUUID, IEnumerable<CsvExtraColumn<VillageInfo>>? extraColumns = null)
        {
            Map(m => m.VillageName).Index(0).Name("village_name");
            Map(m => m.LeftTop.X).Index(1).Name("left_top_x");
            Map(m => m.LeftTop.Y).Index(2).Name("left_top_y");
            Map(m => m.LeftTop.Z).Index(3).Name("left_top_z");
            Map(m => m.RightBottom.X).Index(4).Name("right_bottom_x");
            Map(m => m.RightBottom.Y).Index(5).Name("right_bottom_y");
            Map(m => m.RightBottom.Z).Index(6).Name("right_bottom_z");
            Map(m => m.Center.X).Index(7).Name("center_x");
            Map(m => m.Center.Y).Index(8).Name("center_y");
            Map(m => m.Center.Z).Index(9).Name("center_z");
            Map(m => m.Population).Index(10).Name("population");
            Map(m => m.Guards).Index(11).Name("guards");
            Map(m => m.GuardRate).Index(12).Name("guard_rate");
            Map(m => m.VillageId).Index(13).Name("village_id");
            Map(m => m.ResidentCount).Index(14).Name("resident_count");
            Map(m => m.Beds).Index(15).Name("beds");
            Map().Index(16).Name("buildings").Convert((ConvertToStringArgs<object> args) => ((VillageInfo)args.Value).GetTotalBuildings().ToString());
            Map().Index(17).Name("reputation").Convert((ConvertToStringArgs<object> args) => ((VillageInfo)args.Value).GetReputation(playerUUID).ToString());
            Map(m => m.HasRange).Index(18).Name("has_range");
            Map().Index(19).Name("total_hearts").Convert((ConvertToStringArgs<object> args) => ((VillageInfo)args.Value).GetTotalHearts(playerUUID).ToString());

            // 利用側が持つデータの列は、決まった列の後ろに渡した順で足す
            int index = ColumnCount;
            foreach (CsvExtraColumn<VillageInfo> column in extraColumns ?? [])
            {
                Func<VillageInfo, string?> getValue = column.GetValue;
                Map().Index(index).Name(column.Name).Convert((ConvertToStringArgs<object> args) => getValue((VillageInfo)args.Value) ?? "");
                index++;
            }
        }
    }
}
