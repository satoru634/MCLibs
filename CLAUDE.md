# CLAUDE.md

MCLibs は、Minecraft Java Edition 用ツール群（MCItemViewer など）で共用するクラスライブラリです（.NET 8、WPF、x64）。各ツールからは git サブモジュールとして取り込まれます。コメント・ドキュメントは日本語で書いてください。

## 詳細ドキュメント

タスク開始前に、関連するドキュメントを確認すること。

- [.claude/docs/build.md](.claude/docs/build.md) — ビルド・テスト手順、プロジェクト設定、依存パッケージ、テストの書き方とテスト用ヘルパー、利用側からの参照方法
- [.claude/docs/architecture.md](.claude/docs/architecture.md) — プロジェクト構成、モデル読み込みと描画の流れ、MCA 村・村人情報の読み込みとスキン生成の流れ
- [.claude/docs/quirks.md](.claude/docs/quirks.md) — 綴りや名前空間の癖、バージョン依存の処理、既知の制限

## ビルド / 実行

ライブラリ単体では実行できません。動作は利用側ツール（MCItemViewer、MCACivilRegistryTool など）で確認してください。

```bash
dotnet build MCLibs.sln
dotnet test MCLibs.sln
```

## 開発ルール

- ファイルの変更や追加を行う前に、作業ブランチを切ること。
- クラスを追加・変更したら、対応するユニットテストを追加すること（テストフレームワーク: xUnit v3、配置先: `MCLibsTests/<同じ名前空間>/`）。
- ユニットテストがパスするまで次の実装に進まないこと。
- 指示があるまでコミットしないこと。
- `作業ブランチを切る -> 実装 -> テスト実装`を1タスクとする。
- コミットは1タスク毎に行い、その都度コミットしてよいか確認すること。
- ファイルやディレクトリ構成を変更した場合は、CLAUDE.md および `.claude` 配下に記載の該当箇所も変更する。
- プルリクマージ後は、作業ブランチをローカル・リモート共に削除し、master ブランチを最新にする。
- 公開 API を変更する場合は、このライブラリを参照している各ツールへの影響を確認すること。

## コーディング規約

- 非同期メソッドは必ず `async`/`await` を使用（`Task.Result` / `.Wait()` 禁止）
- nullable 有効化済み（全プロジェクトで `Nullable`・`ImplicitUsings` が `enable`）
- WPF プロジェクトでは暗黙の using に `System.IO` が含まれないため、必要に応じて明示的に `using` する
