using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;

namespace MCALib.Data
{
    /// <summary>
    /// MCAVillagerInfoのCSVマッピングを定義するクラス
    /// </summary>
    /// <remarks>
    /// 列の名前・順番は利用者の CSV の互換のために変えない。列を足すときは末尾に足す。
    /// 利用側が持つデータの列（<see cref="CsvExtraColumn{T}"/>）は、決まった列（<see cref="ColumnCount"/> 列）の後ろに足す。
    /// 見た目の列（clothes〜hetero）は <see cref="MCAVillagerInfo.Appearance"/> などから、以前と同じ意味の値を求めて出力する。
    /// </remarks>
    public class MCAVillagerInfoMap : ClassMap<MCAVillagerInfo>
    {
        /// <summary>
        /// 通常の村人の albinism 列の値（アルビノの村人は <see cref="Utils.VillagerSkinGenerator.AlbinismColormapFactor"/>）
        /// </summary>
        public const float NormalColormapFactor = 1.0F;

        /// <summary>
        /// 特性の列（traits）で ID を区切る文字
        /// </summary>
        public const string TraitSeparator = ";";

        /// <summary>
        /// 決まった列の数（追加の列は、この番号から並ぶ）
        /// </summary>
        public const int ColumnCount = 43;

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <remarks>
        /// 引数付きのコンストラクタのため、CSV出力には CommonLib.WriteCsv(outputPath, data, classMap) を使う。
        /// </remarks>
        /// <param name="playerUUID">好感度・あだ名の列に出力するプレイヤーのUUID</param>
        /// <param name="familyTree">世代の列（generation）を求める家系図（null なら世代の列は空）</param>
        /// <param name="extraColumns">決まった列の後ろに足す列（null なら足さない）</param>
        public MCAVillagerInfoMap(string playerUUID, FamilyTree? familyTree = null, IEnumerable<CsvExtraColumn<MCAVillagerInfo>>? extraColumns = null)
        {
            Map(m => m.Name).Index(0).Name("villager_name");
            Map(m => m.Gender).Index(1).Name("gender");
            Map(m => m.UUID).Index(2).Name("UUID");

            // 辞書のインデクサーはマッピングできないため、変換処理で出力する(記録がない場合は0)
            Map(m => m.Hearts).Index(3).Name("hearts").Convert((ConvertToStringArgs<MCAVillagerInfo> args) => args.Value.GetHearts(playerUUID).ToString());
            Map(m => m.Mood).Index(4).Name("mood");
            Map(m => m.Age).Index(5).Name("age_state");
            Map(m => m.HasBaby).Index(6).Name("has_baby");
            Map(m => m.Profession).Index(7).Name("profession");
            Map(m => m.Traded).Index(8).Name("traded");
            Map(m => m.ResidenceVillageName).Index(9).Name("residence_village_name");
            Map(m => m.CoordinatePos.X).Index(10).Name("position(coordinate_x)");
            Map(m => m.CoordinatePos.Y).Index(11).Name("position(coordinate_y)");
            Map(m => m.CoordinatePos.Z).Index(12).Name("position(coordinate_z)");
            Map(m => m.RegionPos.X).Index(13).Name("position(region_x)");
            Map(m => m.RegionPos.Z).Index(14).Name("position(region_z)");
            Map(m => m.ChunkPos.X).Index(15).Name("position(chunk_x)");
            Map(m => m.ChunkPos.Z).Index(16).Name("position(chunk_z)");
            Map(m => m.WorldChunkPos.X).Index(17).Name("position(world_chunk_x)");
            Map(m => m.WorldChunkPos.Z).Index(18).Name("position(world_chunk_z)");
            Map(m => m.Appearance.Clothes).Index(19).Name("clothes");
            Map(m => m.Appearance.Hair).Index(20).Name("hair");
            MapValue(21, "gene_eumelanin", info => FormatFloat(info.Appearance.GetGene(VillagerAppearance.GeneEumelanin)));
            MapValue(22, "gene_face", info => FormatFloat(info.Appearance.GetGene(VillagerAppearance.GeneFace)));
            MapValue(23, "gene_hemoglobin", info => FormatFloat(info.Appearance.GetGene(VillagerAppearance.GeneHemoglobin)));
            MapValue(24, "gene_melanin", info => FormatFloat(info.Appearance.GetGene(VillagerAppearance.GeneMelanin)));
            MapValue(25, "gene_pheomelanin", info => FormatFloat(info.Appearance.GetGene(VillagerAppearance.GenePheomelanin)));
            MapValue(26, "gene_skin", info => FormatFloat(info.Appearance.GetGene(VillagerAppearance.GeneSkin)));

            // 髪の色は HairColor（ARGB）から 0〜1 の値に戻す（染めていないときは 0）
            MapValue(27, "hair_color_blue", info => FormatFloat(GetHairColorComponent(info, 0)));
            MapValue(28, "hair_color_green", info => FormatFloat(GetHairColorComponent(info, 8)));
            MapValue(29, "hair_color_red", info => FormatFloat(GetHairColorComponent(info, 16)));

            // 以前と同じく、アルビノはカラーマップの倍率（0.1）、それ以外は 1 を出力する
            MapValue(30, "albinism", info => FormatFloat(info.IsAlbino ? Utils.VillagerSkinGenerator.AlbinismColormapFactor : NormalColormapFactor));
            MapValue(31, "hetero", info => info.IsHeterochromia.ToString());

            // ここから下は追加した列
            Map(m => m.VillageId).Index(32).Name("village_id");
            Map(m => m.ProfessionId).Index(33).Name("profession_id");
            Map(m => m.ProfessionLevel).Index(34).Name("profession_level");
            Map(m => m.PersonalityId).Index(35).Name("personality");
            Map(m => m.PersonalitySourceName).Index(36).Name("personality_source");
            Map(m => m.TraitIds).Index(37).Name("traits").Convert((ConvertToStringArgs<MCAVillagerInfo> args) => string.Join(TraitSeparator, args.Value.TraitIds));
            Map(m => m.IsBabyMale).Index(38).Name("is_baby_male");
            Map(m => m.InfectionProgress).Index(39).Name("infection_progress");
            Map(m => m.Nicknames).Index(40).Name("nickname").Convert((ConvertToStringArgs<MCAVillagerInfo> args) => args.Value.GetNickname(playerUUID));
            Map(m => m.DataFormat).Index(41).Name("data_format");

            // 世代は家系図から求める（家系図にいない・家系図が無いときは空）
            MapValue(42, "generation", info => familyTree?.GetGeneration(info.UUID)?.ToString(CultureInfo.InvariantCulture) ?? "");

            // 利用側が持つデータの列は、決まった列の後ろに渡した順で足す
            int index = ColumnCount;
            foreach (CsvExtraColumn<MCAVillagerInfo> column in extraColumns ?? [])
            {
                Func<MCAVillagerInfo, string?> getValue = column.GetValue;
                MapValue(index, column.Name, info => getValue(info) ?? "");
                index++;
            }
        }

