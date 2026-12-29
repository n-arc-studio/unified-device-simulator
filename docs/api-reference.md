# Unified Device Simulator API Reference

Unified Device Simulator は、C# で開発されたマルチプロトコル産業デバイスシミュレータです。三菱 Q・iQ シリーズ（MC プロトコル）、オムロン FINS、キーエンス KV SLMP、Modbus TCP に対応します。PLC に限らず Modbus 機器なども模擬できる統合シミュレーション環境を提供します。

起動中のシミュレータ全体は、OPC UA サーバによって標準アドレス空間（OPC 30000 / PLCopen 準拠）として公開されます。OPC UA はシミュレータの一つではなく、上位システムへ値を渡す公開レイヤとして扱います。

## 主要コンポーネント

### Core Library (`UnifiedDeviceSimulator.Core`)
デバイス通信の基礎となるコアライブラリです。

- [`DeviceAddress`](xref:UnifiedDeviceSimulator.Core.DeviceAddress) - デバイスアドレスの表現
- [`DeviceData`](xref:UnifiedDeviceSimulator.Core.DeviceData) - デバイスデータの格納と変換
- [`IDeviceProtocol`](xref:UnifiedDeviceSimulator.Core.IDeviceProtocol) - デバイスプロトコルのインターフェース
- [`DynamicValueRule`](xref:UnifiedDeviceSimulator.Core.DynamicValueRule) - 値の自動変化ルールの定義 (#50)

### Mitsubishi Protocol (`UnifiedDeviceSimulator.Protocols.Mitsubishi`)
三菱PLCとの通信を実装したプロトコルライブラリです。

- [`MitsubishiMCProtocol`](xref:UnifiedDeviceSimulator.Protocols.Mitsubishi.MitsubishiMCProtocol) - MCプロトコル実装
- [`MitsubishiPLCSeries`](xref:UnifiedDeviceSimulator.Protocols.Mitsubishi.MitsubishiPLCSeries) - サポート機種定義

### Omron Protocol (`UnifiedDeviceSimulator.Protocols.Omron`)
オムロンPLCとの通信を実装したプロトコルライブラリです。

- [`OmronFINSProtocol`](xref:UnifiedDeviceSimulator.Protocols.Omron.OmronFINSProtocol) - FINSプロトコル実装

### Simulators (`UnifiedDeviceSimulator.Simulators`)
デバイスシミュレータの実装です。

- [`DeviceSimulatorBase`](xref:UnifiedDeviceSimulator.Simulators.DeviceSimulatorBase) - シミュレータ基底クラス
- [`MitsubishiMCSimulator`](xref:UnifiedDeviceSimulator.Simulators.MitsubishiMCSimulator) - 三菱MCプロトコルシミュレータ
- [`OmronFINSSimulator`](xref:UnifiedDeviceSimulator.Simulators.OmronFINSSimulator) - オムロンFINSプロトコルシミュレータ
- [`DynamicValueEngine`](xref:UnifiedDeviceSimulator.Simulators.DynamicValueEngine) - 値の自動変化を実行するスケジューラ (#50)

### Hosting (`UnifiedDeviceSimulator.Hosting`)
GUI・CLI・HTTP の共通基盤です。

- [`SimulatorManager`](xref:UnifiedDeviceSimulator.Hosting.SimulatorManager) - 複数シミュレータの起動 / 停止 / 状態管理
- [`SimulatorApiEndpoints`](xref:UnifiedDeviceSimulator.Hosting.SimulatorApiEndpoints) - REST API（`/api/*`）のマッピング
- [`InMemoryLogSink`](xref:UnifiedDeviceSimulator.Hosting.InMemoryLogSink) - ログのリングバッファ（`/api/logs` のバックエンド）
- [`IAppSettingsStore`](xref:UnifiedDeviceSimulator.Hosting.IAppSettingsStore) / [`IProfileStore`](xref:UnifiedDeviceSimulator.Hosting.IProfileStore) - 設定とシミュレータ構成（永続 dynamics ルールを含む）の永続化抽象（実装は Data 側）

### Data (`UnifiedDeviceSimulator.Data`)
設定・シミュレータ構成・ユーザー情報を **SQLite + EF Core の 1 データベース**に集約します (#70)。

- [`SimulatorDbContext`](xref:UnifiedDeviceSimulator.Data.SimulatorDbContext) - `IdentityDbContext` を基底とする 1 コンテキスト
- [`SimulatorDatabase`](xref:UnifiedDeviceSimulator.Data.SimulatorDatabase) - 既定パスと接続文字列、必須 PRAGMA（WAL / foreign_keys / busy_timeout）
- [`SettingsJsonImporter`](xref:UnifiedDeviceSimulator.Data.SettingsJsonImporter) - 旧 `settings.json` を一度だけ取り込む
- [`ProfileDefaultsSeeder`](xref:UnifiedDeviceSimulator.Data.ProfileDefaultsSeeder) - 空の DB へ既定のシミュレータ構成を一度だけ投入する (#71)
- [`SimulatorProfileEntity`](xref:UnifiedDeviceSimulator.Data.SimulatorProfileEntity) / [`DynamicRuleEntity`](xref:UnifiedDeviceSimulator.Data.DynamicRuleEntity) - シミュレータ構成と、それに 1:N で紐づく永続 dynamics ルール (#76)

### Web ホスト (`UnifiedDeviceSimulator.Web`)
React SPA・REST API・SignalR を **1 つのポート** で配信するホストです。
`frontend/` を `npm run build` すると、ビルド時に `frontend/dist` が `wwwroot` へ取り込まれます。

```bash
npm run build --prefix frontend
dotnet run --project src/UnifiedDeviceSimulator.Web
# → http://localhost:5080
```

| オプション | 説明 |
| --- | --- |
| `--port <n>` | 待ち受けポート（既定 `5080`） |
| `--bind <addr>` | バインドアドレス（既定 `localhost`。LAN 公開時はファイアウォールに注意） |
| `--config <path>` | 起動時に読み込むシミュレータ設定 JSON |
| `--db <path>` | SQLite データベースの保存先（既定 `~/.unified-device-simulator/device-simulator.db`） |
| `--migrate-only` | マイグレーションを適用して終了（Docker 初期化用） |
| `--settings <path>` | **[廃止]** 旧 `settings.json`。初回起動時の移行元としてのみ使用 (#70) |
| `--log-level <lvl>` | `Trace` / `Debug` / `Information` / `Warning` / `Error`（既定 `Information`）。レベルの使い分けは [ログレベルの基準](logging.md) を参照 |
| `--no-cli-bridge` | `POST /api/cli` を無効化 |
| `--no-openapi` | OpenAPI 文書（`GET /openapi/v1.json`）の公開を停止 |
| `--path-root <dir>` | スナップショット / シナリオの書き込みを許可するルート（既定は起動時のカレントディレクトリ） |
| `--allow-any-path` | パス制限を撤廃（**非推奨**） |
| `--open` | 起動完了後に既定のブラウザで UI を開く |

## REST API

`/api` 配下の JSON API です。SPA はこの API のみを使用します。

エンドポイントの一覧・パラメータ・スキーマは、Web ホスト自身が公開する **OpenAPI 文書**が一次情報です
（Development 限定ではなく常に公開されます）。手書きの一覧表は実装と乖離するため廃止しました。

```bash
curl http://localhost:5080/openapi/v1.json
```

| タグ | 内容 |
| --- | --- |
| `Simulators` | シミュレータの起動 / 停止 / 一覧、スナップショット保存 |
| `Devices` | デバイス値の読み取り / 書き込み |
| `Scenarios` | シナリオファイルの読み込み / 適用、読み込めるファイルの一覧 (#101) |
| `Catalog` | プロトコル / 機種 / デバイス種別のカタログ |
| `Dynamics` | 値の自動変化ルールの登録 / 切替 / 解除（起動中インスタンス） |
| `Stats` | スループットなどの稼働統計 |
| `Logs` | ログ検索（`take` は**最新 N 件**、時系列順）・保持数・全消去 |
| `Settings` | UI 設定の取得 / 保存 / リセット |
| `Profiles` | ダッシュボードのシミュレータ構成一覧（サーバー側共有）(#71) と永続 dynamics ルール (#76) |
| `OpcUa` | OPC UA 公開の状態と設定 |
| `Cli` | CLI 互換コマンドの実行（`--no-cli-bridge` で無効化） |
| `Health` | データベースの疎通とマイグレーション適用状態 |
| `Auth` | ログイン / ログアウト / 自分自身の情報 / パスワード変更 (#72) |
| `Users` | ユーザーとロールの管理（admin 限定）(#72) |
| `Audit` | 監査ログの絞り込み取得 (#72) |

ファイルパスを受け取る API（`POST /api/simulators` の `scenario`、スナップショット保存、シナリオ適用）は、
すべて `--path-root` の配下に限定されます。範囲外のパスは **403**、空のパスは **400** を返します。
相対パスは `--path-root` 基準で解決されます（プロセスのカレントディレクトリではない）。
シナリオファイルが存在しない場合も設定ミスとして **400** を返し、起動途中のシミュレータは登録されたまま残りません (#101)。

`GET /api/scenario-files` は、その `--path-root` 配下にある `*.json` を**基準ディレクトリからの相対パス**
（区切りは常に `/`）で列挙します (#101)。GUI のシナリオ欄はこの値をそのまま `scenario` に保存するため、
`POST /api/scenarios` に渡しても同じファイルに解決されます。走査は深さ 4・200 件までで、
`node_modules` / `bin` / `obj` などの既知ディレクトリとドット始まりのディレクトリは降しません。
`--allow-any-path`（無制限運用）では走査対象が定まらないため `listed: false` と空の一覧を返します。
一覧は匿名で読めるため、基準ディレクトリの**絶対パスは応答に含めません**（`/api/health` と同じ方針、#87 の監査項目 6）。

### デバイス値の読み取りと表示書式

`GET /api/devices/{id}/{type}/{address}?size=N` は、先頭 1 語ではなく **N ワードぶんの実バイト列**を
返します (#74)。以前は `size` を指定しても先頭 2 バイトしか返らず、D100 / D101 にまたがる
32bit 値（`float` / `int` / `uint`）を REST 経由で取り出せませんでした。
`size` が大きいほど確保ワード数が増えるため、`SimulatorManager.MaxAccessWords`（256）で丸めます。
スナップショットの `size` も丸め後の値になります。

SPA のモニタ／クライアントはこのバイト列を `frontend/src/format.ts` の `interpretBytes` で解釈します。
監視行ごとに次の 3 つを指定できます (#74)。

| 項目 | 選択肢 | 既定 |
| --- | --- | --- |
| 書式 | `ushort` `short` `int` `uint` `float` `hex` `bin` `bool` | `ushort` |
| 語数 | 1 / 2 / 4 ワード | 書式から自動（`int` `uint` `float` は 2、他は 1） |
| 語順 | `little` `big` `littleWordSwap` `bigWordSwap` | `little` |

語順は `Core.ByteOrder` に対応します。シミュレータ内部は常にリトルエンディアン保存のため、
`little` が実データそのまま、他は実機側の並びに読み替えるための指定です。
旧 `formatWord`（16bit 前提）は非推奨になりました。

### SignalR ハブ

`/hubs/live`（閲覧ポリシー `uds.view` を要求 (#72)）。`LiveTicker` が統計とデバイス値を配信し、
SPA のライブストリームは接続が切れると REST のポーリングへ自動でフォールバックします。

## 認証と認可

`/api` 配下と SignalR は **すべて認証済みユーザーのみ**が利用できます (#72)。
ASP.NET Core Identity を使い、ユーザーとロールはシミュレータ構成と同じ SQLite データベースに保存されます。

### ロールとポリシー

| ポリシー | admin | operator | viewer | 対象 |
| --- | :-: | :-: | :-: | --- |
| `uds.view` | ✅ | ✅ | ✅ | 一覧・状態・統計・ログ・監査の読み取り、SignalR |
| `uds.operate` | ✅ | ✅ | ❌ | シミュレータの起動 / 停止、デバイス値の書き込み、シナリオ適用 |
| `uds.configure` | ✅ | ❌ | ❌ | UI 設定・シミュレータ構成一覧の変更 |
| `uds.cli` | ✅ | ❌ | ❌ | `POST /api/cli`（任意コマンドの実行） |
| `uds.purge` | ✅ | ❌ | ❌ | ログの全消去 |

1 つの要求に複数ポリシーが付いている場合は **すべて成立** が必要です（AND 条件）。

### 401 と 403 の使い分け

リダイレクトではなく JSON を返すよう設定しているため、SPA はステータスだけで分岐できます。

| 状況 | 結果 | SPA の挙動 |
| --- | --- | --- |
| 未認証（セッションクッキー無し / 失効） | **401** | ログイン画面へ戻す |
| 認証済みだがロール不足 | **403** | 権限不足を表示（画面は維持） |

SPA は 401 を受けると `uds-unauthorized` イベントを発火し、認証コンテキストを破棄して
API 呼び出しと SignalR 接続そのものを停止します。

### セッション

認証は **HttpOnly クッキー**（`uds.auth`、`SameSite=Lax`、有効期限 8 時間 + スライディング更新）です。
トークンを JavaScript から読ませないことで XSS 時の窃取を防ぎ、`SameSite=Lax` で CSRF を抑止します。
SPA は `credentials: 'same-origin'` で要求するため、追加のヘッダ操作は不要です。

### 最初の管理者

データベースに管理者が 1 人もいない状態で起動すると、管理者ユーザーを作成します。

| 実行形態 | 動作 |
| --- | --- |
| 対話コンソール | プロンプトでユーザー名とパスワードを入力（入力内容は表示されません） |
| コンテナ / サービス（標準入出力が非対話） | `UDS_ADMIN_USER` / `UDS_ADMIN_PASSWORD` を使用。**未設定なら起動を中止**（終了コード 1） |

パスワードはポリシー（8 文字以上、大文字・小文字・数字を含む）を満たす必要があります。
既定の共通パスワードは用意していません。初回ログイン後は 🔑 ボタンから変更してください。

### 監査ログ

変更系の操作（起動 / 停止 / 書き込み / 設定変更 / CLI / ログイン・ログアウト）は
`AuditLogs` テーブルに「誰が・いつ・何をしたか」が残ります。`GET /api/audit` で閲覧し、
SPA の「監査」タブから確認できます。閲覧は `uds.view`、消去は `uds.purge`（admin 限定）です。

### OPC UA

OPC UA は **公開レイヤ**（起動中のシミュレータをアドレス空間へ写すゲートウェイ）です。
REST API とは別体系で、**匿名トークン**と `MessageSecurityMode.None`（無認証・平文）を既定で提供します。
公開ノードは `CurrentReadOrWrite` なので、接続できればデバイス値の**書き込みも可能**です。

`--bind localhost`（既定）でも OPC UA は全インターフェースで待ち受けるため、
LAN 内の信頼できるネットワークでの利用を前提とし、外部へは公開しないでください。
この挙動を含む匿名アクセス全体の棚卸しと是正方針は
[匿名アクセスの棚卸し](anonymous-access-audit.md) を参照してください (#73)。

## Docker

イメージは SPA と .NET ホストを 1 つにまとめ、**5080（Web / API / SignalR）** と **4840（OPC UA）** を公開します。

```bash
cp .env.example .env    # UDS_ADMIN_PASSWORD を設定（必須）
docker compose up -d --build
```

`UDS_ADMIN_PASSWORD` を設定しないと `docker compose` 自体がエラーで停止します。
コンテナは対話コンソールを持たないため、管理者作成はこの環境変数のみに依存します。

```bash
docker run -d -p 5080:5080 -e UDS_ADMIN_PASSWORD='Setup-Password-1' unified-device-simulator/web:local
```

| 項目 | 内容 |
| --- | --- |
| ヘルスチェック | `GET /api/health`（唯一の匿名エンドポイント。認証設定の影響を受けません） |
| `UDS_ADMIN_USER` | 作成する管理者名（既定 `admin`） |
| `UDS_ADMIN_PASSWORD` | 管理者のパスワード（**必須**） |
| `web-data` ボリューム | `/data` に SQLite データベースとスナップショットを保存 |

`.env` はシークレットを含むため `.gitignore` と `.dockerignore` の対象です。リポジトリへコミットしないでください。

## 使用方法

### 基本的な使用例

```csharp
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;

// シミュレータの作成
var simulator = new MitsubishiMCSimulator();
await simulator.StartAsync(5000);

// プロトコルの作成と接続
var protocol = new MitsubishiMCProtocol();
await protocol.ConnectAsync("127.0.0.1", 5000);

// データの読み書き
var address = new DeviceAddress("D", 100, 1);
await protocol.WriteAsync(address, BitConverter.GetBytes((short)1234));
var data = await protocol.ReadAsync(address);

// 切断
await protocol.DisconnectAsync();
await simulator.StopAsync();
```

### サポートされているデバイス

#### 三菱MCプロトコル
- **ビットデバイス**: X, Y, M, SM, L, F, C, B, SB, S
- **ワードデバイス**: D, SD, W, SW, Z, R, ZR, ZZ

#### オムロンFINSプロトコル
- **ビットデバイス**: IO, WR, HR, AR, TS, CS, TKB, TKS
- **ワードデバイス**: DM, EM, EB, IR, DR, TN, CN

### 値の自動変化（dynamics）

インクリメント・乱数・サイン波などをルールとして定義し、起動中のデバイス値を周期で変化させます (#50)。

- **定義場所**: Web GUI の「値の自動変化」パネル（サーバー側 DB に永続化）、シナリオファイルの `dynamics`、
  `simulator.json` の `simulators[].dynamics`、REST API
- **モード**: `increment` / `decrement` / `random` / `sine` / `toggle` / `sequence`
- **32bit 値**: `format` が `int` / `float` のルールは 2 ワード連続を確保します。`size` で語数を、
  `byteOrder`（`little` / `big` / `littleWordSwap` / `bigWordSwap`）で語順を指定できます (#75)
- **実行**: [`DynamicValueEngine`](xref:UnifiedDeviceSimulator.Simulators.DynamicValueEngine) が
  25 ms 分解能の `PeriodicTimer` で各ルールを評価します。シミュレータの停止中は一時停止し、再起動で再開します
- **永続化**: ルールは [`DynamicRuleEntity`](xref:UnifiedDeviceSimulator.Data.DynamicRuleEntity) として
  シミュレータ構成（[`SimulatorProfileEntity`](xref:UnifiedDeviceSimulator.Data.SimulatorProfileEntity)）に
  1:N で保存されます。次回の起動時に構成へ注入され、**シミュレータが停止していても編集できます** (#76)。
  次実行時刻などの実行状態は保存されず、一覧は常に実行状態とマージして返します
- **優先順位**: GUI の永続ルール → `simulator.json` の `dynamics` → シナリオの `dynamics` の順に適用し、
  後に適用されたものが同一 ID では優先されます (#76)
- **GUI**: Web GUI のダッシュボードにある「値の自動変化」パネルはシミュレータ構成（行）を対象とします。
  起動中は `PUT /api/dynamics/{simulatorId}` がその場の変更と永続化を同時に行い、停止中は
  `PUT /api/profiles/{id}/dynamics` を使います (#76)

書式と curl の例は [README の「値の自動変化（dynamics）」](../README.md#値の自動変化dynamics) を参照してください。

## APIドキュメント

各クラスの詳細なAPIドキュメントは、左側のナビゲーションメニューから参照してください。

## 関連リンク

- [プロジェクト概要](../index.md)
- [ログレベルの基準](logging.md) — レベル別の使い分けと既定値 (#99)
- [セキュリティ方針](../SECURITY.md) — 報告手順と対応範囲
- [匿名アクセスの棚卸し: CLI ブリッジ / `--bind` / OPC UA / SignalR](anonymous-access-audit.md) (#73)
- [GitHubリポジトリ](https://github.com/n-arc-studio/unified-device-simulator)