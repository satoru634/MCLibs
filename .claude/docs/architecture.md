# アーキテクチャ

## プロジェクト構成

```
MCLibs.sln
├── MCToolsCommonLib   汎用ヘルパー（他のどのプロジェクトにも依存しない）
├── MCModelRenderer    モデル読み込み・3D描画（MCToolsCommonLib に依存）
├── MCALib             MOD「MCA Reborn」のデータ（村・村人・スキン）を扱う（MCToolsCommonLib に依存）
└── MCLibsTests        xUnit v3 のユニットテスト（3つのライブラリすべてに依存）
    ├── Helpers/          テスト用ヘルパー（一時フォルダ、ダミー jar / .minecraft 構成 / MCA のワールドの作成など）
    ├── MCToolsCommonLib/ MCToolsCommonLib のテスト（名前空間ごとのフォルダ）
    ├── MCModelRenderer/  MCModelRenderer のテスト（名前空間ごとのフォルダ）
    └── MCALib/           MCALib のテスト（名前空間ごとのフォルダ）
```

### MCToolsCommonLib

| フォルダ | 主なクラス | 役割 |
|---|---|---|
| `BaseData/` | `Point3D`、`PointXZ`、`PointRange`、`EntityInfoBase`、`InventoryItem` | 座標・範囲判定・エンティティ/インベントリのデータ型（`InventoryItem`・`EntityInfoBase.ItemInfo` は MCItemViewer などのために残しているが、MCALib では使わない） |
| | `BlockState`、`ChunkSurface`、`SurfaceColumn` | ブロックの状態（ID とプロパティ。値で比べるので辞書のキーに使える）と、チャンクの表面（16×16 列） |
| | `ItemStackInfo`、`ItemEnchantment` | アイテム1つ分の情報（ID・個数・`tag` の文字列・付けた名前・エンチャントの一覧・耐久値の減り）。NBT からは `IItemStackReader` で作る |
| `Common/` | `CommonLib` | 静的ヘルパー。JSON/CSV 読み書き、バージョン比較（`CompareVersion`）、バージョン検出（`GetMinecraftProgramFiles` / `GetMinecraftProgramFilePath`）、ワールド/ディメンション一覧、NBT 文字列化など |
| | `ImageProcessing` | OpenCV の `Mat<Vec4b>` に対する重ね合わせ・色の乗算・マスク生成 |
| | `Setting<T>` | JSON 設定ファイルの読み書き |
| | `NbtValueReader` | NBT の compound から値を読む補助。キーが無いとき・型が違うときは例外にせず既定値を返す。数値は型（byte〜double）を問わず読み、Minecraft と同じ規則で変換する。小数（`GetFloat`・`GetDouble`）の NaN・無限大は既定値にする（JSON に書けないため） |
| | `IItemStackReader`、`TagItemStackReader`、`ItemStackReaders` | アイテムの NBT を `ItemStackInfo` にする読み取り。形式は Minecraft のバージョンで変わるので、`ItemStackReaders.ForMinecraftVersion` で選ぶ。今は 1.20.4 までの形式（`id`・`Count`・`tag`）の `TagItemStackReader` だけ。空のスロット（`{}`・空気・個数 0 以下）は null |
| | `JsonTextComponent`、`TextTemplatePart` | Minecraft の JSON テキスト（アイテムの名前など）を、装飾を除いた文字列にする。翻訳キーを引く処理を渡すと、訳して引数（`with`）も埋め込む。`SplitTemplate` は翻訳文（`%1$s` など）を文字と引数の部分に分ける |
| | `SnbtWriter` | NBT を SNBT（文字列で書いた NBT）にする（fNbt には SNBT を書き出す機能が無いため）。書き方は Minecraft 1.20 の `/data get` の出力に合わせる（「SNBT の書き方」の節）。`WriteList` は NBT の一覧を、1行に1つの SNBT のリストとして書く |
| | `ItemBaseViewModel<T>`、`NotifyInfo`、`ProgressInfo` | UI バインド用の小さなデータ型 |
| `Utils/` | `JarLoader` | クライアント jar（zip）から JSON・画像・ファイル一覧を読み込む基底クラス。`GetTranslation(key[, languageCode])` で言語キーの翻訳を引く（jar の `assets/*/lang/<言語>.json` をまとめて読み、jar の名前空間のファイルを優先。バニラの英語以外は `assets/objects` から。無いキーは `en_us`、それでも無ければ null）。`GetModVersion` で `mods.toml` の `version` を返す |
| | `MCRegion` | リージョンファイル（.mca）からチャンクの NBT を取得。`ReadFile` は読み込み専用で開き、ほかのプロセスの読み書き・削除を妨げない（Minecraft がワールドを開いている間も読める）。`GetChunkData` はチャンクが無いときも読めないときも null、`TryGetChunkData` は読めない（ヘッダーが途中で切れている・位置や長さが割り当てられたセクターやファイルの外を指す・ZLib 以外の圧縮形式・圧縮や NBT が壊れている）ときに false を返して区別する。0 バイトのファイルは Minecraft と同じく空のリージョン |
| | `ChunkSurfaceReader` | ブロックのリージョンファイル（`region/`）のチャンクから、上から見たときのブロック・高さ・バイオーム・水の深さを読む（地図用。「地形の読み込み」の節） |
| | `ModCollector`、`ResourcePackInfo` | MOD jar・リソースパックの収集と検索。`ModCollector.GetModVersion(名前空間)` で MOD のバージョンを返す |
| | `ConvertJsonValue` | JSON 値（`object`）を int/double/string に変換 |

### MCModelRenderer

| フォルダ | 主なクラス | 役割 |
|---|---|---|
| `MCModels/` | `BlockModel`、`ModelElements`、`ModelFace`、`ModelRotation`、`ModelDisplay` | モデル JSON（elements / faces / rotation / display）のデータ型 |
| `Utils/` | `BlockModelLoarder` | `JarLoader` を継承。アイテム一覧の作成、モデル＋テクスチャの読み込み |
| | `ItemModelInfo` | `JarLoader` を継承。1.21.4 以降の `assets/<ns>/items/*.json` からモデルパスを解決 |
| | `ModelRender` | HelixToolkit SharpDX でシーンを構築し `Viewport3DX` に描画、PNG 出力 |
| | `OffscreenModelRender` | ウィンドウを使わずにモデルを描画し、背景が透明な画像（`Mat<Vec4b>`）にする（アイテムのアイコン用） |
| | `ItemIconProvider` | アイテム ID からアイコンを作って PNG に保存し、使い回す。アイテム・エンチャントの表示名も引く |
| | `BlockColorProvider` | ブロックの状態とバイオームから、地図に描く色を求める。求めた色はファイルに保存して使い回す（「ブロックの色」の節） |
| | `TerrainMapRenderer`、`TerrainTile`、`TerrainMapResult` | リージョンファイルから、上から見た地形の画像を作って PNG に保存し、使い回す（「地形の画像」の節） |
| | `BlockTextureResolver`、`BiomeColorReader`、`ResourceJars`（internal） | `BlockColorProvider` の部品。上の面のテクスチャを探す・バイオームの草／葉／水の色を求める・バニラと MOD の jar からファイルを読む |
| | `SafeFileWriter`（internal） | キャッシュのファイルの保存（一時ファイルに書いてから置き換える。使用中なら試し直す） |
| | `ColorConverter`、`CommonCalc`、`ItemInfo` | 色変換、座標変換・回転行列、アイテム種別と表示名 |
| `Resources/` | `colorset.json` | テクスチャに乗算する固定色（草・葉・スポーンエッグなど） |

### MCALib

