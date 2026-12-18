using MCModelRenderer.MCModels;
using OpenCvSharp;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HelixToolkit.SharpDX.Core;
using HelixToolkit.SharpDX.Core.Cameras;
using HelixToolkit.SharpDX.Core.Render;
using HelixToolkit.Wpf.SharpDX;

namespace MCModelRenderer.Utils
{
    /// <summary>
    /// ブロックのモデルを、画面に出さずに描画して画像にするクラス（アイテムのアイコンを作るため）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Viewport3DX"/> はウィンドウに置かないと描画の準備ができず、<c>RenderBitmap</c> が null を返す。
    /// そこで、ウィンドウを使わない HelixToolkit の描画部品（<see cref="ViewportCore"/> と <see cref="DefaultRenderHost"/>）で、
    /// 画面の外のテクスチャに描画する。モデルの組み立てとライトは <see cref="ModelRender"/> と同じで、カメラは平行投影。
    /// </para>
    /// <para>
    /// 描画結果のアルファは常に不透明になるため、背景を黒と白にして2回描画し、その差からアルファと元の色を求める（<see cref="CombineAlpha"/>）。
    /// </para>
    /// <para>
    /// 描画の部品は WPF の要素なので、インスタンスを作ったスレッド（STA スレッド）から使うこと。Direct3D 11 が使える環境が必要。
    /// </para>
    /// </remarks>
    public sealed class OffscreenModelRender : IDisposable
    {
        /// <summary>
        /// 画面の外で描画する部品（ウィンドウを持たない）
        /// </summary>
        private readonly ViewportCore _viewport;

        /// <summary>
        /// モデルを 3D の要素に組み立てる部品（描画の効果（シェーダーなど）を管理する部品も、これが作ったものを使う）
        /// </summary>
        private readonly ModelRender _render;

        /// <summary>
        /// 破棄したかどうか
        /// </summary>
        private bool _disposed;

        /// <summary>
        /// 描画する画像の大きさ（幅・高さ、ピクセル）
        /// </summary>
        public int Size { get; }

        /// <summary>
        /// 指定した大きさの正方形の画像に描画する部品を作る。
        /// </summary>
        /// <param name="size">画像の幅・高さ（ピクセル）。16 以上</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> が 16 未満</exception>
        public OffscreenModelRender(int size)
        {
            // テクスチャの倍率は 2 の累乗を 16 で割った値なので、16 未満では倍率が 0 になる
            ArgumentOutOfRangeException.ThrowIfLessThan(size, 16);

            Size = size;
            _render = new ModelRender(false);
            _render.Resize(size, size);
            _viewport = new ViewportCore(new DefaultRenderHost())
            {
                EffectsManager = _render.EffectsManager,
                CameraCore = new OrthographicCameraCore
                {
                    Position = new SharpDX.Vector3(0, 0, 10),
                    LookDirection = new SharpDX.Vector3(0, 0, -1),
                    UpDirection = new SharpDX.Vector3(0, 1, 0),
                    Width = ModelRender.OrthographicWidth,
                },
                ShowCoordinateSystem = false,
                ShowViewCube = false,
            };
            _viewport.StartD3D(size, size);
        }

        /// <summary>
        /// モデルを描画し、背景が透明な画像（BGRA）を返す。
        /// </summary>
        /// <remarks>
        /// 向きと大きさは、モデルの <c>display.gui</c>（無ければブロックの既定の向き）に従う。
        /// アイテムのモデル（<c>elements</c> が無い）はテクスチャを1面に貼って描画するが、アイコンにはテクスチャをそのまま使う方がよい。
        /// </remarks>
        /// <param name="model">描画するモデル（テクスチャを読み込み済みのもの）</param>
        /// <returns>描画した画像（<see cref="Size"/> × <see cref="Size"/>。呼び出し側で破棄する）</returns>
        public Mat<Vec4b> Render(BlockModel model)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            _render.SetModel(model);
            _viewport.Items.Clear(true);
            foreach (Element3D light in ModelRender.CreateLights())
            {
                _viewport.Items.AddChildNode(light.SceneNode);
            }

