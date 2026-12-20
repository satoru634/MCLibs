using MCALib.Data;
using OpenCvSharp;

namespace MCALib.Utils
{
    /// <summary>
    /// 村人のスキン（64x64）を組み立てる方式。
    /// </summary>
    /// <remarks>
    /// 組み立て方は MCA Reborn の jar のバージョンで変わる（7.6.28-beta.1 から顔と髪の構成が変わった）ため、方式ごとに実装を分ける。
    /// どの方式も、村人の見た目（<see cref="MCAVillagerInfo.Appearance"/>。読み込み時に新しい形式（C 形式）の値にそろえてある）を入力にする。
    /// 方式は <see cref="VillagerSkinGenerator.CreateComposer"/> で、jar のバージョンから選ぶ。
    /// </remarks>
    public interface ISkinComposer
    {
        /// <summary>
        /// スキンを組み立てる。
        /// </summary>
        /// <param name="data">村人情報（見た目・性別・特性を使う）</param>
        /// <returns>スキン（BGRA。呼び出し側で破棄する）</returns>
        Mat<Vec4b> ComposeSkin(in MCAVillagerInfo data);
    }
}
