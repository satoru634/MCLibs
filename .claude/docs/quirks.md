# 注意すべき癖・既知の制限

## 綴り・名前空間

利用側から参照されているため、以下の綴りは修正せずそのまま使ってください（変更する場合は利用側も合わせて修正が必要です）。

- `BlockModelLoarder`（Loader ではない）、`ExsistsItemID`、`AddTexureImages`、`GetMincraftPath`
- `ResourcePackInfo.cs` の名前空間は `MCToolsCommonLib.Util`（他は `MCToolsCommonLib.Utils`）
- `CommonLib` などの静的メソッドは `static public` の順で宣言されています。新規追加時も合わせてください。
- fNbt（パッケージ `MiNET.fnbt` 1.0.22）の long の配列 `NbtLongArray` は、ほかの型と違い名前空間 `fNbt.Tags` にあります（`using fNbt.Tags;` が要る）。また `NbtByte.Value` は符号なし（`byte`）ですが、Minecraft の byte は符号付きです（`SnbtWriter` は `sbyte` にして書く）。
- MCALib: `MCAVillagerInfo.RecordResidenceVillageName` の引数名は `regident`（resident ではない）。`VillagerInfoGenerator` はこのメソッドを使わず、住民リスト（`_residentVillages`）から村の名前を設定します。

## MCALib（MCA Reborn）の前提

- MCA の村人はエンティティ ID `mca:male_villager` / `mca:female_villager`、村の情報は `<ワールド>/data/mca_villages.dat` にある前提です。村人の NBT のキーは MCA Reborn の保存形式に依存します。
  - `MCAVillagerInfo` は、NBT を C 形式（7.7.x の形式）に変換してから C 形式のキーだけを読みます（`McaEntityNormalizer`）。A・B・C 形式の村人が混ざったワールドも読めます。MCA のキーが無いときは MCA の既定値（村 ID は -1、性格は `mca:unassigned`、髪の色は `0xFF000000`、遺伝子は 0.5 など）にします。遺伝子・感染進行度が NaN や無限大のときも既定値にします。性別は `Gender` が 1（男性）・2（女性）ならその値を使い、0（未設定）・3（中性）・無い・読めないときはエンティティ ID（`mca:male_villager` / `mca:female_villager`）から求めます。座標（`Pos`）と UUID（4 要素の整数配列）は必須で、読めなければ `InvalidDataException` にします（`VillagerInfoGenerator` はその村人を読み飛ばして数えます）。
  - 装備・インベントリのアイテムは `IItemStackReader` で読みます。`VillagerInfoGenerator` は level.dat の `Data.Version.Name`（`MinecraftVersion`）から `ItemStackReaders.ForMinecraftVersion` で選びますが、今は 1.20.4 までの形式（`TagItemStackReader`）しかないので、どのバージョンでも同じものを使います。
  - `TagItemStackReader` は Minecraft 1.20.1 と同じ規則で読みます。エンチャントの ID に名前空間が無ければ `minecraft:` を付け、レベルは 0〜255 に丸めます。エンチャントの本（`minecraft:enchanted_book`）だけは、`Enchantments` ではなく `StoredEnchantments` を読みます。空気（`minecraft:air`）・個数 0 以下・`{}` は空のスロット（null）です。付けた名前（`display.Name`）は JSON テキストから文字列を取り出し、JSON として読めなければ空文字にします（Minecraft も表示しません）。`Tag` の文字列は `CommonLib.GenerateDataTagCompound` で作ります。リストの要素は Compound に限らず、`display.Lore` などの文字列のリストも文字列にします（前は Compound 以外の要素で例外になっていた）。
  - アイテム数は、1.20.4 までの `Count` と 1.20.5 以降の `count` の両方を読みます（どちらも無ければ 1。`CommonLib.GetItemInfo` も同じ）。1.20.5 以降のアイテムの `components`（名前・エンチャント・耐久値）は読みません。
  - インベントリは `Inventory`（`ItemStackInfo`）に入れ、基底クラスの `ItemInfo`（`InventoryItem`）は空のままにします。
  - 村（`VillageInfo`）は形式を判定せずに読みます。キーは新旧でほとんど変わらず、違いは A・B 形式にだけある `unspentHearts` です。総好感度（`GetReputation`）は、キーがあれば足すことで形式ごとの計算（A・B：`reputation` の合計＋`unspentHearts`、C：`reputation` の合計）になります。ゲーム内の表示と一致するかは未確認です。村の `reputation` は MCA が村人の好感度を約 60 秒ごとにしか写さないため古いことがあり、利用側で最新の値を出すには `GetTotalHearts`（住民の好感度の合計＋`unspentHearts`）を使います（MCACivilRegistryTool の村ページはこちら）。村 ID は 0 から始まるので、`id` が無いときは -1（`VillageInfo.NoVillageId`）にします。`type` が無い建物は `building`（MCA の既定の種類）として数えます。`buildings` の要素は compound だけを建物とします。建物が無い村は範囲が決まらないので `HasRange` を false にし、範囲による村の検索・村人の選択から外します（座標は (0, 0, 0)。CSV では `has_range` の列で見分けます）。合計は MCA と同じく int で足し、あふれたときは折り返します。村人の住んでいる村は 2 か所から求めます。`MCAVillagerInfo.VillageId`（CSV の `village_id`）は村人自身の `HomeVillage` の値です。`ResidenceVillageName`（CSV の `residence_village_name`）と村ごとの住民の選択（`SelectVillagers`）は、村の住民リスト（`residentNames`）を使います。セーブデータの中で両者が食い違えば、出力も食い違います（テストワールドの 97 人はすべて一致）。
  - 新しい形式の変換規則は MCA 7.7.3 のソースの移植です。MCA が形式を変えたら（`MCADataVersion` が 2 以上）、変換は行わずに C 形式として読み、読めない項目は既定値になります。
  - 遺伝子の既定値は 0.5 です。遺伝子を持たない `MCAVillagerInfo` を手で作ると、素体は 2 番・顔は 11 番（古い方式）を探します（テストでスキンを作るときは遺伝子を 0 にそろえています）。
