namespace MCALib.Data
{
    /// <summary>
    /// 出来事の記録の文の1つの部分（つなげると文になる。名前をリンクにするときに使う）
    /// </summary>
    /// <param name="Text">文字列</param>
    /// <param name="Person">この部分が名前のとき、その人。それ以外は null</param>
    public sealed record CivilRegistryTextPart(string Text, CivilRegistryPerson? Person = null);
}
