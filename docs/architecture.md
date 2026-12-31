# アーキテクチャと設計方針

本ドキュメントは設計情報（構成・役割・判断基準）のみを扱う。
型・メンバーの一覧と使用例は DocFX がソースから自動生成する
[API ドキュメント](xref:UnifiedDeviceSimulator.Core)を一次情報とし、ここには写さない。
REST API のエンドポイント一覧・パラメータ・スキーマは、Web ホスト自身が公開する
OpenAPI 文書（`GET /openapi/v1.json`、常に公開）が一次情報。

## システム構成

```
Core（アドレス / データ / プロトコル抽象）
  ← Protocols.*（MC / FINS / SLMP / Modbus の実装）
  ← Simulators（プロトコルサーバとしてのシミュレータ + 値の自動変化エンジン）
  ← Hosting（SimulatorManager / REST API マッピング / ログリングバッファ）
  ← Data（SQLite + EF Core）
  ← Web / Console / Headless（ホスト）
```

| プロジェクト | 役割 |
| --- | --- |
| `UnifiedDeviceSimulator.Core` | デバイス通信の抽象（アドレス・データ・プロトコルインターフェース）。プロトコル実装に依存しない |
| `UnifiedDeviceSimulator.Protocols.*` | プロトコル毎のクライアント実装。実機にもシミュレータにも接続できる |
| `UnifiedDeviceSimulator.Simulators` | プロトコルサーバ側のシミュレータ実装と `DynamicValueEngine`（値の自動変化）|
| `UnifiedDeviceSimulator.Hosting` | GUI・CLI・HTTP 共通の起動 / 停止 / 状態管理基盤 |
| `UnifiedDeviceSimulator.Data` | 設定・シミュレータ構成・ユーザー情報の永続化 |
| `UnifiedDeviceSimulator.Web` | React SPA・REST API・SignalR を **1 つのポート**（既定 5080）で配信するホスト |
| `UnifiedDeviceSimulator.Console` | CLI ブリッジ互換の対話ホスト |

OPC UA はシミュレータの一つではなく、起動中のシミュレータ全体を標準アドレス空間
（OPC 30000 / PLCopen 準拠、既定ポート 4840）へ写す**公開レイヤ（ノースバウンド）**として扱う。

## 永続化設計 (#70)

設定・シミュレータ構成・ユーザー情報を **SQLite + EF Core の 1 データベース**に集約する。

- `IdentityDbContext` を基底とする 1 コンテキスト（`SimulatorDbContext`）に集約し、
  設定ファイルとユーザー DB の二重管理を廃止した。
- 必須 PRAGMA: `journal_mode=WAL` / `foreign_keys=ON` / `busy_timeout`
  （サービス運用で複数プロセスから開くため）。
