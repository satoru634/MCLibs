using MCToolsCommonLib.Common;
using MCToolsCommonLib.Utils;
using MCModelRenderer.MCModels;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Diagnostics;
using Windows.Globalization;
using System.IO;
using System.Reflection.Metadata.Ecma335;

namespace MCModelRenderer.Utils
{
    /// <summary>
    /// Minecraftのブロックモデルをロードするためのクラス。
    /// Jarファイルからモデルデータやテクスチャを読み込み、BlockModelオブジェクトとして管理します。
    /// </summary>
    public class BlockModelLoarder : JarLoader, IDisposable
    {
        /// <summary>
        /// アイテムIDとそのタイプ（block/item）のマッピング
        /// </summary>
        private Dictionary<string, ItemInfo> _itemTypeList;

        /// <summary>
        /// アイテムIDとその名前部分のマッピング
        /// </summary>
        private Dictionary<string, string> _itemList;

        /// <summary>
        /// ブロックモデルのカラーパレットセットのリスト
        /// </summary>
        private Dictionary<string, Dictionary<string, object>> _colorSetList;

        /// <summary>
        /// アイテムモデル情報を保持するためのフィールド。
        /// </summary>
        private ItemModelInfo _itemModelInfo;

        /// <summary>
        /// リソースの解放状態を示すフラグ。
        /// </summary>
        private bool _disposed = false;

        /// <summary>
        /// 利用可能なアイテムIDのリスト
        /// </summary>
        public List<string> ItemIDList { get; }

        /// <summary>
        /// 利用可能なアイテム名のリスト
        /// </summary>
        public List<string> ItemNameList { get; }

        /// <summary>
        /// 現在のブロックモデルを保持するプロパティ
        /// </summary>
        public BlockModel Model { get; private set; }

        /// <summary>
        /// 現在選択されているアイテムID
        /// </summary>
        public string ItemID { get; private set; }

        /// <summary>
        /// 現在選択されているアイテム名
        /// </summary>
        public string ItemName { get; private set; }

        public bool ModelEnabled { get; private set; }

        /// <summary>
        /// 名前空間から、その名前空間のモデル・テクスチャを持つ jar の読み込み部品を返す関数（無い名前空間は null を返す）。
        /// </summary>
        /// <remarks>
        /// 設定すると、ほかの名前空間の親モデル・テクスチャ（MOD のモデルの親の minecraft:block/slab など）を、この関数が返す jar から読む。
        /// Minecraft と同じく、名前空間の無い場所（block/cube など）は minecraft の名前空間として扱う。
        /// 設定しない（null）ときは、今までどおり、すべて自分の jar の自分の名前空間から読む。
        /// </remarks>
        public Func<string, JarLoader?>? NameSpaceResolver { get; set; }

        /// <summary>
        /// 指定されたJarファイルパスを使用してBlockModelLoarderを初期化します。
        /// </summary>
        /// <param name="jarPath">Jarファイルのパス。</param>
        public BlockModelLoarder(string jarPath, string languageCode, string version) : base(jarPath, languageCode, version)
        {
            _itemTypeList = GetItemIDs();
            _itemList = _itemTypeList.ToDictionary(item => item.Key, item => item.Key.Split(':')[1]);
            _colorSetList = LoadColorSetList();
            _itemModelInfo = new ItemModelInfo();
            ItemIDList = _itemTypeList.Select(item => item.Key).ToList();
            ItemNameList = _itemTypeList.Select(item => item.Value.Name).ToList();
            Model = new BlockModel();
            ItemID = ItemIDList.Count > 0 ? ItemIDList[0] : "";
            ItemName = ItemNameList.Count > 0 ? ItemNameList[0] : "";
            ModelEnabled = ItemNameList.Count > 0;
        }

        /// <summary>
        /// デフォルトコンストラクタ。空のデータで初期化します。
        /// </summary>
        public BlockModelLoarder() : base()
        {
            _itemTypeList = new Dictionary<string, ItemInfo>();
            _itemList = new Dictionary<string, string>();
            _colorSetList = LoadColorSetList();
            _itemModelInfo = new ItemModelInfo();
            ItemIDList = new List<string>();
            ItemNameList = new List<string>();
            Model = new BlockModel();
            ItemID = "";
            ItemName = "";
            ModelEnabled = false;
        }