            foreach (Element3D element in _render.Generate3DModel())
            {
                _viewport.Items.AddChildNode(element.SceneNode);
            }

            using Mat<Vec4b> onBlack = RenderOn(new SharpDX.Color4(0, 0, 0, 1));
            using Mat<Vec4b> onWhite = RenderOn(new SharpDX.Color4(1, 1, 1, 1));
            Mat<Vec4b> result = CombineAlpha(onBlack, onWhite);

            // 次のモデルを描画するまで、GPU のテクスチャを持ち続けないようにする
            _viewport.Items.Clear(true);
            return result;
        }

        /// <summary>
        /// 黒の背景と白の背景に描画した2枚の画像から、背景が透明な画像を作る。
        /// </summary>
        /// <remarks>
        /// 背景が黒のときの色を B、白のときの色を W とすると、元の色 C・アルファ a（0〜1）との関係は
        /// B = C × a、W = C × a + (1 - a) になる。よって a = 1 - (W - B)、C = B ÷ a（3つの色の差の平均から a を求める）。
        /// 入力のアルファ（4つ目の値）は使わない。
        /// </remarks>
        /// <param name="onBlack">背景を黒にして描画した画像</param>
        /// <param name="onWhite">背景を白にして描画した画像（<paramref name="onBlack"/> と同じ大きさ）</param>
        /// <returns>背景が透明な画像（BGRA。呼び出し側で破棄する）</returns>
        /// <exception cref="ArgumentException">2枚の大きさが違う</exception>
        public static Mat<Vec4b> CombineAlpha(Mat<Vec4b> onBlack, Mat<Vec4b> onWhite)
        {
            if ((onBlack.Width != onWhite.Width) || (onBlack.Height != onWhite.Height))
            {
                throw new ArgumentException("黒と白の背景の画像の大きさが違います。", nameof(onWhite));
            }

            var result = new Mat<Vec4b>(onBlack.Height, onBlack.Width);
            var black = onBlack.GetIndexer();
            var white = onWhite.GetIndexer();
            var output = result.GetIndexer();
            for (int y = 0; y < onBlack.Height; y++)
            {
                for (int x = 0; x < onBlack.Width; x++)
                {
                    Vec4b b = black[y, x];
                    Vec4b w = white[y, x];
                    int diff = ((w.Item0 - b.Item0) + (w.Item1 - b.Item1) + (w.Item2 - b.Item2)) / 3;
                    int alpha = Math.Clamp(255 - diff, 0, 255);
                    output[y, x] = alpha == 0
                        ? new Vec4b(0, 0, 0, 0)
                        : new Vec4b(Unpremultiply(b.Item0, alpha), Unpremultiply(b.Item1, alpha), Unpremultiply(b.Item2, alpha), (byte)alpha);
                }
            }

            return result;
        }

        /// <summary>
        /// 背景が黒のときの色（元の色 × アルファ）を、元の色に戻す。
        /// </summary>
        private static byte Unpremultiply(byte value, int alpha) => (byte)Math.Min(255, (value * 255 + alpha / 2) / alpha);

        /// <summary>
        /// 背景の色を変えて描画し、画像（BGRA）を返す。
        /// </summary>
        /// <param name="background">背景の色</param>
        /// <returns>描画した画像（アルファは使わない）</returns>
        private Mat<Vec4b> RenderOn(SharpDX.Color4 background)
        {
            _viewport.BackgroundColor = background;
            _viewport.Render();
            using MemoryStream stream = IViewportExtensions.RenderToBitmapStream(_viewport);
            stream.Position = 0;
            BitmapSource frame = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            if (frame.Format != PixelFormats.Bgr32 && frame.Format != PixelFormats.Bgra32)
            {
                frame = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            }

            var image = new Mat<Vec4b>(frame.PixelHeight, frame.PixelWidth);
            int stride = frame.PixelWidth * 4;
            frame.CopyPixels(System.Windows.Int32Rect.Empty, image.Data, stride * frame.PixelHeight, stride);
            return image;
        }

        /// <summary>
        /// 描画の部品（GPU の資源）を破棄する。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _viewport.Items.Clear(true);
            _viewport.EndD3D();
            _render.EffectsManager.Dispose();
        }
    }
}
