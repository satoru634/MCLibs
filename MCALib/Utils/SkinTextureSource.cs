using System.IO;
using System.Text.Json;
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
        /// 顔の一覧の jar の中のパスの書式（{0} は顔の種類。7.6.28-beta.1 以降の jar にある）
        /// </summary>
        public const string FaceListPathFormat = "assets/mca/eyes/{0}.json";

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
        /// MCA Reborn の jar を持っているか（テクスチャを持たないインスタンスでは false）
        /// </summary>
        private readonly bool _hasJar;

        /// <summary>
        /// テクスチャを持たないインスタンスを作る（ゲームディレクトリを指定しない <see cref="VillagerSkinGenerator"/> 用）。
        /// </summary>
        public SkinTextureSource()
        {
            _gameDirectory = "";
            _jarLoader = new JarLoader();
            _resourcePack = new ResourcePackInfo("");
            _hasJar = false;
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
            _hasJar = true;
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
        /// テクスチャがあるか調べる（<see cref="GetTexture"/> と同じ場所を見る）。
        /// </summary>
        /// <param name="id">テクスチャ（例: mca:skins/hair/female/1.png）</param>
        /// <returns>あれば true</returns>
        public bool Exists(string id)
        {
            string nameSpace = id.Split(':')[0];
            string path = id.Replace(":", "/");
            return nameSpace switch
            {
                "mca" => _resourcePack.ExistsResource(nameSpace, path) || (_hasJar && _jarLoader.Exists($"assets/{path}")),
                "immersive_library" => File.Exists(Path.Combine(_gameDirectory, path.Replace("/", "\\") + ".png")),
                _ => _resourcePack.ExistsResource(nameSpace, path),
            };
        }

        /// <summary>
        /// テクスチャがあれば取得する。
        /// </summary>
        /// <param name="tracker">取得した画像を破棄するリソーストラッカー</param>
        /// <param name="id">テクスチャ（例: mca:skins/hair/female/1.png）</param>
        /// <returns>画像（<paramref name="tracker"/> が破棄する）。無いときや読めないときは null</returns>
        public Mat<Vec4b>? TryGetTexture(in ResourcesTracker tracker, string id)
        {
            if (!Exists(id))
            {
                return null;
            }

            Mat<Vec4b> img = GetTexture(tracker, id);
            return img.Empty() ? null : img;
        }

        /// <summary>
        /// 顔の一覧（jar の <c>assets/mca/eyes/&lt;種類&gt;.json</c> の textures）を読む。
        /// </summary>
        /// <remarks>
        /// MCA と同じく、ファイルは <c>{"textures": [...]}</c> の形か、テクスチャの配列そのもの。文字列でない要素は飛ばす。
        /// リソースパックの一覧は見ない。
        /// </remarks>
        /// <param name="variant">顔の種類（normal）</param>
        /// <returns>テクスチャのリソース ID（ファイルの順）。jar に無いときや読めないときは空</returns>
        public List<string> ReadFaceTextures(string variant)
        {
            List<string> textures = new List<string>();
            string path = string.Format(FaceListPathFormat, variant);
            if (!_hasJar || !_jarLoader.Exists(path))
            {
                return textures;
            }

            JsonElement root;
            try
            {
                root = _jarLoader.JsonLoad<JsonElement>(path);
            }
            catch (JsonException)
            {
                return textures;
            }

            JsonElement array = root;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (!root.TryGetProperty("textures", out array))
                {
                    return textures;
                }
            }

            if (array.ValueKind != JsonValueKind.Array)
            {
                return textures;
            }

            foreach (JsonElement element in array.EnumerateArray())
            {
                if (element.ValueKind == JsonValueKind.String)
                {
                    textures.Add(element.GetString() ?? "");
                }
            }

            return textures;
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
