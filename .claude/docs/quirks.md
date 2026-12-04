# 注意すべき癖・既知の制限

## 綴り・名前空間

利用側から参照されているため、以下の綴りは修正せずそのまま使ってください（変更する場合は利用側も合わせて修正が必要です）。

- `BlockModelLoarder`（Loader ではない）、`ExsistsItemID`、`AddTexureImages`、`GetMincraftPath`
- `ResourcePackInfo.cs` の名前空間は `MCToolsCommonLib.Util`（他は `MCToolsCommonLib.Utils`）
- `CommonLib` などの静的メソッドは `static public` の順で宣言されています。新規追加時も合わせてください。
- MCALib: `MCAVillagerInfo.RecordResidenceVillageName` の引数名と `VillagerInfoGenerator._regidentList` は `regident`（resident ではない）。`VillagerSkinGenerator.GetOriginalSkinPath` はパスではなく素体画像を返します。

## MCALib（MCA Reborn）の前提

- MCA の村人はエンティティ ID `mca:male_villager` / `mca:female_villager`、村の情報は `<ワールド>/data/mca_villages.dat` にある前提です。NBT のキー（`villagerName`、`gender`、`memories`、`ageState`、`gene_*`、`hair_color_*`、`traits` など）は MCA Reborn の保存形式に依存します。MCA 側で形式が変わると読み込みに失敗します。
- 乗り物に乗った村人は `minecraft:boat` の `Passengers` だけを見ています（1.21.2 以降の木材別のボート ID や、他の乗り物は対象外）。
- `MCAVillagerInfo.Profession` には職業 ID ではなく `CommonDefine.VillagerProfession` の日本語名が入ります（未登録の ID は「未知の職業」）。人口・衛兵の集計（`UpdateVillageInfo`）もこの日本語名（「衛兵」「弓兵」「メイド」「無法者」）で判定しているため、日本語名を変える場合は集計側も合わせてください。なお「メイド」は職業定義に存在しません。
- 好感度（`Hearts`）はプレイヤー UUID をキーにした辞書ですが、取得するのは `level.dat` のプレイヤー（シングルプレイのプレイヤー）1人分だけです。
- アルビノの村人は `Albinism = 0.1` とし、カラーマップの参照位置を 0.1 倍にして色を薄くしています（通常は 1.0）。
- `VillagerSkinGenerator` は MCA の jar を言語 `ja-jp` 固定で開きます。
- 中間結果（`_region/region_<X>_<Z>.json`）と `entities_list.json` を使って、更新日時が変わったエンティティファイルだけ再処理します。出力先の `_region/` だけを消すと、未更新のファイルの中間結果が読めず例外になります。消す場合は `entities_list.json` も一緒に消してください。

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

- **村人の重複登録**: 更新日時が変わったエンティティファイルを処理すると、`ProcessingRegionData` 内と呼び出し元の `GetRegionEntityData` の両方で `VillagerList.AddRange` しているため、そのリージョンの村人が2重に登録されます（人口も2倍に数えられます）。
- **好感度がない村人**: `memories` が空の村人は `Hearts` にプレイヤーの値が入らないため、`GetSummary` や `MCAVillagerInfoMap` による CSV 出力で `KeyNotFoundException` になります。`memories` にプレイヤー以外の UUID しかない場合は、読み込み時に例外になります。
- **髪のカラーマップ**: Y 座標の上限に `_hairColor.Width` を使っています（`Height` ではない）。カラーマップが正方形でなければ範囲外を参照する可能性があります。
- **範囲検索**: `FindVillageForTargetRange` は村の範囲の2つの角が半径内にあるかだけを見るため、検索範囲が村の内側にあっても角が半径外ならヒットしません。距離のソートは差を `int` に切り捨てて比較します。
- `UpdateVillageInfo` のコメントは「人口でソート」ですが、実際は村の名前順です。
