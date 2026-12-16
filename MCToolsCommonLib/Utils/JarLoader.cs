using MCToolsCommonLib.Common;
using Nett;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Controls.Primitives;
using Windows.Globalization;

namespace MCToolsCommonLib.Utils
{
    /// <summary>
    /// JARファイルを操作するためのユーティリティクラス
    /// </summary>
    public class JarLoader
    {
        /// <summary>
        /// JARファイルのパスを格納するプロパティ
        /// </summary>
        protected string JarPath { get; set; }

        /// <summary>
        /// 言語設定を保持するプロパティ
        /// </summary>
        protected string LanguageCode { get; set; }

        /// <summary>
        /// バージョン情報を格納するプロパティ
        /// </summary>
        protected string Version { get; set; }

        /// <summary>
        /// 属性ファイルのパスを格納するプロパティ
        /// </summary>
        protected string AttrPath { get; set; }

        /// <summary>
        /// 名前空間を格納するプロパティ
        /// </summary>
        protected string NameSpace { get; set; }

        /// <summary>
        /// 指定されたJARファイルのパスを使用して新しいインスタンスを初期化する。
        /// </summary>
        /// <param name="jarPath">JARファイルのパス</param>
        public JarLoader(string jarPath, string languageCode, string version = "")
        {
            JarPath = jarPath;
            LanguageCode = languageCode;
            Version = version;
            AttrPath = Path.Combine(Path.GetDirectoryName(jarPath) ?? "", Path.GetFileNameWithoutExtension(jarPath)) + ".json";
            NameSpace = GetNameSpace();
        }

        /// <summary>
        /// デフォルトの値を使用して新しいインスタンスを初期化する。
        /// </summary>
        public JarLoader()
        {
            JarPath = "";
            LanguageCode = "";
            Version = "";
            AttrPath = "";
            NameSpace = "";
        }

        /// <summary>
        /// mincraftのパスを取得する。
        /// </summary>
        /// <returns></returns>
        public string GetMincraftPath()
        {
            return CommonLib.GetAncestorDirectory(JarPath, 3);
        }

