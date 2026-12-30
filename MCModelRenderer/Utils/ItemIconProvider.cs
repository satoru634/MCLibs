using MCModelRenderer.MCModels;
using MCToolsCommonLib.Utils;
using OpenCvSharp;
using System.Collections.Concurrent;
using System.IO;
using System.Text.RegularExpressions;

namespace MCModelRenderer.Utils
{
    /// <summary>
    /// アイテムのアイコンを作り、PNG ファイルに保存して使い回すクラス。アイテム・エンチャントの表示名も引ける。
    /// </summary>
    /// <remarks>
    /// <para>
    /// アイテムのモデルとテクスチャは、名前空間 minecraft なら Minecraft 本体の jar、それ以外なら MOD のフォルダの jar
    /// （<see cref="ModCollector"/> で名前空間から探す）から <see cref="BlockModelLoarder"/> で読む。
    /// アイテムのモデル（elements が無い）は layer0、layer1… を重ねた画像を、ブロックのモデルは <see cref="OffscreenModelRender"/> で描画した画像を、
    /// アイコンの大きさに拡大・縮小して使う。
    /// </para>
    /// <para>
    /// 作ったアイコンは <c>&lt;キャッシュのフォルダ&gt;/&lt;アイコンの大きさ&gt;/&lt;名前空間&gt;+&lt;名前&gt;.png</c>（名前の / は + にする）に保存し、次からはそれを使う。
    /// + は名前空間にも名前にも使えない文字なので、ID ごとに別のファイルになる。大きさごとにフォルダを分けるので、大きさの違うインスタンスで同じフォルダを使ってもよい。
    /// エンチャントの光沢や染色の色など、NBT によって変わる見た目は扱わず、基本のアイコンにする。
    /// </para>
    /// <para>
    /// アイコンは、すべてのインスタンスで共有する1本の STA スレッドで作る（描画の部品は作ったスレッドからしか使えず、
    /// HelixToolkit 2.27.0 では作り直すたびに GPU のドライバーのスレッドが残るため、描画の部品もアイコンの大きさごとに1つだけ作って使い回す）。
    /// インスタンスを作り直しても、スレッドは増えない。
    /// </para>
    /// </remarks>
    public sealed class ItemIconProvider : IDisposable
    {
        /// <summary>
        /// 使用中のファイルの保存・削除を試す回数
        /// </summary>
        private const int FileAttempts = 10;

        /// <summary>
        /// 使用中のファイルの保存・削除を試し直すまでの時間（ミリ秒）
        /// </summary>
        private const int FileRetryDelay = 50;

        /// <summary>
        /// ファイルが使用中で保存・削除に失敗し、試し直す直前に、そのファイルのパスを知らせる（テスト用）。
        /// </summary>
        internal static event Action<string>? FileRetrying;

        /// <summary>
        /// アイコンの大きさの最小値（<see cref="OffscreenModelRender"/> の最小値と同じ）
        /// </summary>
        public const int MinIconSize = 16;

        /// <summary>
        /// モデルの読み込みに使う言語（アイコンには名前を使わないので、jar にある英語を使う）
        /// </summary>
        private const string ModelLanguageCode = "en_us";

        /// <summary>
        /// 名前空間に使える文字（Minecraft のリソースの場所と同じ）
        /// </summary>
        private static readonly Regex NameSpacePattern = new Regex(@"^[a-z0-9_.-]+$", RegexOptions.Compiled);

        /// <summary>
        /// 名前（パス）に使える文字（Minecraft のリソースの場所と同じ）
        /// </summary>
        private static readonly Regex PathPattern = new Regex(@"^[a-z0-9_./-]+$", RegexOptions.Compiled);

        /// <summary>
        /// アイコンを作る処理の待ち行列（すべてのインスタンスで共有。初めて使うときにスレッドを作る）
        /// </summary>
        private static readonly Lazy<BlockingCollection<Action>> s_queue = new Lazy<BlockingCollection<Action>>(StartWorker);

        /// <summary>
        /// アイコンの大きさごとの描画の部品（作れなかったときは null）。アイコンを作るスレッドからだけ使う
        /// </summary>
        private static readonly Dictionary<int, OffscreenModelRender?> s_renderers = new Dictionary<int, OffscreenModelRender?>();

