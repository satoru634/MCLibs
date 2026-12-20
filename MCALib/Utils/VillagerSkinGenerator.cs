using System.IO;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using OpenCvSharp.WpfExtensions;
using MCToolsCommonLib.Common;
using MCToolsCommonLib.Util;
using MCALib.Data;
using MCALib.Resources;
using MCToolsCommonLib.Utils;

namespace MCALib.Utils
{
    /// <summary>
    /// MCAの村人のスキンを生成するためのクラス
    /// </summary>
    /// <remarks>
    /// <para>
    /// スキンの組み立ては、MCA Reborn の jar のバージョンに合った方式（<see cref="ISkinComposer"/>）に任せる（<see cref="CreateComposer"/>）。
    /// 7.6.28-beta.1 より前（バージョンが分からないときも含む）は <see cref="LegacySkinComposer"/>。
    /// それ以降の jar の方式（髪の層・目の色の塗り分け）はまだ無いため、<see cref="CanGenerateSkin"/> が false になり、
    /// スキンの生成（<see cref="GenerateSkin"/>・<see cref="OutputSkin"/>）は <see cref="NotSupportedException"/> になる。
    /// 顔のサムネイル（<see cref="GenerateFaceThumb"/>）は、村人の一覧を出せるよう透明な画像を返す。
    /// </para>
    /// </remarks>
    public class VillagerSkinGenerator : IDisposable
    {
        /// <summary>
        /// アルビノの村人のカラーマップの参照位置に掛ける倍率（色を薄くする。<see cref="LegacySkinComposer.AlbinismColormapFactor"/> と同じ）
        /// </summary>
        public const float AlbinismColormapFactor = LegacySkinComposer.AlbinismColormapFactor;

        /// <summary>
        /// テクスチャとカラーマップ
        /// </summary>
        private readonly SkinTextureSource _textures;

        /// <summary>
        /// スキンの組み立て方式（jar のバージョンに合う方式が無ければ null）
        /// </summary>
        private readonly ISkinComposer? _composer;

        /// <summary>
        /// 破棄済みフラグ
        /// </summary>
        private bool _disposed = false;

        /// <summary>
        /// テクスチャを持たないインスタンスを作る（ファイル名の生成などに使う。組み立て方式は <see cref="LegacySkinComposer"/>）。
        /// </summary>
        public VillagerSkinGenerator()
        {
            _textures = new SkinTextureSource();
            ModVersion = null;
            _composer = CreateComposer(ModVersion, _textures);
        }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="gameDirectory">ゲームディレクトリのパス</param>
        /// <exception cref="FileNotFoundException">mods フォルダに MCA Reborn の jar が無いとき</exception>
        public VillagerSkinGenerator(string gameDirectory)
        {
            ModCollector modCollector = new ModCollector(Path.Combine(gameDirectory, "mods"), "ja-jp");

            // MCA Rebornがない場合は例外を投げる
            string mcaModPath = modCollector.GetModPath("mca");
            if (mcaModPath == "")
            {
                throw new FileNotFoundException(MCAStrings.Get("Error_McaNotFound"));
            }

            JarLoader jarLoader = new JarLoader(mcaModPath, "ja-jp");

            ResourcePackInfo resourcePack = new ResourcePackInfo(Path.Combine(gameDirectory, "resourcepacks"));
            resourcePack.GetList();

            _textures = new SkinTextureSource(gameDirectory, jarLoader, resourcePack);
            ModVersion = McaModVersion.TryParse(jarLoader.GetModVersion(), out McaModVersion? version) ? version : null;
            _composer = CreateComposer(ModVersion, _textures);
        }

        /// <summary>
        /// MCA Reborn の jar のバージョン（mods.toml の version。分からないときは null）
        /// </summary>
        public McaModVersion? ModVersion { get; }

        /// <summary>
        /// スキンを生成できるか（jar のバージョンに合う組み立て方式があるか）
        /// </summary>
        public bool CanGenerateSkin => _composer != null;

        /// <summary>
        /// jar のバージョンに合うスキンの組み立て方式を作る。
        /// </summary>
        /// <param name="version">MCA Reborn の jar のバージョン（分からないときは null）</param>
        /// <param name="textures">テクスチャとカラーマップ</param>
        /// <returns>組み立て方式。合う方式がまだ無い（<see cref="McaModVersion.LayeredSkin"/> 以降の）ときは null</returns>
        public static ISkinComposer? CreateComposer(McaModVersion? version, SkinTextureSource textures)
        {
            // 7.6.28-beta.1 以降の方式（LayeredSkinComposer）は、後の段階で作る
            if (UsesLayeredSkin(version))
            {
                return null;
            }

            return new LegacySkinComposer(textures);
        }

        /// <summary>
        /// jar が、顔と髪の新しい構成（髪の層、性別の無い顔のテクスチャ）の版か調べる。
        /// </summary>
        /// <param name="version">MCA Reborn の jar のバージョン（分からないときは null）</param>
        /// <returns><see cref="McaModVersion.LayeredSkin"/> 以降なら true。分からないときは false（古い jar と同じに扱う）</returns>
        public static bool UsesLayeredSkin(McaModVersion? version)
        {
            return (version != null) && (version >= McaModVersion.LayeredSkin);
        }