        /// <summary>
        /// 指定されたパスがJARファイル内に存在するかどうかを確認する。
        /// </summary>
        /// <param name="targetPath"></param>
        /// <returns>存在する場合はtrue、存在しない場合はfalse</returns>
        public bool Exists(string targetPath)
        {
            using (ZipArchive zip = ZipFile.OpenRead(JarPath))
            {
                var found = zip.Entries.Where(entry => entry.FullName == targetPath).ToList();
                if (found.Count == 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// JARファイル内の名前空間を取得する。
        /// </summary>
        /// <returns>名前空間の文字列</returns>
        public string GetNameSpace()
        {
            string nameSpace = "minecraft";
            using (ZipArchive zip = ZipFile.OpenRead(JarPath))
            {
                var found = zip.Entries.Where(entry => entry.FullName == "META-INF/mods.toml").ToList();
                if (found.Count == 0)
                {
                    return nameSpace;
                }

                var toml = Toml.ReadStream(found[0].Open());
                var mods = toml.Get<TomlTableArray>("mods");
                nameSpace = mods[0].Get<string>("modId");
            }

            return nameSpace;
        }

        /// <summary>
        /// 指定されたパスのJSONデータを読み込み、指定された型にデシリアライズする。
        /// </summary>
        /// <typeparam name="T">デシリアライズする型</typeparam>
        /// <param name="targetPath">JSONデータのパス</param>
        /// <returns>デシリアライズされたデータ</returns>
        public T JsonLoad<T>(string targetPath) where T : new()
        {
            T data = new T();
            using (ZipArchive zip = ZipFile.OpenRead(JarPath))
            {
                var found = zip.Entries.Where(entry => entry.FullName == targetPath).ToList();
                if (found.Count == 0)
                {
                    return data;
                }

                data = CommonLib.ReadJson<T>(found[0].Open());
            }

            return data;
        }

        /// <summary>
        /// 指定されたパスのファイルリストを取得する。
        /// </summary>
        /// <param name="basePath">基準パス</param>
        /// <returns>ファイルリスト</returns>
        public List<string> GetFileList(string basePath)
        {
            var filList = new List<string>();
            using (ZipArchive zip = ZipFile.OpenRead(JarPath))
            {
                var entries = zip.Entries.Where(entry => entry.FullName.StartsWith(basePath)).ToList();
                foreach (var entry in entries)
                {
                    // basePathを除去して相対パスを取得
                    string relativePath = entry.FullName.Substring(basePath.Length).TrimStart('/');
                    filList.Add(relativePath);
                }
            }

            return filList;
        }

        /// <summary>
        /// アセットリストのパスを取得する。
        /// </summary>
        /// <returns></returns>
        public string GetAssetListPath()
        {
            var attr = CommonLib.ReadJson<Dictionary<string, object>>(AttrPath);
            var assetIndex = CommonLib.DeserializeJson<Dictionary<string, object>>(attr["assetIndex"].ToString());
            string assetListPath = Path.Combine(GetMincraftPath(), "assets", "indexes", assetIndex["id"].ToString() + ".json");
            return assetListPath;
        }

        /// <summary>
        /// 指定されたパスのフォルダをJARファイルから解凍する。
        /// </summary>
        /// <param name="basePath">基準パス</param>
        /// <param name="unzipBasePath">解凍先基準パス</param>
        /// <returns></returns>
        public string UnzipFolder(string basePath, string unzipBasePath)
        {
            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(JarPath))
                {
                    // 指定されたパスのエントリを取得
                    var entries = zip.Entries.Where(entry => entry.FullName.StartsWith(basePath)).ToList();
                    if (entries.Count == 0)
                    {
                        return $"No entries found for path: {basePath}";
                    }

                    foreach (var entry in entries)
                    {
                        // 出力先のパスを生成
                        string destinationPath = Path.Combine(unzipBasePath, entry.FullName.Substring(basePath.Length).TrimStart('/'));
                        string directoryPath = Path.GetDirectoryName(destinationPath) ?? "";

                        // ディレクトリが存在しない場合は作成
                        if (!Directory.Exists(directoryPath))
                        {
                            Directory.CreateDirectory(directoryPath);
                        }

                        // ファイルを抽出
                        entry.ExtractToFile(destinationPath, true);
                    }
                }
            }
            catch (Exception ex)
            {
                return $"{ex.Message}";
            }

            return "";
        }

        /// <summary>
        /// 指定されたパスの画像データを読み込み、OpenCVのMat形式で返す。
        /// </summary>
        /// <param name="targetPath">画像データのパス</param>
        /// <returns>画像データを格納したMatオブジェクト</returns>
        public Mat<Vec4b> LoadImage(string targetPath)
        {
            Mat<Vec4b> img = new Mat<Vec4b>();
            using (ZipArchive zip = ZipFile.OpenRead(JarPath))
            {
                var found = zip.Entries.Where(entry => entry.FullName == targetPath).ToList();
                if (found.Count == 0)
                {
                    return img;
                }

                using (Stream entryStream = found[0].Open())
                using (MemoryStream memoryStream = new MemoryStream())
                {
                    entryStream.CopyTo(memoryStream);
                    memoryStream.Seek(0, SeekOrigin.Begin);

                    // 画像データをOpenCVのMat形式に変換
                    using var mat = Mat.FromImageData(memoryStream.ToArray(), ImreadModes.Unchanged);
                    if (mat.Type() == MatType.CV_8UC3)
                    {
                        // 3チャンネル(BGR)→4チャンネル(BGRA)へ変換
                        using var mat4 = new Mat();
                        Cv2.CvtColor(mat, mat4, ColorConversionCodes.BGR2BGRA);
                        img = new Mat<Vec4b>(mat4);
                    }
                    else
                    {
                        // 4チャンネル(BGRA)のまま
                        img = new Mat<Vec4b>(mat);
                    }
                }
            }

            return img;
        }

        /// <summary>
        /// リソースのハッシュ値を取得する。
        /// </summary>
        /// <returns>リソースのハッシュ値</returns>
        public string GetResourceHash()
        {
            var assets = CommonLib.ReadJson<Dictionary<string, object>>(GetAssetListPath());
            var assetObjects = CommonLib.DeserializeJson<Dictionary<string, object>>(assets["objects"].ToString());

            // _languageと部分一致するキーを抽出し、リストに格納
            var filteredKeys = assetObjects.Keys
                .Where(key => key.Contains(LanguageCode, StringComparison.OrdinalIgnoreCase))
                .ToList();

            // フィルタリングされたキーが存在しない場合は何もしない
            if (filteredKeys.Count == 0)
            {
                return "";
            }

            // 最初のフィルタリングされたキーを使用して、リソースのハッシュを取得
            var assetObject = CommonLib.DeserializeJson<Dictionary<string, object>>(assetObjects[filteredKeys[0]].ToString());
            return assetObject["hash"].ToString() ?? "";
        }

        /// <summary>
        /// リソースのパスを生成する。
        /// </summary>
        /// <returns>リソースのパス</returns>
        public string GenerateResourcePath()
        {
            string resourcePath = Path.Combine(GetMincraftPath(), "assets", "objects", GetResourceHash().Substring(0, 2), GetResourceHash());
            return resourcePath;
        }

        /// <summary>
        /// 翻訳の既定の言語コード。選んだ言語に無いキーは、Minecraft と同じくこの言語で引く。
        /// </summary>
        public const string DefaultTranslationLanguage = "en_us";

        /// <summary>
        /// 言語コード（<see cref="NormalizeLanguageCode"/> で正規化したもの）ごとの翻訳の表。一度読んだ言語は覚えておく。
        /// </summary>
        private readonly Dictionary<string, Dictionary<string, string>> _translations = new Dictionary<string, Dictionary<string, string>>();

        /// <summary>
        /// 翻訳の表の読み込みを排他するためのオブジェクト
        /// </summary>
        private readonly object _translationLock = new object();

        /// <summary>
        /// 言語キーの翻訳を、このインスタンスの言語（コンストラクタの言語コード）で取得する。
        /// </summary>
        /// <param name="key">言語キー（例: personality.witty）</param>
        /// <returns>翻訳。<see cref="GetTranslation(string, string)"/> と同じ</returns>
        public string? GetTranslation(string key)
        {
            return GetTranslation(key, LanguageCode);
        }

        /// <summary>
        /// 言語キーの翻訳を、指定した言語で取得する。
        /// </summary>
        /// <remarks>
        /// <para>
        /// jar の中の言語ファイル（assets/&lt;名前空間&gt;/lang/&lt;言語コード&gt;.json）をすべて読み、1つの表にする（Minecraft と同じく、名前空間をまたいで引ける）。
        /// 同じキーが複数のファイルにあるときは、jar の名前空間（<see cref="GetNameSpace"/>）のファイルを優先する。
        /// バニラの jar（名前空間 minecraft）の英語以外の言語ファイルは jar に無いので、アセットインデックスから assets/objects のファイルを探して読む。
        /// </para>
        /// <para>
        /// 指定した言語に無いキーは <see cref="DefaultTranslationLanguage"/>（en_us）で引く。
        /// jar・言語ファイルが無い・読めないときは、例外にせず、そのファイルを無いものとして扱う。
        /// </para>
        /// </remarks>
        /// <param name="key">言語キー（例: personality.witty）</param>
        /// <param name="languageCode">言語コード（ja_jp、ja-JP など。<see cref="NormalizeLanguageCode"/> で正規化する）</param>
        /// <returns>翻訳。どちらの言語にも無いときは null</returns>
        public string? GetTranslation(string key, string languageCode)
        {
            string code = NormalizeLanguageCode(languageCode);
            if (GetTranslations(code).TryGetValue(key, out string? text))
            {
                return text;
            }

            if ((code != DefaultTranslationLanguage) && GetTranslations(DefaultTranslationLanguage).TryGetValue(key, out text))
            {
                return text;
            }

            return null;
        }

        /// <summary>
        /// 言語コードを、Minecraft の言語ファイルの名前の形（小文字、区切りは _）にする。
        /// </summary>
        /// <param name="languageCode">言語コード（例: ja-JP）</param>
        /// <returns>正規化した言語コード（例: ja_jp）。空・null のときは <see cref="DefaultTranslationLanguage"/></returns>
        static public string NormalizeLanguageCode(string? languageCode)
        {
            if (string.IsNullOrWhiteSpace(languageCode))
            {
                return DefaultTranslationLanguage;
            }

            return languageCode.Trim().Replace('-', '_').ToLowerInvariant();
        }

        /// <summary>
        /// MOD のバージョンを、jar の META-INF/mods.toml の最初の MOD の version から取得する。
        /// </summary>
        /// <remarks>
        /// version が ${file.jarVersion} のような置き換え前の値のときは、META-INF/MANIFEST.MF の Implementation-Version を使う。
        /// </remarks>
        /// <returns>バージョン（例: 7.6.12+1.20.1）。mods.toml が無い・読めない・version が無いときは空文字</returns>
        public string GetModVersion()
        {
            if (string.IsNullOrEmpty(JarPath) || !File.Exists(JarPath))
            {
                return "";
            }

            try
            {
                using ZipArchive zip = ZipFile.OpenRead(JarPath);
                ZipArchiveEntry? modsToml = zip.GetEntry("META-INF/mods.toml");
                if (modsToml == null)
                {
                    return "";
                }

                TomlTable toml;
                using (Stream stream = modsToml.Open())
                {
                    toml = Toml.ReadStream(stream);
                }

                if (!toml.ContainsKey("mods"))
                {
                    return "";
                }

                TomlTableArray mods = toml.Get<TomlTableArray>("mods");
                if ((mods.Count == 0) || !mods[0].ContainsKey("version"))
                {
                    return "";
                }

                string version = mods[0].Get<string>("version");
                if (version.Contains("${"))
                {
                    version = GetManifestVersion(zip);
                }

                return version.Trim();
            }
            catch (Exception)
            {
                // mods.toml の書き方は MOD ごとに違い、TOML の読み込みの例外の型も決まっていないため、読めなければバージョンなしとする
                return "";
            }
        }

        /// <summary>
        /// META-INF/MANIFEST.MF の Implementation-Version を取得する。
        /// </summary>
        /// <param name="zip">jar</param>
        /// <returns>バージョン。無いときは空文字</returns>
        private static string GetManifestVersion(ZipArchive zip)
        {
            ZipArchiveEntry? manifest = zip.GetEntry("META-INF/MANIFEST.MF");
            if (manifest == null)
            {
                return "";
            }

            using var reader = new StreamReader(manifest.Open());
            const string prefix = "Implementation-Version:";
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return line.Substring(prefix.Length).Trim();
                }
            }