        /// <summary>
        /// リソースを解放するためのメソッド。
        /// </summary>
        /// <remarks>
        /// ファイナライザーから呼ばれたとき（<paramref name="disposing"/> が false）は、ほかのオブジェクトに触らない。
        /// コンストラクターの途中で例外になったインスタンスはフィールドが null のままで、触ると NullReferenceException になり、
        /// ファイナライザーのスレッドの例外でプロセスが落ちる。モデルの画像（Mat）は、それぞれのファイナライザーで解放される。
        /// </remarks>
        /// <param name="disposing">Dispose から呼ばれたとき true、ファイナライザーから呼ばれたとき false</param>
        protected virtual void Dispose(bool disposing)
        {
            if (_disposed == false)
            {
                _disposed = true;
                if (disposing == true)
                {
                    _itemTypeList.Clear();
                    _itemList.Clear();
                    _colorSetList.Clear();
                    ItemIDList.Clear();
                    ItemNameList.Clear();
                    Model.Dispose();
                    GC.SuppressFinalize(this);
                }
            }
        }

        /// <summary>
        /// リソースを解放するためのメソッド。
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
        }

        /// <summary>
        /// デストラクタ。
        /// </summary>
        ~BlockModelLoarder()
        {
            Dispose(false);
        }

        /// <summary>
        /// 指定されたアイテム名に対応するブロックモデルをロードします。
        /// </summary>
        /// <remarks>
        /// 同じ名前のアイテムが複数あるとき（英語のレコードはすべて「Music Disc」など）は、ID の順で最初のアイテムを読む。
        /// ID が分かっているときは <see cref="LoadModelByID"/> を使う。
        /// </remarks>
        /// <param name="itemName">ロードするアイテムの名</param>
        public void LoadModel(string itemName)
        {
            // アイテム名からアイテムIDを取得（未登録の場合は空文字）
            LoadModelByID(GetItemID(itemName));
        }

        /// <summary>
        /// 指定されたアイテムIDに対応するブロックモデルをロードします。
        /// </summary>
        /// <remarks>
        /// 未登録の ID のとき・親のモデルをたどると同じモデルに戻る（壊れたモデル）ときは、空のモデル（<see cref="BlockModel.ModelFilePath"/> が空）にし、選んでいるアイテムは変えない。
        /// </remarks>
        /// <param name="itemID">ロードするアイテムのID（例: minecraft:stone）</param>
        public void LoadModelByID(string itemID)
        {
            Model?.Dispose();

            // 未登録のアイテムの場合は空のモデルにする
            if (!_itemTypeList.ContainsKey(itemID))
            {
                Model = new BlockModel();
                return;
            }

            string modelPath = "";
            if (CommonLib.CompareVersion(Version, "1.21.3") == 1)
            {
                // 1.21.4以降のバージョンでは、アイテムモデルのパスが変更されているため、特別な処理を行う
                _itemModelInfo?.Dispose();
                _itemModelInfo = new ItemModelInfo(itemID, JarPath, LanguageCode, Version);
                modelPath = _itemModelInfo.GetModelPath();
            }
            else
            {
                // 1.21.3以前のバージョンでは、アイテムモデルのパスはアイテムIDに基づいている
                modelPath = $"assets/{NameSpace}/models/item/{_itemList[itemID]}.json";
            }

            // モデルファイルをロード
            Model = new BlockModel(_itemTypeList[itemID].Type, itemID);
            if (!LoadModelRecursive(this, modelPath, false, new HashSet<(JarLoader, string)>()))
            {
                // 親をたどると同じモデルに戻る（自分自身や互いを親にしている）ときは、読み込めなかったものとして扱う
                Model.Dispose();
                Model = new BlockModel();
                return;
            }

            if (Model.ModelFilePath.Count > 0)
            {
                ItemID = itemID;
                ItemName = _itemTypeList[itemID].Name;
                ModelEnabled = true;
            }

            // テクスチャをロード
            LoadTextures();
            return;
        }

