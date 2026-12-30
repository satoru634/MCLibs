# ビルド / テスト

```bash
dotnet build MCLibs.sln
dotnet test MCLibs.sln
```

## プロジェクト設定

全プロジェクト（テストプロジェクトを含む）で以下の共通設定です。

- `TargetFramework`: `net8.0-windows10.0.17763.0`
- `PlatformTarget`: `x64`
- `UseWPF`: `true`、`Nullable`: `enable`、`ImplicitUsings`: `enable`

MCModelRenderer・MCALib・MCToolsCommonLib は、テストから internal のメソッドを呼べるよう `InternalsVisibleTo`（`MCLibsTests`）を設定しています。

## 依存パッケージ

| プロジェクト | パッケージ |
|---|---|
| MCToolsCommonLib | CsvHelper、MiNET.fnbt（NBT）、Nett（TOML）、OpenCvSharp4（＋runtime.win、WpfExtensions）、System.Text.Json |
| MCModelRenderer | HelixToolkit.SharpDX.Core.Wpf、OpenCvSharp4（＋runtime.win、WpfExtensions）、System.Text.Json |
| MCALib | CsvHelper、MiNET.fnbt（NBT）、OpenCvSharp4（＋runtime.win、WpfExtensions）、System.Text.Json |

MCModelRenderer と MCALib は MCToolsCommonLib を `ProjectReference` で参照しています。

## テスト

- テストプロジェクトは `MCLibsTests`（xUnit v3: `xunit.v3`）です。MCToolsCommonLib・MCModelRenderer・MCALib を `ProjectReference` で参照しています。
- `dotnet test`（VSTest）からテストを検出・実行するため、`xunit.runner.visualstudio`（3.x）も参照しています。外すと「使用できるテストはありません」となり、テストが1件も実行されません。
- テストファイルは、対象クラスの名前空間に合わせて `MCLibsTests/<名前空間のフォルダ>/<クラス名>Tests.cs` に配置します（例: `MCLibsTests/MCModelRenderer/Utils/BlockModelLoarderTests.cs`）。テストクラスの名前空間は `MCLibsTests.<対象の名前空間>` です。`ResourcePackInfo` は名前空間が `MCToolsCommonLib.Util` のため、テストも `MCLibsTests/MCToolsCommonLib/Util/` に置きます。
- テストメソッド名は `<メソッド名>_<条件>_<期待結果>`（英語）とし、メソッドごとに `// ── <メソッド名> ───` の区切りコメントを入れます。本文は Arrange / Act / Assert を空行で区切ります。
- ファイルを扱うテストは `IDisposable` を実装し、`TempDirectory` で作った一時フォルダを `Dispose` で削除します。
- MCALib のテストでは、`MCLibsTests.MCALib.*` 名前空間の中で `MCALib` がテスト側の名前空間を指してしまうため、`using MCALib.Data;` などはファイル先頭（名前空間の外）に書きます。
- `VillagerInfoGenerator` / `VillagerSkinGenerator` のテストは、`TestMCA` で一時フォルダにゲームディレクトリ（`mods/mca.jar`、`resourcepacks/`、`saves/<ワールド>/` の `level.dat`・`data/mca_villages.dat`・`entities/r.0.0.mca`）を作って動かします。`resourcepacks/` がないと `ResourcePackInfo.GetList` が例外になります。
- `JarLoader` 系のクラスは、テスト内で一時フォルダに `versions/<バージョン>/<バージョン>.jar` 形式のダミー jar（zip）を作って動かします。言語に `en_us` を指定すると、アセットインデックスがなくても動作します。
- 既知の不具合は、正しい挙動を期待するテストを `[Fact(Skip = "既知の不具合: <内容>")]` として残します。不具合を修正したら `Skip` を外してください。
- `ModelRender` の block モデルの描画・出力は `Viewport3DX`（ウィンドウ・STA スレッド・GPU）が必要なためテスト対象外です。item モデルの出力はビューポートを使わないため、`Output(null!, ...)` でテストしています。
- `OffscreenModelRender` の描画のテストは、`StaThread.Run` で STA スレッドを作って動かします。ウィンドウは要りませんが、Direct3D 11 が使える環境（GPU）が必要です。色は2色の立方体のモデルを描画し、決まった位置の画素で確かめます。
- `ItemIconProvider` のテストは、`TestMinecraft`・`TestZip` でダミーのバニラの jar と MOD の jar（`mods/testmod.jar`）を作って動かします。ブロックのアイコンは共有のスレッドで描画するので、STA スレッドは要りませんが GPU は必要です。描画の部品を作り直していないことは、スレッド数ではなく作った回数（`GetRendererCreationCount`）で確かめます（ほかのテストクラスが並行して `OffscreenModelRender` を作り直すため、スレッド数は当てにならない）。
- WPF プロジェクトでは暗黙の using に `System.IO` が含まれないため、必要に応じて明示的に `using` してください。

