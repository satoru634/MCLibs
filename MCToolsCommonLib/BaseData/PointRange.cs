using MCToolsCommonLib.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MCToolsCommonLib.BaseData
{
    /// <summary>
    /// 2D座標と範囲を表すクラス
    /// </summary>
    public class PointRange
    {
        /// <summary>
        /// 2D座標を表すPointXZオブジェクト
        /// </summary>
        public PointXZ Point { get; set; }

        /// <summary>
        /// 範囲を表す整数値
        /// </summary>
        public int Range { get; set; }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="x">X座標</param>
        /// <param name="z">Z座標</param>
        /// <param name="range">範囲</param>
        public PointRange(int x = 0, int z = 0, int range = int.MaxValue)
        {
            Point = new PointXZ(x, z);
            Range = range;
        }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="point">2D座標</param>
        /// <param name="range">範囲</param>
        public PointRange(PointXZ point, int range = int.MaxValue)
        {
            Point = point;
            Range = range;
        }

        /// <summary>
        /// コピーコンストラクタ
        /// </summary>
        /// <param name="pointRange">2D座標と範囲</param>
        public PointRange(PointRange pointRange)
        {
            Point = new PointXZ(pointRange.Point);
            Range = pointRange.Range;
        }

        /// <summary>
        /// 当たり判定(矩形)
        /// </summary>
        /// <param name="target">対象の2D座標と範囲</param>
        /// <returns>当たり判定の結果</returns>
        public bool IsCollisionWithRect(PointRange target)
        {
            PointXZ baseLT = new PointXZ(Point);
            PointXZ baseRB = new PointXZ(Point);
            baseLT.ShiftAll(-Range);
            baseRB.ShiftAll(Range);

            PointXZ targetLT = new PointXZ(target.Point);
            PointXZ targetRB = new PointXZ(target.Point);
            targetLT.ShiftAll(-target.Range);
            targetRB.ShiftAll(target.Range);
            return baseLT.X <= targetRB.X && targetLT.X <= baseRB.X && baseLT.Z <= targetRB.Z && targetLT.Z <= baseRB.Z;
        }

        /// <summary>
        /// 当たり判定(矩形)
        /// </summary>
        /// <param name="targetLT">左上の3D座標</param>
        /// <param name="targetRB">右下の3D座標</param>
        /// <returns>当たり判定の結果</returns>
        public bool IsCollisionWithRect(Point3D targetLT, Point3D targetRB)
        {
            PointXZ baseLT = new PointXZ(Point);
            PointXZ baseRB = new PointXZ(Point);
            baseLT.ShiftAll(-Range);
            baseRB.ShiftAll(Range);
            return baseLT.X <= targetRB.X && targetLT.X <= baseRB.X && baseLT.Z <= targetRB.Z && targetLT.Z <= baseRB.Z;
        }

        /// <summary>
        /// 当たり判定(円形)
        /// </summary>
        /// <param name="target">対象の2D座標と範囲</param>
        /// <returns>当たり判定の結果</returns>
        public bool IsCollisionWithCircle(PointRange target)
        {
            double dist = CommonLib.CalcDistance2D(Point, target.Point);
            return dist <= Range;
        }

        /// <summary>
        /// 当たり判定(円形)
        /// </summary>
        /// <remarks>
        /// 中心 Point・半径 Range の円と、2 点を対角とする矩形（XZ 平面、Y は無視）が重なっているかを判定する。
        /// 円の中心を矩形内にクランプした点（矩形上で円の中心に最も近い点）と中心との距離が半径以下なら重なっている。
        /// 円の中心が矩形の内側にある場合は距離 0 となり、常に重なっていると判定される。
        /// </remarks>
        /// <param name="targetLT">左上の3D座標</param>
        /// <param name="targetRB">右下の3D座標</param>
        /// <returns>当たり判定の結果</returns>
        public bool IsCollisionWithCircle(Point3D targetLT, Point3D targetRB)
        {
            // 2 点の大小関係が逆でも判定できるよう、最小値・最大値を求めてからクランプする
            int nearestX = Math.Clamp(Point.X, Math.Min(targetLT.X, targetRB.X), Math.Max(targetLT.X, targetRB.X));
            int nearestZ = Math.Clamp(Point.Z, Math.Min(targetLT.Z, targetRB.Z), Math.Max(targetLT.Z, targetRB.Z));
            double dist = CommonLib.CalcDistance2D(Point, new Point3D(nearestX, 0, nearestZ));
            return dist <= Range;
        }

        /// <summary>
        /// 座標を文字列として表現する
        /// </summary>
        /// <returns>文字列</returns>
        public override string ToString()
        {
            return $"X: {Point.X}, Z:{Point.Z}, Range:{Range}";
        }
    }
}
