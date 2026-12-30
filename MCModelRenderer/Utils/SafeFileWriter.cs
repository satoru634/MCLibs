using System.IO;

namespace MCModelRenderer.Utils
{
    /// <summary>
    /// キャッシュのファイルを保存する（書き途中のファイルを残さず、ファイルが少しの間だけ使用中でも試し直す）
    /// </summary>
    internal static class SafeFileWriter
    {
        /// <summary>
        /// 使用中のファイルの保存・削除を試す回数
        /// </summary>
        public const int Attempts = 10;

        /// <summary>
        /// 使用中のファイルの保存・削除を試し直すまでの時間（ミリ秒）
        /// </summary>
        public const int RetryDelay = 50;

        /// <summary>
        /// ファイルが使用中で保存・削除に失敗し、試し直す直前に、そのファイルのパスを知らせる（テスト用）。
        /// </summary>
        public static event Action<string>? Retrying;

        /// <summary>
        /// ファイルに保存する（フォルダが無ければ作り、一時ファイルに書いてから置き換える）。
        /// </summary>
        /// <param name="path">保存先</param>
        /// <param name="data">内容</param>
        public static void Write(string path, byte[] data)
        {
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string temporary = path + ".tmp";
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.WriteAllBytes(temporary, data);
                    File.Move(temporary, path, true);
                    return;
                }
                catch (IOException ex) when (IsFileInUse(ex) && (attempt < Attempts))
                {
                    WaitForRetry([path]);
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
        public static bool IsFileInUse(IOException exception)
        {
            return (exception.HResult & 0xFFFF) is 32 or 33;
        }

        /// <summary>
        /// 試し直すことを知らせて、少し待つ。
        /// </summary>
        /// <param name="paths">使用中のファイル</param>
        public static void WaitForRetry(IReadOnlyList<string> paths)
        {
            foreach (string path in paths)
            {
                Retrying?.Invoke(path);
            }

            Thread.Sleep(RetryDelay);
        }
    }
}
