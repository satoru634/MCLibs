using MCALib.Data;
using MCToolsCommonLib.Common;
using MCToolsCommonLib.Util;
using OpenCvSharp;

namespace MCALib.Utils
{
    /// <summary>
    /// 7.6.28-beta.1 より前の MCA Reborn の jar（作者の環境の 7.6.12 など）の組み立て方でスキンを作る。
    /// </summary>
    /// <remarks>
    /// 素体 → 目 → 髪 → 服の順に重ねる。
    /// <list type="bullet">
    /// <item>素体: <c>mca:skins/skin/&lt;性別&gt;/&lt;0〜4&gt;.png</c>（遺伝子 Skin × 5）に、肌のカラーマップの色（横 Hemoglobin、縦 Melanin）を掛ける。</item>
    /// <item>目: <c>mca:skins/face/normal/&lt;性別&gt;/&lt;0〜21&gt;[_hetero].png</c>（遺伝子 Face × 22。オッドアイなら _hetero）。</item>
    /// <item>髪: <see cref="VillagerAppearance.Hair"/> の1枚に髪の色を掛ける。染めていれば <see cref="VillagerAppearance.HairColor"/>（ARGB を BGRA に戻す）、
    /// そうでなければ髪のカラーマップの色（横 Pheomelanin、縦 Eumelanin）。Hair が空なら描かない（髪の層は描かない）。</item>
    /// <item>服: <see cref="VillagerAppearance.Clothes"/>（空なら描かない）。</item>
    /// </list>
    /// アルビノの村人は、カラーマップの参照位置を <see cref="AlbinismColormapFactor"/> 倍にして色を薄くする。
    /// </remarks>
    public sealed class LegacySkinComposer : ISkinComposer
    {
        /// <summary>
        /// アルビノの村人のカラーマップの参照位置に掛ける倍率（色を薄くする）
        /// </summary>
        public const float AlbinismColormapFactor = 0.1F;

        /// <summary>
        /// テクスチャとカラーマップ
        /// </summary>
        private readonly SkinTextureSource _textures;

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="textures">テクスチャとカラーマップ（破棄は呼び出し側で行う）</param>
        public LegacySkinComposer(SkinTextureSource textures)
        {
            _textures = textures;
        }

        /// <inheritdoc/>
        public Mat<Vec4b> ComposeSkin(in MCAVillagerInfo data)
        {
            Mat<Vec4b> img;
            using (ResourcesTracker tracker = new ResourcesTracker())
            {
                img = new Mat<Vec4b>(GetBaseSkin(tracker, data));
                OverlayEye(tracker, data, ref img);
                OverlayHair(tracker, data, ref img);
                OverlayClothing(tracker, data, ref img);
            }

            return img;
        }

        /// <summary>
        /// カラーマップの参照位置に掛ける倍率を取得する（アルビノなら色を薄くする）。
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <returns>倍率</returns>
        private static float GetColormapFactor(in MCAVillagerInfo data)
        {
            return data.IsAlbino ? AlbinismColormapFactor : 1.0F;
        }

        /// <summary>
        /// 素体画像取得
        /// </summary>
        /// <param name="tracker">リソーストラッカー</param>
        /// <param name="geneSkin">遺伝子 Skin の値</param>
        /// <param name="gender">性別</param>
        /// <returns>素体画像</returns>
        private Mat<Vec4b> GetOriginalSkin(in ResourcesTracker tracker, float geneSkin, string gender)
        {
            int skinID = (int)Math.Min(4.0F, Math.Max(0.0F, geneSkin * 5));
            return _textures.GetTexture(tracker, $"mca:skins/skin/{gender}/{skinID}.png");
        }

        /// <summary>
        /// 髪の色取得
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <returns>髪の色（BGRA）</returns>
        private Vec4b GetHairColor(in MCAVillagerInfo data)
        {
            VillagerAppearance appearance = data.Appearance;
            Vec4b color;
            if (appearance.IsHairDyed)
            {
                // 染めている場合は HairColor（ARGB）の色を使う
                int hairColor = appearance.HairColor;
                color = new Vec4b((byte)(hairColor & 0xFF), (byte)((hairColor >> 8) & 0xFF), (byte)((hairColor >> 16) & 0xFF), 255);
            }
            else
            {
                Mat<Vec4b> colormap = _textures.HairColormap;
                float factor = GetColormapFactor(data);
                int x = (int)CommonLib.ClampFloor<float>(appearance.GetGene(VillagerAppearance.GenePheomelanin) * factor, (float)(colormap.Width - 1));
                int y = (int)CommonLib.ClampFloor<float>(appearance.GetGene(VillagerAppearance.GeneEumelanin) * factor, (float)(colormap.Height - 1));
                color = colormap.GetIndexer()[y, x];
            }

            return color;
        }

