using System.Globalization;
using MCALib.Resources;

namespace MCLibsTests.Helpers
{
    /// <summary>
    /// <see cref="MCAStrings.Culture"/>（MCALib の表示言語）を書き換えるテストのコレクション。
    /// 表示言語はプロセス全体で共有される静的状態のため、このコレクションに所属するテストクラスは並列実行しない
    /// （並列実行しないコレクションは他のテストと同時に走らないため、既定の日本語を前提にした他のテストにも影響しない）。
    /// </summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public class MCAStringsCultureCollection
    {
        /// <summary>
        /// コレクション名
        /// </summary>
        public const string Name = "MCAStringsCulture";
    }

    /// <summary>
    /// テスト中だけ <see cref="MCAStrings.Culture"/> を切り替え、Dispose 時に元へ戻す。
    /// </summary>
    /// <remarks>
    /// 使用するテストクラスには <c>[Collection(MCAStringsCultureCollection.Name)]</c> を付けること。
    /// </remarks>
    public sealed class MCAStringsCultureScope : IDisposable
    {
        /// <summary>
        /// 切り替え前の表示言語
        /// </summary>
        private readonly CultureInfo? _original;

        /// <summary>
        /// 表示言語を指定した言語に切り替える。
        /// </summary>
        /// <param name="cultureName">切り替える言語（"ja"、"en" など）。null は未指定（日本語）</param>
        public MCAStringsCultureScope(string? cultureName)
        {
            _original = MCAStrings.Culture;
            MCAStrings.Culture = cultureName == null ? null : new CultureInfo(cultureName);
        }

        /// <summary>
        /// 表示言語を元に戻す。
        /// </summary>
        public void Dispose()
        {
            MCAStrings.Culture = _original;
        }
    }
}
