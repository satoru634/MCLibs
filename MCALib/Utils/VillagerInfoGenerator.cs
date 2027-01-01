using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;
using System.ComponentModel;
using fNbt;
using CsvHelper;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using CsvHelper.Configuration;
using OpenCvSharp;
using System.Windows.Media.Imaging;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;
using MCToolsCommonLib.Utils;
using MCALib.Data;
using MCALib.Resources;

namespace MCALib.Utils
{
    /// <summary>
    /// 村人情報を生成・管理するクラス
    /// </summary>
    public class VillagerInfoGenerator : IDisposable
    {
        /// <summary>
        /// 中間キャッシュの形式のバージョン。<see cref="MCAVillagerInfo"/> などキャッシュに入る型を変えたら上げる。
        /// </summary>
        /// <remarks>
        /// cache_info.json の値と違う（ファイルが無い場合も）ときは、中間キャッシュを消して全体を読み直す。
        /// 1: 職業を表示名ではなく職業 ID（<see cref="MCAVillagerInfo.ProfessionId"/>）で保存するようにした。
        /// 2: C 形式（MCA 7.7.x）のキーで読むようにし、項目を追加した（見た目を <see cref="MCAVillagerInfo.Appearance"/> にまとめた）。
        /// 3: 装備（<see cref="MCAVillagerInfo.Equipment"/>）とインベントリ（<see cref="MCAVillagerInfo.Inventory"/>）を <see cref="ItemStackInfo"/> で保存するようにした。
        /// 4: 家の記憶の有無を追加した。
        /// 5: 家の記憶の有無を、家・職場・集会所の位置（<see cref="MCAVillagerInfo.HomePosition"/>・<see cref="MCAVillagerInfo.JobSitePosition"/>・<see cref="MCAVillagerInfo.MeetingPointPosition"/>）に替えた。
        /// </remarks>
        public const int CacheSchemaVersion = 5;

        /// <summary>
        /// 1 つのリージョンの 1 辺のチャンク数。
        /// </summary>
        private const int ChunksPerRegion = 32;

        /// <summary>
        /// 村人の情報リスト
        /// </summary>
        public List<MCAVillagerInfo> VillagerList { get; private set; }

        /// <summary>
        /// 村の基本情報リスト
        /// </summary>
        public List<VillageInfo> VillageList { get; private set; }

        /// <summary>
        /// 初期化済みフラグ
        /// </summary>
        public bool IsInitialized { get; private set; }

        /// <summary>
        /// 直前の読み込み（<see cref="StartGenerateInfoAll"/>）で、読み取りに失敗して読み飛ばした村人の数
        /// </summary>
        /// <remarks>
        /// 読み飛ばした村人がいたエンティティファイルは、更新日時を記録せず、次の読み込みでも読み直す（そのため件数は毎回数えられる）。
        /// </remarks>
        public int SkippedVillagerCount { get; private set; }

        /// <summary>
        /// ワールドの Minecraft のバージョン（level.dat の <c>Data.Version.Name</c>。記録が無いときは空文字）
        /// </summary>
        /// <remarks>
        /// アイテムの読み取り（<see cref="ItemStackReaders.ForMinecraftVersion"/>）を選ぶのに使う。
        /// </remarks>
        public string MinecraftVersion { get; private set; }

        /// <summary>
        /// 家系図（data/MCA-FamilyTree.dat）。読み込み（<see cref="StartGenerateInfoAll"/>）で読む。読む前・ファイルが無い・読めないときは空の家系図
        /// </summary>
        public FamilyTree FamilyTree { get; private set; }

        /// <summary>
        /// 直前の読み込みで、家系図のファイルがあったのに読めなかったか（そのときの <see cref="FamilyTree"/> は空）
        /// </summary>
        public bool IsFamilyTreeReadFailed { get; private set; }

        /// <summary>
        /// ワールドの墓石（data/mca_graveyard.dat）。読み込み（<see cref="StartGenerateInfoAll"/>）で読む。読む前・ファイルが無い・読めないときは空
        /// </summary>
        public IReadOnlyList<Tombstone> Tombstones { get; private set; } = [];

        /// <summary>
        /// 直前の読み込みで、墓の一覧のファイルがあったのに読めなかったか（そのときの <see cref="Tombstones"/> は空）
        /// </summary>
        public bool IsGraveyardReadFailed { get; private set; }

        /// <summary>
        /// ゲームディレクトリのパス
        /// </summary>
        private string _gameDirectory;

        /// <summary>
        /// ワールド名
        /// </summary>
        private string _worldName;

        /// <summary>
        /// 出力先のベースパス
        /// </summary>
        private string _outputBasePath;

        /// <summary>
        /// プレイヤーのUUID
        /// </summary>
        private string _playerUUID;

        /// <summary>
        /// セーブデータのパス
        /// </summary>
        private string _savePath = "";

        /// <summary>
        /// アイテムの読み取り（ワールドの Minecraft のバージョンに合うもの）
        /// </summary>
        private IItemStackReader _itemReader;

        /// <summary>
        /// リージョン結果のベースパス
        /// </summary>
        private string _regionResultBasePath = "";

        /// <summary>
        /// 住民リスト（村人の UUID → 住んでいる村）
        /// </summary>
        /// <remarks>
        /// 村の名前は無いことも重なることもあるので、名前ではなく <see cref="VillageList"/> の村そのもので持つ。
        /// </remarks>
        private Dictionary<string, VillageInfo> _residentVillages;

        /// <summary>
        /// 村人の UUID（小文字）→ 村人（<see cref="VillagerList"/> の要素。同じ UUID の村人が重なれば先の村人）。読み込みの最後に作る
        /// </summary>
        private Dictionary<string, MCAVillagerInfo> _villagersByUuid;

        /// <summary>
        /// 処理済みエンティティファイルリスト
        /// </summary>
        private Dictionary<string, string> _entitiesList;

