using System.IO;
using MCToolsCommonLib.Common;
using MCToolsCommonLib.Util;
using MCToolsCommonLib.Utils;
using OpenCvSharp;

namespace MCALib.Utils
{
    /// <summary>
    /// スキンの組み立てに使うテクスチャ（MCA Reborn の jar・リソースパック・Immersive Library）とカラーマップを引く。
    /// </summary>
    /// <remarks>
    /// <para>
    /// テクスチャは「名前空間:パス」で指定し、名前空間で取得元を切り替える（<see cref="GetTexture"/>）。
    /// どの組み立て方式（<see cref="ISkinComposer"/>）からも使う。
    /// </para>
    /// <para>
    /// jar とリソースパックの一覧は、作った側（<see cref="VillagerSkinGenerator"/>）から受け取る。破棄するのは、ここで読み込んだカラーマップだけ。
    /// </para>
    /// </remarks>
    public sealed class SkinTextureSource : IDisposable
    {
        /// <summary>
        /// 肌のカラーマップの jar の中のパス
        /// </summary>
        public const string SkinColormapPath = "assets/mca/textures/colormap/villager_skin.png";

        /// <summary>
        /// 髪のカラーマップの jar の中のパス
        /// </summary>
        public const string HairColormapPath = "assets/mca/textures/colormap/villager_hair.png";

        /// <summary>
        /// ゲームディレクトリのパス（Immersive Library のテクスチャを探す）
        /// </summary>
        private readonly string _gameDirectory;

        /// <summary>
        /// MCA Reborn の jar
        /// </summary>
        private readonly JarLoader _jarLoader;

        /// <summary>
        /// リソースパックの一覧
        /// </summary>
        private readonly ResourcePackInfo _resourcePack;

        /// <summary>
        /// 破棄済みか
        /// </summary>
        private bool _disposed;

        /// <summary>
        /// 肌のカラーマップ（横が Hemoglobin、縦が Melanin）
        /// </summary>
        public Mat<Vec4b> SkinColormap { get; }

        /// <summary>
        /// 髪のカラーマップ（横が Pheomelanin、縦が Eumelanin）
        /// </summary>
        public Mat<Vec4b> HairColormap { get; }

        /// <summary>
        /// テクスチャを持たないインスタンスを作る（ゲームディレクトリを指定しない <see cref="VillagerSkinGenerator"/> 用）。
        /// </summary>
        public SkinTextureSource()
        {
            _gameDirectory = "";
            _jarLoader = new JarLoader();
            _resourcePack = new ResourcePackInfo("");
            SkinColormap = new Mat<Vec4b>();
            HairColormap = new Mat<Vec4b>();
        }

        /// <summary>
        /// コンストラクタ。カラーマップを jar から読み込む。
        /// </summary>
        /// <param name="gameDirectory">ゲームディレクトリのパス</param>
        /// <param name="jarLoader">MCA Reborn の jar</param>
        /// <param name="resourcePack">リソースパックの一覧（一覧を取得済みのもの）</param>
        public SkinTextureSource(string gameDirectory, JarLoader jarLoader, ResourcePackInfo resourcePack)
        {
            _gameDirectory = gameDirectory;
            _jarLoader = jarLoader;
            _resourcePack = resourcePack;
            SkinColormap = _jarLoader.LoadImage(SkinColormapPath);
            HairColormap = _jarLoader.LoadImage(HairColormapPath);
        }

        /// <summary>
        /// テクスチャを取得する。
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item><c>mca</c>: リソースパックにあればリソースパック、無ければ jar の <c>assets/mca/&lt;パス&gt;</c>。</item>
        /// <item><c>immersive_library</c>: <c>&lt;ゲームディレクトリ&gt;/immersive_library/&lt;パス&gt;.png</c>（Immersive Library からダウンロードされた服・髪）。</item>
        /// <item>その他: リソースパック。</item>
        /// </list>
        /// </remarks>
        /// <param name="tracker">取得した画像を破棄するリソーストラッカー</param>
        /// <param name="id">テクスチャ（例: mca:skins/hair/female/1.png）</param>
        /// <returns>画像（<paramref name="tracker"/> が破棄する）</returns>
        public Mat<Vec4b> GetTexture(in ResourcesTracker tracker, string id)
        {
            string nameSpace = id.Split(':')[0];
            string path = id.Replace(":", "/");
            Mat<Vec4b> img;

            // 名前空間で処理を分岐
            switch (nameSpace)
            {
                // mcaの場合
                case "mca":
                    if (_resourcePack.ExistsResource(nameSpace, path))
                    {
                        // リソースパックから取得
                        img = _resourcePack.GetTextureData(tracker, path, nameSpace);
                    }
                    else
                    {
                        // JARローダーから画像を取得
                        img = tracker.T(_jarLoader.LoadImage($"assets/{path}"));
                    }

                    break;

                // immersive_libraryの場合は、ゲームディレクトリ配下のimmersive_libraryから画像を取得
                case "immersive_library":
                    path = path.Replace("/", "\\");
                    img = tracker.T(new Mat<Vec4b>(Cv2.ImRead(Path.Combine(_gameDirectory, path + ".png"), ImreadModes.Unchanged)));
                    break;

                // その他の名前空間の場合は、リソースパックから画像を取得
                default:
                    img = _resourcePack.GetTextureData(tracker, path, nameSpace);
                    break;
            }

            return img;
        }

        /// <summary>
        /// カラーマップを破棄する。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            SkinColormap.Dispose();
            HairColormap.Dispose();
            return;
        }
    }
}