            return "";
        }

        /// <summary>
        /// 言語の翻訳の表を取得する（初めての言語なら読み込む）。
        /// </summary>
        /// <param name="code">正規化した言語コード</param>
        /// <returns>翻訳の表</returns>
        private Dictionary<string, string> GetTranslations(string code)
        {
            lock (_translationLock)
            {
                if (!_translations.TryGetValue(code, out Dictionary<string, string>? table))
                {
                    table = LoadTranslations(code);
                    _translations[code] = table;
                }

                return table;
            }
        }

        /// <summary>
        /// 言語の翻訳の表を、jar（とバニラのアセット）の言語ファイルから作る。
        /// </summary>
        /// <param name="code">正規化した言語コード</param>
        /// <returns>翻訳の表（言語ファイルが無ければ空）</returns>
        private Dictionary<string, string> LoadTranslations(string code)
        {
            var table = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(JarPath) || !File.Exists(JarPath))
            {
                return table;
            }

            // バニラの英語以外の言語ファイルは jar に無く、アセット（assets/objects）にある
            if ((NameSpace == "minecraft") && (code != DefaultTranslationLanguage))
            {
                string? assetPath = FindAssetObjectPath($"minecraft/lang/{code}.json");
                if (assetPath != null)
                {
                    try
                    {
                        using FileStream stream = File.OpenRead(assetPath);
                        MergeTranslations(table, stream);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // 読めないファイルは無いものとして扱う
                    }
                }
            }

