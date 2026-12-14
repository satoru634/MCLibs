namespace MCToolsCommonLib.BaseData
{
    /// <summary>
    /// アイテム1つ分（1 スロット分）の情報
    /// </summary>
    /// <remarks>
    /// アイテムの NBT の形式は Minecraft のバージョンで変わるため、NBT からは
    /// <see cref="Common.IItemStackReader"/> を通して作る（<see cref="Common.ItemStackReaders"/>）。
    /// MCALib の中間キャッシュ（JSON）にも保存されるため、項目を変えたら MCALib の
    /// <c>VillagerInfoGenerator.CacheSchemaVersion</c> を上げる。
    /// </remarks>
    public class ItemStackInfo
    {
        /// <summary>
        /// アイテムの ID（例: <c>minecraft:bread</c>）
        /// </summary>
        public string Id { get; set; }

        /// <summary>
        /// 個数
        /// </summary>
        public int Count { get; set; }

        /// <summary>
        /// アイテムの追加データ（1.20.1 の <c>tag</c>）を文字列にしたもの（<c>{Damage:3,...}</c>）。無いときは空文字
        /// </summary>
        public string Tag { get; set; }

        /// <summary>
        /// 金床などで付けた名前（JSON テキストから取り出した文字列）。付けていないときは空文字
        /// </summary>
        public string CustomName { get; set; }

        /// <summary>
        /// エンチャントの一覧（付いている順）
        /// </summary>
        /// <remarks>
        /// エンチャントの本では、本に記録したエンチャント（1.20.1 の <c>StoredEnchantments</c>）を入れる。
        /// </remarks>
        public List<ItemEnchantment> Enchantments { get; set; }

        /// <summary>
        /// 耐久値の減り（0 は減っていない）
        /// </summary>
        public int Damage { get; set; }

        /// <summary>
        /// デフォルトコンストラクタ
        /// </summary>
        public ItemStackInfo()
        {
            Id = "";
            Count = 0;
            Tag = "";
            CustomName = "";
            Enchantments = new List<ItemEnchantment>();
            Damage = 0;
        }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="id">アイテムの ID</param>
        /// <param name="count">個数</param>
        public ItemStackInfo(string id, int count) : this()
        {
            Id = id;
            Count = count;
        }

        /// <summary>
        /// コピーコンストラクタ
        /// </summary>
        /// <param name="item">コピー元</param>
        public ItemStackInfo(ItemStackInfo item)
        {
            Id = item.Id;
            Count = item.Count;
            Tag = item.Tag;
            CustomName = item.CustomName;
            Enchantments = item.Enchantments.Select(enchantment => new ItemEnchantment(enchantment)).ToList();
            Damage = item.Damage;
        }
    }
}
