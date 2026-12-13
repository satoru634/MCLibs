using fNbt;
using MCToolsCommonLib.Common;

namespace MCALib.Data
{
    /// <summary>
    /// MCA 村人の髪の層（B・C 形式の HairBack・HairBase・HairBangs・HairFront・HairExtra）
    /// </summary>
    /// <remarks>
    /// 値はテクスチャのリソース ID（例: <c>mca:skins/layered_hair/base/1.png</c>）。空文字はその層が無いことを表す。
    /// 7.7.x の髪型の移行を通っていない村人は、層がすべて空で <see cref="VillagerAppearance.Hair"/> に値が入っている。
    /// </remarks>
    public class VillagerHairLayers
    {
        /// <summary>
        /// 後ろ髪（HairBack）
        /// </summary>
        public string Back { get; set; }

        /// <summary>
        /// 土台（HairBase）
        /// </summary>
        public string Base { get; set; }

        /// <summary>
        /// 前髪（HairBangs）
        /// </summary>
        public string Bangs { get; set; }

        /// <summary>
        /// 前面（HairFront）
        /// </summary>
        public string Front { get; set; }

        /// <summary>
        /// 追加（HairExtra）
        /// </summary>
        public string Extra { get; set; }

        /// <summary>
        /// デフォルトコンストラクタ（層はすべて空）
        /// </summary>
        public VillagerHairLayers()
        {
            Back = "";
            Base = "";
            Bangs = "";
            Front = "";
            Extra = "";
        }

        /// <summary>
        /// コピーコンストラクタ
        /// </summary>
        /// <param name="layers">コピー元</param>
        public VillagerHairLayers(VillagerHairLayers layers)
        {
            Back = layers.Back;
            Base = layers.Base;
            Bangs = layers.Bangs;
            Front = layers.Front;
            Extra = layers.Extra;
        }

        /// <summary>
        /// C 形式の村人の NBT から髪の層を読む。キーが無い層は空にする。
        /// </summary>
        /// <param name="data">C 形式の村人の NBT</param>
        public VillagerHairLayers(NbtCompound data)
        {
            Back = NbtValueReader.GetString(data, "HairBack");
            Base = NbtValueReader.GetString(data, "HairBase");
            Bangs = NbtValueReader.GetString(data, "HairBangs");
            Front = NbtValueReader.GetString(data, "HairFront");
            Extra = NbtValueReader.GetString(data, "HairExtra");
        }

        /// <summary>
        /// 値のある層が1つでもあるかを返す。
        /// </summary>
        /// <returns>どれかの層に値があれば true</returns>
        public bool HasAny()
        {
            return GetLayersInDrawOrder().Count > 0;
        }

        /// <summary>
        /// 値のある層を、重ねる順番（back → base → bangs → front → extra）で返す。
        /// </summary>
        /// <returns>テクスチャのリソース ID の一覧</returns>
        public List<string> GetLayersInDrawOrder()
        {
            return new[] { Back, Base, Bangs, Front, Extra }.Where(layer => !string.IsNullOrEmpty(layer)).ToList();
        }
    }
}
