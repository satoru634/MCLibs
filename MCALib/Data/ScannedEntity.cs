using fNbt;

namespace MCALib.Data
{
    /// <summary>
    /// <see cref="Utils.EntityScanner"/> が見つけたエンティティ1体
    /// </summary>
    public sealed class ScannedEntity
    {
        /// <summary>
        /// エンティティ ID（例: <c>minecraft:iron_golem</c>。NBT の <c>id</c>。無ければ空）
        /// </summary>
        public required string Id { get; init; }

        /// <summary>
        /// UUID（ハイフン区切りの小文字。NBT の <c>UUID</c> が int[4] でなければ空）
        /// </summary>
        public required string Uuid { get; init; }

        /// <summary>
        /// 名前（名札などで付けた固有名 <c>CustomName</c> を、装飾を除いた文字にしたもの。
        /// MCA の村人は村人の名前（<c>villagerName</c>）で、無ければ固有名。どちらも無ければ空）
        /// </summary>
        public required string Name { get; init; }

        /// <summary>
        /// X 座標（NBT の <c>Pos</c>）
        /// </summary>
        public required double X { get; init; }

        /// <summary>
        /// Y 座標（NBT の <c>Pos</c>）
        /// </summary>
        public required double Y { get; init; }

        /// <summary>
        /// Z 座標（NBT の <c>Pos</c>）
        /// </summary>
        public required double Z { get; init; }

        /// <summary>
        /// 乗り物のエンティティ ID（乗っていなければ空）
        /// </summary>
        public required string VehicleId { get; init; }

        /// <summary>
        /// 乗り物の UUID（乗っていなければ空）
        /// </summary>
        public required string VehicleUuid { get; init; }

        /// <summary>
        /// 乗り物（乗り物も見つけたエンティティの一覧にいるときだけ。乗り物が範囲の外にいる・座標が読めないときは null）
        /// </summary>
        /// <remarks>
        /// SNBT で出すときは、これが null のエンティティだけを出せば、乗っているエンティティは乗り物の <c>Passengers</c> の中に入ったまま、重ならずに出る。
        /// </remarks>
        public ScannedEntity? Vehicle { get; init; }

        /// <summary>
        /// エンティティの NBT（セーブデータの値そのまま。乗っているエンティティは <c>Passengers</c> の中にある）
        /// </summary>
        /// <remarks>
        /// 読み込んだチャンクの NBT の一部なので、書き換えないこと。
        /// </remarks>
        public required NbtCompound Nbt { get; init; }

        /// <summary>
        /// 乗り物に乗っているか
        /// </summary>
        public bool IsPassenger => VehicleId.Length > 0 || VehicleUuid.Length > 0;
    }
}