        /// <summary>
        /// 指定されたパスからモデルデータを再帰的にロードします。
        /// </summary>
        /// <remarks>
        /// Minecraft と同じく、親のモデルを先に読み、自分の値で上書きする（テクスチャ・表示設定は、キーごとに子の値を使う）。
        /// elements は足さずに置き換える。子（読み込みを始めたモデルの側）に elements があれば、親の elements は使わない。
        /// モデルファイルが無いときは何もしない（親が無いときは、子の値だけを使う）。
        /// </remarks>
        /// <param name="source">モデルファイルがある jar の読み込み部品</param>
        /// <param name="modelPath">モデルファイルのパス</param>
        /// <param name="childHasElements">子のモデルのどれかに elements があるとき true</param>
        /// <param name="loading">読み込み中のモデル（jar とパス）。同じモデルに戻ったことを調べるため</param>
        /// <returns>親をたどると同じモデルに戻ったとき false（再帰が止まらなくなるので、そこで読み込みをやめる）</returns>
        private bool LoadModelRecursive(JarLoader source, string modelPath, bool childHasElements, HashSet<(JarLoader, string)> loading)
        {
            if (!loading.Add((source, modelPath)))
            {
                return false;
            }

            // モデルファイルをロード
            var model = source.JsonLoad<Dictionary<string, object>>(modelPath);
            if (model.Count == 0)
            {
                return true;
            }

            Model.ModelFilePath.Add(modelPath);
            bool hasElements = model.ContainsKey("elements");

            // 親モデル読み込み（JSON の中のキーの順に関係なく、親の値を先に入れる）
            if (model.TryGetValue("parent", out object? parentValue))
            {
                string? parent = parentValue.ToString();
                if ((parent != null) && (ResolveLocation(parent, "models", ".json") is (JarLoader parentSource, string parentPath)))
                {
                    if (!LoadModelRecursive(parentSource, parentPath, childHasElements || hasElements, loading))
                    {
                        return false;
                    }
                }
            }

            // モデル追加（子に elements があれば、子の elements を使う）
            if (hasElements && !childHasElements)
            {
                Model.AddElements(CommonLib.DeserializeJson<List<object>>(model["elements"].ToString()));
            }

            // テクスチャ追加
            if (model.TryGetValue("textures", out object? textures))
            {
                Model.AddTextures(CommonLib.DeserializeJson<Dictionary<string, string>>(textures.ToString()));
            }

            // モデル表示設定追加
            if (model.TryGetValue("display", out object? display))
            {
                Model.AddDisplays(CommonLib.DeserializeJson<Dictionary<string, object>>(display.ToString()));
            }

            // モデルの要素が空の場合、アイテムモデルとして扱う
            if (Model.Elements.Count == 0)
            {
                Model.ModelType = "item";
            }
            else
            {
                Model.ModelType = "block";
            }

            return true;
        }

        /// <summary>
        /// 指定されたBlockModelに対応するテクスチャをロードします。
        /// </summary>
        /// <param name="blockModel">テクスチャをロードする対象のBlockModel。</param>
        public void LoadTextures()
        {
            // テクスチャがない場合は何もしない
            Regex rx = new Regex(@"layer[0-9]{1}", RegexOptions.Compiled);
            foreach (var texture in Model.Textures)
            {
                if (texture.Value.StartsWith("#"))
                {
                    continue;
                }

                // テクスチャのパスを生成（ほかの名前空間のテクスチャで、その jar が無ければ読まない）
                if (ResolveLocation(texture.Value, "textures", ".png") is not (JarLoader source, string texturePath))
                {
                    continue;
                }

                // 乗算する色を取得（色の表は、テクスチャの名前空間で引く）
                string textureNameSpace = texturePath.Split('/')[1];
                string textureName = texturePath[$"assets/{textureNameSpace}/textures/".Length..^".png".Length];
                string color = GetTextureColor(textureNameSpace, textureName);

                // レイヤー指定がある場合はレイヤー順にオーバーレイする
                string key = rx.IsMatch(texture.Key) ? "layer" : texture.Key;
                if (Model.TextureImages.ContainsKey(key))
                {
                    Mat<Vec4b> orgTexture = source.LoadImage(texturePath);
                    if (orgTexture.Empty())
                    {
                        // 読めない層は無いものとして扱う
                        orgTexture.Dispose();
                        continue;
                    }

                    // カラーを乗算する
                    if (color != "")
                    {
                        ImageProcessing.ImageMultiply(color, ref orgTexture);
                    }

                    Mat<Vec4b> previous = Model.TextureImages[key];
                    if (previous.Empty())
                    {
                        // 下の層が読めなかったときは、この層を下の層にする
                        Model.TextureImages[key] = orgTexture;
                        previous.Dispose();
                        continue;
                    }

                    // 層の大きさが違う（高解像度のテクスチャなど）ときは、下の層の大きさに合わせて重ねる
                    if (orgTexture.Size() != previous.Size())
                    {
                        using Mat resized = orgTexture.Resize(previous.Size(), interpolation: InterpolationFlags.Nearest);
                        orgTexture.Dispose();
                        orgTexture = new Mat<Vec4b>(resized.Clone());
                    }

                    Mat<Vec4b> overlay = previous.Clone();
                    ImageProcessing.ImageOverlay(orgTexture, ref overlay);
                    Model.TextureImages[key] = overlay;
                    previous.Dispose();
                    orgTexture.Dispose();
                }
                else
                {
                    Mat<Vec4b> orgTexture = source.LoadImage(texturePath);

                    // カラーを乗算する
                    if (color != "")
                    {
                        ImageProcessing.ImageMultiply(color, ref orgTexture);
                    }

                    // 新しいテクスチャを追加
                    Model.AddTexureImages(key, orgTexture);
                }
            }

            return;
        }

