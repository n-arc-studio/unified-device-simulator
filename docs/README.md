# ドキュメント一覧

DocFX ビルドの対象は `docs/` 直下と `api/` です（`docs/upgrades/` は対象外）。

| ファイル | 内容 | 更新方法 |
| --- | --- | --- |
| [api-reference.md](api-reference.md) | API リファレンス。コンポーネント構成、起動オプション、REST API、認証・認可、OPC UA、Docker | 手編集 |
| [logging.md](logging.md) | ログレベルの基準。レベル別の使い分け、既定値、出力先 | 手編集 |
| [windows-service.md](windows-service.md) | Windows サービス運用（#94）。自動起動、ポート変更、アップグレード、ログ | 手編集 |
| [anonymous-access-audit.md](anonymous-access-audit.md) | 匿名アクセスの棚卸し（#73）。4 経路の実測結果と是正方針 | 手編集（調査結果の記録） |
| [release-info.md](release-info.md) | NuGet / Docker / GitHub Release の配布状況 | `tools/generate-release-info.sh` が生成 |
| [upgrades/](upgrades/) | .NET アップグレード作業の成果物（監査・タスク記録） | アップグレードツールが生成 |

## ビルド

```bash
docfx build          # 出力: api-docs/
docfx serve api-docs
```

サイト全体のトップはリポジトリ直下の [index.md](../index.md)、ナビゲーションは [toc.yml](../toc.yml) です。

### カスタムテンプレート

配色などのスタイルは [templates/uds/styles/main.css](templates/uds/styles/main.css) に定義し、
`docfx.json` の `build.template`（`["default", "docs/templates/uds"]`）で読み込んでいます。
パスは `docfx.json` からの相対です。

**パスを誤っても `docfx build` は成功します**（警告もエラーも出ず、
`api-docs/styles/main.css` が 0 バイトで出力されるだけ）。そのため CI の
`Docs validate` / `Docs (Pages)` ジョブに、生成された `main.css` が空でないことを確認する
`Verify custom template applied` ステップを置いています。テンプレートを移動した場合は
`docfx.json` の指定も忘れずに更新してください。
