using System.Reflection;
using System.Text.Json;
using MCLibsTests.Helpers;
using MCModelRenderer.MCModels;
using MCModelRenderer.Utils;
using OpenCvSharp;

namespace MCLibsTests.MCModelRenderer.Utils
{
    /// <summary>
    /// OffscreenModelRender のテスト
    /// </summary>
    /// <remarks>
    /// 描画のテストは STA スレッドで動かし、Direct3D 11 が使える環境（GPU）が必要。
    /// </remarks>
    public class OffscreenModelRenderTests
    {
        /// <summary>
        /// 上下の面が赤、側面が青の立方体のモデルを作る（to の Y を変えると高さを変えられる）。
        /// </summary>
        /// <param name="height">高さ（16 で立方体、8 でハーフブロック）</param>
        private static BlockModel CreateCubeModel(int height = 16)
        {
            var model = new BlockModel("block", "test:cube");
            model.AddElements(JsonSerializer.Deserialize<List<object>>($$"""
                [{ "from": [0, 0, 0], "to": [16, {{height}}, 16], "faces": {
                  "up": { "uv": [0, 0, 16, 16], "texture": "#top" },
                  "down": { "uv": [0, 0, 16, 16], "texture": "#top" },
                  "north": { "uv": [0, 0, 16, 16], "texture": "#side" },
                  "south": { "uv": [0, 0, 16, 16], "texture": "#side" },
                  "east": { "uv": [0, 0, 16, 16], "texture": "#side" },
                  "west": { "uv": [0, 0, 16, 16], "texture": "#side" } } }]
                """)!);
            model.AddTextures(new Dictionary<string, string> { ["top"] = "test:block/top", ["side"] = "test:block/side" });

            var red = new Mat<Vec4b>(16, 16);
            red.SetTo(new Scalar(0, 0, 255, 255));
            model.AddTexureImages("top", red);
            var blue = new Mat<Vec4b>(16, 16);
            blue.SetTo(new Scalar(255, 0, 0, 255));
            model.AddTexureImages("side", blue);
            return model;
        }

        /// <summary>
        /// 1画素だけの画像を作る（BGRA）。
        /// </summary>
        private static Mat<Vec4b> Pixel(byte blue, byte green, byte red, byte alpha = 255)
        {
            var image = new Mat<Vec4b>(1, 1);
            image.GetIndexer()[0, 0] = new Vec4b(blue, green, red, alpha);
            return image;
        }

        private static bool IsRed(Vec4b pixel) => (pixel.Item3 == 255) && (pixel.Item2 > pixel.Item0);

        private static bool IsBlue(Vec4b pixel) => (pixel.Item3 == 255) && (pixel.Item0 > pixel.Item2);

        // ── コンストラクタ ────────────────────────────────────────────────────