- 移行は一方通行: 旧 `settings.json` は初回起動時に一度だけ取り込む。
- シミュレータ構成（profile）は空 DB へ既定値を一度だけ投入し、以後 DB が正。
  永続 dynamics ルールは profile に 1:N で紐づく (#76)。

## 認証と認可 (#72)

`/api` 配下と SignalR は**すべて認証済みユーザーのみ**が利用できる。
ASP.NET Core Identity を使い、ユーザーとロールはシミュレータ構成と同じ SQLite DB に保存する。

### ロールとポリシー

| ポリシー | admin | operator | viewer | 対象 |
| --- | :-: | :-: | :-: | --- |
| `uds.view` | ✅ | ✅ | ✅ | 一覧・状態・統計・ログ・監査の読み取り、SignalR |
| `uds.operate` | ✅ | ✅ | ❌ | シミュレータの起動 / 停止、デバイス値の書き込み、シナリオ適用 |
| `uds.configure` | ✅ | ❌ | ❌ | UI 設定・シミュレータ構成一覧の変更 |
| `uds.cli` | ✅ | ❌ | ❌ | `POST /api/cli`（任意コマンドの実行） |
| `uds.purge` | ✅ | ❌ | ❌ | ログの全消去 |

1 つの要求に複数ポリシーが付いている場合は**すべて成立**が必要（AND 条件）。

### 401 と 403 の使い分け

リダイレクトではなく JSON を返すよう設定し、SPA はステータスだけで分岐できるようにする。

| 状況 | 結果 | SPA の挙動 |
| --- | --- | --- |
| 未認証（セッションクッキー無し / 失効） | **401** | ログイン画面へ戻す |
| 認証済みだがロール不足 | **403** | 権限不足を表示（画面は維持） |

SPA は 401 を受けると `uds-unauthorized` イベントを発火し、認証コンテキストを破棄して
API 呼び出しと SignalR 接続そのものを停止する。

### セッション

認証は **HttpOnly クッキー**（`uds.auth`、`SameSite=Lax`、有効期限 8 時間 + スライディング更新）。
トークンを JavaScript から読ませないことで XSS 時の窃取を防ぎ、`SameSite=Lax` で CSRF を抑止する。
SPA は `credentials: 'same-origin'` で要求するため、追加のヘッダ操作は不要。

### 最初の管理者

DB に管理者が 1 人もいない状態で起動すると管理者を作成する。既定の共通パスワードは用意しない。

| 実行形態 | 動作 |
| --- | --- |
| 対話コンソール | プロンプトでユーザー名とパスワードを入力（入力内容は表示されない） |
| コンテナ / サービス（標準入出力が非対話） | `UDS_ADMIN_USER` / `UDS_ADMIN_PASSWORD` を使用。**未設定なら起動を中止**（終了コード 1） |

パスワードポリシーは 8 文字以上、大文字・小文字・数字を含む。

### 監査ログ

変更系の操作（起動 / 停止 / 書き込み / 設定変更 / CLI / ログイン・ログアウト）は
`AuditLogs` テーブルに「誰が・いつ・何をしたか」が残る。
閲覧は `uds.view`、消去は `uds.purge`（admin 限定）。

## パス制限設計

ファイルパスを受け取る API（`POST /api/simulators` の `scenario`、スナップショット保存、
シナリオ適用）は、すべて `--path-root` の配下に限定する。

- 範囲外のパスは **403**、空のパスは **400**。
- 相対パスは `--path-root` 基準で解決する（プロセスのカレントディレクトリではない）。
- シナリオファイルが存在しない場合も設定ミスとして **400** を返し、
  起動途中のシミュレータは登録されたまま残さない (#101)。
- `GET /api/scenario-files` は `--path-root` 配下の `*.json` を**基準ディレクトリからの
  相対パス**（区切りは常に `/`）で列挙する。GUI がその値をそのまま `scenario` に保存でき、
  適用時に同じファイルへ解決される (#101)。走査は深さ 4・200 件まで、
  `node_modules` / `bin` / `obj` とドット始まりディレクトリは降りない。
  `--allow-any-path` では走査対象が定まらないため `listed: false` と空の一覧を返す。
- 一覧は匿名で読めるため、基準ディレクトリの**絶対パスは応答に含めない**
  （`/api/health` と同じ方針、#87）。

## デバイス値の読み取り設計 (#74)

`GET /api/devices/{id}/{type}/{address}?size=N` は、先頭 1 語ではなく
**N ワードぶんの実バイト列**を返す。解釈（書式・語数・語順）は SPA 側の
`frontend/src/format.ts`（`interpretBytes`）が担い、サーバは生のバイト列だけを渡す。

- 確保ワード数は `SimulatorManager.MaxAccessWords`（256）で丸める。スナップショットの
  `size` も丸め後の値。
- 語順は `Core.ByteOrder` に対応。シミュレータ内部は常にリトルエンディアン保存のため、
  `little` が実データそのまま、他は実機側の並びに読み替えるための指定。

## バルク読みの設計 (#131)

`POST /api/devices/{id}/bulk-read` は要求本文 `items: [{type, address, size}]` を
**要求と同じ順序・同じ件数**の `DeviceSnapshot` 一覧で返す。項目の `size` はワード数で、
連続範囲は 1 項目（`size=N`）、離散アドレスは N 項目で表す。監視ポーリングと
メモリマップビューのウィンドウ読み（#138: type + start + count）を同じ形で共用する。

- 個別失敗は返さない。読み取れなかった項目は 1 件読みと同じく `bytes: []` /
  `word: null` / `bit: null` になり、SPA 側が索引で行へ戻す (#74 の設計思想)。
- 項目数は `SimulatorManager.MaxBulkReadItems`（5000）まで、ワード数は項目ごとに
  `MaxAccessWords`（256）で丸める。
- メソッドは POST だが意味的には読み取りなので、`AuditEndpointFilter.SkipAuditItemKey` を
  設定して監査ログへ残さない（監視の間隔で自作用の読み取りが積み上がるため、#72）。

## 値の自動変化（dynamics）の設計 (#50, #75, #76)

- **モード**: `increment` / `decrement` / `random` / `sine` / `toggle` / `sequence`。
- **32bit 値**: `format` が `int` / `float` のルールは 2 ワード連続を確保し、
  `size` で語数、`byteOrder` で語順を指定する (#75)。
- **実行**: `DynamicValueEngine` が 25 ms 分解能の `PeriodicTimer` で各ルールを評価する。
  シミュレータの停止中は一時停止し、再起動で再開する。
- **永続化**: ルールは profile に 1:N で保存し、次回起動時に構成へ注入する。
  **シミュレータが停止していても編集できる**。次実行時刻などの実行状態は保存せず、
  一覧は常に実行状態とマージして返す (#76)。
- **優先順位**: GUI の永続ルール → `simulator.json` の `dynamics` → シナリオの
  `dynamics` の順に適用し、後に適用されたものが同一 ID では優先される (#76)。
- **API 面**: 起動中は `PUT /api/dynamics/{simulatorId}`（その場の変更と永続化を同時）、
  停止中は `PUT /api/profiles/{id}/dynamics` を使う (#76)。

## リアルタイム配信

SignalR `/hubs/live`（ポリシー `uds.view` を要求）。`LiveTicker` が統計とデバイス値を配信し、
SPA のライブストリームは接続が切れると REST のポーリングへ自動でフォールバックする。

## 関連リンク

- [API ドキュメント（DocFX 自動生成）](xref:UnifiedDeviceSimulator.Core) — 型・メンバー一覧と使用例
- [ログレベルの基準](logging.md) — レベル別の使い分けと既定値 (#99)
- [Windows サービス運用](windows-service.md) — サービスとしての配布・運用 (#94)
- [メモリマップビューの設計](memory-map.md) — アドレス空間の俯瞰と取得・描画方針 (#138)
- [セキュリティ方針](../SECURITY.md) — 報告手順と対応範囲
- [匿名アクセスの棚卸し](anonymous-access-audit.md) — 実測結果と是正方針 (#73)
- [サードパーティ互換マトリクス](compat-matrix.md) — 実クライアントとの往復結果と既知の不適合 (#151)
