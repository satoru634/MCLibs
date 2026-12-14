namespace MCToolsCommonLib.Common
{
    /// <summary>
    /// Minecraft のバージョンに合うアイテムの読み取り（<see cref="IItemStackReader"/>）を選ぶ。
    /// </summary>
    public static class ItemStackReaders
    {
        /// <summary>
        /// アイテムの NBT が <c>count</c>・<c>components</c> の形式に変わったバージョン
        /// </summary>
        public const string ComponentsFormatVersion = "1.20.5";

        /// <summary>
        /// Minecraft のバージョンに合うアイテムの読み取りを返す。
        /// </summary>
        /// <remarks>
        /// 今は 1.20.4 までの形式（<see cref="TagItemStackReader"/>）だけを作っている。
        /// 1.20.5 以降（<see cref="ComponentsFormatVersion"/>）とバージョンが分からないときも同じものを返す。
        /// <see cref="TagItemStackReader"/> は <c>count</c> も読むので個数は分かるが、<c>components</c>（名前・エンチャント・耐久値）は読めない。
        /// </remarks>
        /// <param name="minecraftVersion">Minecraft のバージョン（level.dat の <c>Data.Version.Name</c>。例: <c>1.20.1</c>）</param>
        /// <returns>アイテムの読み取り</returns>
        public static IItemStackReader ForMinecraftVersion(string? minecraftVersion)
        {
            return TagItemStackReader.Instance;
        }
    }
}
