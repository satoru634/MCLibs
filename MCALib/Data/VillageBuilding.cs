using MCToolsCommonLib.BaseData;

namespace MCALib.Data
{
    /// <summary>
    /// 村の建物1件（<c>mca_villages.dat</c> の <c>buildings</c> の要素）
    /// </summary>
    /// <param name="Type">種類（<c>house</c> など。記録が無ければ <see cref="VillageInfo.DefaultBuildingType"/>）</param>
    /// <param name="Min">範囲の最小側の角（<c>pos0*</c>）</param>
    /// <param name="Max">範囲の最大側の角（<c>pos1*</c>。この座標のブロックも範囲に含む）</param>
    public sealed record VillageBuilding(string Type, Point3D Min, Point3D Max);
}