        [Theory]
        [InlineData(0)]
        [InlineData(15)]
        public void Constructor_SizeLessThan16_ThrowsArgumentOutOfRangeException(int size)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new OffscreenModelRender(size));
        }

        [Fact]
        public void Constructor_StartD3DFails_ThrowsAndAnotherInstanceCanRender()
        {
            // Direct3D 11 のテクスチャの上限（16384）を超える大きさでは、準備（StartD3D）が失敗する。
            // 作った部品を破棄してから例外を投げ直し、その後に作った部品は普通に描画できる
            StaThread.Run(() =>
            {
                Assert.Throws<SharpDX.SharpDXException>(() => new OffscreenModelRender(20000));

                using var model = CreateCubeModel();
                using var render = new OffscreenModelRender(64);
                using Mat<Vec4b> image = render.Render(model);
                Assert.Equal(255, image.GetIndexer()[32, 32].Item3);
            });
        }

        // ── Render ────────────────────────────────────────────────────────────

        [Fact]
        public void Render_Cube_DrawsWithTransparentBackground()
        {
            StaThread.Run(() =>
            {
                using var model = CreateCubeModel();
                using var render = new OffscreenModelRender(64);

                using Mat<Vec4b> image = render.Render(model);

                Assert.Equal(64, image.Width);
                Assert.Equal(64, image.Height);
                var pixels = image.GetIndexer();
                // 四隅は背景（透明）、中央はブロック（不透明）
                Assert.Equal(0, pixels[0, 0].Item3);
                Assert.Equal(0, pixels[0, 63].Item3);
                Assert.Equal(0, pixels[63, 0].Item3);
                Assert.Equal(0, pixels[63, 63].Item3);
                Assert.Equal(255, pixels[32, 32].Item3);
            });
        }

        [Fact]
        public void Render_Cube_DrawsTopFaceAboveAndSideFacesBelow()
        {
            // 既定の向き（X 30°・Y 135°）では、上の面が上側に、2つの側面が左下と右下に見える
            StaThread.Run(() =>
            {
                using var model = CreateCubeModel();
                using var render = new OffscreenModelRender(64);

                using Mat<Vec4b> image = render.Render(model);

                var pixels = image.GetIndexer();
                Assert.True(IsRed(pixels[12, 32]), $"上の面: {pixels[12, 32]}");
                Assert.True(IsBlue(pixels[40, 16]), $"左の側面: {pixels[40, 16]}");
                Assert.True(IsBlue(pixels[40, 48]), $"右の側面: {pixels[40, 48]}");
            });
        }

        [Fact]
        public void Constructor_MakesRenderHostThreadBackground()
        {
            // HelixToolkit の render host の処理用のスレッドはフォアグラウンドで、破棄し忘れるとプロセスが終われないため、
            // バックグラウンドにしてある（非公開のフィールドなので、HelixToolkit の版を上げて見つからなくなったら、このテストで分かる）
            StaThread.Run(() =>
            {
                using var render = new OffscreenModelRender(16);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                object? renderHost = typeof(OffscreenModelRender).GetField("_renderHost", flags)?.GetValue(render);
                object? parallelThread = renderHost?.GetType().GetField("parallelThread", flags)?.GetValue(renderHost);
                var thread = parallelThread?.GetType().GetField("jobThread", flags)?.GetValue(parallelThread) as Thread;

                Assert.NotNull(thread);
                Assert.True(thread.IsBackground);
            });
        }

        [Fact]
        public void Render_FirstAndSecondTime_ReturnsSameImage()
        {
            // 最初の描画だけライトが反映されず暗くなることがないよう、1回目と2回目の絵が同じになる
            StaThread.Run(() =>
            {
                using var model = CreateCubeModel();
                using var render = new OffscreenModelRender(64);

                using Mat<Vec4b> first = render.Render(model);
                using Mat<Vec4b> second = render.Render(model);

                using var diff = new Mat();
                Cv2.Absdiff(first, second, diff);
                Assert.Equal(0, Cv2.CountNonZero(diff.Reshape(1)));
            });
        }

        [Fact]
        public void Render_Size32_ReturnsImageOfThatSize()
        {
            StaThread.Run(() =>
            {
                using var model = CreateCubeModel();
                using var render = new OffscreenModelRender(32);

                using Mat<Vec4b> image = render.Render(model);

                Assert.Equal(32, image.Width);
                Assert.Equal(32, image.Height);
                Assert.Equal(255, image.GetIndexer()[16, 16].Item3);
            });
        }

        [Fact]
        public void Render_AnotherModel_DoesNotKeepPreviousModel()
        {
            // 同じ部品で続けて描画しても、前のモデルが残らない（ハーフブロックの上は空く）
            StaThread.Run(() =>
            {
                using var cube = CreateCubeModel();
                using var slab = CreateCubeModel(height: 8);
                using var render = new OffscreenModelRender(64);
                using Mat<Vec4b> cubeImage = render.Render(cube);

                using Mat<Vec4b> slabImage = render.Render(slab);

                Assert.True(IsRed(cubeImage.GetIndexer()[6, 32]));
                Assert.Equal(0, slabImage.GetIndexer()[6, 32].Item3);
                Assert.Equal(255, slabImage.GetIndexer()[40, 32].Item3);
            });
        }

        [Fact]
        public void Render_AfterDispose_ThrowsObjectDisposedException()
        {
            StaThread.Run(() =>
            {
                using var model = CreateCubeModel();
                var render = new OffscreenModelRender(64);
                render.Dispose();

                Assert.Throws<ObjectDisposedException>(() => render.Render(model));
            });
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        [Fact]
        public void Dispose_Twice_DoesNotThrow()
        {
            StaThread.Run(() =>
            {
                var render = new OffscreenModelRender(64);

                render.Dispose();
                render.Dispose();
            });
        }

        // ── CombineAlpha ──────────────────────────────────────────────────────

        [Fact]
        public void CombineAlpha_SameColorOnBothBackgrounds_IsOpaqueWithThatColor()
        {
            using var onBlack = Pixel(10, 20, 30);
            using var onWhite = Pixel(10, 20, 30);

            using var result = OffscreenModelRender.CombineAlpha(onBlack, onWhite);

            Assert.Equal(new Vec4b(10, 20, 30, 255), result.GetIndexer()[0, 0]);
        }

        [Fact]
        public void CombineAlpha_BackgroundOnly_IsTransparent()
        {
            using var onBlack = Pixel(0, 0, 0);
            using var onWhite = Pixel(255, 255, 255);

            using var result = OffscreenModelRender.CombineAlpha(onBlack, onWhite);

            Assert.Equal(new Vec4b(0, 0, 0, 0), result.GetIndexer()[0, 0]);
        }

        [Fact]
        public void CombineAlpha_HalfTransparent_RestoresAlphaAndColor()
        {
            // 元の色 (255, 0, 0)・アルファ 51（0.2）を、黒と白の背景に重ねた色（背景は 204 ずつ足される）
            using var onBlack = Pixel(51, 0, 0);
            using var onWhite = Pixel(255, 204, 204);

            using var result = OffscreenModelRender.CombineAlpha(onBlack, onWhite);

            Assert.Equal(new Vec4b(255, 0, 0, 51), result.GetIndexer()[0, 0]);
        }

        [Fact]
        public void CombineAlpha_IgnoresInputAlpha()
        {
            using var onBlack = Pixel(10, 20, 30, alpha: 0);
            using var onWhite = Pixel(10, 20, 30, alpha: 0);

            using var result = OffscreenModelRender.CombineAlpha(onBlack, onWhite);

            Assert.Equal(255, result.GetIndexer()[0, 0].Item3);
        }

        [Fact]
        public void CombineAlpha_WhiteDarkerThanBlack_ClampsToOpaque()
        {
            // 描画の誤差で白の背景の方が暗くても、アルファは 255 を超えない
            using var onBlack = Pixel(12, 12, 12);
            using var onWhite = Pixel(10, 10, 10);

            using var result = OffscreenModelRender.CombineAlpha(onBlack, onWhite);

            Assert.Equal(new Vec4b(12, 12, 12, 255), result.GetIndexer()[0, 0]);
        }

        [Fact]
        public void CombineAlpha_DifferentSize_ThrowsArgumentException()
        {
            using var onBlack = new Mat<Vec4b>(2, 2);
            using var onWhite = new Mat<Vec4b>(2, 3);

            Assert.Throws<ArgumentException>(() => OffscreenModelRender.CombineAlpha(onBlack, onWhite));
        }
    }
}