MOD「MCA Reborn」（[minecraft-comes-alive](https://github.com/Luke100000/minecraft-comes-alive)、名前空間 `mca`）のセーブデータとテクスチャを扱います。名前空間は `MCALib.Data` / `MCALib.Utils` / `MCALib.Resources` です。

| フォルダ | 主なクラス | 役割 |
|---|---|---|
| `Data/` | `CommonDefine` | 定数定義。衛兵として数える職業 ID（`GuardProfessionIds`）、人口に数えない職業 ID（`NonResidentProfessionIds`）、`EntityType`、`AgeState`（Baby=1〜Adult=5）、スキン正面の部位矩形（`SkinFrontPositions`）、インベントリサイズ（27）、顔パーツ数（22。古い方式）、スキン生成で使う特性の ID（アルビノ・オッドアイ・虹色の髪・虹色の目） |
| | `MCAVillagerInfo` | `EntityInfoBase` を継承した MCA 村人の情報。NBT を C 形式に変換してから（「MCA のデータの形式の変換」の節）、性別・あだ名・好感度・気分・年齢・妊娠と赤ちゃんの性別・ゾンビ化の進行度・職業 ID（`ProfessionId`）とレベル・交易済み・村 ID（`VillageId`）・性格（`PersonalityId`、変換前の名前 `PersonalitySourceName`）・特性（`TraitIds`）・見た目（`Appearance`）・読み込んだときの形式（`DataFormat`）・装備（`Equipment`）・インベントリ（`Inventory`。`ItemStackInfo` の一覧）を取得する。家・職場・集会所の位置（`HomePosition`・`JobSitePosition`・`MeetingPointPosition`。`Brain.memories` の `minecraft:home`・`minecraft:job_site`・`minecraft:meeting_point` で、ディメンションも持つ `VillagerMemoryPosition`。覚えていなければ null）も読む。アイテムはコンストラクタに渡された `IItemStackReader` で読む（省略時は `TagItemStackReader`）。キーが無いときは MCA の既定値にする。職業の表示名（`Profession`）は職業 ID から表示言語で求める。アルビノ・オッドアイ（`IsAlbino`・`IsHeterochromia`）は特性から求める。`GetHearts` で好感度（記録がなければ 0）、`GetNickname` であだ名、`GetSummary` で表示用の要約を返す |
| | `VillagerEquipment` | 村人の装備（メインハンド・オフハンド・頭・胴・脚・足の `ItemStackInfo?`）。`HandItems` は [メイン, オフ]、`ArmorItems` は [足, 脚, 胴, 頭] の順に読む |
| | `VillagerAppearance`、`VillagerHairLayers` | 村人の見た目（スキン生成に使う値）。服・髪・髪の層（B・C 形式）・肌のテクスチャ・肌/髪/目の色（ARGB）・遺伝子（`Genes`。名前 → 値。無ければ 0.5）。髪を染めているかは `IsHairDyed`（`HairColor` が `0xFF000000` 以外） |
| | `CacheInfo` | 中間キャッシュの情報（`cache_info.json`。形式のバージョン `SchemaVersion`） |
| | `FamilyTree`、`FamilyTreeMember`、`McaRelationshipState` | 家系図（`data/MCA-FamilyTree.dat`）。`FamilyTree.Load` で読み（ファイル・フォルダが無ければ空の家系図、開けなければ `IOException`・`UnauthorizedAccessException`、NBT として読めなければ `InvalidDataException`。無いかどうかは開いてみて決める。`File.Exists` はアクセスを拒否されたときも false を返すため）、UUID で人（`FamilyTreeMember`：名前・性別の値・プレイヤーか・死亡しているか・父・母・配偶者・結婚の状態・子ども）を引く。父・母・配偶者・子ども・兄弟姉妹（親の一方が同じ人を含む。MCA の `siblings()` と同じ）・孫を返す。架空の親の判定（`IsGeneratedParent`）と世代（`GetGeneration`。数える親がいなければ第1世代、いれば親の世代の大きいほう＋1。全員分を初めて呼ばれたときにまとめて求める）も返す。相手が家系図に無いときは除く（MCA の家系図の画面と同じ）。UUID は小文字にそろえ、0 の UUID は「いない」（空文字）にする。結婚の状態・性別の範囲外の値は、MCA と同じく未婚・未設定にする |
| | `CivilRegistry`、`CivilRegistryEntry`、`CivilRegistryEventKind`、`CivilRegistryPerson`、`CivilRegistryTextPart` | 村の出来事の記録（`data/mca_civil_registry_<村 ID>.dat`）と、その1件・種類（結婚・出生・死亡・その他）・名前が出てくる人・文の部分（「出来事の記録」の節） |
| | `McaModVersion` | MCA の jar のバージョン（`7.6.12+1.20.1` など）の解析と比較（SemVer の規則。`+` 以降は比べず、`-beta.N` は正式版より前。プレリリース・ビルドメタデータは英数字と `-` の空でない識別子だけを受け付ける）。`V1DataFormat`（7.7.0-beta.1）は新しい形式になった最初の版、`LayeredSkin`（7.6.28-beta.1）はスキンの顔と髪の構成が変わった最初の版 |
| | `MarriageObstacle` | 村人が結婚できない理由（大人ではない・結婚・婚約・約束・好みが合わない・親族）。`MarriageCandidateFinder` が返す |
| | `McaDataFormat` | 村人のデータの形式（`Legacy`＝A 形式 7.6.12〜7.6.27、`Transitional`＝B 形式 7.6.28-beta、`V1`＝C 形式 7.7.x、`Unknown`＝`MCADataVersion` が 2 以上） |
| | `VillageInfo` | 村 ID・名前・範囲（`LeftTop` / `RightBottom`）・中心・人口・衛兵数・衛兵率・住民登録の人数・ベッドの数・建物の種類ごとの数（`BuildingCounts`）・建物の種類と位置（`Buildings`。`VillageBuilding`）・プレイヤーごとの総好感度（`Reputation`、`GetReputation`。村の `reputation` から求める MCA の計算）・配り切れていない好感度（`UnspentHearts`）・住民の好感度の合計（`ResidentHearts`。`VillagerInfoGenerator` が村人から集計する）と、その2つを足した総好感度（`GetTotalHearts`）。`mca_villages.dat` の村1件の NBT から作る（キーが無くても例外にしない）。建物が無い村は範囲が決まらないので `HasRange` が false で、座標は (0, 0, 0)。人口・衛兵は `VillagerInfoGenerator` が村人から集計する |
| | `ScannedEntity`、`EntityScanResult` | `EntityScanner` が見つけたエンティティ1体（ID・UUID・名前・座標・乗り物の ID と UUID・乗り物・NBT そのもの）と、読み込みの結果（エンティティの一覧・座標が読めず読み飛ばした数・開けなかったリージョンファイル） |
| | `MCAVillagerInfoMap`、`VillageInfoMap`、`CsvExtraColumn<T>` | CsvHelper の `ClassMap`（CSV 出力の列定義）。`MCAVillagerInfoMap` は好感度・あだ名の列に、`VillageInfoMap` は総好感度の列にプレイヤー UUID を使うため、コンストラクタで UUID を受け取る（出力には `CommonLib.WriteCsv(path, data, classMap)` を使う。`VillageInfoMap` の引数なしのコンストラクタは総好感度が 0 になる）。`MCAVillagerInfoMap` の以前からある 32 列（`villager_name`〜`hetero`）は名前・順番・値の意味を変えず、見た目の列は `Appearance` などから求める。追加した列（`village_id`〜`data_format`、`generation`）は末尾にある。`generation`（世代）は、コンストラクタに家系図（`FamilyTree`）を渡したときだけ値を出す（`VillagerInfoGenerator` は読み込んだ家系図を渡す。家系図にいない村人は空）。`VillageInfoMap` も、以前からある 13 列（`village_name`〜`guard_rate`）の後ろに `village_id`〜`has_range`・`total_hearts` を足した（`reputation` は MCA の計算、`total_hearts` は住民の好感度の合計＋配り切れていない好感度）。どちらも、利用側が持つデータの列（`CsvExtraColumn<T>`。列の名前と、1行のデータから値を求める処理）をコンストラクタに渡すと、決まった列（`ColumnCount` 列。村人 43・村 20）の後ろに渡した順で足す（値が null なら空） |
| `Utils/` | `VillagerInfoGenerator` | ワールドのセーブデータから村と村人の一覧を作る。進捗通知・キャンセル、差分更新（中間 JSON のキャッシュ）、家系図の読み込み（`FamilyTree`）、村・村人の検索、CSV・スキンの出力。`IDisposable` |
| | `TombstoneReader` | 墓石（`Tombstone`。位置・埋まっているか・眠っている人の UUID と名前）を読む |
| | `EntityScanner` | エンティティファイルから、箱の範囲（村の範囲など）にいるすべてのエンティティを読む（「エンティティの読み込み」の節） |
| | `MarriageCandidateFinder` | 村人と結婚できる村人を探す（`Find`）。相手ごとの結婚できない理由（`GetObstacles`）と、本人だけの理由（`GetObstacle`。年齢・結婚の状態）も返す。条件は MCA が村人どうしを自動で結婚させるときと同じ。村は調べないので、探す範囲は渡す村人で決める。癖は quirks.md |
| | `CivilRegistryTranslator` | 出来事の記録を、MCA の jar とバニラの jar の言語ファイルで表示言語の文にする |
| | `VillagerSkinGenerator` | 村人の 64x64 のスキン画像を作る。組み立ては jar のバージョンに合った方式（`ISkinComposer`）に任せる（`CreateComposer`）。PNG 出力と顔サムネイル（`BitmapSource`）の生成。`IDisposable` |
| | `ISkinComposer`、`LegacySkinComposer`、`LayeredSkinComposer` | スキンの組み立て方式。`LegacySkinComposer` は 7.6.28-beta.1 より前の jar の方式（素体 → 目 → 髪 → 服）、`LayeredSkinComposer` はそれ以降の jar の方式（MCA 7.7.3 の `SkinExporter` の移植。肌 → 顔 → 服 → 髪の層） |
| | `SkinTextureSource` | スキンのテクスチャ（名前空間で MCA の jar・リソースパック・Immersive Library を切り替える）とカラーマップを引く。テクスチャがあるかの確認（`Exists`・`TryGetTexture`）と、顔の一覧（jar の `assets/mca/eyes/normal.json`）の読み込み（`ReadFaceTextures`）もできる。どの組み立て方式からも使う。`IDisposable` |
| | `McaNameResolver` | MCA の ID を表示名にする（性格・特性・気分の段階・建物の種類は MCA の jar の言語ファイルから、職業は `MCAStrings` から）。言語は `MCAStrings.Culture` で呼び出すたびに決める。「表示名の解決」の節 |
| `Utils/Format/` | `McaFormatDetector` | 村人の NBT から形式（`McaDataFormat`）を判定する（村人1人ごと） |
| | `McaEntityNormalizer`、`McaNormalizationResult` | A・B 形式の村人の NBT を C 形式に変換する（MCA 7.7.x の `McaDataFixers.update`・`PersonalityAndTraitsFix` の移植）。元の NBT はコピーしてから変換し、変換後の NBT・元の形式・変換前の性格の名前を返す（「MCA のデータの形式の変換」の節） |
| `Resources/` | `MCAStrings`、`Strings.resx`（日本語・既定）、`Strings.en.resx`（英語） | MCALib が作る表示文言（職業・性別・年齢の段階の名前、性格が決め直される村人の表示・気分の書式、進捗、エラー）。言語は `MCAStrings.Culture` で指定し、未指定（null）なら日本語。職業名のキーは `Profession_<職業 ID>`。英語はサテライトアセンブリにせず本体に埋め込む（[quirks.md](quirks.md)） |

## MCA 村・村人情報の読み込みの流れ（`VillagerInfoGenerator`）

1. **初期化**（コンストラクタ `(gameDirectory, worldName, outputBasePath)`）
   - セーブデータは `<gameDirectory>/saves/<worldName>/`、出力先は `<outputBasePath>/<worldName>/` です。出力先と `_region/` フォルダがなければ作成します。
   - `level.dat` の `Data.Player.UUID` からプレイヤー UUID を取得します（シングルプレイ前提）。
   - `VillagerSkinGenerator(gameDirectory)` を作成します。MCA Reborn の jar がなければ `FileNotFoundException` になります。
2. **村の情報の作成**（`StartGenerateInfoAll` → `InitData` → `GenerateVillageInfo`）
   - `cache_info.json` の `SchemaVersion` が `VillagerInfoGenerator.CacheSchemaVersion` と違う（ファイルが無い場合も）ときは、`_region/` の JSON と `entities_list.json` を消して、全体を読み直します。
   - `entities_list.json`（前回処理したエンティティファイルのタイムスタンプ）を読み込みます。
   - `data/mca_villages.dat` の `data.villages` を読み、1件ごとに `VillageInfo` を作ります（キーが無くても例外にしません）。
     - `residentNames` のキー（村人 UUID）→ 村（`VillageInfo` そのもの）を住民リスト（`_residentVillages`）に登録します。村の名前は無いことも重なることもあるので、名前では紐付けません。同じ村人が複数の村にいるときは、先に読んだ村の住民にします。件数は `ResidentCount` です。
     - `buildings` の `pos0X/Y/Z` の最小値と `pos1X/Y/Z` の最大値を村の範囲とし、外側に 32 ブロック（`VillageInfo.RangeMargin`）のマージンを加えます。中心は範囲の中心です。建物が無い村は範囲なし（`HasRange` が false）にします。建物の種類（`type`）ごとの数も数えます。
     - 総好感度は、プレイヤーごとに `reputation.<プレイヤー>` の値の合計に `unspentHearts.<プレイヤー>` を足したものです（MCA の `Village.getReputation`）。
     - ただし MCA 7.6.12 は、村人の好感度を村の `reputation` に約 60 秒ごと（村人ごとに 1200 tick に1回、村人が読み込まれていてプレイヤーがいるとき）にしか写しません（`Residency.tick`）。好感度を変えた直後にセーブすると、村の `reputation` は古い値のまま残ります。そのため、村人を読み込んだ後に、住民リストでその村に属する村人の好感度を合計して `ResidentHearts` に入れ、`GetTotalHearts`（住民の好感度の合計＋`unspentHearts`）でも求められるようにしています。範囲内にいるだけで住民リストに無い村人は、MCA の村の総好感度にも入らないので数えません。
3. **村人の読み込み**（`GenerateInfoAll`、`Task.Run` で別スレッド実行）
   - `entities/*.mca`（ファイル名 `r.<X>.<Z>.mca` からリージョン座標を取得）を順に処理し、1ファイルごとに `IProgress<ProgressInfo>` へ進捗を通知します。`CancelGenerate` でキャンセルできます。
   - ファイルの最終更新日時が `entities_list.json` の値と異なる場合だけ、`MCRegion` で 32x32 チャンクを読み、`_region/region_<X>_<Z>.json` に中間結果を保存します。同じ場合は中間結果の JSON を読み込みます。
   - チャンクの `Position` が無いときは、リージョン座標×32＋リージョン内のチャンク座標をワールドチャンク座標にします。
   - チャンクの `Entities` のうち、ID が `mca:male_villager` / `mca:female_villager` のもの、および `minecraft:boat` の `Passengers` にいる MCA 村人を `MCAVillagerInfo` にします。住民リストにあれば住んでいる村の名前を設定します（なければ `"-"`）。中間結果の JSON から読んだ村人も、今の住民リストで設定し直します。
   - 1人の村人の読み取りに失敗しても（座標・UUID が読めないなど）、全体は止めずにその村人を読み飛ばし、`SkippedVillagerCount` に数えます。読み飛ばした村人がいたエンティティファイルは `entities_list.json` に更新日時を記録しないので、次の読み込みでも読み直します（件数は毎回数えられます）。
4. **家系図の読み込み**（`ReadFamilyTree`）
   - 村人の一覧を UUID で引く表（`FindVillager` で使う）を作ってから、`data/MCA-FamilyTree.dat` を `FamilyTree` に読みます。家系図は毎回ファイルから読み、中間キャッシュには入れません。
   - ファイルが無いときは空の家系図です。読めないとき（壊れている・開けない・アクセスを拒否された）は空の家系図にして `IsFamilyTreeReadFailed` を true にし、村・村人の読み込みは止めません。
5. **墓石の読み込み**（`ReadTombstones`）
   - `TombstoneReader` で `data/mca_graveyard.dat` の墓石の位置と、埋まっているか・空いているかを読み、`Tombstones` に入れます。だれの墓かは、墓石のあるチャンク（`region/*.mca`）のブロックエンティティ `mca:tombstone` の `entityData.UUID`・`entityName` から読みます。毎回ファイルから読み、中間キャッシュには入れません。
   - ファイルが無いときは空です。読めないときは空にして `IsGraveyardReadFailed` を true にします。チャンクを読めない墓石は、位置だけで、UUID と名前は空文字です。
6. **村の集計**（`UpdateVillageInfo`）
   - 村ごとに `SelectVillagers` で村人を集め、職業 ID が `NonResidentProfessionIds`（無法者）以外を人口、`GuardProfessionIds`（衛兵・弓兵）を衛兵として数え、衛兵率を算出します。表示名は言語で変わるため、職業 ID で判定します。村の一覧は名前順に並べます。
   - 最後に `entities_list.json` と `cache_info.json` を更新します。キャンセルしたときは更新しません。

### 村の検索・出力

- `FindVillage(name)`: 名前が一致する村を返します。
- `FindVillageForTargetRange(PointRange)`: 村の範囲（`LeftTop`～`RightBottom` の矩形）が検索範囲の円と重なる村を、中心までの距離が近い順に返します（XZ 平面のみ。同じ距離の村は `VillageList` の順。範囲が無い村は含めない）。
- `SelectVillagers(village)`: 住民リストでその村（`VillageList` の要素。名前ではなく村そのもので比べる）に属する村人に加え、どの村にも属さず村の範囲（XYZ）内にいる村人を返します（範囲が無い村では、住民リストの村人だけ）。
- `FindListingVillage(villager)`: 村人がどの村の `SelectVillagers` に入るかを返します（住民リストに登録されていればその村、されていなければ範囲内にいる最初の村。どちらでもなければ null）。家族を村人一覧で選ぶときに使います。
- `FindResidentVillage(villager)`: 村人が住民リストに登録されている村を返します（範囲内にいるだけの村人は null）。村の範囲の内外は `VillageInfo.IsInRange(point)` で調べます（両端を含む。範囲が無い村は false）。
- `HasHome(villager)`: 村人に家（ベッド）があるかを返します。村人自身の記憶（`Brain.memories` の `minecraft:home`。`MCAVillagerInfo.HomePosition`）か、どれかの村の `residentHomes`（`VillageInfo.ResidentHomeUuids`）にあれば true です。
- `FindVillager(uuid)`: UUID（大文字・小文字は区別しない）で読み込んだ村人を返します。同じ UUID の村人が重なれば先の村人です。
- `OutputVillageInfo()`: `<outputBasePath>/<worldName>/all_village_info.csv`。総好感度の列は `level.dat` のプレイヤーの値です。
- CSV を出すメソッド（`OutputVillageInfo`・`OutputVillagerListCSV`・`OutputVillagerListCSVForVillage`）は、省略できる引数 `extraColumns` で追加の列（`CsvExtraColumn<T>`）を受け取り、末尾に足します（MCACivilRegistryTool がメモ・☆・タグを出すのに使う）。
- `OutputVillagerListCSV(basePath, villageName)`: `<basePath>/<villageName>/all_villagers.csv`。村は `FindVillage` で探すので、同じ名前の村があるときは最初の村になります。
- `OutputSkin(basePath, villageName)`: `<basePath>/<villageName>/skins/<UUID>.png`。村の探し方は上と同じです。
- `OutputVillagerListCSVForVillage(basePath, village)`・`OutputSkinForVillage(basePath, village)`: 村（`VillageList` の要素）を指定して出力します。出力先は `<basePath>/<GetOutputFolderName(village)>/` の下です（ファイル名は上と同じ）。同じ名前の村を見分けるときはこちらを使います。名前を受け取るメソッドのオーバーロードにすると `null` リテラルを渡す呼び出しがあいまいになるので、別の名前にしています。
- `GetOutputFolderName(village)`: 村ごとの出力先のフォルダ名です。`VillageList` のどの2つの村も別のフォルダになるように決めます。名前は大文字・小文字を区別せずに比べます（Windows では同じフォルダになるため）。
  - 村の名前はセーブデータの値なので、まずフォルダ名に使える形にします。ファイル名に使えない文字（パスの区切り文字など）は `_` にし、末尾の `.` と空白を取り除き、空になれば `_`、予約名（`CON`・`nul.txt` など）は先頭に `_` を付けます。`..` などで出力先の外に出ることはありません。以下の「名前」は変換後の名前です。
  - 名前がほかの村と重ならない村は、村の名前です。
  - 重なる村は `<名前>_<村 ID>` です。村 ID が同じ名前の村の中で重なる・無い（`NoVillageId`）とき、またはほかの村のフォルダ名と重なるときは、`<名前>_index<VillageList での位置>` にします（それも重なれば後ろに `_2`、`_3`… を付ける）。

## エンティティの読み込み（`EntityScanner`）

村人の読み込み（`VillagerInfoGenerator`）とは別に、箱の範囲にいるすべてのエンティティを読みます。結果は保存しません（キャッシュを作らない）。MCACivilRegistryTool のエンティティの一覧（村の範囲のエンティティ）に使います。

- **読むファイル**：渡したフォルダ（読み込んでいるディメンションの `entities`）の `r.<X>.<Z>.mca` のうち、範囲にかかるリージョンファイルの、範囲にかかるチャンクだけを読みます。判定に使う座標は四捨五入するので、最小の側は1ブロック広げて探します（例えば X が 511.5 のエンティティはリージョン 0 にいるが、512 として判定する）。フォルダが無ければエンティティなしです。
- **範囲の判定**：村人の読み込み（`SelectVillagers`）と同じく、`Pos` を四捨五入した整数が、X・Y・Z とも範囲の両端を含む内側にあるかで決めます。`ScanVillageAsync` は村の範囲（`LeftTop`～`RightBottom`）を使い、範囲が無い村はエンティティなしです。
- **乗り物**：`Passengers` を、乗り物の種類を問わず入れ子までたどります（深さ `MaxPassengerDepth`＝64 まで）。乗客も自分の座標で判定し、乗り物の ID・UUID を持ちます。乗り物も範囲にいれば `Vehicle` でたどれます。乗り物の NBT には乗客が入ったままなので、SNBT で出すときは `Vehicle` が null のものだけを出せば重なりません。
- **名前**：MCA の村人は村人の名前（`villagerName`。古い形式は C 形式にそろえてから読む）、それ以外と名前の無い MCA の村人は `CustomName`（JSON のテキスト）を `JsonTextComponent` で文字にしたものです。
- **失敗**：座標が読めないエンティティは数えて（`SkippedEntityCount`）読み飛ばし、乗客はたどります。開けないリージョンファイルと、範囲にかかるチャンクが1つでも読めない（`MCRegion.TryGetChunkData` が false）リージョンファイルは `FailedRegionFiles` に入れて、ほかのファイル・チャンクを読みます（読めたチャンクのエンティティは結果に入ります）。範囲にかからないチャンクは読まないので、壊れていても入りません。
- **進捗・キャンセル**：リージョンファイルを1つ読むごとと、終わったときに `IProgress<ProgressInfo>` へ知らせます。キャンセルはチャンクを1つ読むごとに確かめ、例外にせず、それまでに読んだ分を `EntityScanResult.IsCanceled` を true にして返します（別のスレッドの処理から例外を出すと、デバッガーがそこで止まるため）。`ScanAsync`・`ScanVillageAsync` は別のスレッドで読みます。

## 出来事の記録（`CivilRegistry`）

1. **読み込み**：`CivilRegistry.Load(worldPath, villageId)` が `<worldPath>/data/mca_civil_registry_<村 ID>.dat` を読みます。`worldPath` はワールドのフォルダ（`level.dat` のある場所）で、ディメンションのフォルダではありません。ファイルが無い・村 ID が `NoVillageId` のときは空の記録、読めないときの例外は `FamilyTree.Load` と同じです。
2. **順番**：`Entries` はファイルの順のままで、新しい順です。
3. **種類と人**：`CivilRegistryEntry` は翻訳キーから種類（`Kind`）を決め、引数から人（`People`。名前と、あれば UUID）を読みます。翻訳キーの引数（名前の無いモブの種類・道具）は人として扱いません。JSON として読めない記録も捨てず、「その他」にして文字列をそのまま出します。
4. **文**：`CivilRegistryTranslator` が表示言語（`MCAStrings.Culture`）で文にします。`GetText` は1つの文字列、`GetParts` は名前とそれ以外に分けた部分です（利用側で名前をリンクにするため）。訳が無いときは「`<翻訳キー> (<名前>, <名前>)`」にします。バニラの jar は `JarLoader` で渡します（バージョンも渡す。英語以外の訳をアセットから探すため）。

## 地形の読み込み（`ChunkSurfaceReader`）

`MCRegion.TryGetChunkData` で取得したチャンクの NBT を `ChunkSurfaceReader.Read(chunk, isTransparent, maxY)` に渡すと、各列のいちばん上のブロックが `ChunkSurface` で返ります（1.18 以降の形式だけ）。

- **探し方**：`Heightmaps.WORLD_SURFACE` の高さから下へ、空気と透明なブロックを飛ばして探します。どのブロックが透明かは、呼び出し側が `isTransparent` で決めます（空気と水については尋ねない）。
- **ハイトマップのビット数**：ワールドの高さで変わるので、配列の長さから求めます。11 ビットと 12 ビットは同じ長さになり区別できないため、1つに決まる 10 ビットまでを使い、それ以外は（ハイトマップが無いときも）いちばん上から探します。
- **天井のあるディメンション**：`maxY` を渡すと、その高さから下を探します。
- **水**：水は透明にせず、水面を `minecraft:water` として返し、水のブロックが続く数を `WaterDepth` に入れます。海草・昆布と、透明で `waterlogged` のブロックも水とみなします。透明でない `waterlogged` のブロック（ハーフブロックなど）は、そのブロックを返します。
- **返す値**：出すブロックが無い列（奈落まで空気）は null です。生成が終わっていない（`Status` が `full` でない）チャンク・1.17 以前の形式・壊れているチャンクは、チャンクごと null を返します。バイオームだけが読めないときは空文字にして、地形は返します。

## SNBT の書き方（`SnbtWriter`）

Minecraft 1.20 の `StringTagVisitor`（`/data get` の出力）と同じ形で書きます。

- 数値の接尾辞は byte `b`・short `s`・long `L`・float `f`・double `d`（int は無し）。byte は符号付き（fNbt の `NbtByte` は符号なしなので、255 は `-1b`）。小数は Java の `Double.toString`・`Float.toString` と同じ形です。往復できる最短の桁で、10<sup>-3</sup> 以上 10<sup>7</sup> 未満は指数を使わずに小数点の後に1桁以上（`64.0d`・`0.001d`）、それ以外は指数の形（`1.0E-5d`・`1.0E20d`。指数に `+` と先頭の0を付けない）にします。最短が1桁のときは Java と同じく、値に近い2桁があればそれを使います（`4.9E-324d`）。非数・無限大は `NaNd`・`Infinityd`・`-Infinityd` です。表示言語・地域によらず小数点は `.` です。Minecraft 1.20.1 が動く Java 17 の `Double.toString` は、まれに最短より長い桁を出す（JDK 19 で直った不具合）ので、そのときだけ桁が合いません（どちらも読むと同じ値）。
- 配列は `[B;1B,-1B]`・`[I;1,2]`・`[L;1L,2L]`、compound は `{キー:値,キー:値}`、リストは `[値,値]` で、空白を入れません。compound のキーの順は fNbt の順です。
- キーは英数字と `_`・`-`・`.`・`+` だけならそのまま書き、それ以外は `"` で囲みます。文字列はいつも `"` で囲み、`\` と `"` だけをエスケープします。改行などの制御文字はそのまま書きます（Minecraft 1.20 の SNBT の読み込みはほかのエスケープを受け付けないため）。そのため、改行を含む文字列があると、`WriteList` の出力の1体が複数の行になります。

## MCA のデータの形式の変換（`McaFormatDetector`・`McaEntityNormalizer`）

MCA Reborn は 7.7.0 で村人の NBT の形式を変えました（キー名の PascalCase 化、性格の ID 化など）。1つのワールドに新旧の形式が混ざるため、村人1人ごとに形式を判定し、C 形式にそろえてから読みます。規則の詳細は利用側ツール（MCACivilRegistryTool）の `docs/mca-version-differences.md` にあります。

1. **判定**（`McaFormatDetector.Detect`）
   - `MCADataVersion`（数値）が 1 なら `V1`、2 以上なら `Unknown`。無い（0 以下・数値でない）ときは、`HairColor`・`HairStyle`・`Skin` のどれかがあれば `Transitional`、無ければ `Legacy`。
2. **変換**（`McaEntityNormalizer.Normalize`）。`Legacy`・`Transitional` だけ変換し、`V1`・`Unknown` はコピーをそのまま返します。
   - キー名を対応表（`LegacyKeys`。MCA の `LEGACY_KEYS` と同じ 37 件）で変えます。旧キーと新キーが両方あるときは新キーの値を残し、表に無いキーはそのまま残します。
   - 性格：数値は順番で ID に（範囲外は `mca:unassigned`）、文字列は小文字にして名前空間 `mca` の古い名前（`witty` など）を新しい名前に変えます。ATHLETIC は `mca:unassigned` にし、特性 `mca:athletic` を足します。
   - 特性：キーを小文字にし、`:` が無ければ `mca:` を付けます（名前空間付きのキーが優先）。
   - 髪の色：`HairColor` が無いときだけ、`hair_color_*`（float 3つ）から ARGB の int を作ります（3つとも 0 以下なら `0xFF000000`＝染めていない）。
   - 最後に `MCADataVersion` を 1 にします。旧来の入れ子の形式（`MCAData` の compound）は、中身を変換して直下に移します。
   - 結果の `SourcePersonalityName` は変換前の性格の名前（`witty` など）で、性格の表示名を jar のバージョンに合わせて引くために使います。

## 表示名の解決（`McaNameResolver`）

1. **初期化**
   - `McaNameResolver(gameDirectory)` は `<gameDirectory>/mods` から `ModCollector` で名前空間 `mca` の jar を探します。`FromModJar(path)` は jar を直接指定します。jar が無いときも、jar が開けない（mods フォルダに壊れた jar・名前空間が重なる jar がある、`mods.toml` が壊れている）ときも例外にせず、名前は ID のままになります（`HasModJar` が false）。
   - jar の `mods.toml` の `version` を `McaModVersion` にします（読めなければ `ModVersion` は null）。
2. **言語キー**
   - 言語は `MCAStrings.GetMinecraftLanguageCode()`（英語なら `en_us`、それ以外は `ja_jp`）で、呼び出すたびに決めます。表示言語を変えると、次に引いた名前から変わります。
   - 言語キーの後ろの部分は `ToLanguageKeySuffix`（名前空間が `mca` ならパスだけ、それ以外は `<名前空間>.<パス>` で `/` は `.`）で作ります。
   - 性格 `personality.<接尾辞>`、特性 `trait.<接尾辞>`、気分 `mood.<段階名>`、建物 `buildingType.<種類>` です。見つからなければ ID（気分は段階名、建物は種類）を返します。
3. **性格**（`GetPersonalityName(personalityId, sourceName)`）
   - 古い jar（`ModVersion` が `V1DataFormat` より前、または不明）は、変換前の名前（`MCAVillagerInfo.PersonalitySourceName`）→ 変換後の ID の順に引きます。新しい jar は逆の順です。
   - 新しい jar で性格が `mca:unassigned` なら、ゲームに読み込まれたときに性格が決め直されるので、「不明（次に読み込まれたときに決まる）」（`Personality_PendingRandom`）を返します。
4. **気分**：`GetMoodLevel` は MCA の `MoodGroup.getLevel` と同じ `clamp((気分 + 15) × 7 ÷ 30, 0, 6)` です。`GetMoodText` は「幸せ（8）」の形（`Mood_Format`）です。
5. **職業**：`GetProfessionName` は `MCAStrings.GetProfessionName` で引き、知らない ID は「未知の職業(<ID>)」（`Profession_UnknownWithId`）にします。

## MCA 村人のスキン生成の流れ（`VillagerSkinGenerator`）

1. **初期化**（コンストラクタ `(gameDirectory)`）
   - `<gameDirectory>/mods` から `ModCollector` で名前空間 `mca` の jar を探し、`JarLoader` で開きます（言語は `ja-jp` 固定）。
   - `<gameDirectory>/resourcepacks` のリソースパック一覧を取得します。
   - `SkinTextureSource` を作り、カラーマップ `assets/mca/textures/colormap/villager_skin.png` と `villager_hair.png` を読み込みます。
   - jar の `mods.toml` の `version` を `McaModVersion` にし（`ModVersion`。読めなければ null）、組み立て方式を選びます（`CreateComposer`）。
     - 7.6.28-beta.1（`McaModVersion.LayeredSkin`）より前、またはバージョンが分からないとき: `LegacySkinComposer`。
     - それ以降: `LayeredSkinComposer`。作るときに、jar の顔の一覧（`assets/mca/eyes/normal.json`）を MCA と同じ順に並べ替えて持ちます。
2. **スキンの合成（古い方式）**（`LegacySkinComposer.ComposeSkin`）。以下の順に重ねます。
   - 値は `MCAVillagerInfo.Appearance`（遺伝子は `GetGene`）から取ります。アルビノ（特性 `mca:albinism`）は、カラーマップの参照位置を 0.1 倍（`AlbinismColormapFactor`）にします。
   - 素体: `mca:skins/skin/<gender>/<0〜4>.png`（遺伝子 `Skin` * 5 を 0〜4 に丸める）に、肌のカラーマップの色（X = `Hemoglobin`、Y = `Melanin`）を乗算します。
   - 目: `mca:skins/face/normal/<gender>/<0〜21>[_hetero].png`（遺伝子 `Face` * 22、オッドアイ（特性 `mca:heterochromia`）なら `_hetero`）。
   - 髪: `Hair` のテクスチャに髪の色を乗算します。染めていれば（`IsHairDyed`）`HairColor` の色、そうでなければ髪のカラーマップの色（X = `Pheomelanin`、Y = `Eumelanin`）を使います。`Hair` が空なら描きません（髪の層は描かない。7.7.x の新しい jar 向けのスキン生成は未対応）。
   - 服: `Clothes` のテクスチャ（空なら描かない）。
3. **スキンの合成（新しい方式）**（`LayeredSkinComposer.ComposeSkin`）。MCA 7.7.3 の `SkinExporter.createSkin` と同じく、透明な 64x64 の画像に以下の順に重ねます。
   - 重ねるときは、テクスチャの RGB と不透明度に色の成分を掛け（整数で 255 で割る）、不透明なら置き換え、半透明なら下と混ぜます（`BlendPixel`）。テクスチャは画像より大きい部分を使いません（縮小しない）。無いテクスチャは飛ばします。
   - 肌: `Skin` があればそれ、空なら `mca:skins/skin/<gender>/<0〜4>.png`（遺伝子 `Skin` * 5）。`SkinColor` が指定されていればその色、そうでなければ肌のカラーマップの色を掛けます。
   - 顔: 顔の一覧の件数 × 遺伝子 `Face` で選びます（一覧が無ければ古い方式と同じ性別のフォルダの 22 枚）。顔のテクスチャの画素を色で強膜・細部・虹彩に分け（`IsPixelForLayer`）、強膜はそのまま、細部は `0xFF808080`、虹彩は目の色を掛けて重ねます。オッドアイなら、見える画素の左端と右端の真ん中で分け、画像の右側（左目）に左目の色を掛けます。
   - 目の色（`GetEyeColor`）: `EyeColor`（オッドアイの左目は `EyeColorLeft`）が `0xFFFFFFFF` 以外ならその色、アルビノは `0xFFE8A0A0`、それ以外は遺伝子 `Face`（オッドアイの左目は +0.43）の小数部で青 → 緑 → ヘーゼル → 茶の間の色。最後に遺伝子 `EyeBrightness` で明るさを変えます（0.5 でそのまま）。
   - 服: `Clothes`（空なら描かない）。
   - 髪: 髪の色（`GetHairColor`。虹色の特性 → 染めた色 → カラーマップ）を掛けて、髪の層を back → base → bangs → front → extra の順に重ねます。層がどれも空なら `Hair` の1枚。層のテクスチャに `_overlay.png` があれば、色を掛けずに重ねます。
4. **テクスチャの取得元**（`SkinTextureSource.GetTexture`）。`<名前空間>:<パス>` の名前空間で切り替えます。
   - `mca`: リソースパックにあればリソースパック、なければ MCA の jar の `assets/mca/<パス>`。
   - `immersive_library`: `<gameDirectory>/immersive_library/<パス>.png`（Immersive Library からダウンロードされた服・髪）。
   - その他: リソースパックから取得します。
5. **出力**
   - `OutputSkin(data, path, uuidOnly = true)`: `<UUID>.png`（`uuidOnly = false` なら `region_<X>_<Z>_<UUID>.png`）を書き出します。
   - `GenerateFaceThumb(data, size = 32)`: 頭部と頭部の外装レイヤーを重ね、最近傍補間で拡大した `BitmapSource` を返します。

## モデル読み込みの流れ（`BlockModelLoarder`）

1. **アイテム一覧の作成**（コンストラクタ → `GetItemIDs`）
   - `assets/<ns>/lang/en_us.json` の `block.<ns>.` / `item.<ns>.` で始まるキーからアイテムID を抽出する（`lore.block.<ns>.*` のように途中に含むキーは使わない）。
   - 表示名は指定言語の lang ファイルから取得する。バニラ（`minecraft`）の場合、jar ではなく `.minecraft/assets/objects/` 内のファイルをアセットインデックスのハッシュから探して読む（`JarLoader.GenerateResourcePath`）。
   - 1.21.4 以降は `assets/<ns>/items/` に存在するものだけに絞り込む。
2. **モデルの読み込み**（`LoadModelByID(itemID)`。`LoadModel(itemName)` は名前から ID を引いて呼ぶ。同じ名前のアイテム（英語のレコードはすべて「Music Disc」）は、名前では ID の順で最初のものになる）
   - 1.21.3 以前: `assets/<ns>/models/item/<名前>.json` を読む。
   - 1.21.4 以降: `ItemModelInfo.GetModelPath` で items 定義の `type` を辿ってモデルパスを決める（`select` は `fallback`、`condition` は `on_false`、`range_dispatch` は閾値 0 のエントリを採用）。
   - `LoadModelRecursive` が `parent` を再帰的に辿る。Minecraft と同じく、JSON の中のキーの順に関係なく親を先に読み、`textures` / `display` は子の値で上書きする。`elements` は足さずに置き換え、子に `elements` があれば親の `elements` は使わない（彩釉テラコッタは、親の `block/cube` と自分の両方に `elements` がある）。`elements` が空なら `ModelType` は `item`、あれば `block`。読み込み中のモデル（jar とパス）を覚えておき、親をたどって同じモデルに戻ったら（自分自身や互いを親にしている壊れたモデル）、再帰をやめて空のモデルにする（`StackOverflowException` はキャッチできず、プロセスが終わるため）。
   - `NameSpaceResolver`（名前空間 → その名前空間の jar の `JarLoader`）を設定すると、ほかの名前空間の親モデル・テクスチャをその jar から読み、名前空間の無い場所は `minecraft` とみなす（MOD のモデルの親の `minecraft:block/slab` など）。設定しなければ、今までどおり自分の jar の自分の名前空間だけを読む（MCItemViewer はこちら）。
3. **テクスチャの読み込み**（`LoadTextures`）
   - `#` で始まる参照はスキップし、`assets/<ns>/textures/*.png` を読む。
   - `colorset.json` に色があれば乗算する（色の表は、テクスチャの名前空間で引く）。
   - `layer0`、`layer1`… は `layer` キーに順に重ね合わせる。読めない層は飛ばし（下の層が読めなければ、上の層を下の層にする）、大きさの違う層は下の層の大きさに合わせてから重ねる。

## 描画と出力の流れ（`ModelRender`）

- `Render(viewport, backgroundColor)`: 背景色とライト3つを設定し、`Generate3DModel` で面ごとの `MeshGeometryModel3D` を追加する。
  - item モデルは南面1枚だけ生成する。block モデルは要素ごとに6面生成する。
  - 回転・スケールは `display.gui` があればそれを使い、なければ既定値（block は回転 30/135/0、スケール 0.625）を使う。
  - テクスチャは出力サイズ以下の最大の2の累乗を 16 で割った倍率で、最近傍補間により拡大する。
- `Output(viewport, basePath)`: `<名前空間>_<ID>_x<幅>.png` を出力する。
  - item モデルはビューポートを使わず、生成したテクスチャをそのまま `Cv2.ImWrite` で書き出す。
  - block モデルは `viewport.RenderBitmap()` でキャプチャして PNG エンコードする。`Viewport3DX` はウィンドウに置かないと描画の準備ができず、`RenderBitmap` は null を返す（MCItemViewer は高さ 0 の行に置いた `Viewport3DX` を使う）。

## 画面に出さない描画（`OffscreenModelRender`）

- ウィンドウを持たない HelixToolkit の描画部品（`HelixToolkit.SharpDX.Core` の `ViewportCore` と `DefaultRenderHost`）で、画面の外のテクスチャに描画する。`StartD3D(大きさ, 大きさ)` で準備し、`Render` の後に描画先のテクスチャ（`RenderBuffer.BackBuffer`）を `ScreenCapture.CaptureTexture` で CPU で読めるテクスチャに写して読み出す（`IViewportExtensions.RenderToBitmapStream` は BMP にする分だけ遅い）。
- 3D の要素とライトは `ModelRender` と同じもの（`Generate3DModel`・`CreateLights`。どちらも internal）を使い、要素の `SceneNode` を `ViewportCore.Items` に足す。カメラは平行投影（`ModelRender(false)` と同じ位置・幅）。
- 描画結果のアルファは常に 255 になるため、背景を黒と白にして2回描画し、`CombineAlpha` で差からアルファと元の色を求める（背景が黒のとき B、白のとき W なら、アルファ = 1 − (W − B)、元の色 = B ÷ アルファ）。
- 描画の部品は WPF の要素なので、インスタンスを作った STA スレッドから使う。Direct3D 11 が必要。HelixToolkit の部品を複数のスレッドで同時に使うと内部で共有している状態が壊れる（何も描かれない・失敗する）ため、作成・描画・破棄はプロセス全体の lock で1つずつ行う。
- `DefaultRenderHost` が準備のときに作る処理用のスレッド（`AsyncActionThread`）はフォアグラウンドのスレッドで、破棄し忘れるとプロセスが終われない。非公開のフィールド（`parallelThread`・`jobThread`）をリフレクションで引き、バックグラウンドにする（`MakeHostThreadBackground`。見つからなければ何もしない。テスト `Constructor_MakesRenderHostThreadBackground` で、HelixToolkit の版を上げたときに分かる）。
- ライトと要素は描画のたびに作り、描画が終わったら外して（`Items.Clear(true)`。外すだけで破棄はしない）、それぞれの `SceneNode` を `Dispose` する。
- 最初のモデルの最初の描画ではライトが反映されず暗い絵になるため、最初のモデルだけ描画を1回多くする（空の描画を先にしても直らない）。
- `Dispose` では、`ViewportCore` と `DefaultRenderHost`（`ViewportCore` は破棄しない）と描画の効果の部品を破棄する。コンストラクターで準備（`StartD3D` など）が例外になったときも、作った部品を破棄してから投げ直す。
- 1.20.1 のバニラの jar のブロック 737 個を 64×64 で描画して、メモリは増え続けないことを確かめた。1つのインスタンスで 300 回描画して、1回あたり約 5 ms（黒と白の2回分）、スレッドも増えない（モデルの読み込み `LoadModel` は1個あたり約 170 ms かかる）。
- インスタンスは作り直さず、1つを使い回す。HelixToolkit 2.27.0 では、2回以上描画した描画の部品をすべて破棄しても Direct3D のデバイスの参照が1つ残り、GPU のドライバーのスレッド（NVIDIA の `nvwgf2umx.dll` で約 53 本）がインスタンスごとに残る（quirks.md）。`ItemIconProvider` は、アイコンの大きさごとに1つだけ作って、プロセスが終わるまで使い回す。

## アイテムのアイコン（`ItemIconProvider`）

- `ItemIconProvider(バニラの jar, MOD のフォルダ, バージョン, キャッシュのフォルダ, アイコンの大きさ)` を作り、`GetIconPathAsync(アイテム ID)` で PNG のパスを受け取る（作れないときは null）。名前空間 `minecraft` はバニラの jar、それ以外は `ModCollector` で MOD のフォルダから探した jar の `BlockModelLoarder`（言語は en_us、名前空間ごとに1つ）で読む。`NameSpaceResolver` を設定し、MOD のモデルの親やテクスチャがバニラや別の MOD にあっても読む。
- アイテムのモデル（`elements` が無い）は `layer` の画像（縦長のアニメーションするテクスチャは上の正方形）を、ブロックのモデルは `OffscreenModelRender` で描画した画像を、最近傍補間でアイコンの大きさにする。`layer` が無い（`builtin/entity` の盾・チェスト・ベッドなど）・不透明な画素が無いときは作れない（null）。
- 作ったアイコンは `<キャッシュのフォルダ>/<アイコンの大きさ>/<名前空間>+<名前>.png`（名前の `/` は `+`）に、一時ファイルに書いてから置き換えて保存する（パスに日本語があっても書けるよう、`Cv2.ImEncode` してから書く）。次からはファイルを使う。同じアイテムの処理は覚えておき、同じ `Task` を返す（作れなかったアイテムも、`ClearCacheAsync` まで作り直さない）。
  - `+` は名前空間にも名前にも使えない文字なので、ID ごとに別のファイルになる（区切りを `_` にすると `a:b_c` と `a_b:c` が同じになる）。大きさごとにフォルダを分けるので、大きさの違うインスタンスで同じキャッシュのフォルダを使ってもよい。
- `ClearCacheAsync` は、先に頼まれた処理が終わってから、キャッシュのフォルダとその下のフォルダの PNG ファイルを消す（ほかの大きさのアイコンも消す）。jar の中身（アイテムの一覧・表示名・追加した MOD）を読み直すよう、覚えている結果と読み込み部品（モデル・表示名・`ModCollector`）も捨てる。
  - キャッシュを消した回数をすべてのインスタンスで共有し、ほかのインスタンスは次にアイコンや表示名を頼まれたときに回数の違いに気づいて、同じように捨てる（同じフォルダを使うインスタンスが、消えたファイルのパスを返さないため）。読み込み部品は jar を開いたままにしないので、捨てる前でも jar を差し替えられる。消す処理を待ち行列に入れてから回数を増やすので、回数の違いに気づいたインスタンスのアイコンの処理は、必ず消した後に行われる。消す処理は、その前にインスタンスを破棄しても行う。
- 読み込みと描画は、すべてのインスタンスで共有する1本の STA スレッド（バックグラウンド）で、頼まれた順に行う（`BlockingCollection` の待ち行列）。描画の部品はアイコンの大きさごとに1つだけ作る（作れなければ、その大きさのブロックのアイコンは作らない）。1つのアイテムで例外になったときは、そのアイテムだけ null にする。
- `GetItemName`・`GetEnchantmentName`・`GetEntityName`・`GetBiomeName` は、名前空間の jar の `JarLoader.GetTranslation` で `item.<ns>.<名前>`（無ければ `block.<ns>.<名前>`）・`enchantment.<ns>.<名前>`・`entity.<ns>.<名前>`・`biome.<ns>.<名前>` を引く（呼んだスレッドで動く）。
- `Dispose` の後に作り終えていない処理は、作らずに null にする。モデルの読み込み部品は、アイコンを作るスレッドで破棄する。
- 1.20.1 のバニラの jar では、言語ファイルにある ID 1401 個のうち 1175 個のアイコンを作れた（1個あたり約 100 ms。ほとんどがモデルの読み込み）。作れない 226 個は、ほとんどがアイテムではないブロック（壁の看板・植木鉢の花・作物など）と、`builtin/entity` のアイテム。作者の環境の MOD（名前空間ごとに先頭 15 個、942 個）では 722 個を作れた。
- PNG の保存と、`ClearCacheAsync` での削除は、ファイルが使用中のときだけ 50 ms おきに10回まで試す。ウイルス対策ソフトなどが、書いたばかりのファイルを少しの間だけ開くことがあるため（試し直さないと、消して作り直したときに約1%が失敗した）。試しても保存できなければ、アイコンを作れなかったものとして null を返す。

## ブロックの色（`BlockColorProvider`）

- `BlockColorProvider(バニラの jar, MOD のフォルダ, 保存するファイル)` を作り、`GetColor(BlockState, バイオーム)` で色（0xRRGGBB）を受け取る。透明なブロックは null、テクスチャが見つからないブロックは灰色（`UnknownColor`）。`IsTransparent` は `ChunkSurfaceReader.Read` の `isTransparent` にそのまま渡せる。複数のスレッドから使える。
- 流れ：`blockstates` の JSON（`variants`・`multipart`）→ モデル → 上を向いている面のうち、いちばん広いもの（同じ広さなら高いもの）のテクスチャ → 不透明な画素の平均。モデルが X 軸で回っているとき（横向きの原木など）は、回した後に上になる面を使う。上の面が無ければ `particle` のテクスチャを使う。
- テクスチャの不透明な画素（アルファ 128 以上）が半分未満なら透明とする。空気・バリア・ライト・ストラクチャーヴォイドはいつも透明、水と溶岩（大釜に入ったものも）は透明にしない。
- 形はあるが上を向いた面が無いブロック（草・花・つる・サトウキビなど、立っている板だけのもの）も透明とする。描くと地面が1ブロックごとにでこぼこになり、陰影を付けた草原がざらざらに見えるため。上の面があるのにテクスチャだけが決まらないもの（独自の方式のモデルの階段など）は、透明にしない。
- バイオームの色は、面に `tintindex` があるブロックだけに付ける。バニラは表（`VanillaTints`・`VanillaFixedTints`）で決める。MOD は、テクスチャが灰色で、ブロックかテクスチャの名前に `leaves`・`vine`・`grass`・`fern` が入っているときだけ付ける（紅葉などの、テクスチャに色が付いている葉には付けない）。
- バイオームの定義が jar に無いとき（データパックのバイオームなど）は、平原の色にする。沼の草の色は、ゲームでは場所によって2色になるが、広いほうの1色にする。
- モデルの読み込みに `BlockModelLoarder`・`JarLoader`・`ModCollector` は使わない。アイテム用で `blockstates` を読めないことと、1ファイル読むごとに jar を開き直すので遅いこと、`ModCollector` は MOD の ID で jar を引くので、ID と違う名前空間を使う MOD を見つけられず、壊れた jar が1つあると全部の MOD を読めないことによる。代わりに `ResourceJars` が、jar の中のフォルダ（`assets/<名前空間>`・`data/<名前空間>`）で探し、開いたまま読む（jar の置き換え・削除は妨げない）。
- 保存するファイルには、jar の一覧を表す値（パス・大きさ・更新日時から作る）を入れる。jar を足したり更新したりすると、保存した色は使わない。使用中で読めない jar があったときは、間違った色を残さないよう保存しない（`Save` が false を返す）。色の求め方を変えたら `SchemaVersion` を増やす。
- 灰色になるブロック：独自の方式（Forge の `loader` など）でモデルを作る MOD のブロック、入っていない MOD のテクスチャを使うブロック、jar の中の jar（`META-INF/jarjar`）にあるブロック。作者の環境（MOD 122 個）では、約 12,000 種類のうち 620 種類ほど。
- 速さ（作者の環境）：最初の1つで jar をすべて調べるのに約 0.6 秒、約 12,000 種類の色を求めるのに約 3 秒。

## 地形の画像（`TerrainMapRenderer`）

- `TerrainMapRenderer(BlockColorProvider, region フォルダ, 画像を保存するフォルダ, maxY)` を作り、`RenderAsync(範囲の角, 対角, 進捗, キャンセル)` で画像（`TerrainTile`）の一覧を受け取る。範囲にかかるリージョンごとに 512×512 の PNG（1ブロック＝1画素、左上が北西、地形の無いところは透明）を1枚作る。リージョンファイルが無いところは一覧に入らず、開けない・画像を保存できないものは `FailedRegionFiles` に入る。壊れたチャンクは透明のままにして、ほかを描く。
- 陰影は、ゲームの地図と同じ3段階（北隣の列より高い＝255、同じ＝220、低い＝180。255 が元の色）。北隣のリージョンも読むので、画像の境目に線は出ない（北隣が無ければ同じ高さとみなす）。水は陰影の代わりに、1ブロック深くなるごとに 4 ずつ、140 まで暗くする。
- 画像は `r.<x>.<z>.png`（`maxY` を指定したときは `r.<x>.<z>.y<maxY>.png`）で、同じ名前の `.json` に、リージョンファイルの大きさ・更新日時、jar の一覧と色の求め方を表す値、画像の作り方のバージョンを入れる。どれかが変わったら作り直す。作り方を変えたら `FormatVersion` を増やす。
- 北隣のリージョンだけが変わったときは作り直さない（上端の1行の明るさにしか関わらないため）。
- 新しく描いたときは、最後に `BlockColorProvider.Save` を呼ぶ。使用中で読めない jar があったときは、画像は作るが `.json` を残さず、次に作り直す。
- キャンセルされたときは例外にせず、`TerrainMapResult.IsCanceled` を true にして返す（別のスレッドの処理から例外を出すと、デバッガーがそこで止まるため）。
- 保存した画像は `DeleteImages(フォルダ)` で消す。画像を作っている間は呼ばないこと。
- 利用側は、画像を `BitmapCacheOption.OnLoad` で読むこと。ファイルを開いたままにすると、作り直した画像を保存できない。
- 速さ（作者の環境）：1リージョンあたり約 0.5 秒（20 リージョンで約 10 秒）。保存した画像を使うときは 20 リージョンで約 10 ミリ秒。
- 画像に入っていない、位置ごとのブロック・高さ・バイオームは、`ReadChunkAsync(チャンクの X, Z)` で読む（呼ぶたびにリージョンファイルを読むので、結果は利用側で使い回す）。