        /// <summary>
        /// アイテム名からアイテムIDを取得
        /// </summary>
        /// <param name="itemName">アイテム名</param>
        /// <returns>アイテムID</returns>
        public string GetItemID(string itemName)
        {
            // アイテム名からアイテムIDを取得
            var item = _itemTypeList.FirstOrDefault(x => x.Value.Name == itemName);
            if (item.Equals(default(KeyValuePair<string, ItemInfo>)))
            {
                return "";
            }

            return item.Key;
        }

        /// <summary>
        /// アイテムIDからアイテム名を取得
        /// </summary>
        /// <param name="itemID">アイテムID</param>
        /// <returns>アイテム名</returns>
        public string GetItemName(string itemID)
        {
            // アイテムIDからアイテム名を取得
            if (_itemTypeList.ContainsKey(itemID))
            {
                return _itemTypeList[itemID].Name;
            }

            return "";
        }

        /// <summary>
        /// 指定されたアイテムIDが存在するか確認する。
        /// </summary>
        /// <param name="itemID"></param>
        /// <returns></returns>
        public bool ExsistsItemID(string itemID)
        {
            // アイテムIDが存在するか確認
            return _itemTypeList.ContainsKey(itemID);
        }

        /// <summary>
        /// 指定されたアイテム名が存在するか確認する。
        /// </summary>
        /// <param name="itemName"></param>
        /// <returns></returns>
        public bool ExistsItemName(string itemName)
        {
            // アイテム名が存在するか確認
            var item = _itemTypeList.FirstOrDefault(x => x.Value.Name == itemName);
            if (item.Equals(default(KeyValuePair<string, ItemInfo>)))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Jarファイル内の言語ファイルからアイテムIDを抽出します。
        /// </summary>
        /// <returns>アイテムIDとそのタイプのマッピング。</returns>
        private Dictionary<string, ItemInfo> GetItemIDs()
        {
            // 言語ファイルを読み込む
            Dictionary<string, string> lang = JsonLoad<Dictionary<string, string>>($"assets/{NameSpace}/lang/en_us.json");
            Dictionary<string, string> otherLang;
            if (LanguageCode != "en_us")
            {
                // 他の言語ファイルを読み込む
                if (NameSpace == "minecraft")
                {
                    otherLang = CommonLib.ReadJson<Dictionary<string, string>>(GenerateResourcePath());
                }
                else
                {
                    otherLang = JsonLoad<Dictionary<string, string>>($"assets/{NameSpace}/lang/{LanguageCode}.json");
                }
            }
            else
            {
                // 英語以外の言語ファイルがない場合は、英語の言語ファイルをコピー
                otherLang = new Dictionary<string, string>(lang);
            }

            // 言語ファイルからアイテムIDを抽出（block.<名前空間>. / item.<名前空間>. で始まるキー。
            // lore.block.<名前空間>.<名前> のように途中に含むキーを拾うと、ID が作れず例外になる）
            Regex rx = new Regex($@"^(block|item)\.{Regex.Escape(NameSpace)}\.", RegexOptions.Compiled);
            var filteredItems = lang.Keys.Where(x => rx.IsMatch(x)).ToList();

            // 1.21.4以降はitems配下のアイテムモデルでフィルタリングする
            if (CommonLib.CompareVersion(Version, "1.21.3") == 1)
            {
                var itemList = GetFileList($"assets/{NameSpace}/items");
                filteredItems = filteredItems.Where(x => itemList.Contains($"{rx.Replace(x, "")}.json")).ToList();
            }

            // アイテムリスト作成
            Dictionary<string, ItemInfo> itemTypeList = new Dictionary<string, ItemInfo>();
            foreach (string item in filteredItems)
            {
                // アイテムIDを抽出
                string itemID = rx.Replace(item, $"{NameSpace}:").Split('.')[0];
                if (itemTypeList.ContainsKey(itemID))
                {
                    continue;
                }

                // アイテムIDとそのタイプを追加
                itemTypeList.Add(itemID, new ItemInfo(item.Contains($"block.{NameSpace}") ? "block" : "item", otherLang[item]));
            }

            // アイテムIDをソートして返す
            return itemTypeList.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value);
        }