        /// <summary>
        /// アイコンの大きさごとの、描画の部品を作った回数（テストで、作り直していないことを確かめるため）
        /// </summary>
        private static readonly ConcurrentDictionary<int, int> s_rendererCreations = new ConcurrentDictionary<int, int>();

        /// <summary>
        /// キャッシュを消した回数（すべてのインスタンスで共有）。ほかのインスタンスが消したことに気づくため
        /// </summary>
        private static int s_cacheGeneration;

        /// <summary>
        /// Minecraft 本体の jar のパス
        /// </summary>
        private readonly string _vanillaJarPath;

        /// <summary>
        /// MOD の jar があるフォルダのパス
        /// </summary>
        private readonly string _modsPath;

        /// <summary>
        /// Minecraft のバージョン
        /// </summary>
        private readonly string _version;

        /// <summary>
        /// アイテム ID ごとの、アイコンを作る処理（同じアイテムを何度も作らないため）。<see cref="_lock"/> で排他する
        /// </summary>
        private readonly Dictionary<string, Task<string?>> _icons = new Dictionary<string, Task<string?>>();

        /// <summary>
        /// 名前空間ごとのモデルの読み込み部品（jar が無い・開けないときは null）。アイコンを作るスレッドからだけ使う
        /// </summary>
        private readonly Dictionary<string, BlockModelLoarder?> _modelLoaders = new Dictionary<string, BlockModelLoarder?>();

        /// <summary>
        /// 名前空間ごとの、表示名を引くための jar の読み込み部品（jar が無い・開けないときは null）。<see cref="_nameLock"/> で排他する
        /// </summary>
        private readonly Dictionary<string, JarLoader?> _nameLoaders = new Dictionary<string, JarLoader?>();

        /// <summary>
        /// <see cref="_icons"/> と <see cref="_disposed"/> を排他するためのオブジェクト
        /// </summary>
        /// <remarks>
        /// ロックを重ねて取るときは、必ず <see cref="_lock"/> → <see cref="_nameLock"/> → <see cref="_modLock"/> の順に取る（逆の順に取る経路を作らない）。
        /// </remarks>
        private readonly object _lock = new object();

        /// <summary>
        /// <see cref="_nameLoaders"/> を排他するためのオブジェクト
        /// </summary>
        private readonly object _nameLock = new object();

        /// <summary>
        /// <see cref="_modCollector"/> を排他するためのオブジェクト
        /// </summary>
        private readonly object _modLock = new object();

        /// <summary>
        /// MOD の jar を名前空間から探す部品（初めて MOD のアイテムを扱うときに作る）
        /// </summary>
        private ModCollector? _modCollector;

        /// <summary>
        /// 破棄したかどうか
        /// </summary>
        private volatile bool _disposed;

        /// <summary>
        /// 最後に合わせたキャッシュを消した回数（<see cref="s_cacheGeneration"/> と違えば、ほかのインスタンスがキャッシュを消した）。<see cref="_lock"/> で排他する
        /// </summary>
        private int _cacheGeneration;

        /// <summary>
        /// コンストラクター
        /// </summary>
        /// <param name="vanillaJarPath">Minecraft 本体の jar のパス（例: &lt;.minecraft&gt;/versions/1.20.1/1.20.1.jar）。無いときは名前空間 minecraft のアイテムのアイコンを作れない</param>
        /// <param name="modsPath">MOD の jar があるフォルダのパス（例: &lt;ゲームディレクトリ&gt;/mods）。空・無いときは MOD のアイテムのアイコンを作れない</param>
        /// <param name="version">Minecraft のバージョン（例: 1.20.1）</param>
        /// <param name="cacheDirectory">作ったアイコンを保存するフォルダ（このクラス専用のフォルダにすること。<see cref="ClearCacheAsync"/> でその中（下のフォルダも含む）の PNG ファイルを消す）</param>
        /// <param name="iconSize">アイコンの大きさ（画素。<see cref="MinIconSize"/> 以上）</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="iconSize"/> が <see cref="MinIconSize"/> より小さい</exception>
        public ItemIconProvider(string vanillaJarPath, string modsPath, string version, string cacheDirectory, int iconSize = 64)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(iconSize, MinIconSize);
            ArgumentException.ThrowIfNullOrEmpty(cacheDirectory);
            _cacheGeneration = Volatile.Read(ref s_cacheGeneration);
            _vanillaJarPath = vanillaJarPath ?? "";
            _modsPath = modsPath ?? "";
            _version = version ?? "";
            CacheDirectory = cacheDirectory;
            IconSize = iconSize;
        }

