using fNbt;
using MCToolsCommonLib.BaseData;
using MCToolsCommonLib.Common;

namespace MCALib.Data
{
    /// <summary>
    /// 村の情報を保持するクラス
    /// </summary>
    /// <remarks>
    /// <c>mca_villages.dat</c> の <c>data.villages</c> の要素から作る。キーが無いときは既定値にし、例外にしない。
    /// 新旧の形式（A・B・C）でキーはほとんど変わらない。違いは <c>unspentHearts</c> の有無だけで、総好感度の計算で扱う。
    /// </remarks>
    public class VillageInfo
    {
        /// <summary>
        /// 村 ID が無いときの値
        /// </summary>
        public const int NoVillageId = -1;

        /// <summary>
        /// 種類が無い建物の種類（MCA の既定の種類）
        /// </summary>
        public const string DefaultBuildingType = "building";

        /// <summary>
        /// 村の範囲として建物の外側に足す余白（ブロック数）。ツール側で決めた値で、MCA の仕様ではない
        /// </summary>
        public const int RangeMargin = 32;

        /// <summary>
        /// 村 ID（<c>id</c>）
        /// </summary>
        public int VillageId { get; set; }

        /// <summary>
        /// 村の名前
        /// </summary>
        public string VillageName { get; set; }

        /// <summary>
        /// 村の範囲（<see cref="LeftTop"/>・<see cref="RightBottom"/>・<see cref="Center"/>）があるか
        /// </summary>
        /// <remarks>
        /// 建物が1つも無い村（<c>buildings</c> が無い・空・compound の要素が無い）は範囲が決まらないので false にし、座標はすべて (0, 0, 0) にする。
        /// 範囲が無い村は、範囲による村の検索や村人の選択の対象にしない。手で作った村（既定のコンストラクタ）は true。
        /// </remarks>
        public bool HasRange { get; set; }

        /// <summary>
        /// 村の左上の座標
        /// </summary>
        public Point3D LeftTop { get; set; }

        /// <summary>
        /// 村の右下の座標
        /// </summary>
        public Point3D RightBottom { get; set; }

        /// <summary>
        /// 村の中心の座標
        /// </summary>
        public Point3D Center { get; set; }

        /// <summary>
        /// 村の人口
        /// </summary>
        public int Population { get; set; }

        /// <summary>
        /// 村の衛兵の数
        /// </summary>
        public int Guards { get; set; }

        /// <summary>
        /// 村の衛兵の割合（例: "0.00%"）
        /// </summary>
        public string GuardRate { get; set; }

        /// <summary>
        /// 住民登録の人数（<c>residentNames</c> の件数）
        /// </summary>
        public int ResidentCount { get; set; }

        /// <summary>
        /// ベッドの数（<c>beds</c>）
        /// </summary>
        public int Beds { get; set; }

        /// <summary>
        /// 村に家（ベッド）が登録されている村人の UUID（<c>residentHomes</c> のキー。大文字・小文字は区別しない）
        /// </summary>
        public HashSet<string> ResidentHomeUuids { get; set; }

        /// <summary>
        /// 建物の種類（<c>buildings[].type</c>）ごとの数
        /// </summary>
        public Dictionary<string, int> BuildingCounts { get; set; }

        /// <summary>
        /// 建物の種類と位置（<c>buildings</c> の順）
        /// </summary>
        public IReadOnlyList<VillageBuilding> Buildings { get; set; }

        /// <summary>
        /// プレイヤーの UUID ごとの総好感度
        /// </summary>
        /// <remarks>
        /// MCA の村の画面と同じ計算（<c>Village.getReputation</c>）。
        /// <c>reputation.&lt;プレイヤー&gt;</c> の値の合計に、<c>unspentHearts.&lt;プレイヤー&gt;</c> を足す。
        /// <c>unspentHearts</c> は A・B 形式で保存した村にだけあるので、キーの有無で判断すれば形式ごとの計算になる。
        /// </remarks>
        public Dictionary<string, int> Reputation { get; set; }

        /// <summary>
        /// プレイヤーの UUID ごとの、まだ村人に配り切れていない好感度（<c>unspentHearts</c>）
        /// </summary>
        /// <remarks>
        /// A・B 形式で保存した村にだけある（C 形式では空）。<see cref="Reputation"/> にも足してある。
        /// </remarks>
        public Dictionary<string, int> UnspentHearts { get; set; }

