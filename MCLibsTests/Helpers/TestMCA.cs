using System.Globalization;
using System.IO;
using System.IO.Compression;
using fNbt;
using fNbt.Tags;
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
        /// <param name="modVersion">mods.toml の version（例: 7.6.12+1.20.1）。null なら書かない（バージョンが分からない jar）</param>
        /// <param name="addEntries">ほかのエントリを足す処理（同じ名前のエントリは足せない）</param>
        /// <returns>作成した jar のパス</returns>
        public static string CreateModJar(string gameDirectory, byte[]? hairColormapPng = null, string? modVersion = null, Action<ZipArchive>? addEntries = null)
        {
            Directory.CreateDirectory(Path.Combine(gameDirectory, "resourcepacks"));

            Scalar white = new Scalar(255, 255, 255, 255);
            Scalar transparent = new Scalar(0, 0, 0, 0);
            string versionLine = (modVersion == null) ? "" : $"version=\"{modVersion}\"";
            return TestZip.Create(Path.Combine(gameDirectory, "mods", "mca.jar"), zip =>
            {
                zip.AddText("META-INF/mods.toml", $"""
                    modLoader="javafml"
                    [[mods]]
                    modId="mca"
                    {versionLine}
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
                addEntries?.Invoke(zip);
            });
        }

        /// <summary>
        /// &lt;savePath&gt;/level.dat（プレイヤーの UUID と、指定したときは Minecraft のバージョン）を作成する。
        /// </summary>
        /// <param name="savePath">ワールドのセーブデータのパス</param>
        /// <param name="playerUUID">プレイヤーの UUID（int 4つ）</param>
        /// <param name="minecraftVersion">Minecraft のバージョン（<c>Data.Version.Name</c>。null なら書かない）</param>
        public static void CreateLevelDat(string savePath, int[] playerUUID, string? minecraftVersion = null)
        {
            Directory.CreateDirectory(savePath);
            var data = new NbtCompound("Data")
            {
                new NbtCompound("Player") { new NbtIntArray("UUID", playerUUID) }
            };
            if (minecraftVersion != null)
            {
                data.Add(new NbtCompound("Version") { new NbtString("Name", minecraftVersion) });
            }

            var root = new NbtCompound("") { data };
            new NbtFile(root).SaveToFile(Path.Combine(savePath, "level.dat"), NbtCompression.GZip);
        }

        /// <summary>
        /// &lt;savePath&gt;/data/mca_villages.dat を作成する。村ごとに建物（種類 <c>house</c>）を1つ持ち、村 ID は 1 からの連番。
        /// </summary>
        /// <param name="savePath">ワールドのセーブデータのパス</param>
        /// <param name="villages">村の名前・住民の UUID・建物の範囲（pos0, pos1）の組</param>
        public static void CreateVillagesDat(string savePath, params (string name, string[] residents, (int x, int y, int z) pos0, (int x, int y, int z) pos1)[] villages)
        {
            CreateVillagesDat(savePath, villages.Select((village, index) =>
                CreateVillageNbt(index + 1, village.name, village.residents, ("house", village.pos0, village.pos1))).ToArray());
        }

        /// <summary>
        /// &lt;savePath&gt;/data/mca_villages.dat を作成する。
        /// </summary>
        /// <param name="savePath">ワールドのセーブデータのパス</param>
        /// <param name="villages">村の NBT（<see cref="CreateVillageNbt"/> で作る）</param>
        public static void CreateVillagesDat(string savePath, params NbtCompound[] villages)
        {
            var villageList = new NbtList("villages", NbtTagType.Compound);
            foreach (NbtCompound village in villages)
            {
                villageList.Add(village);
            }

            var root = new NbtCompound("") { new NbtCompound("data") { villageList } };
            string dataPath = Path.Combine(savePath, "data");
            Directory.CreateDirectory(dataPath);
            new NbtFile(root).SaveToFile(Path.Combine(dataPath, "mca_villages.dat"), NbtCompression.GZip);
        }

        /// <summary>
        /// テスト用の村人の性格（A・B 形式の順番。3 = FRIENDLY）
        /// </summary>
        public const int LegacyPersonality = 3;

        /// <summary>
        /// テスト用の村人の性格（C 形式の ID。<see cref="LegacyPersonality"/> を変換したもの）
        /// </summary>
        public const string PersonalityId = "mca:friendly";

        /// <summary>
        /// テスト用の村人の変換前の性格の名前（<see cref="LegacyPersonality"/> の名前）
        /// </summary>
        public const string LegacyPersonalityName = "friendly";

        /// <summary>
        /// 染めていない髪の色（B・C 形式の HairColor）
        /// </summary>
        public const int UndyedHairColor = unchecked((int)0xFF000000);

        /// <summary>
        /// 肌の色の既定値（B・C 形式の SkinColor。遺伝子で決める）
        /// </summary>
        public const int DefaultSkinColor = unchecked((int)0xFF000000);

        /// <summary>
        /// 目の色・左目の色の既定値（B・C 形式の EyeColor・EyeColorLeft。遺伝子で決める）
        /// </summary>
        public const int DefaultEyeColor = unchecked((int)0xFFFFFFFF);

        /// <summary>
        /// MCA 村人のエンティティ NBT（男性、A 形式＝7.6.12〜7.6.27）を作成する。
        /// </summary>
        /// <remarks>
        /// <see cref="CreateTransitionalVillagerNbt"/>（B 形式）・<see cref="CreateV1VillagerNbt"/>（C 形式）と同じ村人を表す。
        /// </remarks>
        /// <param name="uuid">村人の UUID（int 4つ）</param>
        /// <param name="pos">座標</param>
        /// <param name="profession">職業 ID</param>
        /// <param name="memories">memories に登録する UUID 文字列と好感度の組</param>
        /// <returns>村人の NBT</returns>
        public static NbtCompound CreateVillagerNbt(int[] uuid, (double x, double y, double z) pos, string profession = "mca:guard", params (string uuid, int hearts)[] memories)
        {
            var entity = CreateVillagerBase(uuid, pos, profession);
            entity.AddRange(
            [
                CreateMemories("memories", memories),
                new NbtInt("gender", 1),
                new NbtInt("mood", 10),
                new NbtInt("ageState", 5),
                new NbtInt("hasBaby", 0),
                new NbtInt("personality", LegacyPersonality),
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
            ]);
            return entity;
        }

        /// <summary>
        /// MCA 村人のエンティティ NBT（男性、B 形式＝7.6.28-beta.1〜beta.10）を作成する。
        /// </summary>
        /// <remarks>
        /// A 形式のキーのうち髪の色（<c>hair_color_*</c>）が <c>HairColor</c> に変わり、見た目のキー（<c>Skin</c>・<c>HairStyle</c>・髪の層・<c>EyeColor</c> など）が増えたもの。
        /// そのほかのキーは A 形式と同じ。<see cref="CreateVillagerNbt"/> と同じ村人を表す。
        /// </remarks>
        /// <param name="uuid">村人の UUID（int 4つ）</param>
        /// <param name="pos">座標</param>
        /// <param name="profession">職業 ID</param>
        /// <param name="memories">memories に登録する UUID 文字列と好感度の組</param>
        /// <returns>村人の NBT</returns>
        public static NbtCompound CreateTransitionalVillagerNbt(int[] uuid, (double x, double y, double z) pos, string profession = "mca:guard", params (string uuid, int hearts)[] memories)
        {
            var entity = CreateVillagerBase(uuid, pos, profession);
            entity.AddRange(
            [
                CreateMemories("memories", memories),
                new NbtInt("gender", 1),
                new NbtInt("mood", 10),
                new NbtInt("ageState", 5),
                new NbtInt("hasBaby", 0),
                new NbtInt("personality", LegacyPersonality),
                new NbtString("clothes", ClothesTexture),
                new NbtString("hair", HairTexture),
                new NbtFloat("gene_eumelanin", 0.0F),
                new NbtFloat("gene_face", 0.0F),
                new NbtFloat("gene_hemoglobin", 0.0F),
                new NbtFloat("gene_melanin", 0.0F),
                new NbtFloat("gene_pheomelanin", 0.0F),
                new NbtFloat("gene_skin", 0.0F),
                new NbtFloat("gene_eyebrightness", 0.5F),
                new NbtCompound("traits"),
            ]);
            entity.AddRange(CreateAppearanceTags());
            return entity;
        }

        /// <summary>
        /// MCA 村人のエンティティ NBT（男性、C 形式＝7.7.0-beta.1 以降。<c>MCADataVersion: 1</c>）を作成する。
        /// </summary>
        /// <remarks>
        /// MCA のキーは PascalCase、性格は名前空間付きの ID。<see cref="CreateVillagerNbt"/> と同じ村人を表す。
        /// 髪は、7.7.x の髪型の移行（<c>Hair</c> を髪型と層に置き換える）をまだ通っていない状態とし、<c>Hair</c> に値を入れ、<c>HairStyle</c> と層は空にする。
        /// </remarks>
        /// <param name="uuid">村人の UUID（int 4つ）</param>
        /// <param name="pos">座標</param>
        /// <param name="profession">職業 ID</param>
        /// <param name="memories">Memories に登録する UUID 文字列と好感度の組</param>
        /// <returns>村人の NBT</returns>
        public static NbtCompound CreateV1VillagerNbt(int[] uuid, (double x, double y, double z) pos, string profession = "mca:guard", params (string uuid, int hearts)[] memories)
        {
            var entity = CreateVillagerBase(uuid, pos, profession);
            entity.AddRange(
            [
                new NbtInt("MCADataVersion", 1),
                CreateMemories("Memories", memories),
                new NbtInt("Gender", 1),
                new NbtInt("Mood", 10),
                new NbtInt("AgeState", 5),
                new NbtInt("HasBaby", 0),
                new NbtString("Personality", PersonalityId),
                new NbtString("Clothes", ClothesTexture),
                new NbtString("Hair", HairTexture),
                new NbtFloat("GeneEumelanin", 0.0F),
                new NbtFloat("GeneFace", 0.0F),
                new NbtFloat("GeneHemoglobin", 0.0F),
                new NbtFloat("GeneMelanin", 0.0F),
                new NbtFloat("GenePheomelanin", 0.0F),
                new NbtFloat("GeneSkin", 0.0F),
                new NbtFloat("GeneEyeBrightness", 0.5F),
                new NbtCompound("Traits"),
                new NbtCompound("nicknames"),
            ]);
            entity.AddRange(CreateAppearanceTags());
            return entity;
        }

        /// <summary>
        /// 形式によらない村人のキー（エンティティ ID、座標、名前、UUID、職業、経験値、インベントリ）を作成する。
        /// </summary>
        private static NbtCompound CreateVillagerBase(int[] uuid, (double x, double y, double z) pos, string profession)
        {
            return new NbtCompound
            {
                new NbtString("id", "mca:male_villager"),
                new NbtList("Pos", NbtTagType.Double) { new NbtDouble(pos.x), new NbtDouble(pos.y), new NbtDouble(pos.z) },
                new NbtString("villagerName", "Taro"),
                new NbtIntArray("UUID", uuid),
                new NbtInt("Xp", 0),
                new NbtCompound("VillagerData") { new NbtString("profession", profession) },
                new NbtList("Inventory", NbtTagType.Compound),
                new NbtList("HandItems", NbtTagType.Compound) { new NbtCompound(), new NbtCompound() },
                new NbtList("ArmorItems", NbtTagType.Compound) { new NbtCompound(), new NbtCompound(), new NbtCompound(), new NbtCompound() },
            };
        }

        /// <summary>
        /// 1.20.1 の形式のアイテムの NBT（<c>id</c>・<c>Count</c>（byte）・<c>tag</c>）を作成する。
        /// </summary>
        /// <param name="id">アイテムの ID</param>
        /// <param name="count">個数</param>
        /// <param name="tag">追加データ（null なら付けない）</param>
        /// <returns>アイテムの NBT</returns>
        public static NbtCompound CreateItemNbt(string id, int count = 1, NbtCompound? tag = null)
        {
            var item = new NbtCompound
            {
                new NbtString("id", id),
                new NbtByte("Count", (byte)count),
            };
            if (tag != null)
            {
                tag.Name = "tag";
                item.Add(tag);
            }

            return item;
        }

        /// <summary>
        /// プレイヤーとの記憶（好感度）の compound を作成する。
        /// </summary>
        private static NbtCompound CreateMemories(string key, (string uuid, int hearts)[] memories)
        {
            var memoriesTag = new NbtCompound(key);
            foreach (var memory in memories)
            {
                memoriesTag.Add(new NbtCompound(memory.uuid) { new NbtInt("hearts", memory.hearts) });
            }

            return memoriesTag;
        }

        /// <summary>
        /// B・C 形式で増えた見た目のキー（すべて既定値＝指定なし）を作成する。
        /// </summary>
        private static NbtTag[] CreateAppearanceTags()
        {
            return
            [
                new NbtString("Skin", ""),
                new NbtInt("SkinColor", DefaultSkinColor),
                new NbtString("HairStyle", ""),
                new NbtString("HairBase", ""),
                new NbtString("HairBangs", ""),
                new NbtString("HairBack", ""),
                new NbtString("HairFront", ""),
                new NbtString("HairExtra", ""),
                new NbtInt("HairColor", UndyedHairColor),
                new NbtInt("EyeColor", DefaultEyeColor),
                new NbtInt("EyeColorLeft", DefaultEyeColor),
                new NbtByte("ClothingLocked", 0),
            ];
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
        /// mca_villages.dat の村1件（<c>data.villages</c> の要素）の NBT を作る。
        /// </summary>
        /// <remarks>
        /// <c>id</c>・<c>name</c>・<c>residentNames</c>・<c>buildings</c> だけを持つ。
        /// <c>beds</c>・<c>reputation</c>・<c>unspentHearts</c> などは、テストで足す（<see cref="CreateReputationNbt"/>）。
        /// </remarks>
        /// <param name="id">村 ID</param>
        /// <param name="name">村の名前</param>
        /// <param name="residents">住民の UUID（ハイフン区切り）</param>
        /// <param name="buildings">建物の種類と範囲（pos0, pos1）</param>
        public static NbtCompound CreateVillageNbt(int id, string name, string[] residents, params (string type, (int x, int y, int z) pos0, (int x, int y, int z) pos1)[] buildings)
        {
            var residentNames = new NbtCompound("residentNames");
            foreach (string resident in residents)
            {
                residentNames.Add(new NbtString(resident, "villager"));
            }

            var buildingList = new NbtList("buildings", NbtTagType.Compound);
            foreach (var building in buildings)
            {
                buildingList.Add(new NbtCompound
                {
                    new NbtString("type", building.type),
                    new NbtInt("pos0X", building.pos0.x), new NbtInt("pos0Y", building.pos0.y), new NbtInt("pos0Z", building.pos0.z),
                    new NbtInt("pos1X", building.pos1.x), new NbtInt("pos1Y", building.pos1.y), new NbtInt("pos1Z", building.pos1.z),
                });
            }

            return new NbtCompound
            {
                new NbtInt("id", id),
                new NbtString("name", name),
                residentNames,
                buildingList,
            };
        }

        /// <summary>
        /// 村の <c>reputation</c>（<c>{&lt;プレイヤー&gt;: {&lt;村人&gt;: int}}</c>）の NBT を作る。
        /// </summary>
        /// <param name="players">プレイヤーの UUID と、村人の UUID ごとの好感度</param>
        public static NbtCompound CreateReputationNbt(params (string player, (string villager, int hearts)[] hearts)[] players)
        {
            var reputation = new NbtCompound("reputation");
            foreach (var player in players)
            {
                var hearts = new NbtCompound(player.player);
                foreach (var villager in player.hearts)
                {
                    hearts.Add(new NbtInt(villager.villager, villager.hearts));
                }

                reputation.Add(hearts);
            }

            return reputation;
        }

        /// <summary>
        /// 家系図（MCA-FamilyTree.dat）の1人分の NBT を作成する。
        /// </summary>
        /// <param name="uuid">本人の UUID（int 4つ。名前のキーになる）</param>
        /// <param name="name">名前</param>
        /// <param name="gender">性別の値（1 = 男性、2 = 女性）</param>
        /// <param name="father">父の UUID（null なら 0）</param>
        /// <param name="mother">母の UUID（null なら 0）</param>
        /// <param name="spouse">配偶者の UUID（null なら 0）</param>
        /// <param name="marriageState">結婚の状態の値</param>
        /// <param name="isDeceased">死亡しているか</param>
        /// <param name="isPlayer">プレイヤーか</param>
        /// <param name="children">子どもの UUID</param>
        /// <returns>1人分の NBT</returns>
        public static NbtCompound CreateFamilyTreeMemberNbt(int[] uuid, string name, int gender = 1, int[]? father = null, int[]? mother = null,
            int[]? spouse = null, int marriageState = 0, bool isDeceased = false, bool isPlayer = false, params int[][] children)
        {
            var childList = new NbtList("children", NbtTagType.Compound);
            foreach (int[] child in children)
            {
                childList.Add(new NbtCompound { new NbtIntArray("uuid", child) });
            }

            return new NbtCompound(ToUUIDString(uuid))
            {
                new NbtString("name", name),
                new NbtInt("gender", gender),
                new NbtByte("isPlayer", (byte)(isPlayer ? 1 : 0)),
                new NbtByte("isDeceased", (byte)(isDeceased ? 1 : 0)),
                new NbtIntArray("father", father ?? [0, 0, 0, 0]),
                new NbtIntArray("mother", mother ?? [0, 0, 0, 0]),
                new NbtIntArray("spouse", spouse ?? [0, 0, 0, 0]),
                new NbtInt("marriageState", marriageState),
                childList,
            };
        }

        /// <summary>
        /// 墓石のあるワールドのデータ（&lt;savePath&gt;/data/mca_graveyard.dat と、墓石のあるチャンクだけのリージョンファイル）を作成する。
        /// </summary>
        /// <remarks>
        /// 同じ名前のリージョンファイルは上書きする。
        /// </remarks>
        /// <param name="savePath">ワールドのセーブデータのパス</param>
        /// <param name="tombstones">墓石の位置・眠っている人の UUID（空いている墓石なら null）・名前</param>
        public static void CreateGraveyard(string savePath, params ((int X, int Y, int Z) Position, int[]? Uuid, string Name)[] tombstones)
        {
            var data = new NbtCompound("data");
            foreach (var state in tombstones.GroupBy(tombstone => (tombstone.Uuid == null) ? "EMPTY" : "FILLED"))
            {
                data.Add(new NbtCompound(state.Key, state
                    .GroupBy(tombstone => (X: tombstone.Position.X >> 4, Z: tombstone.Position.Z >> 4))
                    .Select(chunk => new NbtLongArray(
                        ((chunk.Key.X & 0xFFFFFFFFL) | ((long)chunk.Key.Z << 32)).ToString(CultureInfo.InvariantCulture),
                        chunk.Select(tombstone => PackBlockPos(tombstone.Position)).ToArray()))));
            }

            string dataPath = Path.Combine(savePath, "data");
            Directory.CreateDirectory(dataPath);
            new NbtFile(new NbtCompound("") { data, new NbtInt("DataVersion", 3465) }).SaveToFile(Path.Combine(dataPath, "mca_graveyard.dat"), NbtCompression.GZip);

            foreach (var region in tombstones.GroupBy(tombstone => (X: tombstone.Position.X >> 9, Z: tombstone.Position.Z >> 9)))
            {
                TestRegion.Create(Path.Combine(savePath, "region", $"r.{region.Key.X}.{region.Key.Z}.mca"), region
                    .GroupBy(tombstone => (X: (tombstone.Position.X >> 4) & 31, Z: (tombstone.Position.Z >> 4) & 31))
                    .Select(chunk => (chunk.Key.X, chunk.Key.Z, (byte)2, new NbtCompound("")
                    {
                        new NbtList("block_entities", chunk.Select(tombstone => CreateTombstoneNbt(tombstone.Position, tombstone.Uuid, tombstone.Name)), NbtTagType.Compound),
                    }))
                    .ToArray());
            }
        }

        /// <summary>
        /// 墓石のブロックエンティティの NBT を作成する。
        /// </summary>
        private static NbtCompound CreateTombstoneNbt((int X, int Y, int Z) position, int[]? uuid, string name)
        {
            var tombstone = new NbtCompound
            {
                new NbtString("id", "mca:tombstone"),
                new NbtInt("x", position.X),
                new NbtInt("y", position.Y),
                new NbtInt("z", position.Z),
            };
            if (uuid != null)
            {
                tombstone.Add(new NbtString("entityName", $$"""{"text":"{{name}}"}"""));
                tombstone.Add(new NbtCompound("entityData") { new NbtString("id", "mca:female_villager"), new NbtIntArray("UUID", uuid) });
            }

            return tombstone;
        }

        /// <summary>
        /// ブロックの座標を1つの long に詰める（Minecraft の BlockPos.asLong と同じ）。
        /// </summary>
        private static long PackBlockPos((int X, int Y, int Z) position)
        {
            return ((position.X & 0x3FFFFFFL) << 38) | ((position.Z & 0x3FFFFFFL) << 12) | (position.Y & 0xFFFL);
        }

        /// <summary>
        /// &lt;savePath&gt;/data/MCA-FamilyTree.dat を作成する。
        /// </summary>
        /// <param name="savePath">ワールドのセーブデータのパス</param>
        /// <param name="members">1人分の NBT（<see cref="CreateFamilyTreeMemberNbt"/> で作る）</param>
        public static void CreateFamilyTreeDat(string savePath, params NbtCompound[] members)
        {
            var data = new NbtCompound("data");
            foreach (NbtCompound member in members)
            {
                data.Add(member);
            }

            var root = new NbtCompound("") { data, new NbtInt("DataVersion", 3465) };
            string dataPath = Path.Combine(savePath, "data");
            Directory.CreateDirectory(dataPath);
            new NbtFile(root).SaveToFile(Path.Combine(dataPath, "MCA-FamilyTree.dat"), NbtCompression.GZip);
        }

        /// <summary>
        /// &lt;savePath&gt;/data/mca_civil_registry_&lt;村 ID&gt;.dat（出来事の記録）を作成する。
        /// </summary>
        /// <param name="savePath">ワールドのセーブデータのパス</param>
        /// <param name="villageId">村 ID</param>
        /// <param name="entries">記録の JSON テキスト（新しい順）</param>
        /// <returns>作成したファイルのパス</returns>
        public static string CreateCivilRegistryDat(string savePath, int villageId, params string[] entries)
        {
            var list = new NbtList("entries", NbtTagType.String);
            foreach (string entry in entries)
            {
                list.Add(new NbtString(entry));
            }

            var root = new NbtCompound("") { new NbtCompound("data") { list }, new NbtInt("DataVersion", 3465) };
            string dataPath = Path.Combine(savePath, "data");
            Directory.CreateDirectory(dataPath);
            string path = Path.Combine(dataPath, $"mca_civil_registry_{villageId}.dat");
            new NbtFile(root).SaveToFile(path, NbtCompression.GZip);
            return path;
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
