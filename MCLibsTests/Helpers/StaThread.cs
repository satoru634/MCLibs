using System.Runtime.ExceptionServices;
using System.Threading;

namespace MCLibsTests.Helpers
{
    /// <summary>
    /// WPF の要素を使うテストを、STA スレッドで動かすためのヘルパー
    /// </summary>
    public static class StaThread
    {
        /// <summary>
        /// 処理を新しい STA スレッドで実行し、終わるまで待つ。処理の例外は、呼び出し元にそのまま投げ直す。
        /// </summary>
        /// <param name="action">実行する処理</param>
        public static void Run(Action action)
        {
            ExceptionDispatchInfo? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    error = ExceptionDispatchInfo.Capture(e);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            error?.Throw();
        }
    }
}