        /// <summary>
        /// 作ったアイコンを保存するフォルダ
        /// </summary>
        public string CacheDirectory { get; }

        /// <summary>
        /// アイコンの大きさ（画素）
        /// </summary>
        public int IconSize { get; }

        /// <summary>
        /// アイテムのアイコンの PNG ファイルのパスを取得する。保存したアイコンが無ければ作って保存する。
        /// </summary>
        /// <remarks>
        /// 同じアイテムを続けて頼んだときは、同じ処理の結果を返す（作れなかったアイテムも、<see cref="ClearCacheAsync"/> までは作り直さない）。
        /// ほかのインスタンスが <see cref="ClearCacheAsync"/> を呼んだときも、覚えている結果と読み込み部品を捨てて作り直す。
        /// </remarks>
        /// <param name="itemId">アイテム ID（例: minecraft:iron_sword。名前空間が無ければ minecraft）</param>
        /// <returns>PNG ファイルのパス。ID の形が正しくない・jar やモデルが見つからない・読み込みや描画に失敗したときは null</returns>
        /// <exception cref="ObjectDisposedException">破棄した後に呼んだ</exception>
        public Task<string?> GetIconPathAsync(string itemId)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!TryParseId(itemId, out string nameSpace, out string path))
            {
                return Task.FromResult<string?>(null);
            }

            string id = $"{nameSpace}:{path}";
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                SyncCacheGeneration();
                if (!_icons.TryGetValue(id, out Task<string?>? task))
                {
                    task = Enqueue(() => CreateIcon(nameSpace, path));
                    _icons[id] = task;
                }

                return task;
            }
        }

        /// <summary>
        /// 保存したアイコン（キャッシュのフォルダとその下のフォルダの PNG ファイル。ほかの大きさのアイコンも消す）を消し、次に頼まれたときに作り直すようにする（jar を更新したときのため）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 先に頼まれたアイコンを作り終えてから消す。消せないファイルは残す。
        /// </para>
        /// <para>
        /// jar の中身（アイテムの一覧・表示名・追加した MOD）を読み直すよう、読み込み部品も作り直す。
        /// ほかのインスタンスも、次にアイコンや表示名を頼まれたときに、覚えている結果と読み込み部品を捨てる。
        /// </para>
        /// <para>
        /// 消す処理を待ち行列に入れてから、キャッシュを消した回数を増やす。ほかのインスタンスは回数の違いに気づいてからアイコンの処理を入れるので、
        /// その処理は必ず消した後に行われる（回数を先に増やすと、消す前に新しいアイコンを作って（または消す前のファイルを見つけて）パスを返し、そのファイルを消してしまう）。
        /// 消す処理は、その前にこのインスタンスを破棄しても行う（ほかのインスタンスが、消したものとして作り直すため）。
        /// </para>
        /// </remarks>
        /// <returns>消し終わったら完了するタスク</returns>
        /// <exception cref="ObjectDisposedException">破棄した後に呼んだ</exception>
        public Task ClearCacheAsync()
        {
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                ResetLoaded();

                // 読み込み部品を捨てる処理（ResetLoaded で待ち行列に入れた）の後に消す
                var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                s_queue.Value.Add(() =>
                {
                    try
                    {
                        DeleteCacheFiles();
                    }
                    finally
                    {
                        completion.TrySetResult();
                    }
                });

                // 消す処理を入れた後に回数を増やす（Interlocked はメモリバリアになるので、回数の違いに気づいたスレッドからは、消す処理が待ち行列に見える）
                _cacheGeneration = Interlocked.Increment(ref s_cacheGeneration);
                return completion.Task;
            }
        }

        /// <summary>
        /// アイテムの表示名を取得する（jar の言語ファイルの item.&lt;名前空間&gt;.&lt;名前&gt;、無ければ block.&lt;名前空間&gt;.&lt;名前&gt;）。
        /// </summary>
        /// <remarks>
        /// 初めての名前空間では jar を開く（MOD の名前空間では、最初に MOD のフォルダの jar をすべて調べる）ので、時間がかかることがある。
        /// </remarks>
        /// <param name="itemId">アイテム ID（例: minecraft:iron_sword）</param>
        /// <param name="languageCode">言語コード（ja_jp など。<see cref="JarLoader.GetTranslation(string, string)"/> と同じ）</param>
        /// <returns>表示名。ID の形が正しくない・jar や言語キーが無いときは null</returns>
        /// <exception cref="ObjectDisposedException">破棄した後に呼んだ</exception>
        public string? GetItemName(string itemId, string languageCode)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!TryParseId(itemId, out string nameSpace, out string path))
            {
                return null;
            }

            SyncCacheGeneration();
            JarLoader? loader = GetNameLoader(nameSpace);
            string key = path.Replace('/', '.');
            return loader?.GetTranslation($"item.{nameSpace}.{key}", languageCode)
                ?? loader?.GetTranslation($"block.{nameSpace}.{key}", languageCode);
        }

        /// <summary>
        /// エンチャントの表示名を取得する（jar の言語ファイルの enchantment.&lt;名前空間&gt;.&lt;名前&gt;）。
        /// </summary>
        /// <param name="enchantmentId">エンチャント ID（例: minecraft:sharpness）</param>
        /// <param name="languageCode">言語コード（ja_jp など）</param>
        /// <returns>表示名。ID の形が正しくない・jar や言語キーが無いときは null</returns>
        /// <exception cref="ObjectDisposedException">破棄した後に呼んだ</exception>
        public string? GetEnchantmentName(string enchantmentId, string languageCode)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!TryParseId(enchantmentId, out string nameSpace, out string path))
            {
                return null;
            }

            SyncCacheGeneration();
            return GetNameLoader(nameSpace)?.GetTranslation($"enchantment.{nameSpace}.{path.Replace('/', '.')}", languageCode);
        }

        /// <summary>
        /// エンティティの表示名を取得する（jar の言語ファイルの entity.&lt;名前空間&gt;.&lt;名前&gt;）。
        /// </summary>
        /// <remarks>
        /// <see cref="GetItemName"/> と同じく、初めての名前空間では jar を開くので、時間がかかることがある。
        /// </remarks>
        /// <param name="entityId">エンティティ ID（例: minecraft:iron_golem）</param>
        /// <param name="languageCode">言語コード（ja_jp など）</param>
        /// <returns>表示名。ID の形が正しくない・jar や言語キーが無いときは null</returns>
        /// <exception cref="ObjectDisposedException">破棄した後に呼んだ</exception>
        public string? GetEntityName(string entityId, string languageCode)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!TryParseId(entityId, out string nameSpace, out string path))
            {
                return null;
            }

            SyncCacheGeneration();
            return GetNameLoader(nameSpace)?.GetTranslation($"entity.{nameSpace}.{path.Replace('/', '.')}", languageCode);
        }

        /// <summary>
        /// 破棄する。作り終えていないアイコンは作らず、結果を null にする。
        /// </summary>
        /// <remarks>
        /// モデルの読み込み部品は、アイコンを作るスレッドで（先に頼まれた処理が終わってから）破棄する。描画の部品とスレッドは共有なので残す。
        /// </remarks>
        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _icons.Clear();
            }

            ReleaseLoaders();
        }

        /// <summary>
        /// アイテム ID を名前空間と名前に分ける。
        /// </summary>
        /// <param name="id">ID（例: minecraft:iron_sword。名前空間が無ければ minecraft）</param>
        /// <param name="nameSpace">名前空間</param>
        /// <param name="path">名前</param>
        /// <returns>Minecraft のリソースの場所として正しい形なら true</returns>
        internal static bool TryParseId(string? id, out string nameSpace, out string path)
        {
            nameSpace = "";
            path = "";
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }

            string text = id.Trim();
            int colon = text.IndexOf(':');
            string ns = colon < 0 ? "minecraft" : text.Substring(0, colon);
            string name = colon < 0 ? text : text.Substring(colon + 1);
            if (!NameSpacePattern.IsMatch(ns) || !PathPattern.IsMatch(name))
            {
                return false;
            }

            nameSpace = ns;
            path = name;
            return true;
        }

        /// <summary>
        /// アイコンのファイル名を作る（&lt;名前空間&gt;+&lt;名前&gt;.png。名前の / は + にする）。
        /// </summary>
        /// <remarks>
        /// + は名前空間にも名前にも使えない文字（<see cref="TryParseId"/>）なので、最初の + で名前空間と名前に分けられ、ID ごとに別の名前になる
        /// （区切りを _ にすると、a:b_c と a_b:c が同じ名前になる）。名前に / が無いので、キャッシュのフォルダの外を指すこともない。
        /// </remarks>
        /// <param name="nameSpace">名前空間</param>
        /// <param name="path">名前</param>
        /// <returns>ファイル名</returns>
        internal static string GetCacheFileName(string nameSpace, string path)
        {
            return $"{nameSpace}+{path.Replace('/', '+')}.png";
        }

        /// <summary>
        /// アイコンを保存するパスを作る（&lt;キャッシュのフォルダ&gt;/&lt;アイコンの大きさ&gt;/&lt;ファイル名&gt;）。
        /// </summary>
        /// <param name="nameSpace">名前空間</param>
        /// <param name="path">名前</param>
        /// <returns>パス</returns>
        internal string GetCachePath(string nameSpace, string path)
        {
            return Path.Combine(CacheDirectory, IconSize.ToString(System.Globalization.CultureInfo.InvariantCulture), GetCacheFileName(nameSpace, path));
        }

        /// <summary>
        /// 画像の大きさを変える。縦長の画像（アニメーションするテクスチャ）は、上の正方形だけを使う。
        /// </summary>
        /// <param name="image">画像</param>
        /// <param name="size">大きさ</param>
        /// <returns>大きさを変えた画像（ドット絵なので、近い画素の色を使う）</returns>
        internal static Mat<Vec4b> ResizeIcon(Mat<Vec4b> image, int size)
        {
            int side = Math.Min(image.Width, image.Height);
            using var square = new Mat(image, new Rect(0, 0, side, side));
            using var resized = new Mat();
            Cv2.Resize(square, resized, new Size(size, size), 0, 0, InterpolationFlags.Nearest);
            return new Mat<Vec4b>(resized.Clone());
        }

        /// <summary>
        /// 画像に不透明な画素（アルファが 0 でない画素）があるか調べる。
        /// </summary>
        /// <param name="image">画像</param>
        /// <returns>1つでもあれば true</returns>
        internal static bool HasVisiblePixel(Mat<Vec4b> image)
        {
            using var alpha = new Mat();
            Cv2.ExtractChannel(image, alpha, 3);
            return Cv2.CountNonZero(alpha) > 0;
        }

        /// <summary>
        /// 指定した大きさの描画の部品を作った回数を取得する（テスト用）。
        /// </summary>
        /// <param name="size">アイコンの大きさ</param>
        /// <returns>作った回数（作るのに失敗した回も数える）</returns>
        internal static int GetRendererCreationCount(int size)
        {
            return s_rendererCreations.TryGetValue(size, out int count) ? count : 0;
        }

        /// <summary>
        /// ほかのインスタンスがキャッシュを消していたら、覚えている結果と読み込み部品を捨てる。
        /// </summary>
        private void SyncCacheGeneration()
        {
            lock (_lock)
            {
                // ロックを取ってから読む（取る前に読むと、その間にほかのインスタンスが消したことを見逃す）
                int generation = Volatile.Read(ref s_cacheGeneration);
                if (_disposed || (generation == _cacheGeneration))
                {
                    return;
                }

                _cacheGeneration = generation;
                ResetLoaded();
            }
        }

        /// <summary>
        /// 覚えているアイコンの結果と読み込み部品を捨てる（次に頼まれたときに、jar を読み直して作り直す）。<see cref="_lock"/> を取ってから呼ぶ。
        /// </summary>
        private void ResetLoaded()
        {
            _icons.Clear();
            ReleaseLoaders();
        }

        /// <summary>
        /// 読み込み部品（モデル・表示名・MOD の jar の一覧）を捨てる。
        /// </summary>
        /// <remarks>
        /// モデルの読み込み部品はアイコンを作るスレッドだけが使うので、そのスレッドで（先に頼まれた処理が終わってから）破棄する。
        /// </remarks>
        private void ReleaseLoaders()
        {
            // 表示名・モデルの読み込み部品が古い MOD の jar の一覧を使わないよう、MOD の jar の一覧を先に捨てる
            // （_modLock を放してから _nameLock を取るので、_nameLock → _modLock の順に取る GetNameLoader と待ち合うことはない）
            lock (_modLock)
            {
                _modCollector?.Dispose();
                _modCollector = null;
            }

            lock (_nameLock)
            {
                _nameLoaders.Clear();
            }

            // スレッドをまだ作っていなければ、モデルの読み込み部品も無い
            if (s_queue.IsValueCreated)
            {
                s_queue.Value.Add(() =>
                {
                    foreach (BlockModelLoarder? loader in _modelLoaders.Values)
                    {
                        loader?.Dispose();
                    }

                    _modelLoaders.Clear();
                });
            }
        }

        /// <summary>
        /// アイコンを作るスレッドを作り、待ち行列を返す。
        /// </summary>
        /// <returns>待ち行列</returns>
        private static BlockingCollection<Action> StartWorker()
        {
            var queue = new BlockingCollection<Action>();
            var thread = new Thread(() =>
            {
                foreach (Action work in queue.GetConsumingEnumerable())
                {
                    RunWork(work);
                }
            })
            {
                // アプリを終えるときに止めなくてよいよう、バックグラウンドのスレッドにする
                IsBackground = true,
                Name = nameof(ItemIconProvider),
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return queue;
        }

        /// <summary>
        /// 待ち行列の処理を1つ実行する。例外になっても、スレッドを終わらせない。
        /// </summary>
        /// <remarks>
        /// 例外でスレッドが終わると、その後に頼まれたアイコンの処理がいつまでも終わらなくなる。
        /// 結果を返す処理は <see cref="Enqueue{T}"/> で例外を処理しているが、読み込み部品の破棄などはここで受け止める。
        /// </remarks>
        /// <param name="work">処理</param>
        internal static void RunWork(Action work)
        {
            try
            {
                work();
            }
            catch (Exception)
            {
                // 処理によって例外の型が決まっていないため、すべて受け止めて次の処理に進む
            }
        }

        /// <summary>
        /// アイコンの大きさに合った描画の部品を取得する（初めての大きさなら作る）。アイコンを作るスレッドから呼ぶ。
        /// </summary>
        /// <param name="size">アイコンの大きさ</param>
        /// <returns>描画の部品。作れなかった（Direct3D 11 が使えないなど）ときは null（次からも作らない）</returns>
        private static OffscreenModelRender? GetRenderer(int size)
        {
            if (!s_renderers.TryGetValue(size, out OffscreenModelRender? renderer))
            {
                s_rendererCreations.AddOrUpdate(size, 1, (_, count) => count + 1);
                try
                {
                    renderer = new OffscreenModelRender(size);
                }
                catch (Exception)
                {
                    // GPU・ドライバーによって例外の型が決まっていないため、すべて描画できないものとして扱う
                    renderer = null;
                }

                s_renderers[size] = renderer;
            }

            return renderer;
        }

        /// <summary>
        /// 処理をアイコンを作るスレッドの待ち行列に入れる。
        /// </summary>
        /// <typeparam name="T">結果の型</typeparam>
        /// <param name="work">処理</param>
        /// <returns>処理の結果。破棄した後・例外になったときは既定値</returns>
        private Task<T?> Enqueue<T>(Func<T?> work)
        {
            var completion = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
            s_queue.Value.Add(() =>
            {
                if (_disposed)
                {
                    completion.TrySetResult(default);
                    return;
                }

                try
                {
                    completion.TrySetResult(work());
                }
                catch (Exception)
                {
                    // jar・モデル・テクスチャの壊れ方によって例外の型が決まっていないため、アイコンを作れなかったものとして扱う
                    completion.TrySetResult(default);
                }
            });
            return completion.Task;
        }

        /// <summary>
        /// アイコンを作って保存する。アイコンを作るスレッドから呼ぶ。
        /// </summary>
        /// <param name="nameSpace">名前空間</param>
        /// <param name="path">名前</param>
        /// <returns>PNG ファイルのパス。作れなかったときは null</returns>
        private string? CreateIcon(string nameSpace, string path)
        {
            string cachePath = GetCachePath(nameSpace, path);
            if (File.Exists(cachePath))
            {
                return cachePath;
            }

            string id = $"{nameSpace}:{path}";
            BlockModelLoarder? loader = GetModelLoader(nameSpace);
            if ((loader == null) || !loader.ExsistsItemID(id))
            {
                return null;
            }

            loader.LoadModelByID(id);
            BlockModel model = loader.Model;
            if (model.ModelFilePath.Count == 0)
            {
                return null;
            }

            using Mat<Vec4b>? icon = (model.Elements.Count == 0) ? CreateItemIcon(model) : RenderBlockIcon(model);
            if ((icon == null) || !HasVisiblePixel(icon))
            {
                return null;
            }

            SavePng(icon, cachePath);
            return cachePath;
        }

        /// <summary>
        /// アイテムのモデル（elements が無い）のアイコンを作る（layer0、layer1… を重ねた画像）。
        /// </summary>
        /// <param name="model">モデル</param>
        /// <returns>アイコン。layer のテクスチャが無いとき（builtin/entity の盾・チェストなど）は null</returns>
        private Mat<Vec4b>? CreateItemIcon(BlockModel model)
        {
            if (!model.TextureImages.TryGetValue("layer", out Mat<Vec4b>? layer) || layer.Empty())
            {
                return null;
            }

            return ResizeIcon(layer, IconSize);
        }

        /// <summary>
        /// ブロックのモデルを描画してアイコンを作る。
        /// </summary>
        /// <param name="model">モデル</param>
        /// <returns>アイコン。描画の部品を作れないときは null</returns>
        private Mat<Vec4b>? RenderBlockIcon(BlockModel model)
        {
            return GetRenderer(IconSize)?.Render(model);
        }

        /// <summary>
        /// 名前空間のモデルの読み込み部品を取得する（初めての名前空間なら作る）。アイコンを作るスレッドから呼ぶ。
        /// </summary>
        /// <param name="nameSpace">名前空間</param>
        /// <returns>読み込み部品。jar が無い・開けないときは null</returns>
        private BlockModelLoarder? GetModelLoader(string nameSpace)
        {
            if (!_modelLoaders.TryGetValue(nameSpace, out BlockModelLoarder? loader))
            {
                string jarPath = GetJarPath(nameSpace);
                try
                {
                    loader = (jarPath != "") ? new BlockModelLoarder(jarPath, ModelLanguageCode, _version) : null;
                    if (loader != null)
                    {
                        // MOD のモデルの親（minecraft:block/slab など）やテクスチャを、その名前空間の jar から読む
                        loader.NameSpaceResolver = GetModelLoader;
                    }
                }
                catch (Exception)
                {
                    // jar の壊れ方（zip・mods.toml・言語ファイル）によって例外の型が決まっていないため、jar が無いものとして扱う
                    loader = null;
                }

                _modelLoaders[nameSpace] = loader;
            }

            return loader;
        }

        /// <summary>
        /// 名前空間の、表示名を引くための jar の読み込み部品を取得する（初めての名前空間なら作る）。
        /// </summary>
        /// <param name="nameSpace">名前空間</param>
        /// <returns>読み込み部品。jar が無い・開けないときは null</returns>
        private JarLoader? GetNameLoader(string nameSpace)
        {
            lock (_nameLock)
            {
                if (!_nameLoaders.TryGetValue(nameSpace, out JarLoader? loader))
                {
                    string jarPath = GetJarPath(nameSpace);
                    try
                    {
                        loader = (jarPath != "") ? new JarLoader(jarPath, ModelLanguageCode, _version) : null;
                    }
                    catch (Exception)
                    {
                        // JarLoader のコンストラクターは mods.toml を読むので、壊れた jar では型の決まっていない例外になる
                        loader = null;
                    }

                    _nameLoaders[nameSpace] = loader;
                }

                return loader;
            }
        }

        /// <summary>
        /// 名前空間の jar のパスを取得する。
        /// </summary>
        /// <param name="nameSpace">名前空間</param>
        /// <returns>jar のパス。無いときは空文字</returns>
        private string GetJarPath(string nameSpace)
        {
            if (nameSpace == "minecraft")
            {
                return File.Exists(_vanillaJarPath) ? _vanillaJarPath : "";
            }

            lock (_modLock)
            {
                if (_disposed)
                {
                    return "";
                }

                if (_modCollector == null)
                {
                    try
                    {
                        _modCollector = new ModCollector(_modsPath, ModelLanguageCode);
                    }
                    catch (Exception)
                    {
                        // 壊れた jar や、同じ名前空間の jar が2つあると例外になる。MOD の jar は無いものとして扱う
                        _modCollector = new ModCollector();
                    }
                }

                return _modCollector.GetModPath(nameSpace);
            }
        }

        /// <summary>
        /// アイコンを PNG ファイルに保存する（書き途中のファイルが残らないよう、一時ファイルに書いてから置き換える）。
        /// </summary>
        /// <remarks>
        /// パスに日本語が入っていても保存できるよう、<see cref="Cv2.ImWrite(string, Mat, int[])"/> ではなく、PNG にしてから書き込む。
        /// </remarks>
        /// <param name="icon">アイコン</param>
        /// <param name="path">保存先</param>
        private static void SavePng(Mat<Vec4b> icon, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Cv2.ImEncode(".png", icon, out byte[] png);
            string temporary = path + ".tmp";
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.WriteAllBytes(temporary, png);
                    File.Move(temporary, path, true);
                    return;
                }
                catch (IOException ex) when (IsFileInUse(ex) && (attempt < FileAttempts))
                {
                    FileRetrying?.Invoke(path);
                    Thread.Sleep(FileRetryDelay);
                }
            }
        }

        /// <summary>
        /// ファイルがほかの処理に使われているための例外か調べる。
        /// </summary>
        /// <remarks>
        /// ウイルス対策ソフトなどが、書いたばかりのファイルを少しの間だけ開くことがあるので、このときだけ試し直す。
        /// </remarks>
        /// <param name="exception">例外</param>
        /// <returns>使用中（ERROR_SHARING_VIOLATION・ERROR_LOCK_VIOLATION）なら true</returns>
        private static bool IsFileInUse(IOException exception)
        {
            return (exception.HResult & 0xFFFF) is 32 or 33;
        }

        /// <summary>
        /// キャッシュのフォルダとその下のフォルダ（アイコンの大きさごと）の PNG ファイルを消す。消せないファイルは残す。
        /// </summary>
        private void DeleteCacheFiles()
        {
            DeleteCacheFiles(CacheDirectory);
        }

        /// <summary>
        /// フォルダとその下のフォルダの PNG ファイルを消す。消せないファイル、開けないフォルダは残す。
        /// </summary>
        /// <param name="directory">フォルダ</param>
        internal static void DeleteCacheFiles(string directory)
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            // 先に一覧を作る（開けないフォルダは飛ばす。消している間にフォルダが消えても、一覧作りの途中で止まらないよう例外を受け止める）
            List<string> files;
            try
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
                files = Directory.EnumerateFiles(directory, "*.png", options).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // フォルダごと消された・開けなくなったときは、消すものが無いものとして扱う
                return;
            }

            // 使用中のファイルは、ほかのファイルを消してからまとめて試し直す（使用中のファイルが多くても、待つ時間を増やさない）
            for (int attempt = 1; ; attempt++)
            {
                var inUse = new List<string>();
                foreach (string file in files)
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch (IOException ex) when (IsFileInUse(ex))
                    {
                        inUse.Add(file);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // 権限が無いなどで消せないファイルは残す（次に作るときは、残ったファイルを使う）
                    }
                }

                if ((inUse.Count == 0) || (attempt >= FileAttempts))
                {
                    return;
                }

                files = inUse;
                files.ForEach(file => FileRetrying?.Invoke(file));
                Thread.Sleep(FileRetryDelay);
            }
        }
    }
}
