using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace MCModelRenderer.Utils
{
    /// <summary>
    /// バニラと MOD の jar から、リソース（assets・data）のファイルを読む（jar を開いたままにして、続けて速く読む）
    /// </summary>
    /// <remarks>
    /// <para>jar は、MOD の ID ではなく、中のフォルダ（<c>assets/&lt;名前空間&gt;</c>・<c>data/&lt;名前空間&gt;</c>）で探す。
    /// ID と違う名前空間を使う MOD や、バニラのファイルを置き換える MOD があるため。同じファイルがあれば、MOD のほうを使う。</para>
    /// <para>開いている間も、jar の置き換え・削除を妨げない。スレッドセーフではない。</para>
    /// </remarks>
    internal sealed class ResourceJars : IDisposable
    {
        /// <summary>
        /// jar のパス（使う順。MOD、バニラの順）
        /// </summary>
        private readonly List<string> _jarPaths;

        /// <summary>
        /// 開いている jar（開けなかったものは null）
        /// </summary>
        private readonly Dictionary<string, ZipArchive?> _archives = [];

        /// <summary>
        /// フォルダ（assets/minecraft など）→ それがある jar のパス（まだ調べていなければ null）
        /// </summary>
        private Dictionary<string, List<string>>? _jarsByFolder;

        /// <summary>
        /// jar の一覧が変わったことを見分けるための値（パス・大きさ・更新日時から作る）
        /// </summary>
        public string Fingerprint { get; }

        /// <summary>
        /// 使用中などで読めない jar があったか（後で読めるようになるかもしれない）
        /// </summary>
        public bool HasReadError { get; private set; }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="vanillaJarPath">バニラの jar のパス（無ければ空文字）</param>
        /// <param name="modsPath">MOD のフォルダ（無ければ空文字）</param>
        public ResourceJars(string vanillaJarPath, string modsPath)
        {
            _jarPaths = [];
            try
            {
                if (Directory.Exists(modsPath))
                {
                    _jarPaths.AddRange(Directory.GetFiles(modsPath, "*.jar").Order(StringComparer.OrdinalIgnoreCase));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                HasReadError = true;
            }

            if (File.Exists(vanillaJarPath))
            {
                _jarPaths.Add(vanillaJarPath);
            }

            var text = new StringBuilder();
            foreach (FileInfo file in _jarPaths.Select(path => new FileInfo(path)).Where(file => file.Exists))
            {
                text.Append(file.FullName).Append('|').Append(file.Length).Append('|').Append(file.LastWriteTimeUtc.Ticks).Append('\n');
            }

            Fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        }

        /// <summary>
        /// ファイルを読む。
        /// </summary>
        /// <param name="path">jar の中のパス（assets/minecraft/textures/block/stone.png など）</param>
        /// <returns>内容。どの jar にも無い・読めないときは null</returns>
        public byte[]? Read(string path)
        {
            _jarsByFolder ??= FindFolders();
            if (!_jarsByFolder.TryGetValue(GetFolder(path), out List<string>? jarPaths))
            {
                return null;
            }

            foreach (string jarPath in jarPaths)
            {
                try
                {
                    if (Open(jarPath)?.GetEntry(path) is not ZipArchiveEntry entry)
                    {
                        continue;
                    }

                    using Stream stream = entry.Open();
                    using var memory = new MemoryStream();
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
                catch (InvalidDataException)
                {
                    // 壊れたファイルは、無いものとして扱う
                }
                catch (IOException)
                {
                    HasReadError = true;
                }
            }

            return null;
        }

        /// <summary>
        /// 開いている jar を閉じる。
        /// </summary>
        public void Dispose()
        {
            foreach (ZipArchive? archive in _archives.Values)
            {
                archive?.Dispose();
            }

            _archives.Clear();
        }

        /// <summary>
        /// jar の中のパスから、先頭の2つのフォルダ（assets/minecraft など）を取り出す。
        /// </summary>
        private static string GetFolder(string path)
        {
            int first = path.IndexOf('/');
            int second = (first < 0) ? -1 : path.IndexOf('/', first + 1);
            return (second < 0) ? "" : path[..second];
        }

        /// <summary>
        /// すべての jar を開き、どのフォルダがどの jar にあるかを調べる（メモリを使いすぎないよう、調べた jar は閉じる）。
        /// </summary>
        private Dictionary<string, List<string>> FindFolders()
        {
            Dictionary<string, List<string>> result = [];
            foreach (string jarPath in _jarPaths)
            {
                using ZipArchive? archive = OpenArchive(jarPath);
                if (archive == null)
                {
                    continue;
                }

                IEnumerable<string> folders = archive.Entries.Select(entry => GetFolder(entry.FullName)).Distinct()
                    .Where(folder => folder.StartsWith("assets/", StringComparison.Ordinal) || folder.StartsWith("data/", StringComparison.Ordinal));
                foreach (string folder in folders)
                {
                    if (!result.TryGetValue(folder, out List<string>? jarPaths))
                    {
                        result[folder] = jarPaths = [];
                    }

                    jarPaths.Add(jarPath);
                }
            }

            return result;
        }

        /// <summary>
        /// jar を開く（開いてあれば、それを返す）。
        /// </summary>
        private ZipArchive? Open(string jarPath)
        {
            if (!_archives.TryGetValue(jarPath, out ZipArchive? archive))
            {
                archive = OpenArchive(jarPath);
                _archives[jarPath] = archive;
            }

            return archive;
        }

        /// <summary>
        /// jar を新しく開く。
        /// </summary>
        /// <returns>jar。壊れている・使用中などで開けないときは null</returns>
        private ZipArchive? OpenArchive(string jarPath)
        {
            FileStream? stream = null;
            try
            {
                stream = new FileStream(jarPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                _ = archive.Entries.Count;   // 一覧が壊れていれば、ここで例外になる
                return archive;
            }
            catch (InvalidDataException)
            {
                // 壊れた jar は、無いものとして扱う
                stream?.Dispose();
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                stream?.Dispose();
                HasReadError = true;
                return null;
            }
        }
    }
}
