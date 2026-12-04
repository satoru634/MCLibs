using System.IO;
using fNbt;
using MCToolsCommonLib.Common;
using OpenCvSharp;

namespace MCLibsTests.Helpers
{
    /// <summary>
    /// MCA Reborn 関連のテストデータ（MOD jar・セーブデータ・村人 NBT）を作成するヘルパー
    /// </summary>
    public static class TestMCA
    {
        /// <summary>
        /// テスト用 MCA jar に含まれる髪のテクスチャ（不透明な白）
        /// </summary>
        public const string HairTexture = "mca:skins/hair/0.png";

        /// <summary>
        /// テスト用 MCA jar に含まれる服のテクスチャ（透明）
        /// </summary>
        public const string ClothesTexture = "mca:skins/clothing/0.png";

        /// <summary>
        /// スキン画像の一辺の長さ
        /// </summary>
        public const int SkinSize = 64;

        /// <summary>
        /// &lt;gameDirectory&gt;/mods/mca.jar（MCA Reborn のダミー）と空の resourcepacks フォルダを作成する。
        /// jar には mods.toml、カラーマップ、素体（白）、目（透明）、髪（白）、服（透明）のテクスチャを含める。
        /// </summary>
        /// <param name="gameDirectory">ゲームディレクトリ</param>
        /// <param name="hairColormapPng">髪のカラーマップ（PNG）。null なら白一色の 4x4</param>
        /// <returns>作成した jar のパス</returns>
        public static string CreateModJar(string gameDirectory, byte[]? hairColormapPng = null)
        {
            Directory.CreateDirectory(Path.Combine(gameDirectory, "resourcepacks"));

            Scalar white = new Scalar(255, 255, 255, 255);
            Scalar transparent = new Scalar(0, 0, 0, 0);
            return TestZip.Create(Path.Combine(gameDirectory, "mods", "mca.jar"), zip =>
            {
                zip.AddText("META-INF/mods.toml", """
                    modLoader="javafml"
                    [[mods]]
                    modId="mca"
                    """);
                zip.AddPng("assets/mca/textures/colormap/villager_skin.png", white, 4);
                zip.AddBytes("assets/mca/textures/colormap/villager_hair.png", hairColormapPng ?? TestZip.EncodePng(white, 4));
                foreach (string gender in new[] { "male", "female" })
                {
                    zip.AddPng($"assets/mca/skins/skin/{gender}/0.png", white, SkinSize);
                    zip.AddPng($"assets/mca/skins/face/normal/{gender}/0.png", transparent, SkinSize);
                }

                zip.AddPng($"assets/{HairTexture.Replace(':', '/')}", white, SkinSize);
                zip.AddPng($"assets/{ClothesTexture.Replace(':', '/')}", transparent, SkinSize);
            });
        }

        /// <summary>
        /// &lt;savePath&gt;/level.dat（プレイヤーの UUID のみ）を作成する。
        /// </summary>
        /// <param name="savePath">ワールドのセーブデータのパス</param>
        /// <param name="playerUUID">プレイヤーの UUID（int 4つ）</param>
        public static void CreateLevelDat(string savePath, int[] playerUUID)
        {
            Directory.CreateDirectory(savePath);
            var root = new NbtCompound("")
            {
                new NbtCompound("Data")
                {
                    new NbtCompound("Player") { new NbtIntArray("UUID", playerUUID) }
                }
            };
            new NbtFile(root).SaveToFile(Path.Combine(savePath, "level.dat"), NbtCompression.GZip);
        }