        /// <summary>
        /// 村人のスキンを生成するためのインスタンス
        /// </summary>
        private VillagerSkinGenerator _skinGenerator;

        /// <summary>
        /// 処理キャンセル用のトークンソース
        /// </summary>
        private CancellationTokenSource? _cancelTokenSrc = null;

        /// <summary>
        /// 破棄済みフラグ
        /// </summary>
        private bool disposed = false;

        /// <summary>
        /// デフォルトコンストラクタ
        /// </summary>
        public VillagerInfoGenerator()
        {
            VillagerList = new List<MCAVillagerInfo>();
            VillageList = new List<VillageInfo>();
            IsInitialized = false;
            _gameDirectory = "";
            _worldName = "";
            _outputBasePath = "";
            _playerUUID = "";
            MinecraftVersion = "";
            _itemReader = ItemStackReaders.ForMinecraftVersion(MinecraftVersion);
            FamilyTree = FamilyTree.Empty;
            _savePath = "";
            _regionResultBasePath = "";
            _residentVillages = new Dictionary<string, VillageInfo>();
            _villagersByUuid = new Dictionary<string, MCAVillagerInfo>();
            _entitiesList = new Dictionary<string, string>();
            _skinGenerator = new VillagerSkinGenerator();
        }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="gameDirectory">ゲームディレクトリ</param>
        /// <param name="worldName">ワールド名</param>
        /// <param name="outputBasePath">出力先のベースパス</param>
        public VillagerInfoGenerator(string gameDirectory, string worldName, string outputBasePath)
        {
            VillagerList = new List<MCAVillagerInfo>();
            VillageList = new List<VillageInfo>();
            IsInitialized = false;

            _gameDirectory = gameDirectory;
            _worldName = worldName;
            _outputBasePath = Path.Combine(outputBasePath, worldName);

            _savePath = Path.Combine(_gameDirectory, "saves", _worldName);

            _regionResultBasePath = Path.Combine(_outputBasePath, "_region");
            _playerUUID = CommonLib.GetPlayerUUID(Path.Combine(_savePath, "level.dat"));
            MinecraftVersion = CommonLib.GetMinecraftVersion(Path.Combine(_savePath, "level.dat"));
            _itemReader = ItemStackReaders.ForMinecraftVersion(MinecraftVersion);
            FamilyTree = FamilyTree.Empty;

            _residentVillages = new Dictionary<string, VillageInfo>();
            _villagersByUuid = new Dictionary<string, MCAVillagerInfo>();
            _entitiesList = new Dictionary<string, string>();

            _skinGenerator = new VillagerSkinGenerator(_gameDirectory);

            if (!Directory.Exists(_outputBasePath))
            {
                Directory.CreateDirectory(_outputBasePath);
            }

            if (!Directory.Exists(_regionResultBasePath))
            {
                Directory.CreateDirectory(_regionResultBasePath);
            }

            IsInitialized = true;
            return;
        }