        /// <summary>
        /// クラスのメンバーに対応しない列（求めた値）を定義する。
        /// </summary>
        /// <param name="index">列の番号</param>
        /// <param name="name">列の名前</param>
        /// <param name="convert">村人の情報から値の文字列を求める処理</param>
        private void MapValue(int index, string name, Func<MCAVillagerInfo, string> convert)
        {
            // メンバーに対応しない列は object として扱われるため、村人の情報に戻して値を求める
            Map().Index(index).Name(name).Convert((ConvertToStringArgs<object> args) => convert((MCAVillagerInfo)args.Value));
        }

        /// <summary>
        /// 髪の色（HairColor）の成分を 0〜1 の値で取得する。
        /// </summary>
        /// <param name="info">村人の情報</param>
        /// <param name="shift">成分のビット位置（青 0、緑 8、赤 16）</param>
        /// <returns>成分の値。染めていないときは 0</returns>
        private static float GetHairColorComponent(MCAVillagerInfo info, int shift)
        {
            if (!info.Appearance.IsHairDyed)
            {
                return 0.0F;
            }

            return ((info.Appearance.HairColor >> shift) & 0xFF) / 255.0F;
        }

        /// <summary>
        /// float を CSV 用の文字列にする（カルチャに依存しない）。
        /// </summary>
        private static string FormatFloat(float value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
