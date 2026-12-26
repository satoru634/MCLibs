namespace MCALib.Data
{
    /// <summary>
    /// 出来事の記録に名前が出てくる1人（村人・プレイヤーなど）
    /// </summary>
    /// <param name="Name">名前（後ろに付く状態の表示「 (ついていく)」などは含まない）</param>
    /// <param name="Uuid">UUID（ハイフン区切りの小文字）。結婚・出生の記録には入っていないので空</param>
    public sealed record CivilRegistryPerson(string Name, string Uuid);
}