        /// <summary>
        /// Disposeメソッド
        /// </summary>
        /// <remarks>
        /// このクラス自体はアンマネージドリソースを直接持たない（画像は VillagerSkinGenerator が管理する）ため、ファイナライザーは持たない。
        /// 以前はファイナライザーから Dispose(false) でフィールドに触れていたため、コンストラクターが途中で例外になったインスタンス
        /// （_skinGenerator などが未設定）が GC で回収されると NullReferenceException でプロセスが終了していた。
        /// </remarks>
        /// <param name="disposing">Dispose() から呼ばれた場合は true</param>
        protected virtual void Dispose(bool disposing)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            IsInitialized = false;
            if (disposing)
            {
                // マネージドオブジェクトの解放は Dispose() から呼ばれたときだけ行う
                VillageList.Clear();
                VillagerList.Clear();
                _residentVillages.Clear();
                _villagersByUuid.Clear();
                _entitiesList.Clear();
                _skinGenerator.Dispose();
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
        /// エンティティファイルの一覧を取得する
        /// </summary>
        /// <returns>エンティティファイル一覧</returns>
        public List<string> GetEntitiesFileList()
        {
            string entityPath = Path.Combine(_savePath, "entities");
            return Directory.EnumerateFiles(entityPath, "*.mca", SearchOption.TopDirectoryOnly).ToList();
        }

        /// <summary>
        /// エンティティファイルの数を取得する
        /// </summary>
        /// <returns></returns>
        public int GetEntitiesFileCount()
        {
            return GetEntitiesFileList().Count;
        }

        /// <summary>
        /// 全てのエンティティ情報を生成するメソッド
        /// </summary>
        /// <param name="progress">進捗状況</param>
        /// <returns></returns>
        public async Task StartGenerateInfoAll(IProgress<ProgressInfo> progress)
        {
            // 村の基本情報の生成
            List<string> entityFileList = GetEntitiesFileList();
            InitData();

            // 別スレッドでエンティティ情報の生成を行う
            await Task.Run(() =>
            {
                GenerateInfoAll(entityFileList, progress);
            });

            return;
        }

        /// <summary>
        /// 全てのエンティティ情報を生成する
        /// </summary>
        /// <param name="entityFileList">エンティティファイルリスト</param>
        /// <param name="progress">進捗状況</param>
        private void GenerateInfoAll(List<string> entityFileList, IProgress<ProgressInfo> progress)
        {
            int count = 0;
            SkippedVillagerCount = 0;
            using (_cancelTokenSrc = new CancellationTokenSource())
            {
                try
                {
                    foreach (string entityFile in entityFileList)
                    {
                        // 処理キャンセルの確認
                        _cancelTokenSrc.Token.ThrowIfCancellationRequested();

                        // エンティティ情報を生成
                        GenerateInfoSingle(entityFile);

                        // 進捗状況の更新
                        count++;
                        float percentage = count / (float)entityFileList.Count;
                        progress.Report(new ProgressInfo((int)(percentage * 100.0F), MCAStrings.Format("Progress_CheckChunk", count, entityFileList.Count, percentage.ToString("P"))));
                    }

                    BuildVillagerIndex();
                    ReadFamilyTree();
                    ReadTombstones();
                    UpdateVillageInfo();
                    WriteEntitiesList(_entitiesList);
                }
                catch (OperationCanceledException)
                {
                    // 処理がキャンセルされた場合
                    progress.Report(new ProgressInfo(0, MCAStrings.Get("Progress_Canceled")));
                    return;
                }
            }

            progress.Report(new ProgressInfo(100, MCAStrings.Get("Progress_Completed")));
            return;
        }

        /// <summary>
        /// 処理キャンセル
        /// </summary>
        public void CancelGenerate()
        {
            if (_cancelTokenSrc?.IsCancellationRequested == false)
            {
                _cancelTokenSrc.Cancel();
            }

            return;
        }

        /// <summary>
        /// 村検索(名前で検索)
        /// </summary>
        /// <param name="villageName">村の名前</param>
        /// <returns>ヒットした村情報</returns>
        public VillageInfo? FindVillage(string villageName)
        {
            return VillageList.Find(v => v.VillageName == villageName);
        }

        /// <summary>
        /// 村検索(範囲で検索)
        /// </summary>
        /// <param name="baseRange">検索範囲</param>
        /// <returns>ヒットした村情報（村の中心までの距離が近い順。同じ距離の村は VillageList の順。範囲が無い村は含めない）</returns>
        public List<VillageInfo> FindVillageForTargetRange(PointRange baseRange)
        {
            // 距離は double のまま比較する（差を int に切り捨てると、差が 1 未満の村同士の順序が決まらない）。
            // OrderBy は安定ソートなので、同じ距離の村は VillageList の順になる
            List<VillageInfo> vid = VillageList.Where(village =>
                village.HasRange && baseRange.IsCollisionWithCircle(village.LeftTop, village.RightBottom)
            ).OrderBy(village => village.GetDistanceToVillageCenter(baseRange.Point)).ToList();

            return vid;
        }

        /// <summary>
        /// 村人選択
        /// </summary>
        /// <remarks>
        /// 住民リストでその村に属する村人と、どの村にも属さず村の範囲内にいる村人を返す。
        /// 村は <see cref="VillageList"/> の要素（<see cref="FindVillage"/> などで取得したもの）を渡す。
        /// </remarks>
        /// <param name="targetVillage">対象の村情報</param>
        /// <returns>対象の村に住んでいる村人情報</returns>
        public List<MCAVillagerInfo> SelectVillagers(VillageInfo? targetVillage)
        {
            // 対象の村がnullの場合は空のリストを返す
            if (targetVillage == null)
            {
                return new List<MCAVillagerInfo>();
            }

            // 対象の村に住んでいる村人をフィルタリング（名前は無いことも重なることもあるので、村そのもので比べる）
            List<MCAVillagerInfo> villageFilter = VillagerList.Where(villager =>
                _residentVillages.TryGetValue(villager.UUID, out VillageInfo? home) && ReferenceEquals(home, targetVillage)).ToList();

            // 住民リストに登録されていない村人をフィルタリング（範囲が無い村では選ばない）
            List<MCAVillagerInfo> noVillageFilter = VillagerList.Where(villager =>
                !_residentVillages.ContainsKey(villager.UUID) && targetVillage.IsInRange(villager.CoordinatePos)).ToList();

            // 住民リストに登録されていない村人を追加
            villageFilter.AddRange(noVillageFilter);
            return villageFilter;
        }

        /// <summary>
        /// 村人が、どの村の村人一覧（<see cref="SelectVillagers"/>）に入るかを探す。
        /// </summary>
        /// <remarks>
        /// 住民リストに登録されていればその村、登録されていなければ範囲内にいる最初の村（<see cref="VillageList"/> の順）。
        /// </remarks>
        /// <param name="villager">村人（<see cref="VillagerList"/> の要素）</param>
        /// <returns>村（どの村の一覧にも入らないときは null）</returns>
        public VillageInfo? FindListingVillage(MCAVillagerInfo villager)
        {
            if (FindResidentVillage(villager) is VillageInfo home)
            {
                return home;
            }

            return VillageList.FirstOrDefault(village => village.IsInRange(villager.CoordinatePos));
        }

        /// <summary>
        /// 村人が、どの村の住民リスト（<c>residentNames</c>）に登録されているかを探す。
        /// </summary>
        /// <param name="villager">村人（<see cref="VillagerList"/> の要素）</param>
        /// <returns>村（<see cref="VillageList"/> の要素。どの村の住民でもなければ null）</returns>
        public VillageInfo? FindResidentVillage(MCAVillagerInfo villager)
        {
            return _residentVillages.GetValueOrDefault(villager.UUID);
        }

        /// <summary>
        /// 村人に家（ベッド）があるかどうかを返す。
        /// </summary>
        /// <param name="villager">村人</param>
        /// <returns>村人自身が家を覚えているか、どれかの村に家が登録されていれば true</returns>
        public bool HasHome(MCAVillagerInfo villager)
        {
            return villager.HasHomeMemory || VillageList.Exists(village => village.ResidentHomeUuids.Contains(villager.UUID));
        }

        /// <summary>
        /// UUID で村人を探す（大文字・小文字は区別しない）。
        /// </summary>
        /// <param name="uuid">村人の UUID</param>
        /// <returns>村人（<see cref="VillagerList"/> の要素。見つからないときは null）</returns>
        public MCAVillagerInfo? FindVillager(string? uuid)
        {
            if (string.IsNullOrEmpty(uuid))
            {
                return null;
            }

            return _villagersByUuid.TryGetValue(uuid.ToLowerInvariant(), out MCAVillagerInfo? villager) ? villager : null;
        }

        /// <summary>
        /// サムネイル(顔)の生成
        /// </summary>
        /// <param name="data">村人情報</param>
        /// <returns>サムネイル</returns>
        public BitmapSource GenerateFaceThumb(in MCAVillagerInfo data)
        {
            return _skinGenerator.GenerateFaceThumb(data);
        }

        /// <summary>
        /// 対象村人のスキン出力
        /// </summary>
        /// <remarks>
        /// 村は名前で探す（同じ名前の村があるときは最初の村）。同じ名前の村を見分けるときは、<see cref="OutputSkinForVillage"/> を使う。
        /// </remarks>
        /// <param name="outputBasePath">出力先のベースパス</param>
        /// <param name="villageName">村の名前</param>
        public void OutputSkin(string outputBasePath, string villageName)
        {
            OutputSkinTo(Path.Combine(outputBasePath, villageName, "skins"), FindVillage(villageName));
            return;
        }

        /// <summary>
        /// 対象村人のスキン出力（村を指定する）
        /// </summary>
        /// <remarks>
        /// 出力先は <c>&lt;outputBasePath&gt;/&lt;GetOutputFolderName(village)&gt;/skins</c>。
        /// </remarks>
        /// <param name="outputBasePath">出力先のベースパス</param>
        /// <param name="village">村（<see cref="VillageList"/> の要素）</param>
        /// <remarks>
        /// 名前を受け取る <see cref="OutputSkin"/> のオーバーロードにすると、null リテラルを渡す呼び出しがあいまいになるため、別の名前にしている。
        /// </remarks>
        public void OutputSkinForVillage(string outputBasePath, VillageInfo village)
        {
            OutputSkinTo(Path.Combine(outputBasePath, GetOutputFolderName(village), "skins"), village);
            return;
        }

        /// <summary>
        /// 村人リストをCSV形式で出力する
        /// </summary>
        /// <remarks>
        /// 村は名前で探す（同じ名前の村があるときは最初の村）。同じ名前の村を見分けるときは、<see cref="OutputVillagerListCSVForVillage"/> を使う。
        /// </remarks>
        /// <param name="outputBasePath">出力先のベースパス</param>
        /// <param name="villageName">村の名前</param>
        /// <param name="extraColumns">決まった列の後ろに足す列（null なら足さない）</param>
        public void OutputVillagerListCSV(string outputBasePath, string villageName, IEnumerable<CsvExtraColumn<MCAVillagerInfo>>? extraColumns = null)
        {
            OutputVillagerListCSVTo(Path.Combine(outputBasePath, villageName), FindVillage(villageName), extraColumns);
            return;
        }

        /// <summary>
        /// 村人リストをCSV形式で出力する（村を指定する）
        /// </summary>
        /// <remarks>
        /// 出力先は <c>&lt;outputBasePath&gt;/&lt;GetOutputFolderName(village)&gt;/all_villagers.csv</c>。
        /// </remarks>
        /// <param name="outputBasePath">出力先のベースパス</param>
        /// <param name="village">村（<see cref="VillageList"/> の要素）</param>
        /// <remarks>
        /// 名前を受け取る <see cref="OutputVillagerListCSV"/> のオーバーロードにすると、null リテラルを渡す呼び出しがあいまいになるため、別の名前にしている。
        /// </remarks>
        /// <param name="extraColumns">決まった列の後ろに足す列（null なら足さない）</param>
        public void OutputVillagerListCSVForVillage(string outputBasePath, VillageInfo village, IEnumerable<CsvExtraColumn<MCAVillagerInfo>>? extraColumns = null)
        {
            OutputVillagerListCSVTo(Path.Combine(outputBasePath, GetOutputFolderName(village)), village, extraColumns);
            return;
        }

        /// <summary>
        /// 村ごとの出力先のフォルダ名を返す
        /// </summary>
        /// <remarks>
        /// 村の名前はセーブデータの値なので、まずフォルダ名に使える形にする（<see cref="ToSafeFolderName"/>。
        /// パスの区切り文字などを <c>_</c> にし、<c>..</c> などで出力先の外に出ないようにする）。以下の「名前」は変換後の名前のこと。
        /// <see cref="VillageList"/> のどの2つの村も、別のフォルダになるように決める。
        /// 名前は大文字・小文字を区別せずに比べる（Windows のファイルシステムでは同じフォルダになるため）。
        /// <list type="bullet">
        /// <item>名前がほかの村と重ならない村は、その名前</item>
        /// <item>重なる村は、村 ID が同じ名前の村の中で重ならなければ <c>&lt;名前&gt;_&lt;村 ID&gt;</c></item>
        /// <item>村 ID が重なる・無いとき、または <c>&lt;名前&gt;_&lt;村 ID&gt;</c> がほかの村のフォルダ名と重なるときは、
        /// <see cref="VillageList"/> での位置（0 始まり）を使って <c>&lt;名前&gt;_index&lt;位置&gt;</c>（それも重なれば後ろに <c>_2</c>、<c>_3</c>… を付ける）</item>
        /// </list>
        /// 名前が重なる村は <see cref="VillageList"/> の順に決めるので、どの村を渡しても同じ結果になる。
        /// </remarks>
        /// <param name="village">村（<see cref="VillageList"/> の要素。要素でないときは、変換後の村の名前を返す）</param>
        /// <returns>フォルダ名</returns>
        public string GetOutputFolderName(VillageInfo village)
        {
            int index = VillageList.FindIndex(v => ReferenceEquals(v, village));
            return index >= 0 ? GetOutputFolderNames()[index] : ToSafeFolderName(village.VillageName);
        }

        /// <summary>
        /// Windows のフォルダ名に使えない予約名（拡張子が付いていても予約名になる）
        /// </summary>
        private static readonly HashSet<string> ReservedFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        /// <summary>
        /// 村の名前を、フォルダ名に使える形にする
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item>ファイル名に使えない文字（パスの区切り文字・<c>:</c>・<c>*</c>・<c>?</c>・制御文字など）は <c>_</c> にする</item>
        /// <item>末尾の <c>.</c> と空白は取り除く（Windows では取り除かれて別の名前と同じフォルダになるため。<c>.</c>・<c>..</c> もこれで空になる）</item>
        /// <item>空になったときは <c>_</c> にする</item>
        /// <item>予約名（<c>CON</c>・<c>NUL</c>・<c>COM1</c> など。<c>nul.txt</c> のように拡張子が付いていても同じ）は、先頭に <c>_</c> を付ける</item>
        /// </list>
        /// </remarks>
        /// <param name="name">村の名前</param>
        /// <returns>フォルダ名</returns>
        private static string ToSafeFolderName(string name)
        {
            char[] invalidChars = Path.GetInvalidFileNameChars();
            string safe = new string(name.Select(c => invalidChars.Contains(c) ? '_' : c).ToArray()).TrimEnd('.', ' ');
            if (safe.Length == 0)
            {
                return "_";
            }

            int dot = safe.IndexOf('.');
            string baseName = dot >= 0 ? safe.Substring(0, dot) : safe;
            return ReservedFolderNames.Contains(baseName.TrimEnd(' ')) ? $"_{safe}" : safe;
        }

        /// <summary>
        /// <see cref="VillageList"/> の村ごとの出力先のフォルダ名を、<see cref="VillageList"/> の順に返す（決め方は <see cref="GetOutputFolderName"/>）
        /// </summary>
        /// <returns>フォルダ名</returns>
        private string[] GetOutputFolderNames()
        {
            StringComparer comparer = StringComparer.OrdinalIgnoreCase;
            string[] names = VillageList.Select(v => ToSafeFolderName(v.VillageName)).ToArray();
            Dictionary<string, int> nameCounts = names.GroupBy(name => name, comparer).ToDictionary(g => g.Key, g => g.Count(), comparer);
            string[] folders = new string[VillageList.Count];
            HashSet<string> used = new HashSet<string>(comparer);

            // 名前がほかの村と重ならない村は、その名前をそのまま使う（先に確保して、区別を付けた名前と重ならないようにする）
            for (int i = 0; i < VillageList.Count; i++)
            {
                string name = names[i];
                if (nameCounts[name] == 1)
                {
                    folders[i] = name;
                    used.Add(name);
                }
            }

            // 名前が重なる村は、後ろに区別を付ける（ほかの村のフォルダ名と重なれば次の候補にする）
            for (int i = 0; i < VillageList.Count; i++)
            {
                if (folders[i] != null)
                {
                    continue;
                }

                VillageInfo village = VillageList[i];
                string name = names[i];
                bool idIsUnique = (village.VillageId != VillageInfo.NoVillageId) &&
                    (Enumerable.Range(0, VillageList.Count).Count(j => comparer.Equals(names[j], name) && (VillageList[j].VillageId == village.VillageId)) == 1);
                string folder = idIsUnique ? $"{name}_{village.VillageId}" : "";
                if ((folder.Length == 0) || used.Contains(folder))
                {
                    string indexFolder = $"{name}_index{i}";
                    folder = indexFolder;
                    for (int suffix = 2; used.Contains(folder); suffix++)
                    {
                        folder = $"{indexFolder}_{suffix}";
                    }
                }

                folders[i] = folder;
                used.Add(folder);
            }

            return folders;
        }

        /// <summary>
        /// 村の村人のスキンを、指定したフォルダに出力する
        /// </summary>
        /// <param name="outputDir">出力先のフォルダ（無ければ作る）</param>
        /// <param name="village">村（null なら村人は無い）</param>
        private void OutputSkinTo(string outputDir, VillageInfo? village)
        {
            // 出力先のディレクトリを作成
            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            // 村人のスキンを出力
            foreach (MCAVillagerInfo data in SelectVillagers(village))
            {
                _skinGenerator.OutputSkin(data, outputDir);
            }

            return;
        }

        /// <summary>
        /// 村の村人の一覧を、指定したフォルダに CSV 形式で出力する
        /// </summary>
        /// <param name="outputDir">出力先のフォルダ（無ければ作る）</param>
        /// <param name="village">村（null なら村人は無い）</param>
        /// <param name="extraColumns">決まった列の後ろに足す列（null なら足さない）</param>
        private void OutputVillagerListCSVTo(string outputDir, VillageInfo? village, IEnumerable<CsvExtraColumn<MCAVillagerInfo>>? extraColumns)
        {
            // 出力先のディレクトリを作成
            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            // 村人の情報をCSV形式で出力（世代は読み込んだ家系図から求める）
            CommonLib.WriteCsv(Path.Combine(outputDir, "all_villagers.csv"), SelectVillagers(village), new MCAVillagerInfoMap(_playerUUID, FamilyTree, extraColumns));
            return;
        }

        /// <summary>
        /// 全ての村の情報をCSV形式で出力する
        /// </summary>
        /// <param name="extraColumns">決まった列の後ろに足す列（null なら足さない）</param>
        public void OutputVillageInfo(IEnumerable<CsvExtraColumn<VillageInfo>>? extraColumns = null)
        {
            CommonLib.WriteCsv(Path.Combine(_outputBasePath, "all_village_info.csv"), VillageList, new VillageInfoMap(_playerUUID, extraColumns));
            return;
        }

        /// <summary>
        /// 村の基本情報を初期化する
        /// </summary>
        private void InitData()
        {
            // 村の基本情報の生成
            VillagerList.Clear();
            _villagersByUuid.Clear();
            FamilyTree = FamilyTree.Empty;
            IsFamilyTreeReadFailed = false;
            Tombstones = [];
            IsGraveyardReadFailed = false;
            ReadEntitiesList();
            GenerateVillageInfo();
            return;
        }

        /// <summary>
        /// 村の基本情報の生成
        /// </summary>
        private void GenerateVillageInfo()
        {
            _residentVillages.Clear();
            VillageList.Clear();

            // MCAの村情報を取得するために、mca_villages.datを読み込む
            NbtFile nbt = new NbtFile();
            nbt.LoadFromFile(Path.Combine(_savePath, "data", "mca_villages.dat"));
            NbtList? villages = NbtValueReader.GetList(NbtValueReader.GetCompound(nbt.RootTag, "data"), "villages");

            // 村の情報を取得（キーが無くても例外にしない）
            foreach (NbtTag village in villages ?? new NbtList())
            {
                if (village is not NbtCompound villageCompound)
                {
                    continue;
                }

                VillageInfo villageInfo = new VillageInfo(villageCompound);
                AddResidentList(NbtValueReader.GetCompound(villageCompound, "residentNames"), villageInfo);
                VillageList.Add(villageInfo);
            }

            return;
        }

        /// <summary>
        /// 住民リスト追加
        /// </summary>
        /// <remarks>
        /// 同じ村人が複数の村の住民になっているときは、先に読んだ村の住民にする。
        /// </remarks>
        /// <param name="villagers">村人リスト(NBTフォーマット。無いときは null)</param>
        /// <param name="village">村</param>
        private void AddResidentList(NbtCompound? villagers, VillageInfo village)
        {
            // 村人を住民リストに追加
            foreach (NbtTag villager in villagers ?? new NbtCompound())
            {
                _residentVillages.TryAdd(villager.Name!, village);
            }

            return;
        }

        /// <summary>
        /// UUID で村人を引く表（<see cref="FindVillager"/>）を作る。
        /// </summary>
        private void BuildVillagerIndex()
        {
            _villagersByUuid.Clear();
            foreach (MCAVillagerInfo villager in VillagerList)
            {
                _villagersByUuid.TryAdd(villager.UUID.ToLowerInvariant(), villager);
            }

            return;
        }

        /// <summary>
        /// 家系図（data/MCA-FamilyTree.dat）を読む。読めないときは空の家系図にし、<see cref="IsFamilyTreeReadFailed"/> を true にする（村・村人の読み込みは止めない）。
        /// </summary>
        /// <remarks>
        /// 家系図は毎回ファイルから読む（中間キャッシュには入れない）。
        /// </remarks>
        private void ReadFamilyTree()
        {
            try
            {
                FamilyTree = FamilyTree.Load(Path.Combine(_savePath, "data", FamilyTree.FileName));
                IsFamilyTreeReadFailed = false;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                FamilyTree = FamilyTree.Empty;
                IsFamilyTreeReadFailed = true;
                Debug.WriteLine($"家系図を読めませんでした: {ex}");
            }

            return;
        }

        /// <summary>
        /// 墓石（data/mca_graveyard.dat）を読む。読めないときは空にし、<see cref="IsGraveyardReadFailed"/> を true にする（村・村人の読み込みは止めない）。
        /// </summary>
        /// <remarks>
        /// 数が少ないので、毎回ファイルから読む（中間キャッシュには入れない）。
        /// </remarks>
        private void ReadTombstones()
        {
            try
            {
                Tombstones = TombstoneReader.Read(_savePath);
                IsGraveyardReadFailed = false;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Tombstones = [];
                IsGraveyardReadFailed = true;
                Debug.WriteLine($"墓の一覧を読めませんでした: {ex}");
            }

            return;
        }

        /// <summary>
        /// 村人に、住民リストから住んでいる村の名前を設定する（住民でなければ "-"）。
        /// </summary>
        /// <param name="villager">村人情報</param>
        private void RecordResidence(MCAVillagerInfo villager)
        {
            villager.ResidenceVillageName = _residentVillages.TryGetValue(villager.UUID, out VillageInfo? home) ? home.VillageName : "-";
        }

        /// <summary>
        /// ファイル名からリージョン座標を取得
        /// </summary>
        /// <param name="entityFile">エンティティファイル名</param>
        /// <returns>リージョン座標</returns>
        private PointXZ GetRegionPosFromEntityFileName(string entityFile)
        {
            string[] splitRegion = Path.GetFileName(entityFile).Split('.');
            return new PointXZ(int.Parse(splitRegion[1]), int.Parse(splitRegion[2]));
        }

        /// <summary>
        /// エンティティファイル一覧読み込み
        /// </summary>
        private void ReadEntitiesList()
        {
            _entitiesList.Clear();
            string entitiesListPath = Path.Combine(_outputBasePath, "entities_list.json");

            // 中間キャッシュの形式が古い（cache_info.json が無い場合も）ときは、キャッシュを消して全体を読み直す
            if (ReadCacheInfo().SchemaVersion != CacheSchemaVersion)
            {
                ClearIntermediateCache(entitiesListPath);
                return;
            }

            if (File.Exists(entitiesListPath))
            {
                _entitiesList = CommonLib.ReadJson<Dictionary<string, string>>(entitiesListPath);
            }

            return;
        }

        /// <summary>
        /// エンティティファイル一覧出力
        /// </summary>
        /// <param name="entitiesList">エンティティファイル一覧</param>
        private void WriteEntitiesList(Dictionary<string, string> entitiesList)
        {
            string entitiesListPath = Path.Combine(_outputBasePath, "entities_list.json");
            CommonLib.WriteJson(entitiesListPath, entitiesList);

            // 中間キャッシュを今の形式で書き終えたことを記録する
            CommonLib.WriteJson(GetCacheInfoPath(), new CacheInfo { SchemaVersion = CacheSchemaVersion });
            return;
        }

        /// <summary>
        /// cache_info.json のパスを取得する
        /// </summary>
        /// <returns>cache_info.json のパス</returns>
        private string GetCacheInfoPath()
        {
            return Path.Combine(_outputBasePath, "cache_info.json");
        }

        /// <summary>
        /// 中間キャッシュの情報を読み込む（ファイルが無い、または読めない場合はバージョン 0）
        /// </summary>
        /// <returns>中間キャッシュの情報</returns>
        private CacheInfo ReadCacheInfo()
        {
            string cacheInfoPath = GetCacheInfoPath();
            if (!File.Exists(cacheInfoPath))
            {
                return new CacheInfo();
            }

            try
            {
                return CommonLib.ReadJson<CacheInfo>(cacheInfoPath) ?? new CacheInfo();
            }
            catch (JsonException)
            {
                return new CacheInfo();
            }
        }

        /// <summary>
        /// 中間キャッシュ（_region/ の JSON と entities_list.json）を消す
        /// </summary>
        /// <param name="entitiesListPath">entities_list.json のパス</param>
        private void ClearIntermediateCache(string entitiesListPath)
        {
            if (Directory.Exists(_regionResultBasePath))
            {
                foreach (string regionCache in Directory.GetFiles(_regionResultBasePath, "*.json"))
                {
                    File.Delete(regionCache);
                }
            }

            if (File.Exists(entitiesListPath))
            {
                File.Delete(entitiesListPath);
            }

            return;
        }

        /// <summary>
        /// 単一のエンティティファイルから情報を生成する
        /// </summary>
        /// <param name="entityFile">エンティティファイル名</param>
        private void GenerateInfoSingle(string entityFile)
        {
            // entityファイルのタイムスタンプを取得
            string fileName = Path.GetFileName(entityFile);
            string? prevTimestamp = "0";
            _entitiesList.TryGetValue(fileName, out prevTimestamp);
            string nowTimestamp = File.GetLastWriteTime(entityFile).ToString("yyyyMMdd_HHmmss_fff");

            // リージョン内のエンティティデータ取得
            int skipped = GetRegionEntityData(entityFile, prevTimestamp != nowTimestamp);

            // 読み飛ばした村人がいたファイルは、次の読み込みでも読み直すため、更新日時を記録しない
            if (skipped > 0)
            {
                SkippedVillagerCount += skipped;
                _entitiesList.Remove(fileName);
                return;
            }

            // エンティティファイル一覧更新
            if (_entitiesList.ContainsKey(fileName))
            {
                _entitiesList[fileName] = nowTimestamp;
            }
            else
            {
                _entitiesList.Add(fileName, nowTimestamp);
            }

            return;
        }

        /// <summary>
        /// リージョン内のエンティティデータ取得
        /// </summary>
        /// <param name="entityFile">エンティティファイル名</param>
        /// <param name="isUpdate">更新フラグ</param>
        /// <returns>読み取りに失敗して読み飛ばした村人の数</returns>
        private int GetRegionEntityData(string entityFile, bool isUpdate)
        {
            // エンティティファイル名からリージョン座標を取得
            PointXZ regionPos = GetRegionPosFromEntityFileName(entityFile);
            string regionFileName = $"region_{regionPos.X}_{regionPos.Z}.json";
            string intermediatePath = Path.Combine(_regionResultBasePath, regionFileName);

            int skipped = 0;
            if (isUpdate)
            {
                // タイムスタンプが更新されているファイルだけ処理する
                VillagerList.AddRange(ProcessingRegionData(entityFile, regionPos, intermediatePath, out skipped));
            }
            else
            {
                // タイムスタンプが更新されていない場合は、既存のデータを読み込む
                List<MCAVillagerInfo>? regionVillagerData = CommonLib.ReadJson<List<MCAVillagerInfo>>(intermediatePath);
                if (regionVillagerData != null)
                {
                    // 住んでいる村は、キャッシュの値ではなく今の住民リストで決める
                    regionVillagerData.ForEach(RecordResidence);
                    VillagerList.AddRange(regionVillagerData);
                }
            }

            return skipped;
        }

        /// <summary>
        /// リージョンデータ処理
        /// </summary>
        /// <param name="entityFile">エンティティファイル名</param>
        /// <param name="regionPos">リージョン座標</param>
        /// <param name="intermediatePath">中間処理結果のパス</param>
        /// <param name="skipped">読み取りに失敗して読み飛ばした村人の数</param>
        /// <returns>リージョン内のMCA村人リスト</returns>
        private List<MCAVillagerInfo> ProcessingRegionData(string entityFile, PointXZ regionPos, string intermediatePath, out int skipped)
        {
            List<MCAVillagerInfo> regionVillagerData = new List<MCAVillagerInfo>();
            skipped = 0;
            MCRegion region = new MCRegion();
            region.ReadFile(entityFile);

            // チャンク毎に処理
            for (int chunkX = 0; chunkX < ChunksPerRegion; chunkX++)
            {
                for (int chunkZ = 0; chunkZ < ChunksPerRegion; chunkZ++)
                {
                    // チャンクデータ取得
                    NbtTag? chunk = region.GetChunkData(chunkX, chunkZ);
                    if (chunk == null)
                    {
                        continue;
                    }

                    // チャンク内のエンティティデータを処理
                    regionVillagerData.AddRange(ProcessingChunkEntityData(chunk, regionPos, new PointXZ(chunkX, chunkZ), ref skipped));
                }
            }

            // 中間処理結果を保存(VillagerList への追加は呼び出し元で行う)
            CommonLib.WriteJson(intermediatePath, regionVillagerData);
            return regionVillagerData;
        }

        /// <summary>
        /// チャンク内のエンティティを処理
        /// </summary>
        /// <param name="chunk">チャンクデータ(NBTフォーマット)</param>
        /// <param name="regionPos">リージョン座標</param>
        /// <param name="chunkPos">チャンク座標</param>
        /// <param name="skipped">読み取りに失敗して読み飛ばした村人の数（加算する）</param>
        /// <returns>チャンク内のMCA村人リスト</returns>
        private List<MCAVillagerInfo> ProcessingChunkEntityData(in NbtTag chunk, PointXZ regionPos, PointXZ chunkPos, ref int skipped)
        {
            List<MCAVillagerInfo> chunkEntityData = new List<MCAVillagerInfo>();
            // Position が無いときは、リージョン座標とリージョン内のチャンク座標から求める
            int[] position = NbtValueReader.GetIntArray(chunk, "Position");
            PointXZ worldChunkPos = position.Length >= 2
                ? new PointXZ(position[0], position[1])
                : new PointXZ((regionPos.X * ChunksPerRegion) + chunkPos.X, (regionPos.Z * ChunksPerRegion) + chunkPos.Z);
            NbtList? entities = NbtValueReader.GetList(chunk, "Entities");
            if (entities == null)
            {
                return chunkEntityData;
            }

            foreach (NbtTag entity in entities)
            {
                switch (NbtValueReader.GetString(entity, "id"))
                {
                    // ボートに乗っているエンティティ
                    case "minecraft:boat":
                        NbtList? passengers = NbtValueReader.GetList(entity, "Passengers");
                        if (passengers == null)
                        {
                            break;
                        }

                        foreach (NbtTag passenger in passengers)
                        {
                            if (IsMcaVillager(passenger))
                            {
                                AddVillagerData(chunkEntityData, passenger, regionPos, chunkPos, worldChunkPos, ref skipped);
                            }
                        }

                        break;

                    // MCA村人
                    case CommonDefine.MaleVillagerEntityId:
                    case CommonDefine.FemaleVillagerEntityId:
                        AddVillagerData(chunkEntityData, entity, regionPos, chunkPos, worldChunkPos, ref skipped);
                        break;
                }
            }

            return chunkEntityData;
        }

        /// <summary>
        /// MCA 村人のエンティティかどうかを返す。
        /// </summary>
        /// <param name="entity">エンティティデータ(NBTフォーマット)</param>
        /// <returns>MCA 村人なら true</returns>
        private static bool IsMcaVillager(NbtTag entity)
        {
            string id = NbtValueReader.GetString(entity, "id");
            return (id == CommonDefine.MaleVillagerEntityId) || (id == CommonDefine.FemaleVillagerEntityId);
        }

        /// <summary>
        /// MCA村人追加。読み取りに失敗した村人は読み飛ばして数える（1人の失敗で全体を止めない）。
        /// </summary>
        /// <param name="villagers">追加先</param>
        /// <param name="entity">エンティティデータ(NBTフォーマット)</param>
        /// <param name="regionPos">リージョン座標</param>
        /// <param name="chunkPos">チャンク座標</param>
        /// <param name="worldChunkPos">ワールドチャンク座標</param>
        /// <param name="skipped">読み飛ばした村人の数（失敗したら 1 加算する）</param>
        private void AddVillagerData(List<MCAVillagerInfo> villagers, in NbtTag entity, PointXZ regionPos, PointXZ chunkPos, PointXZ worldChunkPos, ref int skipped)
        {
            try
            {
                MCAVillagerInfo villager = new MCAVillagerInfo(entity, _playerUUID, regionPos, chunkPos, worldChunkPos, _itemReader);
                RecordResidence(villager);
                villagers.Add(villager);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                skipped++;
                Debug.WriteLine($"村人の読み取りに失敗したため読み飛ばしました（リージョン {regionPos}、チャンク {chunkPos}）: {ex}");
            }
        }

        /// <summary>
        /// 住民リストで村に属する村人の、プレイヤーごとの好感度を合計する。
        /// </summary>
        /// <param name="village">村（<see cref="VillageList"/> の要素）</param>
        /// <returns>プレイヤーの UUID ごとの好感度の合計</returns>
        private Dictionary<string, int> SumResidentHearts(VillageInfo village)
        {
            Dictionary<string, int> result = new Dictionary<string, int>();
            IEnumerable<MCAVillagerInfo> residents = VillagerList.Where(villager =>
                _residentVillages.TryGetValue(villager.UUID, out VillageInfo? home) && ReferenceEquals(home, village));
            foreach (MCAVillagerInfo resident in residents)
            {
                foreach (KeyValuePair<string, int> hearts in resident.Hearts)
                {
                    // MCA と同じく int で足す（あふれたときも Java と同じく折り返す）
                    result[hearts.Key] = unchecked(result.GetValueOrDefault(hearts.Key) + hearts.Value);
                }
            }

            return result;
        }

        /// <summary>
        /// 村の基本情報を更新
        /// </summary>
        private void UpdateVillageInfo()
        {
            foreach (VillageInfo vid in VillageList)
            {
                // 村人集計
                List<MCAVillagerInfo> villageFilter = SelectVillagers(vid);
                // 職業の表示名は表示言語で変わるため、職業 ID で判定する
                List<MCAVillagerInfo> mcaVillagers = villageFilter.Where(villager =>
                    !CommonDefine.NonResidentProfessionIds.Contains(villager.ProfessionId)).ToList();

                // 人口取得
                vid.Population = mcaVillagers.Count;
                vid.Guards = mcaVillagers.Where(villager =>
                    CommonDefine.GuardProfessionIds.Contains(villager.ProfessionId)).Count();
                if (vid.Population > 0)
                {
                    vid.GuardRate = (vid.Guards / (float)vid.Population).ToString("P");
                }

                // 住民の好感度の合計（住民リストでこの村に属する村人だけ。範囲内にいるだけの村人は MCA の村の総好感度にも入らないので数えない）
                vid.ResidentHearts = SumResidentHearts(vid);
            }

            // 村の名前でソート
            VillageList.Sort((v1, v2) => v1.VillageName.CompareTo(v2.VillageName));
            //VillageDataList.Sort((v1, v2) => v2.Population - v1.Population);
            return;
        }
    }
}