- 乗り物に乗った村人は `minecraft:boat` の `Passengers` だけを見ています（1.21.2 以降の木材別のボート ID や、他の乗り物は対象外）。
- 職業は `MCAVillagerInfo.ProfessionId`（職業 ID）で持ち、`Profession`（表示名）は `MCAStrings.GetProfessionName` で表示言語に合わせて毎回求めます（未登録の ID は「未知の職業」）。`Profession` は JSON に保存しません（`[JsonIgnore]`）が、CSV には出力します。人口・衛兵の集計は職業 ID で判定します。職業を足すときは、`Strings.resx` と `Strings.en.resx` の両方に `Profession_<職業 ID>` を足してください。
- MCALib の表示文言の言語は `MCAStrings.Culture`（静的プロパティ）で決まり、未指定（null）なら日本語です。OS やスレッドの UI カルチャには従いません。村人情報の生成は別スレッドで動くため、スレッドのカルチャではなく静的プロパティにしています。利用側ツールは表示言語を変えたときにこのプロパティも設定してください。
- MCALib の英語のリソース（`Strings.en.resx`）は、サテライトアセンブリ（`en/MCALib.resources.dll`）にせず MCALib 本体に埋め込んでいます（MCALib.csproj の `WithCulture="false"`）。利用側ツールが Costura.Fody で MCALib を exe に埋め込むと、バイト列から読み込まれた MCALib からはサテライトアセンブリが読めず、英語にならなかったためです。そのため `MCAStrings` は `ResourceManager` のカルチャによるフォールバックを使わず、`ResourceManager`（日本語）と `EnglishResourceManager`（英語）を引き分けます。言語を足すときも同じ形にしてください。
- 好感度（`Hearts`）はプレイヤー UUID をキーにした辞書ですが、取得するのは `level.dat` のプレイヤー（シングルプレイのプレイヤー）1人分だけです。そのプレイヤーとの記憶（`memories`）がない村人は辞書に登録されないため、値は `GetHearts` で取得してください（記録がなければ 0）。
- `MCAVillagerInfoMap` はコンストラクタに引数があるため、`CommonLib.WriteCsv<T, TMap>`（`RegisterClassMap<TMap>()` で引数なしのコンストラクタを使う）では出力できません。`CommonLib.WriteCsv(path, data, new MCAVillagerInfoMap(playerUUID))` を使ってください。また、CsvHelper の `Map` には辞書のインデクサー（`m => m.Hearts[uuid]`）を書けないため、好感度の列は `Convert` で出力しています。
- アルビノ・オッドアイは項目として持たず、特性（`TraitIds` の `mca:albinism`・`mca:heterochromia`）から求めます（`IsAlbino`・`IsHeterochromia`）。アルビノの村人は、スキン生成でカラーマップの参照位置を 0.1 倍（`VillagerSkinGenerator.AlbinismColormapFactor`。`LegacySkinComposer.AlbinismColormapFactor` と同じ値）にして色を薄くしています。CSV の `albinism` 列には以前と同じく 0.1 / 1 を出力します。
- A 形式の髪の色（float 3つ）は、読み込み時に MCA と同じ規則で `HairColor`（ARGB）に変換します（0〜1 を 255 倍して四捨五入）。以前のスキン生成は切り捨てだったため、染めた髪の色が 1 ずれることがあります。CSV の `hair_color_*` 列は `HairColor` を 0〜1 に戻した値です。
- `VillagerSkinGenerator` は MCA の jar を言語 `ja-jp` 固定で開きます。
- スキンの組み立て方式は、村人のデータの形式ではなく MCA の jar のバージョンで選びます（テクスチャは jar の中のものを使うため）。7.6.28-beta.1 以降の jar は `LayeredSkinComposer`、それより前は `LegacySkinComposer` です。`mods.toml` の `version` が読めない jar は、古い jar と同じ方式で作ります。
- 新しい方式（`LayeredSkinComposer`）の癖（どれも MCA 7.7.3 の `SkinExporter` に合わせたもの）:
  - 顔の一覧には目を閉じた顔（`blink.png`）も入っているため、遺伝子 `Face` が 11/12 以上の村人は目を閉じた顔になります（ゲームの中でも同じ）。
  - 顔の一覧は jar の `assets/mca/eyes/normal.json` だけから読みます（リソースパックの一覧は見ない）。
  - 時間で色が変わる特性（虹色の髪 `mca:rainbow`・虹色の目 `mca:rainbow_eyes`）は、時刻 0・エンティティ ID 0 の時点の色（白い羊毛の色。オッドアイの左目は薄灰色の羊毛の色）にします。
  - ゾンビ化の途中の村人の肌を緑がかった色にする処理（感染の進み具合）は行いません。
  - 髪の層が無い村人（7.7.x で読み込まれていない A 形式の村人など）は `Hair` の1枚を描きます。ゲームの中では、読み込んだときに `Hair` から髪型（層）に移行するので、見た目が変わることがあります。
  - 顔のテクスチャに見える画素が無いときは、顔を描きません（MCA ではスキンの書き出しが失敗する）。