        /// <summary>
        /// カラーパレットセットをロードする。
        /// </summary>
        /// <returns>カラーパレットセットのリスト</returns>
        private Dictionary<string, Dictionary<string, object>> LoadColorSetList()
        {
            // カラーパレットセットを読み込む
            var assembly = System.Reflection.Assembly.GetExecutingAssembly();
            using (Stream? stream = assembly.GetManifestResourceStream("MCModelRenderer.Resources.colorset.json"))
            {
                if (stream != null)
                {
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        return CommonLib.DeserializeJson<Dictionary<string, Dictionary<string, object>>>(reader.ReadToEnd());
                    }
                }
            }

            return new Dictionary<string, Dictionary<string, object>>();
        }

        /// <summary>
        /// リソースの場所（例: minecraft:block/stone）から、ファイルがある jar の読み込み部品と、jar の中のパスを求める。
        /// </summary>
        /// <remarks>
        /// <see cref="NameSpaceResolver"/> が無いときは、今までどおり自分の名前空間の接頭辞だけを外し、自分の jar の自分の名前空間から読む。
        /// </remarks>
        /// <param name="location">リソースの場所</param>
        /// <param name="folder">assets/&lt;名前空間&gt;/ の下のフォルダ（models、textures）</param>
        /// <param name="extension">拡張子（.json、.png）</param>
        /// <returns>読み込み部品とパス。ほかの名前空間で、その jar が無いときは null</returns>
        private (JarLoader Source, string Path)? ResolveLocation(string location, string folder, string extension)
        {
            if (NameSpaceResolver == null)
            {
                return (this, $"assets/{NameSpace}/{folder}/{location.Replace($"{NameSpace}:", "")}{extension}");
            }

            int colon = location.IndexOf(':');
            string nameSpace = colon < 0 ? "minecraft" : location.Substring(0, colon);
            string path = colon < 0 ? location : location.Substring(colon + 1);
            JarLoader? source = (nameSpace == NameSpace) ? this : NameSpaceResolver(nameSpace);
            if (source == null)
            {
                return null;
            }

            return (source, $"assets/{nameSpace}/{folder}/{path}{extension}");
        }

        /// <summary>
        /// 指定されたテクスチャ名に対応する色を取得する。
        /// </summary>
        /// <param name="nameSpace">テクスチャの名前空間</param>
        /// <param name="textureName">テクスチャ名（名前空間を除いたもの。例: block/grass_block_top）</param>
        /// <returns>乗算する色（RRGGBB）。無いときは空文字</returns>
        private string GetTextureColor(string nameSpace, string textureName)
        {
            // 名前空間が存在しない場合は空文字列を返す
            if (!_colorSetList.ContainsKey(nameSpace))
            {
                return "";
            }

            // カラーパレットセットからテクスチャの色を取得
            var colorSet = _colorSetList[nameSpace].FirstOrDefault(x => x.Key == textureName);
            if (colorSet.Equals(default(KeyValuePair<string, object>)))
            {
                return "";
            }

            // 色の値が文字列型であることを確認
            string color = colorSet.Value.ToString() ?? "";
            if (color.Length == 6)
            {
                return color;
            }

            // 色の値がJSON形式である場合、デシリアライズして取得
            string itemName = ItemID.Replace($"{NameSpace}:", "");
            var spawnEggColor = CommonLib.DeserializeJson<Dictionary<string, string>>(color);
            var spawnEggColorSet = spawnEggColor.FirstOrDefault(x => x.Key == itemName);
            if (spawnEggColorSet.Equals(default(KeyValuePair<string, string>)))
            {
                return "";
            }

            return spawnEggColorSet.Value;
        }
    }
}
