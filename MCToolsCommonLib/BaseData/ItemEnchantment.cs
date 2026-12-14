namespace MCToolsCommonLib.BaseData
{
    /// <summary>
    /// アイテムに付いているエンチャント1つ分（ID とレベル）
    /// </summary>
    public class ItemEnchantment
    {
        /// <summary>
        /// エンチャントの ID（名前空間付き。例: <c>minecraft:protection</c>）
        /// </summary>
        public string Id { get; set; }

        /// <summary>
        /// レベル
        /// </summary>
        public int Level { get; set; }

        /// <summary>
        /// デフォルトコンストラクタ
        /// </summary>
        public ItemEnchantment()
        {
            Id = "";
            Level = 0;
        }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="id">エンチャントの ID</param>
        /// <param name="level">レベル</param>
        public ItemEnchantment(string id, int level)
        {
            Id = id;
            Level = level;
        }

        /// <summary>
        /// コピーコンストラクタ
        /// </summary>
        /// <param name="enchantment">コピー元</param>
        public ItemEnchantment(ItemEnchantment enchantment)
        {
            Id = enchantment.Id;
            Level = enchantment.Level;
        }
    }
}
