namespace MCToolsCommonLib.Common
{
    /// <summary>
    /// 翻訳文を <see cref="JsonTextComponent.SplitTemplate"/> で分けた1つの部分
    /// </summary>
    /// <param name="Text">文字の部分の文字列（引数の部分は空）</param>
    /// <param name="ArgumentIndex">引数の部分の、引数の番号（0 から）。文字の部分は null</param>
    public readonly record struct TextTemplatePart(string Text, int? ArgumentIndex);
}