            try
            {
                using ZipArchive zip = ZipFile.OpenRead(JarPath);
                string fileName = $"/lang/{code}.json";
                var entries = zip.Entries
                    .Where(entry => entry.FullName.StartsWith("assets/", StringComparison.Ordinal)
                        && entry.FullName.EndsWith(fileName, StringComparison.Ordinal)
                        && (entry.FullName.Count(c => c == '/') == 3))
                    .OrderBy(entry => entry.FullName.Split('/')[1] == NameSpace ? 0 : 1)
                    .ThenBy(entry => entry.FullName, StringComparer.Ordinal)
                    .ToList();
                foreach (ZipArchiveEntry entry in entries)
                {
                    try
                    {
                        using Stream stream = entry.Open();
                        MergeTranslations(table, stream);
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException)
                    {
                        // 圧縮データが壊れているなどで読めないファイルは、そのファイルだけ無いものとして扱い、ほかのファイルは読み続ける。
                        // MergeTranslations はファイルを読み終えてから表に足すので、途中まで読んだ値は表に残らない
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                // 開けない jar は言語ファイルが無いものとして扱う
            }

            return table;
        }

        /// <summary>
        /// 言語ファイル（JSON）の文字列の値を、翻訳の表に足す。表にすでにあるキーは変えない。
        /// </summary>
        /// <param name="table">翻訳の表</param>
        /// <param name="stream">言語ファイルの内容</param>
        private static void MergeTranslations(Dictionary<string, string> table, Stream stream)
        {
            try
            {
                var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
                using JsonDocument document = JsonDocument.Parse(stream, options);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                // 1つのファイルの中で同じキーが重なったときは、Minecraft と同じく後の値を使う
                var file = new Dictionary<string, string>();
                foreach (JsonProperty property in document.RootElement.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.String)
                    {
                        file[property.Name] = property.Value.GetString() ?? "";
                    }
                }

                foreach (KeyValuePair<string, string> pair in file)
                {
                    table.TryAdd(pair.Key, pair.Value);
                }
            }
            catch (JsonException)
            {
                // JSON として読めないファイルは無いものとして扱う
            }
        }

