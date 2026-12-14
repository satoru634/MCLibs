using fNbt;
using MCToolsCommonLib.BaseData;

namespace MCToolsCommonLib.Common
{
    /// <summary>
    /// 1.20.4 までのアイテムの NBT（<c>id</c>・<c>Count</c>・<c>tag</c> の形式）の読み取り
    /// </summary>
    /// <remarks>
    /// <code>
    /// { id: "minecraft:iron_sword", Count: 1b,
    ///   tag: { Damage: 3, display: { Name: '{"text":"名前"}' }, Enchantments: [{ id: "minecraft:sharpness", lvl: 2s }] } }
    /// </code>
    /// 値は Minecraft 1.20.1 と同じ規則で読む（エンチャントの ID に名前空間が無ければ <c>minecraft:</c>、レベルは 0〜255 に丸める）。
    /// </remarks>
    public class TagItemStackReader : IItemStackReader
    {
        /// <summary>
        /// 空気（空のスロット）のアイテム ID
        /// </summary>
        public const string AirId = "minecraft:air";

        /// <summary>
        /// 名前空間が無い ID に付ける名前空間
        /// </summary>
        public const string DefaultNamespace = "minecraft";

        /// <summary>
        /// エンチャントのレベルの最大値（Minecraft 1.20.1 の <c>EnchantmentHelper</c> と同じ）
        /// </summary>
        public const int MaxEnchantmentLevel = 255;

        /// <summary>
        /// エンチャントの本のアイテム ID（エンチャントを <c>StoredEnchantments</c> に持つ）
        /// </summary>
        public const string EnchantedBookId = "minecraft:enchanted_book";

        /// <summary>
        /// 共有のインスタンス（状態を持たない）
        /// </summary>
        public static TagItemStackReader Instance { get; } = new TagItemStackReader();

        /// <inheritdoc/>
        /// <remarks>
        /// <c>Count</c> が無いときは 1.20.5 以降の <c>count</c> を読み、それも無ければ 1 とする（<see cref="CommonLib.GetItemInfo"/> と同じ）。
        /// エンチャントは <c>tag.Enchantments</c> から読む。エンチャントの本（<see cref="EnchantedBookId"/>）だけは <c>tag.StoredEnchantments</c> から読む。
        /// </remarks>
        public ItemStackInfo? Read(NbtTag? item)
        {
            if (item is not NbtCompound compound)
            {
                return null;
            }

            string id = NbtValueReader.GetString(compound, "id");
            int count = NbtValueReader.GetInt(compound, "Count", NbtValueReader.GetInt(compound, "count", 1));
            if (string.IsNullOrEmpty(id) || (id == AirId) || (count <= 0))
            {
                return null;
            }

            ItemStackInfo info = new ItemStackInfo(id, count);
            NbtCompound? tag = NbtValueReader.GetCompound(compound, "tag");
            if (tag == null)
            {
                return info;
            }

            info.Tag = CommonLib.GenerateDataTagCompound(tag);
            info.Damage = NbtValueReader.GetInt(tag, "Damage");
            info.CustomName = JsonTextComponent.ToPlainText(NbtValueReader.GetString(NbtValueReader.GetCompound(tag, "display"), "Name"));
            // エンチャントの本は、付いているエンチャントではなく本に記録したエンチャント（StoredEnchantments）を読む
            string enchantmentsKey = (id == EnchantedBookId) ? "StoredEnchantments" : "Enchantments";
            info.Enchantments = ReadEnchantments(NbtValueReader.GetList(tag, enchantmentsKey));
            return info;
        }

        /// <summary>
        /// エンチャントの一覧を読む。ID が無いものは読み飛ばす。
        /// </summary>
        /// <param name="enchantments">エンチャントのリスト（無いときは null）</param>
        /// <returns>エンチャントの一覧</returns>
        private static List<ItemEnchantment> ReadEnchantments(NbtList? enchantments)
        {
            List<ItemEnchantment> result = new List<ItemEnchantment>();
            if (enchantments == null)
            {
                return result;
            }

            foreach (NbtTag enchantment in enchantments)
            {
                string id = NbtValueReader.GetString(enchantment, "id");
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                int level = Math.Clamp(NbtValueReader.GetInt(enchantment, "lvl"), 0, MaxEnchantmentLevel);
                result.Add(new ItemEnchantment(AddDefaultNamespace(id), level));
            }

            return result;
        }

        /// <summary>
        /// 名前空間が無い ID に <c>minecraft:</c> を付ける。
        /// </summary>
        /// <param name="id">ID</param>
        /// <returns>名前空間付きの ID</returns>
        private static string AddDefaultNamespace(string id)
        {
            return id.Contains(':') ? id : $"{DefaultNamespace}:{id}";
        }
    }
}