        /// <summary>
        /// プレイヤーの UUID ごとの、住民の好感度の合計
        /// </summary>
        /// <remarks>
        /// 住民リスト（<c>residentNames</c>）でこの村に属する村人の、プレイヤーに対する好感度（村人の <c>memories.&lt;プレイヤー&gt;.hearts</c>）を足したもの。
        /// 村の NBT からは作れないので、<see cref="Utils.VillagerInfoGenerator"/> が村人を読み込んだ後に設定する（手で作った村は空）。
        /// <see cref="Reputation"/>（村の <c>reputation</c>）は、MCA が村人の好感度を約 60 秒ごとにしか写さないため、
        /// 好感度を変えた直後にセーブすると古い値のまま残る。こちらはセーブした時点の村人の好感度から求める。
        /// </remarks>
        public Dictionary<string, int> ResidentHearts { get; set; }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        public VillageInfo()
        {
            VillageId = NoVillageId;
            VillageName = "";
            HasRange = true;
            LeftTop = new Point3D();
            RightBottom = new Point3D();
            Center = new Point3D();
            Population = 0;
            Guards = 0;
            GuardRate = "0.00%";
            ResidentCount = 0;
            Beds = 0;
            ResidentHomeUuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            BuildingCounts = new Dictionary<string, int>();
            Buildings = [];
            Reputation = new Dictionary<string, int>();
            UnspentHearts = new Dictionary<string, int>();
            ResidentHearts = new Dictionary<string, int>();
        }

        /// <summary>
        /// コンストラクタ（<c>mca_villages.dat</c> の村1件から作る）
        /// </summary>
        /// <remarks>
        /// 人口・衛兵の数は村人の情報から集計するので、ここでは 0 のまま。
        /// </remarks>
        /// <param name="village">村の NBT（<c>data.villages</c> の要素）</param>
        public VillageInfo(NbtCompound village) : this()
        {
            VillageId = NbtValueReader.GetInt(village, "id", NoVillageId);
            VillageName = NbtValueReader.GetString(village, "name");
            ResidentCount = NbtValueReader.GetCompound(village, "residentNames")?.Count ?? 0;
            Beds = NbtValueReader.GetInt(village, "beds");
            ResidentHomeUuids.UnionWith(NbtValueReader.GetCompound(village, "residentHomes")?.Names.OfType<string>() ?? []);

            // 建物は compound の要素だけを数える（文字列などの要素は建物にしない）
            List<NbtCompound> buildings = NbtValueReader.GetList(village, "buildings")?.OfType<NbtCompound>().ToList() ?? new List<NbtCompound>();
            SetRange(buildings);
            Buildings = buildings.Select(ReadBuilding).ToList();
            BuildingCounts = Buildings.GroupBy(building => building.Type).ToDictionary(group => group.Key, group => group.Count());
            UnspentHearts = ReadUnspentHearts(NbtValueReader.GetCompound(village, "unspentHearts"));
            Reputation = SumReputation(NbtValueReader.GetCompound(village, "reputation"), UnspentHearts);
        }

        /// <summary>
        /// 建物の総数を取得する。
        /// </summary>
        /// <returns>建物の総数</returns>
        public int GetTotalBuildings()
        {
            return BuildingCounts.Values.Sum();
        }

        /// <summary>
        /// プレイヤーの総好感度を取得する。
        /// </summary>
        /// <param name="playerUUID">プレイヤーの UUID（ハイフン区切り）</param>
        /// <returns>総好感度。記録が無いときは 0</returns>
        public int GetReputation(string playerUUID)
        {
            return Reputation.TryGetValue(playerUUID, out int reputation) ? reputation : 0;
        }

        /// <summary>
        /// プレイヤーに対する、住民の好感度の合計に配り切れていない好感度を足した値を取得する。
        /// </summary>
        /// <remarks>
        /// <see cref="GetReputation"/>（MCA の村の画面と同じ、村の <c>reputation</c> から求める値）と違い、
        /// 村人自身の好感度から求めるので、好感度を変えた直後にセーブしても反映される。
        /// MCA が村の <c>reputation</c> を村人の好感度に合わせ終われば、どちらも同じ値になる（住民が全員読み込まれた場合）。
        /// </remarks>
        /// <param name="playerUUID">プレイヤーの UUID（ハイフン区切り）</param>
        /// <returns>総好感度。記録が無いときは 0</returns>
        public int GetTotalHearts(string playerUUID)
        {
            // MCA と同じく int で足す（あふれたときも Java と同じく折り返す）
            return unchecked(ResidentHearts.GetValueOrDefault(playerUUID) + UnspentHearts.GetValueOrDefault(playerUUID));
        }

        /// <summary>
        /// 村の情報を要約して辞書形式で返すメソッド
        /// </summary>
        /// <returns></returns>
        public Dictionary<string, string> GetSummary()
        {
            Dictionary<string, string> summary = new Dictionary<string, string>
            {
                { "VillageName", VillageName },
                { "Population", Population.ToString() },
                { "Guards", Guards.ToString() },
                { "GuardRate", GuardRate.ToString() },
                { "Position", Center.ToString() },
            };

            return summary;
        }

        /// <summary>
        /// 指定した座標から村の中心までの距離を計算するメソッド
        /// </summary>
        /// <param name="point">座標(X,Z)</param>
        /// <returns>村の中心までの距離</returns>
        public double GetDistanceToVillageCenter(PointXZ point)
        {
            return CommonLib.CalcDistance2D(point, Center);
        }