        /// <summary>
        /// アセットインデックスから、アセットの実体（assets/objects/&lt;ハッシュの先頭2文字&gt;/&lt;ハッシュ&gt;）のパスを探す。
        /// </summary>
        /// <param name="assetKey">アセットのキー（例: minecraft/lang/ja_jp.json）</param>
        /// <returns>パス。バージョン情報・アセットインデックス・キーが無いときは null</returns>
        private string? FindAssetObjectPath(string assetKey)
        {
            try
            {
                if (string.IsNullOrEmpty(AttrPath) || !File.Exists(AttrPath))
                {
                    return null;
                }

                string? indexId;
                using (JsonDocument attr = JsonDocument.Parse(File.ReadAllText(AttrPath)))
                {
                    indexId = GetStringProperty(GetObjectProperty(attr.RootElement, "assetIndex"), "id");
                }

                string indexPath = Path.Combine(GetMincraftPath(), "assets", "indexes", $"{indexId}.json");
                if (string.IsNullOrEmpty(indexId) || !File.Exists(indexPath))
                {
                    return null;
                }

                string? hash;
                using (JsonDocument index = JsonDocument.Parse(File.ReadAllText(indexPath)))
                {
                    hash = GetStringProperty(GetObjectProperty(GetObjectProperty(index.RootElement, "objects"), assetKey), "hash");
                }

                if (string.IsNullOrEmpty(hash) || (hash.Length < 2))
                {
                    return null;
                }

                string path = Path.Combine(GetMincraftPath(), "assets", "objects", hash.Substring(0, 2), hash);
                return File.Exists(path) ? path : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// JSON のオブジェクトから、オブジェクトのプロパティを取得する。
        /// </summary>
        /// <param name="element">JSON の要素（null・オブジェクト以外なら null を返す）</param>
        /// <param name="name">プロパティ名</param>
        /// <returns>プロパティの値。無い・オブジェクトでないときは null</returns>
        private static JsonElement? GetObjectProperty(JsonElement? element, string name)
        {
            if ((element is JsonElement e) && (e.ValueKind == JsonValueKind.Object)
                && e.TryGetProperty(name, out JsonElement value) && (value.ValueKind == JsonValueKind.Object))
            {
                return value;
            }

            return null;
        }

        /// <summary>
        /// JSON のオブジェクトから、文字列のプロパティを取得する。
        /// </summary>
        /// <param name="element">JSON の要素（null・オブジェクト以外なら null を返す）</param>
        /// <param name="name">プロパティ名</param>
        /// <returns>プロパティの値。無い・文字列でないときは null</returns>
        private static string? GetStringProperty(JsonElement? element, string name)
        {
            if ((element is JsonElement e) && (e.ValueKind == JsonValueKind.Object)
                && e.TryGetProperty(name, out JsonElement value) && (value.ValueKind == JsonValueKind.String))
            {
                return value.GetString();
            }

            return null;
        }
    }
}