- 家系図（`FamilyTree`）の癖:
  - 家系図の形式は MCA 7.6.12 と 7.7.x で同じです（MCA 7.7.3 の `FamilyTreeNode` のソースで確認）。7.7.3 の `FamilyTreeNode` は `profession` も読みますが、書き込まない（保存されない）ので読みません。
  - 性別の値は MCA の `Gender` の並び順（0 = 未設定、1 = 男性、2 = 女性、3 = 中性）です。範囲外は未設定にします。
  - 関係は家系図に書かれたとおりに返します。親が1人だけのとき、MCA は性別に関係なく空いている欄（`father`・`mother`）に入れるので、欄と性別が合わないことがあります（利用側で関係の名前を付けるときは性別を見てください）。
  - 家系図には、村人を生み出したときに MCA が作った架空の親（死亡済み・親なし・子ども1人）も入っています。父・母・兄弟姉妹などの関係では区別せずに返します。
  - 世代（`GetGeneration`）では、架空の親（`IsGeneratedParent`：死亡・プレイヤーではない・親が家系図にいない・配偶者がいない・子ども1人）と、家系図にいない親を数えません。故人でも、架空の親でなければ数えます。配偶者がいないことを条件に入れているのは、夫婦だった実在の故人を取り違えないためです（テストワールドと `ss_world_mca10` の架空の親 5,194 人は、すべて配偶者なし・未婚でした）。親子が輪になっている壊れた家系図では、輪を閉じる親を数えません。
  - 中間キャッシュには入れず、読み込みのたびにファイルから読みます（キャッシュの形式のバージョンは変わりません）。