### テスト用ヘルパー（`MCLibsTests/Helpers/`）

| クラス | 役割 |
|---|---|
| `TempDirectory` | 一時ディレクトリの作成・削除、配下へのファイル作成 |
| `TestZip` | ダミー jar / リソースパック（zip）の作成。テキスト・単色 PNG・ディレクトリエントリを追加できる |
| `TestMinecraft` | `.minecraft` 構成（`versions/` の jar・バージョン JSON、`assets/indexes`、`assets/objects`）の作成 |
| `TestJson` | JSON 文字列を `object`（`JsonElement`）に変換する。モデル系クラスのコンストラクタ引数の作成に使う |
| `StaThread` | 処理を新しい STA スレッドで実行して終わるまで待ち、例外を呼び出し元に投げ直す（WPF の要素を使うテスト用） |
| `TestRegion` | リージョンファイル（.mca）の作成。チャンクごとに座標・圧縮形式・NBT を指定する。壊れたチャンクを作る `CorruptChunk`（圧縮データを壊す）・`SetChunkLength`・`SetLocation` もある |
| `TestChunk` | ブロックのチャンク（`sections`・`Heightmaps`）の NBT を作る。ブロックとバイオームは、位置を受け取って ID を返す処理で指定する |
| `TestSnbt` | テストの中だけで使う簡単な SNBT の読み込み（`SnbtWriter` が書く形だけを読む）と、2つの NBT が同じであることの確認（`AssertEqual`）。書き出した SNBT を読み戻して確かめるのに使う |
| `TestMCA` | MCA Reborn のダミー jar（mods.toml・カラーマップ・スキン用テクスチャ。`CreateModJar` は mods.toml の `version` と、ほかのエントリも足せる）、`level.dat`、`mca_villages.dat`、村人のエンティティ NBT、エンティティのチャンク NBT の作成。村人の NBT は A 形式（`CreateVillagerNbt`）・B 形式（`CreateTransitionalVillagerNbt`）・C 形式（`CreateV1VillagerNbt`）で作れ、3つとも同じ村人を表す（A・B 形式を変換すると C 形式と同じ値になる）。村人の装備（`HandItems`・`ArmorItems`）は空のスロットで作る。`CreateItemNbt` で 1.20.1 の形式のアイテムの NBT を作れる。`CreateLevelDat` は Minecraft のバージョン（`Data.Version.Name`）も書ける。村は `CreateVillagesDat` に名前・住民・建物の範囲の組を渡すと、村 ID 1 からの連番・建物の種類 `house` で作る。`CreateVillageNbt`（村1件。ID・建物の種類も指定できる）と `CreateReputationNbt`（`reputation`）で作った NBT を渡すこともできる。家系図は `CreateFamilyTreeMemberNbt`（1人分）で作った NBT を `CreateFamilyTreeDat` に渡して `data/MCA-FamilyTree.dat` を作る。出来事の記録は `CreateCivilRegistryDat` で作る |
| `MCAStringsCultureScope`、`MCAStringsCultureCollection` | テスト中だけ `MCAStrings.Culture`（MCALib の表示言語）を切り替えて戻す。表示言語は静的な状態のため、切り替えるテストクラスには `[Collection(MCAStringsCultureCollection.Name)]` を付けて並列実行しない。日本語の文言を確かめるテストは、既定（未指定＝日本語）を前提にしてよい |

## 補足

- `MCModelRenderer/Resources/colorset.json` は埋め込みリソース（`MCModelRenderer.Resources.colorset.json`）としてビルドされます。

## 利用側からの参照

利用側ツール（例: MCItemViewer）は、このリポジトリを `submodules/MCLibs` にサブモジュールとして配置し、csproj から各プロジェクトを `ProjectReference` で参照します。このリポジトリでコミットした後、利用側ではサブモジュール参照の更新を別途コミットする必要があります。