        /// <summary>
        /// &lt;savePath&gt;/data/mca_villages.dat を作成する。村ごとに建物を1つ持つ。
        /// </summary>
        /// <param name="savePath">ワールドのセーブデータのパス</param>
        /// <param name="villages">村の名前・住民の UUID・建物の範囲（pos0, pos1）の組</param>
        public static void CreateVillagesDat(string savePath, params (string name, string[] residents, (int x, int y, int z) pos0, (int x, int y, int z) pos1)[] villages)
        {
            var villageList = new NbtList("villages", NbtTagType.Compound);
            foreach (var village in villages)
            {
                var residentNames = new NbtCompound("residentNames");
                foreach (string resident in village.residents)
                {
                    residentNames.Add(new NbtString(resident, "villager"));
                }

                villageList.Add(new NbtCompound
                {
                    new NbtString("name", village.name),
                    residentNames,
                    new NbtList("buildings", NbtTagType.Compound)
                    {
                        new NbtCompound
                        {
                            new NbtInt("pos0X", village.pos0.x), new NbtInt("pos0Y", village.pos0.y), new NbtInt("pos0Z", village.pos0.z),
                            new NbtInt("pos1X", village.pos1.x), new NbtInt("pos1Y", village.pos1.y), new NbtInt("pos1Z", village.pos1.z),
                        }
                    }
                });
            }

            var root = new NbtCompound("") { new NbtCompound("data") { villageList } };
            string dataPath = Path.Combine(savePath, "data");
            Directory.CreateDirectory(dataPath);
            new NbtFile(root).SaveToFile(Path.Combine(dataPath, "mca_villages.dat"), NbtCompression.GZip);
        }

        /// <summary>
        /// MCA 村人のエンティティ NBT（男性）を作成する。
        /// </summary>
        /// <param name="uuid">村人の UUID（int 4つ）</param>
        /// <param name="pos">座標</param>
        /// <param name="profession">職業 ID</param>
        /// <param name="memories">memories に登録する UUID 文字列と好感度の組</param>
        /// <returns>村人の NBT</returns>
        public static NbtCompound CreateVillagerNbt(int[] uuid, (double x, double y, double z) pos, string profession = "mca:guard", params (string uuid, int hearts)[] memories)
        {
            var memoriesTag = new NbtCompound("memories");
            foreach (var memory in memories)
            {
                memoriesTag.Add(new NbtCompound(memory.uuid) { new NbtInt("hearts", memory.hearts) });
            }

            return new NbtCompound
            {
                new NbtString("id", "mca:male_villager"),
                new NbtList("Pos", NbtTagType.Double) { new NbtDouble(pos.x), new NbtDouble(pos.y), new NbtDouble(pos.z) },
                new NbtString("villagerName", "Taro"),
                new NbtInt("gender", 1),
                new NbtIntArray("UUID", uuid),
                memoriesTag,
                new NbtInt("mood", 10),
                new NbtInt("ageState", 5),
                new NbtInt("hasBaby", 0),
                new NbtInt("Xp", 0),
                new NbtCompound("VillagerData") { new NbtString("profession", profession) },
                new NbtString("clothes", ClothesTexture),
                new NbtString("hair", HairTexture),
                new NbtFloat("gene_eumelanin", 0.0F),
                new NbtFloat("gene_face", 0.0F),
                new NbtFloat("gene_hemoglobin", 0.0F),
                new NbtFloat("gene_melanin", 0.0F),
                new NbtFloat("gene_pheomelanin", 0.0F),
                new NbtFloat("gene_skin", 0.0F),
                new NbtFloat("hair_color_blue", 0.0F),
                new NbtFloat("hair_color_green", 0.0F),
                new NbtFloat("hair_color_red", 0.0F),
                new NbtCompound("traits"),
                new NbtList("Inventory", NbtTagType.Compound),
            };
        }

        /// <summary>
        /// エンティティファイル内のチャンク NBT を作成する。
        /// </summary>
        /// <param name="worldChunkX">ワールドのチャンク座標 X</param>
        /// <param name="worldChunkZ">ワールドのチャンク座標 Z</param>
        /// <param name="entities">チャンク内のエンティティ</param>
        /// <returns>チャンクの NBT</returns>
        public static NbtCompound CreateEntityChunk(int worldChunkX, int worldChunkZ, params NbtCompound[] entities)
        {
            var list = new NbtList("Entities", NbtTagType.Compound);
            foreach (NbtCompound entity in entities)
            {
                list.Add(entity);
            }

            return new NbtCompound("")
            {
                new NbtIntArray("Position", [worldChunkX, worldChunkZ]),
                list,
            };
        }

        /// <summary>
        /// int 4つの UUID を文字列に変換する。
        /// </summary>
        public static string ToUUIDString(int[] uuid)
        {
            return CommonLib.ConvertUUID(uuid);
        }
    }
}