        /// <summary>
        /// 素体取得
        /// </summary>
        /// <param name="tracker">リソーストラッカー</param>
        /// <param name="data">村人データ</param>
        /// <returns>素体画像</returns>
        private Mat<Vec4b> GetBaseSkin(in ResourcesTracker tracker, in MCAVillagerInfo data)
        {
            VillagerAppearance appearance = data.Appearance;
            Mat<Vec4b> colormap = _textures.SkinColormap;
            float factor = GetColormapFactor(data);
            Mat<Vec4b> img = GetOriginalSkin(tracker, appearance.GetGene(VillagerAppearance.GeneSkin), data.Gender);
            int x = (int)CommonLib.ClampFloor<float>(appearance.GetGene(VillagerAppearance.GeneHemoglobin) * factor, (float)(colormap.Width - 1));
            int y = (int)CommonLib.ClampFloor<float>(appearance.GetGene(VillagerAppearance.GeneMelanin) * factor, (float)(colormap.Height - 1));
            Vec4b color = colormap.GetIndexer()[y, x];
            ImageProcessing.ImageMultiply(color, ref img);
            return img;
        }

        /// <summary>
        /// 目のレンダリング
        /// </summary>
        /// <param name="tracker">リソーストラッカー</param>
        /// <param name="data">村人データ</param>
        /// <param name="img">レンダリング元の画像</param>
        private void OverlayEye(in ResourcesTracker tracker, in MCAVillagerInfo data, ref Mat<Vec4b> img)
        {
            int index = (int)Math.Min((float)(CommonDefine.MCAFaceCount - 1), Math.Max(0.0F, data.Appearance.GetGene(VillagerAppearance.GeneFace) * (float)CommonDefine.MCAFaceCount));
            string hetero = data.IsHeterochromia ? "_hetero" : "";
            Mat<Vec4b> eyeImg = _textures.GetTexture(tracker, $"mca:skins/face/normal/{data.Gender}/{index}{hetero}.png");
            ImageProcessing.ImageOverlay(eyeImg, ref img);
            return;
        }

        /// <summary>
        /// 髪のレンダリング
        /// </summary>
        /// <remarks>
        /// <see cref="VillagerAppearance.Hair"/> の1枚だけを描く。髪の層（<see cref="VillagerAppearance.HairLayers"/>）は描かないため、
        /// 7.7.x で髪型の移行を通った村人（Hair が空）は髪が描かれない。
        /// </remarks>
        /// <param name="tracker">リソーストラッカー</param>
        /// <param name="data">村人データ</param>
        /// <param name="img">レンダリング元の画像</param>
        private void OverlayHair(in ResourcesTracker tracker, in MCAVillagerInfo data, ref Mat<Vec4b> img)
        {
            if (string.IsNullOrEmpty(data.Appearance.Hair))
            {
                return;
            }

            Mat<Vec4b> hairImg = _textures.GetTexture(tracker, data.Appearance.Hair);
            ImageProcessing.ImageMultiply(GetHairColor(data), ref hairImg);
            ImageProcessing.ImageOverlay(hairImg, ref img);
            return;
        }

        /// <summary>
        /// 服のレンダリング
        /// </summary>
        /// <param name="tracker">リソーストラッカー</param>
        /// <param name="data">村人データ</param>
        /// <param name="img">レンダリング元の画像</param>
        private void OverlayClothing(in ResourcesTracker tracker, in MCAVillagerInfo data, ref Mat<Vec4b> img)
        {
            if (string.IsNullOrEmpty(data.Appearance.Clothes))
            {
                return;
            }

            ImageProcessing.ImageOverlay(_textures.GetTexture(tracker, data.Appearance.Clothes), ref img);
            return;
        }
    }
}