        /// <summary>
        /// 座標が村の範囲（<see cref="LeftTop"/>～<see cref="RightBottom"/>。両端を含む）の中かどうかを返す。
        /// </summary>
        /// <param name="point">座標</param>
        /// <returns>範囲の中なら true（範囲が無い村では false）</returns>
        public bool IsInRange(Point3D point)
        {
            return HasRange &&
                point.X >= LeftTop.X && point.Y >= LeftTop.Y && point.Z >= LeftTop.Z &&
                point.X <= RightBottom.X && point.Y <= RightBottom.Y && point.Z <= RightBottom.Z;
        }

        /// <summary>
        /// 建物の座標から村の範囲と中心を決める。
        /// </summary>
        /// <remarks>
        /// 全建物の <c>pos0*</c> の最小値から <c>pos1*</c> の最大値までを取り、外側に <see cref="RangeMargin"/> の余白を足す。
        /// 建物が無いときは範囲なし（<see cref="HasRange"/> が false、座標は (0, 0, 0)）にする。
        /// </remarks>
        /// <param name="buildings">建物の一覧</param>
        private void SetRange(List<NbtCompound> buildings)
        {
            if (buildings.Count == 0)
            {
                HasRange = false;
                LeftTop = new Point3D();
                RightBottom = new Point3D();
                Center = new Point3D();
                return;
            }

            HasRange = true;
            LeftTop = new Point3D(int.MaxValue, int.MaxValue, int.MaxValue);
            RightBottom = new Point3D(int.MinValue, int.MinValue, int.MinValue);
            foreach (NbtCompound building in buildings)
            {
                LeftTop.Min(NbtValueReader.GetInt(building, "pos0X"), NbtValueReader.GetInt(building, "pos0Y"), NbtValueReader.GetInt(building, "pos0Z"));
                RightBottom.Max(NbtValueReader.GetInt(building, "pos1X"), NbtValueReader.GetInt(building, "pos1Y"), NbtValueReader.GetInt(building, "pos1Z"));
            }

            LeftTop.ShiftAll(-RangeMargin);
            RightBottom.ShiftAll(RangeMargin);
            Center = CommonLib.GetBoxCenter(LeftTop, RightBottom);
        }

        /// <summary>
        /// 建物1件を読む。
        /// </summary>
        /// <param name="building">建物の NBT</param>
        /// <returns>建物</returns>
        private static VillageBuilding ReadBuilding(NbtCompound building)
        {
            string type = NbtValueReader.GetString(building, "type");
            return new VillageBuilding(
                string.IsNullOrEmpty(type) ? DefaultBuildingType : type,
                new Point3D(NbtValueReader.GetInt(building, "pos0X"), NbtValueReader.GetInt(building, "pos0Y"), NbtValueReader.GetInt(building, "pos0Z")),
                new Point3D(NbtValueReader.GetInt(building, "pos1X"), NbtValueReader.GetInt(building, "pos1Y"), NbtValueReader.GetInt(building, "pos1Z")));
        }

        /// <summary>
        /// プレイヤーごとの総好感度を求める。
        /// </summary>
        /// <param name="reputation">村人ごとの好感度（<c>{&lt;プレイヤー&gt;: {&lt;村人&gt;: int}}</c>。無いときは null）</param>
        /// <param name="unspentHearts">配り切れていない好感度（<c>{&lt;プレイヤー&gt;: int}</c>。C 形式では無いので null）</param>
        /// <returns>プレイヤーの UUID ごとの総好感度</returns>
        private static Dictionary<string, int> SumReputation(NbtCompound? reputation, Dictionary<string, int> unspentHearts)
        {
            Dictionary<string, int> result = new Dictionary<string, int>();
            foreach (NbtTag player in reputation ?? new NbtCompound())
            {
                if (player is not NbtCompound hearts)
                {
                    continue;
                }

                // MCA と同じく int で足す（あふれたときも Java と同じく折り返す）
                int sum = 0;
                foreach (NbtTag villager in hearts)
                {
                    sum = unchecked(sum + NbtValueReader.GetInt(hearts, villager.Name!));
                }

                result[player.Name!] = sum;
            }

            foreach (KeyValuePair<string, int> player in unspentHearts)
            {
                result[player.Key] = unchecked(result.GetValueOrDefault(player.Key) + player.Value);
            }

            return result;
        }

        /// <summary>
        /// 配り切れていない好感度（<c>{&lt;プレイヤー&gt;: int}</c>）を読む。数値でない値は無視する。
        /// </summary>
        /// <param name="unspentHearts"><c>unspentHearts</c> の NBT（C 形式では無いので null）</param>
        /// <returns>プレイヤーの UUID ごとの配り切れていない好感度</returns>
        private static Dictionary<string, int> ReadUnspentHearts(NbtCompound? unspentHearts)
        {
            Dictionary<string, int> result = new Dictionary<string, int>();
            foreach (NbtTag player in unspentHearts ?? new NbtCompound())
            {
                if (NbtValueReader.IsNumeric(player))
                {
                    result[player.Name!] = NbtValueReader.GetInt(unspentHearts, player.Name!);
                }
            }

            return result;
        }
    }
}
