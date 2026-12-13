# 注意すべき癖・既知の制限

## 綴り・名前空間

利用側から参照されているため、以下の綴りは修正せずそのまま使ってください（変更する場合は利用側も合わせて修正が必要です）。

- `BlockModelLoarder`（Loader ではない）、`ExsistsItemID`、`AddTexureImages`、`GetMincraftPath`
- `ResourcePackInfo.cs` の名前空間は `MCToolsCommonLib.Util`（他は `MCToolsCommonLib.Utils`）
- `CommonLib` などの静的メソッドは `static public` の順で宣言されています。新規追加時も合わせてください。
- MCALib: `MCAVillagerInfo.RecordResidenceVillageName` の引数名と `VillagerInfoGenerator._regidentList` は `regident`（resident ではない）。`VillagerSkinGenerator.GetOriginalSkinPath` はパスではなく素体画像を返します。

## MCALib（MCA Reborn）の前提

- MCA の村人はエンティティ ID `mca:male_villager` / `mca:female_villager`、村の情報は `<ワールド>/data/mca_villages.dat` にある前提です。NBT のキー（`villagerName`、`gender`、`memories`、`ageState`、`gene_*`、`hair_color_*`、`traits` など）は MCA Reborn の保存形式に依存します。MCA 側で形式が変わると読み込みに失敗します。
  - 7.7.x の新しい形式（C 形式）に対応するため、形式の判定と C 形式への変換（`MCALib.Utils.Format` の `McaFormatDetector`・`McaEntityNormalizer`）を用意しています。ただし、`MCAVillagerInfo` はまだ A 形式のキーを直接読んでいて、変換は使っていません（C 形式の村人がいると読み込みに失敗します）。
- 乗り物に乗った村人は `minecraft:boat` の `Passengers` だけを見ています（1.21.2 以降の木材別のボート ID や、他の乗り物は対象外）。
- 職業は `MCAVillagerInfo.ProfessionId`（職業 ID）で持ち、`Profession`（表示名）は `MCAStrings.GetProfessionName` で表示言語に合わせて毎回求めます（未登録の ID は「未知の職業」）。`Profession` は JSON に保存しません（`[JsonIgnore]`）が、CSV には出力します。人口・衛兵の集計は職業 ID で判定します。職業を足すときは、`Strings.resx` と `Strings.en.resx` の両方に `Profession_<職業 ID>` を足してください。
- MCALib の表示文言の言語は `MCAStrings.Culture`（静的プロパティ）で決まり、未指定（null）なら日本語です。OS やスレッドの UI カルチャには従いません。村人情報の生成は別スレッドで動くため、スレッドのカルチャではなく静的プロパティにしています。利用側ツールは表示言語を変えたときにこのプロパティも設定してください。
- MCALib の英語のリソース（`Strings.en.resx`）は、サテライトアセンブリ（`en/MCALib.resources.dll`）にせず MCALib 本体に埋め込んでいます（MCALib.csproj の `WithCulture="false"`）。利用側ツールが Costura.Fody で MCALib を exe に埋め込むと、バイト列から読み込まれた MCALib からはサテライトアセンブリが読めず、英語にならなかったためです。そのため `MCAStrings` は `ResourceManager` のカルチャによるフォールバックを使わず、`ResourceManager`（日本語）と `EnglishResourceManager`（英語）を引き分けます。言語を足すときも同じ形にしてください。
- 好感度（`Hearts`）はプレイヤー UUID をキーにした辞書ですが、取得するのは `level.dat` のプレイヤー（シングルプレイのプレイヤー）1人分だけです。そのプレイヤーとの記憶（`memories`）がない村人は辞書に登録されないため、値は `GetHearts` で取得してください（記録がなければ 0）。
- `MCAVillagerInfoMap` はコンストラクタに引数があるため、`CommonLib.WriteCsv<T, TMap>`（`RegisterClassMap<TMap>()` で引数なしのコンストラクタを使う）では出力できません。`CommonLib.WriteCsv(path, data, new MCAVillagerInfoMap(playerUUID))` を使ってください。また、CsvHelper の `Map` には辞書のインデクサー（`m => m.Hearts[uuid]`）を書けないため、好感度の列は `Convert` で出力しています。
- アルビノの村人は `Albinism = 0.1` とし、カラーマップの参照位置を 0.1 倍にして色を薄くしています（通常は 1.0）。
- `VillagerSkinGenerator` は MCA の jar を言語 `ja-jp` 固定で開きます。
- 中間結果（`_region/region_<X>_<Z>.json`）と `entities_list.json` を使って、更新日時が変わったエンティティファイルだけ再処理します。出力先の `_region/` だけを消すと、未更新のファイルの中間結果が読めず例外になります。消す場合は `entities_list.json` も一緒に消してください（`cache_info.json` を消すと、次の読み込みで中間キャッシュ全体を作り直します）。
- **`MCAVillagerInfo` など中間キャッシュに入る型を変えたら、`VillagerInfoGenerator.CacheSchemaVersion` を上げてください。** 上げないと、古い形式のキャッシュがそのまま読まれ、新しい項目が空になります。

## 前提としているパス構成

- `JarLoader` は jar が `.minecraft/versions/<バージョン>/<バージョン>.jar` にある前提で、3階層上を `.minecraft` とみなします（`GetMincraftPath`）。
- 同じ場所の `<バージョン>.json` から `assetIndex` を読み、アセットインデックスを特定します。
- `GetNameSpace` は jar 内に `META-INF/mods.toml` があれば `modId` を、なければ `minecraft` を名前空間とします。

## バージョン依存の処理

- 1.21.4 以降かどうかは `CommonLib.CompareVersion(Version, "1.21.3") == 1` で判定しています。
- 1.21.4 以降の items 定義は条件分岐を持ちますが、常に既定の分岐（`fallback` / `on_false` / 閾値 0）だけを採用します。

## 既知の制限

- バイオームの色は `colorset.json` の固定値です。1.21.4 以降では反映されない場合があります。
- ブロックエンティティ（チェスト、ベッドなど）は描画されません。
- `MCToolsCommonLib` にはリージョン/NBT 関連など、MCItemViewer では使わない機能も含まれます。他ツールで使われている可能性があるため、未使用に見えても削除しないでください。

### MCALib の既知の制限・不具合

- **範囲検索**: `FindVillageForTargetRange` の結果の距離ソートは、以前は距離の差を `int` に切り捨てて比較していたため差が 1 未満の村同士の順序が不定でしたが、距離（`double`）の安定ソートに修正済みです（同じ距離の村は `VillageList` の順＝名前順）。
  当たり判定（`PointRange.IsCollisionWithCircle(Point3D, Point3D)`）は、以前は村の範囲の2つの角が半径内にあるかだけを見ていましたが、円と矩形の正しい判定に修正済みです（検索地点が村の内側なら半径に関係なくヒットします）。