- 結婚相手の候補（`MarriageCandidateFinder`）の癖（MCA 7.6.12 と 7.7.7 のソースと、7.6.12 の jar の逆アセンブルで確認）:
  - 条件は MCA の `VillageMarriageManager.marry` と同じです。死別（`Widow`）の人は結婚できます。職業（無法者など）は見ません。
  - 親族の判定は MCA のバージョンで違います。7.6.28-beta.1（`McaModVersion.AncestorBasedRelatives`）以降は「共通の先祖がいるか」、それより前は「家系図の親子を 8 回までたどって着くか」です。古い判定では、血のつながりが無くても、子どもをもうけた相手は親族になります。親や子の UUID が分かっていても家系図にいない人は、古い判定では親族に含めず、新しい判定では先祖に含めます。バージョンが分からないときは古い判定にします。
  - 性別は 4 種類（未設定・男性・女性・中性）で判定しますが、`MCAVillagerInfo.Gender` は男女だけなので、中性かは家系図の性別で調べます（テストワールドの村人 249 人では、村人の NBT と家系図の性別は全員一致）。
  - 特性なしの中性の村人が好むのは女性と中性です（MCA の `Gender.opposite` が、女性以外の反対を女性とするため）。男性と中性は、中性の側に両性愛の特性が無ければ結婚できません。
- 出来事の記録（`CivilRegistry`）の癖（MCA 7.6.12 の jar を逆アセンブルして確認）:
  - 記録はファイルの先頭が新しいものです（`CivilRegistryManager.addText` が `LinkedList.addFirst` で足し、その順で保存する）。
  - ファイルは、村のディメンションに関係なくオーバーワールドの `data` に置かれます。村 ID はディメンションごとの連番なので、別のディメンションの同じ ID の村の記録が1つのファイルに混ざります。見分ける方法はありません。
  - 死亡の記録の名前は表示名（`getDisplayName`）なので、後ろに「 (ついていく)」のような状態の表示が付くことがあり、`hoverEvent` に UUID が入ります。結婚・出生の記録は名前だけです。死亡の記録はテストワールドに無いため、この形は jar とバニラの処理からの推測で、実データでは確かめていません。
