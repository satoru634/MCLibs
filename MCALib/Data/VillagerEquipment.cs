using fNbt;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;

namespace MCALib.Data
{
    /// <summary>
    /// 村人の装備（手に持っているもの・身に着けているもの）
    /// </summary>
    /// <remarks>
    /// <c>HandItems</c> は [メインハンド, オフハンド]、<c>ArmorItems</c> は [足, 脚, 胴, 頭] の順のリスト（バニラのキー）。
    /// 空のスロット（<c>{}</c>）や、リストに無いスロットは null。
    /// 装備しているアイテムは、インベントリにも入っていることがある。
    /// </remarks>
    public class VillagerEquipment
    {
        /// <summary>
        /// メインハンド
        /// </summary>
        public ItemStackInfo? MainHand { get; set; }

        /// <summary>
        /// オフハンド
        /// </summary>
        public ItemStackInfo? OffHand { get; set; }

        /// <summary>
        /// 頭
        /// </summary>
        public ItemStackInfo? Head { get; set; }

        /// <summary>
        /// 胴
        /// </summary>
        public ItemStackInfo? Chest { get; set; }

        /// <summary>
        /// 脚
        /// </summary>
        public ItemStackInfo? Legs { get; set; }

        /// <summary>
        /// 足
        /// </summary>
        public ItemStackInfo? Feet { get; set; }

        /// <summary>
        /// デフォルトコンストラクタ（何も装備していない）
        /// </summary>
        public VillagerEquipment()
        {
        }

        /// <summary>
        /// コピーコンストラクタ
        /// </summary>
        /// <param name="equipment">コピー元</param>
        public VillagerEquipment(VillagerEquipment equipment)
        {
            MainHand = Copy(equipment.MainHand);
            OffHand = Copy(equipment.OffHand);
            Head = Copy(equipment.Head);
            Chest = Copy(equipment.Chest);
            Legs = Copy(equipment.Legs);
            Feet = Copy(equipment.Feet);
        }

        /// <summary>
        /// 村人の NBT（<c>HandItems</c>・<c>ArmorItems</c>）から装備を読む。
        /// </summary>
        /// <param name="data">村人の NBT</param>
        /// <param name="itemReader">アイテムの読み取り</param>
        public VillagerEquipment(NbtCompound data, IItemStackReader itemReader)
        {
            NbtList? handItems = NbtValueReader.GetList(data, "HandItems");
            MainHand = ReadSlot(handItems, 0, itemReader);
            OffHand = ReadSlot(handItems, 1, itemReader);

            NbtList? armorItems = NbtValueReader.GetList(data, "ArmorItems");
            Feet = ReadSlot(armorItems, 0, itemReader);
            Legs = ReadSlot(armorItems, 1, itemReader);
            Chest = ReadSlot(armorItems, 2, itemReader);
            Head = ReadSlot(armorItems, 3, itemReader);
        }

        /// <summary>
        /// 何か装備しているかどうかを返す。
        /// </summary>
        /// <returns>1つでも装備していれば true</returns>
        public bool HasAny()
        {
            return (MainHand != null) || (OffHand != null) || (Head != null) || (Chest != null) || (Legs != null) || (Feet != null);
        }

        /// <summary>
        /// リストの指定した位置のスロットを読む。
        /// </summary>
        /// <param name="items">アイテムのリスト（無いときは null）</param>
        /// <param name="index">位置</param>
        /// <param name="itemReader">アイテムの読み取り</param>
        /// <returns>アイテム。空のスロットやリストに無いときは null</returns>
        private static ItemStackInfo? ReadSlot(NbtList? items, int index, IItemStackReader itemReader)
        {
            return (items != null) && (index < items.Count) ? itemReader.Read(items[index]) : null;
        }

        /// <summary>
        /// アイテムをコピーする。
        /// </summary>
        /// <param name="item">アイテム（null でもよい）</param>
        /// <returns>コピー</returns>
        private static ItemStackInfo? Copy(ItemStackInfo? item)
        {
            return item != null ? new ItemStackInfo(item) : null;
        }
    }
}
