# ドキュメント一覧

DocFX ビルドの対象は `docs/` 直下と `api/` です。

`docs/` は**設計情報のみ**を置く。型・メンバー一覧や REST API の使用方法などの
リファレンスは重複するため手編集しない —
API ドキュメントは DocFX が `src/` から自動生成し（`api/`）、
REST API の一次情報は Web ホストが返す OpenAPI 文書（`GET /openapi/v1.json`）である。

| ファイル | 内容 | 更新方法 |
| --- | --- | --- |
| [architecture.md](architecture.md) | アーキテクチャと設計方針。プロジェクト構成・永続化・認証と認可・パス制限・dynamics | 手編集 |
| [logging.md](logging.md) | ログレベルの基準。レベル別の使い分け、既定値、出力先 | 手編集 |
| [windows-service.md](windows-service.md) | Windows サービス運用（#94）。自動起動、ポート変更、アップグレード、ログ | 手編集 |
| [memory-map.md](memory-map.md) | メモリマップビューの設計（#138）。取得・更新・重ね描き・描画の不変条件 | 手編集 |
| [password-recovery.md](password-recovery.md) | パスワードリセットの設計（#179）。リカバリコードの不変条件・変更必須の発火条件 | 手編集 |
| [anonymous-access-audit.md](anonymous-access-audit.md) | 匿名アクセスの棚卸し（#73）。4 経路の実測結果と是正方針 | 手編集（調査結果の記録） |
| [compat-matrix.md](compat-matrix.md) | サードパーティ互換マトリクス（#151）。実クライアントとの往復結果と既知の不適合 | 手編集（compat 実施時に更新） |
| [release-info.md](release-info.md) | NuGet / Docker / GitHub Release の配布状況 | `tools/generate-release-info.sh` が生成 |

## ビルド

```bash
docfx build          # 出力: api-docs/
docfx serve api-docs
```

リファレンス站点のトップはリポジトリ直下の [index.md](../index.md)、ナビゲーションは [toc.yml](../toc.yml) です。
Pages へ公開される際は站点全体が `/reference/` 配下に置かれ、Pages ルートは `landing/`（React）が占めます（ci.yml の pages ジョブで組み立て）。

### カスタムテンプレート

配色などのスタイルは [templates/uds/styles/main.css](templates/uds/styles/main.css) に定義し、
`docfx.json` の `build.template`（`["default", "docs/templates/uds"]`）で読み込んでいます。
パスは `docfx.json` からの相対です。

**パスを誤っても `docfx build` は成功します**（警告もエラーも出ず、
`api-docs/styles/main.css` が 0 バイトで出力されるだけ）。そのため CI の
`Docs validate` / `Docs (Pages)` ジョブに、生成された `main.css` が空でないことを確認する
`Verify custom template applied` ステップを置いています。テンプレートを移動した場合は
`docfx.json` の指定も忘れずに更新してください。
