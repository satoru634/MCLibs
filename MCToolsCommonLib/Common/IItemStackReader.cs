using fNbt;
using MCToolsCommonLib.BaseData;

namespace MCToolsCommonLib.Common
{
    /// <summary>
    /// アイテムの NBT を <see cref="ItemStackInfo"/> にする読み取り。アイテムの NBT の形式は Minecraft のバージョンで変わるため、形式ごとに作る。
    /// </summary>
    /// <remarks>
    /// ワールドの Minecraft のバージョンに合うものは <see cref="ItemStackReaders.ForMinecraftVersion"/> で選ぶ。
    /// </remarks>
    public interface IItemStackReader
    {
        /// <summary>
        /// アイテムの NBT を読む。
        /// </summary>
        /// <param name="item">アイテムの NBT（compound。null でもよい）</param>
        /// <returns>アイテムの情報。空のスロット（<c>{}</c>、空気、個数が 0 以下）や compound でないときは null</returns>
        ItemStackInfo? Read(NbtTag? item);
    }
}
