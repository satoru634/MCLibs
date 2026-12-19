using MCModelRenderer.MCModels;
using OpenCvSharp;
using HelixToolkit.SharpDX.Core;
using HelixToolkit.SharpDX.Core.Cameras;
using HelixToolkit.SharpDX.Core.Model.Scene;
using HelixToolkit.SharpDX.Core.Render;
using HelixToolkit.SharpDX.Core.Utilities;
using HelixToolkit.Wpf.SharpDX;
using SharpDX.Direct3D11;
using SharpDX.DXGI;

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
    /// 別のスレッドで作った別のインスタンスと同時に使わないよう、作成・描画・破棄はプロセス全体で1つずつ行う（HelixToolkit が内部で共有している状態が壊れるため）。
    /// </para>
    /// <para>
    /// 破棄し忘れてもプロセスが終われるよう、HelixToolkit の render host のスレッドはバックグラウンドにする（<see cref="MakeHostThreadBackground"/>）。
    /// </para>
    /// <para>
    /// インスタンスは作り直さず、1つを使い回すこと。HelixToolkit（2.27.0）では、2回以上描画した描画の部品を破棄しても
    /// Direct3D のデバイスの参照が1つ残り、GPU のドライバーのスレッド（NVIDIA で約 50 本）がインスタンスごとに残る。
    /// 1つのインスタンスで何回描画しても、スレッドやメモリは増えない。
    /// </para>
    /// </remarks>
    public sealed class OffscreenModelRender : IDisposable
    {
        /// <summary>
        /// 画面の外で描画する部品（ウィンドウを持たない）
        /// </summary>
        private readonly ViewportCore _viewport;

        /// <summary>
        /// 画面の外のテクスチャに描画する部品（<see cref="_viewport"/> は破棄しないので、ここで持って破棄する）
        /// </summary>
        private readonly DefaultRenderHost _renderHost;

        /// <summary>
        /// モデルを 3D の要素に組み立てる部品（描画の効果（シェーダーなど）を管理する部品も、これが作ったものを使う）
        /// </summary>
        private readonly ModelRender _render;

        /// <summary>
        /// 描画の部品の作成・描画・破棄を、プロセス全体で1つずつ行うためのオブジェクト。
        /// HelixToolkit の部品を複数のスレッドで同時に使うと、内部で共有している状態が壊れ、描画が失敗したり何も描かれなかったりする
        /// </summary>
        private static readonly object s_renderLock = new object();

        /// <summary>
        /// 破棄したかどうか
        /// </summary>
        private bool _disposed;

        /// <summary>
        /// まだ1つもモデルを描画していないか（最初のモデルは、描画を1回多くする）
        /// </summary>
        private bool _isFirstRender = true;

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
            lock (s_renderLock)
            {
                Size = size;
                var render = new ModelRender(false);
                render.Resize(size, size);

                // 準備（StartD3D など）が例外になったら、作った部品を破棄してから投げ直す（GPU の資源とスレッドを残さない）
                DefaultRenderHost? renderHost = null;
                ViewportCore? viewport = null;
                try
                {
                    renderHost = new DefaultRenderHost();
                    viewport = new ViewportCore(renderHost)
                    {
                        EffectsManager = render.EffectsManager,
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
                    viewport.StartD3D(size, size);
                    MakeHostThreadBackground(renderHost);
                }
                catch
                {
                    viewport?.Dispose();
                    renderHost?.Dispose();
                    render.EffectsManager.Dispose();
                    throw;
                }

                _render = render;
                _renderHost = renderHost;
                _viewport = viewport;
            }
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
            lock (s_renderLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _render.SetModel(model);

                // ライトとモデルの要素は描画のたびに作るので、描画が終わったら（失敗しても）外して破棄する。
                // Items.Clear は外す（Detach）だけで破棄しないため、GPU の資源（頂点・テクスチャ）は Dispose で放す
                var nodes = new List<SceneNode>();
                try
                {
                    nodes.AddRange(ModelRender.CreateLights().Select(light => light.SceneNode));
                    nodes.AddRange(_render.Generate3DModel().Select(element => element.SceneNode));
                    foreach (SceneNode node in nodes)
                    {
                        _viewport.Items.AddChildNode(node);
                    }

                    // 最初のモデルの最初の描画では、ライトが反映されず暗い絵になる（空の描画を先にしても同じ）。一度描画してから読み出す
                    if (_isFirstRender)
                    {
                        _viewport.Render();
                        _isFirstRender = false;
                    }

                    using Mat<Vec4b> onBlack = RenderOn(new SharpDX.Color4(0, 0, 0, 1));
                    using Mat<Vec4b> onWhite = RenderOn(new SharpDX.Color4(1, 1, 1, 1));
                    return CombineAlpha(onBlack, onWhite);
                }
                finally
                {
                    _viewport.Items.Clear(true);
                    foreach (SceneNode node in nodes)
                    {
                        node.Dispose();
                    }
                }
            }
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
        /// render host が準備（StartD3D）のときに作る処理用のスレッドを、バックグラウンドのスレッドにする。
        /// </summary>
        /// <remarks>
        /// HelixToolkit 2.27.0 の <see cref="DefaultRenderHost"/> は、並列処理を使わない設定でも処理用のスレッド（AsyncActionThread）を作り、
        /// それがフォアグラウンドのスレッドなので、破棄するまでプロセスが終われない（アプリを閉じても終わらない）。
        /// 使い回すインスタンスを破棄し忘れてもアプリを終えられるよう、バックグラウンドにする。
        /// 非公開のフィールド（parallelThread・jobThread）を使うため、HelixToolkit の版が変わって見つからないときは何もしない。
        /// </remarks>
        /// <param name="renderHost">準備した render host</param>
        /// <returns>バックグラウンドにできたら true</returns>
        internal static bool MakeHostThreadBackground(DefaultRenderHost renderHost)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            object? parallelThread = typeof(DefaultRenderHost).GetField("parallelThread", flags)?.GetValue(renderHost);
            if (parallelThread?.GetType().GetField("jobThread", flags)?.GetValue(parallelThread) is not Thread thread)
            {
                return false;
            }

            thread.IsBackground = true;
            return true;
        }

        /// <summary>
        /// 背景の色を変えて描画し、画像（BGRA）を返す。
        /// </summary>
        /// <remarks>
        /// 描画先のテクスチャ（バックバッファ）を、CPU で読めるテクスチャに写して読み出す。
        /// HelixToolkit の <c>IViewportExtensions.RenderToBitmapStream</c> は、呼んだ描画の部品を破棄しても
        /// Direct3D のデバイスが解放されず、部品1つにつき数十本のスレッドが残るため使わない。
        /// </remarks>
        /// <param name="background">背景の色</param>
        /// <returns>描画した画像（アルファは使わない）</returns>
        private Mat<Vec4b> RenderOn(SharpDX.Color4 background)
        {
            _viewport.BackgroundColor = background;
            _viewport.Render();

            var backBuffer = (Texture2D)_renderHost.RenderBuffer.BackBuffer.Resource;
            DeviceContext context = _renderHost.Device.ImmediateContext;
            ScreenCapture.CaptureTexture(context, backBuffer, out Texture2D staging);
            using (staging)
            {
                Texture2DDescription description = staging.Description;
                var image = new Mat<Vec4b>(description.Height, description.Width);
                SharpDX.DataBox box = context.MapSubresource(staging, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
                try
                {
                    int rowBytes = description.Width * 4;
                    for (int y = 0; y < description.Height; y++)
                    {
                        SharpDX.Utilities.CopyMemory(image.Data + (y * rowBytes), box.DataPointer + (y * box.RowPitch), rowBytes);
                    }
                }
                finally
                {
                    context.UnmapSubresource(staging, 0);
                }

                switch (description.Format)
                {
                    case Format.B8G8R8A8_UNorm:
                    case Format.B8G8R8A8_UNorm_SRgb:
                        return image;

                    case Format.R8G8B8A8_UNorm:
                    case Format.R8G8B8A8_UNorm_SRgb:
                        Cv2.CvtColor(image, image, ColorConversionCodes.RGBA2BGRA);
                        return image;

                    default:
                        image.Dispose();
                        throw new NotSupportedException($"描画先の形式 {description.Format} は読み出せません。");
                }
            }
        }

        /// <summary>
        /// 描画の部品（GPU の資源）を破棄する。
        /// </summary>
        public void Dispose()
        {
            lock (s_renderLock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _viewport.Items.Clear(true);
                _viewport.EndD3D();
                _viewport.Dispose();

                // ViewportCore は描画の部品（スレッドなどを持つ）を破棄しないので、ここで破棄する
                _renderHost.Dispose();
                _render.EffectsManager.Dispose();
            }
        }
    }
}