- 表示名（`McaNameResolver`・`JarLoader.GetTranslation`）は、Minecraft と同じく選んだ言語に無いキーを `en_us` で引きます。`JarLoader` は一度読んだ言語の表を覚えておくので、jar を差し替えたときは `JarLoader`（`McaNameResolver`）を作り直してください。言語コードは `ja-JP` のような形でも `ja_jp` に直して引きます。`JarLoader` のコンストラクタは `mods.toml` を解析する（`GetNameSpace`）ので、壊れた jar では例外になります。`ModCollector.GetModVersion`・`McaNameResolver` はこれを捕まえて「バージョンなし」「jar なし」にします。`McaNameResolver(gameDirectory)` は、mods フォルダに壊れた jar が1つでもあると（`ModCollector` が例外になるため）MCA の jar も見つからない扱いになり、名前は ID のまま表示されます。言語ファイルの JSON が壊れているときは、そのファイルが無いものとして扱います（1つのファイルの中で重なったキーは後の値）。
- 性格の名前を引く順番は、jar が `7.7.0-beta.1`（`McaModVersion.V1DataFormat`。C 形式の最初の版）以降かで切り替えます（設計書の「7.7.0」は、SemVer では 7.7.0 のベータ版を含まないため、ベータ版も新しい順にしています）。jar のバージョンが読めないときは古い jar と同じ順にします。7.6.12 の jar の言語ファイルには `personality.upbeat` などの新しい名前が無いので、C 形式の村人の性格（`mca:upbeat` など）は ID のまま表示されます。
- 気分の段階は MCA 7.6.12 の jar の `MoodGroup.getLevel` を逆アセンブルして確かめました（`(気分 + 15) × 段階の数 ÷ 30` を 0〜6 に丸める）。気分 12 は「大喜び」（段階 6）です。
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
- `BlockModelLoarder` は、以前は親のモデルの `elements` も足していたため、彩釉テラコッタが描画できませんでした（修正済み。Minecraft と同じく子の `elements` で置き換える）。
- `ItemIconProvider` は、ゲームでプログラムが描くアイテム（`builtin/entity` のベッド・旗・チェスト・シュルカーボックス・頭・盾など）のアイコンを作れません。MOD のスポーンエッグは、ゲームでは色をプログラムで付けるため、`colorset.json` に色が無く灰色になります。染色・ポーションの色・エンチャントの光沢など、NBT で変わる見た目も扱いません（染めていない革の防具の色 `A06540` だけは `colorset.json` にあります）。
- `ItemIconProvider` は、作れなかったアイテムをファイルに残さないので、インスタンスを作り直すたびにモデルを探し直します（1個あたり約 40 ms。jar を開き直すため）。
- `ImageProcessing.ImageOverlay` は、元の画像からはみ出す部分を描きません。`Mat<Vec4b>` のインデクサーは範囲を確かめずにメモリへ書き込むため、以前は大きさの違うテクスチャ（MOD の高解像度の層）や空の画像を重ねると、ネイティブのメモリを壊してプロセスが落ちました（`Internal CLR error (0x80131506)`・セグメンテーション違反）。
- `OffscreenModelRender` を破棄し忘れても、プロセスは終われます（HelixToolkit の render host のフォアグラウンドのスレッドを、リフレクションでバックグラウンドにしているため。architecture.md）。HelixToolkit の版を上げてフィールドが見つからなくなると、破棄しない `OffscreenModelRender`（`ItemIconProvider` が持つものも）があるとアプリを閉じても終わらなくなります。
- `OffscreenModelRender` は、作り直すたびに GPU のドライバーのスレッドが残ります（NVIDIA の環境で、1つあたり約 53 本）。HelixToolkit 2.27.0 の `ViewportCore`・`DefaultRenderHost` で2回以上描画すると、描画の部品・効果の部品・シーンのノードをすべて破棄し、SharpDX のオブジェクトがすべて解放されていても、Direct3D のデバイスの参照が1つ残るためです（1回だけなら残らない。`ClearState`・`Flush` や、2D の描画を止めても変わらない）。1つのインスタンスを使い回せば増えません。
- `BlockModelLoarder` のファイナライザー（`Dispose(false)`）は、ほかのオブジェクトに触りません。以前はリストを空にしていたため、コンストラクターの途中で例外になったインスタンス（フィールドが null）のファイナライザーが `NullReferenceException` になり、テストの実行中にプロセスが止まることがありました。
- `MCToolsCommonLib` にはリージョン/NBT 関連など、MCItemViewer では使わない機能も含まれます。他ツールで使われている可能性があるため、未使用に見えても削除しないでください。

### MCALib の既知の制限・不具合

- **範囲検索**: `FindVillageForTargetRange` の結果の距離ソートは、以前は距離の差を `int` に切り捨てて比較していたため差が 1 未満の村同士の順序が不定でしたが、距離（`double`）の安定ソートに修正済みです（同じ距離の村は `VillageList` の順＝名前順）。
  当たり判定（`PointRange.IsCollisionWithCircle(Point3D, Point3D)`）は、以前は村の範囲の2つの角が半径内にあるかだけを見ていましたが、円と矩形の正しい判定に修正済みです（検索地点が村の内側なら半径に関係なくヒットします）。