        /// <summary>
        /// Disposeメソッド
        /// </summary>
        /// <remarks>
        /// このクラス自体はアンマネージドリソースを直接持たない（画像は OpenCvSharp の <see cref="Mat"/> が自分のファイナライザーでも解放する）ため、ファイナライザーは持たない。
        /// ファイナライザーから Dispose(false) でフィールドに触れると、コンストラクターが途中で例外になったインスタンス
        /// （MCA の jar が無いときなど。<see cref="_textures"/> が未設定）が GC で回収されたときに、NullReferenceException でプロセスが終了する
        /// （<see cref="VillagerInfoGenerator"/> と同じ）。
        /// </remarks>
        /// <param name="disposing">Dispose() から呼ばれた場合は true</param>
        protected virtual void Dispose(bool disposing)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (disposing)
            {
                _textures.Dispose();
            }
        }

        /// <summary>
        /// Disposeメソッド
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// スキンを生成して指定されたパスに書き出す。
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <param name="outputBasePath">出力先パス</param>
        /// <param name="uuidOnly">ファイル名をUUIDのみにするかのフラグ</param>
        /// <exception cref="NotSupportedException">jar のバージョンに合う組み立て方式が無いとき（<see cref="CanGenerateSkin"/> が false）</exception>
        public void OutputSkin(in MCAVillagerInfo data, string outputBasePath, bool uuidOnly = true)
        {
            // スキン生成
            Mat<Vec4b> img = GenerateSkin(data);

            // 画像書き出し
            string skinPath = Path.Combine(outputBasePath, GenerateSkinFileName(data, uuidOnly));
            Cv2.ImWrite(skinPath, img);

            img.Dispose();
            return;
        }

        /// <summary>
        /// スキンパス生成
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <param name="uuidOnly">ファイル名をUUIDのみにするかのフラグ</param>
        /// <returns>スキンパス</returns>
        public string GenerateSkinFileName(in MCAVillagerInfo data, bool uuidOnly = true)
        {
            string skinFileName = uuidOnly ? $"{data.UUID}.png" :
                $"region_{data.RegionPos.X}_{data.RegionPos.Z}_{data.UUID}.png";
            return skinFileName;
        }

        /// <summary>
        /// サムネイル(顔)の生成
        /// </summary>
        /// <remarks>
        /// スキンを生成できない（<see cref="CanGenerateSkin"/> が false）ときは、例外にせず透明な画像を返す（村人の一覧は出せるようにする）。
        /// </remarks>
        /// <param name="data">村人データ</param>
        /// <param name="size">サムネイルのサイズ</param>
        /// <returns>サムネイル</returns>
        public BitmapSource GenerateFaceThumb(in MCAVillagerInfo data, int size = 32)
        {
            BitmapSource thumb;
            using (ResourcesTracker tracker = new ResourcesTracker())
            {
                if (_composer == null)
                {
                    Mat transparent = tracker.T(new Mat(size, size, MatType.CV_8UC4, Scalar.All(0)));
                    return BitmapSourceConverter.ToBitmapSource(transparent);
                }

                Mat<Vec4b> img = tracker.T(_composer.ComposeSkin(data));
                Mat<Vec4b> outImg = tracker.T(new Mat<Vec4b>(img.Clone(CommonDefine.SkinFrontPositions["head"])));
                ImageProcessing.ImageOverlay(tracker.T(new Mat<Vec4b>(img.Clone(CommonDefine.SkinFrontPositions["head_armor"]))), ref outImg);
                thumb = BitmapSourceConverter.ToBitmapSource(tracker.T(new Mat<Vec4b>(outImg.Resize(new OpenCvSharp.Size(size, size), interpolation: InterpolationFlags.Nearest))));
            }

            return thumb;
        }

        /// <summary>
        /// スキン生成
        /// </summary>
        /// <param name="data">村人データ</param>
        /// <returns>スキン（呼び出し側で破棄する）</returns>
        /// <exception cref="NotSupportedException">jar のバージョンに合う組み立て方式が無いとき（<see cref="CanGenerateSkin"/> が false）</exception>
        public Mat<Vec4b> GenerateSkin(in MCAVillagerInfo data)
        {
            ThrowIfCannotGenerateSkin();
            return _composer!.ComposeSkin(data);
        }

        /// <summary>
        /// スキンを生成できないとき（<see cref="CanGenerateSkin"/> が false）、<see cref="NotSupportedException"/> を投げる。
        /// </summary>
        /// <exception cref="NotSupportedException">jar のバージョンに合う組み立て方式が無いとき</exception>
        internal void ThrowIfCannotGenerateSkin()
        {
            if (_composer == null)
            {
                throw new NotSupportedException(MCAStrings.Format("Error_SkinNotSupported", ModVersion?.Text ?? ""));
            }

            return;
        }
    }
}
