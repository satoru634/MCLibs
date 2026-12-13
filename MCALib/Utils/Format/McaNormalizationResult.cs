using fNbt;
using MCALib.Data;

namespace MCALib.Utils.Format
{
    /// <summary>
    /// <see cref="McaEntityNormalizer.Normalize"/> の結果
    /// </summary>
    /// <param name="Data">変換後の NBT（C 形式のキーを持つ。元の NBT のコピーで、元のデータとは独立している）</param>
    /// <param name="SourceFormat">変換前の形式</param>
    /// <param name="SourcePersonalityName">
    /// 変換前の性格の名前（A・B 形式の性格の名前。<c>witty</c> など小文字で、名前空間 <c>mca</c> は付けない）。
    /// 性格の表示名を、変換前の名前で引くときに使う。C 形式・未知の形式、または性格のキーが無いときは空文字。
    /// </param>
    public sealed record McaNormalizationResult(NbtCompound Data, McaDataFormat SourceFormat, string SourcePersonalityName);
}
