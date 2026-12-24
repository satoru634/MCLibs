namespace MCALib.Data
{
    /// <summary>
    /// CSV の末尾に足す列（利用側が持つデータ。例: ツールで付けたメモ・☆・タグ）
    /// </summary>
    /// <remarks>
    /// <see cref="MCAVillagerInfoMap"/>・<see cref="VillageInfoMap"/> に渡すと、決まった列の後ろに、渡した順で足す。
    /// </remarks>
    /// <typeparam name="T">1行のデータの型（村人は <see cref="MCAVillagerInfo"/>、村は <see cref="VillageInfo"/>）</typeparam>
    /// <param name="Name">列の名前（ヘッダー）</param>
    /// <param name="GetValue">1行のデータから値の文字列を求める処理（null を返したら空にする）</param>
    public sealed record CsvExtraColumn<T>(string Name, Func<T, string?> GetValue);
}
