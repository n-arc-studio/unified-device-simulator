# Unified Device Simulator

[![CI](https://github.com/n-arc-studio/unified-device-simulator/workflows/CI/badge.svg)](https://github.com/n-arc-studio/unified-device-simulator/actions/workflows/ci.yml)
[![codecov](https://codecov.io/gh/n-arc-studio/unified-device-simulator/branch/master/graph/badge.svg)](https://codecov.io/gh/n-arc-studio/unified-device-simulator)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

C# で開発されたマルチプロトコル産業デバイスシミュレータ。PLC（三菱 MC / オムロン FINS / キーエンス SLMP）に加え Modbus TCP に対応し、PLC 以外の現場機器も模擬できます。起動中のシミュレータ全体は OPC UA で公開され、上位システムから標準アドレス空間として参照できます。

## 特徴

- **4 プロトコル対応** - 三菱 MC Protocol / オムロン FINS / Modbus TCP / キーエンス KV SLMP
- **OPC UA 公開** - シミュレータではなく公開レイヤ。起動中の全デバイスを標準 OPC UA アドレス空間へ写す（`None` / `Basic256Sha256`）
- **TCP / UDP デュアル通信** - 同一シミュレータで TCP・UDP を並行リッスン可能
- **ヘッドレス運用** - 設定ファイル + REST API で CI / Docker / スクリプトから制御
- **Web GUI** - React + Vite 製のフロントエンド（`frontend/`）。ブラウザで Windows / Linux / macOS から利用
- **クライアントモード** - フロントエンドのクライアント画面で実 PLC やシミュレータに接続・読み書き・監視
- **612 テスト** - 単体テスト + REST API / クライアント↔シミュレータ往復 / OPC UA 公開の統合テスト

## クイックスタート

### 前提条件

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Node.js（`frontend/` の Web GUI を起動する場合のみ）

### 起動

```bash
git clone https://github.com/n-arc-studio/unified-device-simulator.git
cd unified-device-simulator

# コンソール版（インタラクティブ）
dotnet run --project src/UnifiedDeviceSimulator.Console

# Web GUI（SPA + REST API + SignalR を 1 ポートで配信）
cd frontend
npm install
npm run build          # 成果物が src/UnifiedDeviceSimulator.Web/wwwroot に取り込まれる
cd ..
dotnet run --project src/UnifiedDeviceSimulator.Web
# → http://localhost:5080/

# 開発モード（Vite :5173 から :5080 の API / SignalR にプロキシ）
dotnet run --project src/UnifiedDeviceSimulator.Web   # 1 つ目のターミナル
cd frontend && npm run dev                          # 2 つ目のターミナル → http://localhost:5173/
```

`--open` を付けると起動完了後に既定のブラウザが自動的に開きます。
その他のオプション（`--port` / `--bind` / `--config` / `--db` / `--migrate-only` / `--log-level` / `--no-cli-bridge` / `--no-openapi` / `--path-root` / `--allow-any-path`）と REST API 仕様は [docs/index.md](./docs/index.md) を参照してください。
REST API のエンドポイント一覧は Web ホスト自身が OpenAPI 文書（`GET /openapi/v1.json`）として公開します。

> v* タグからビルドされる Windows インストーラ（MSI）には Web GUI とコンソール版の両方が同梱され、
> スタートメニューから「Unified Device Simulator」（ブラウザ自動で起動）と
> 「Unified Device Simulator (Console)」を利用できます。

### シミュレータ起動（コマンドライン）

```bash
# 三菱 MC（デフォルト: ポート 5000）
dotnet run --project src/UnifiedDeviceSimulator.Console -- mitsubishi

# オムロン FINS（デフォルト: ポート 9600）
dotnet run --project src/UnifiedDeviceSimulator.Console -- omron

# Modbus TCP（デフォルト: ポート 502）
dotnet run --project src/UnifiedDeviceSimulator.Console -- modbus

# キーエンス SLMP（デフォルト: ポート 5001）
dotnet run --project src/UnifiedDeviceSimulator.Console -- keyence

# ポート指定
dotnet run --project src/UnifiedDeviceSimulator.Console -- mitsubishi --port 5001
```

### ヘッドレス運用（設定ファイル + REST API）

```bash
dotnet run --project src/UnifiedDeviceSimulator.Console -- --config examples/simulator.json
```

`examples/simulator.json`:

```json
{
  "simulators": [
    { "protocol": "mitsubishi", "series": "QJ71E71_Binary_Station1", "tcp": 5000, "udp": 5000 },
    { "protocol": "omron", "tcp": 9600, "udp": 9600 },
    { "protocol": "modbus", "tcp": 502 },
    { "protocol": "keyence", "tcp": 5001 }
  ],
  "api": { "enabled": true, "port": 8080 },
  "logging": { "level": "Information" }
}
```

REST API でデバイスを読み書き:

```bash
# 起動中のシミュレータ一覧
curl http://localhost:8080/api/simulators

# D0 に 1234 を書き込み
curl -X PUT http://localhost:8080/api/devices/mitsubishi-0/D/0 \
  -H "Content-Type: application/json" -d '{"word": 1234}'

# D0 を読み取り
curl http://localhost:8080/api/devices/mitsubishi-0/D/0
```

### 値の自動変化（dynamics）

`D0 を 1 秒ごとに +1`、`W100 を 0〜4095 のサイン波で揺らす` といった**値の自動変化**を
ルールとして定義できます。ルールはシナリオファイルと `simulator.json` の両方に書け、
起動中のシミュレータには REST API（または Web GUI の「値の自動変化」パネル）から反映します。
Web GUI で組んだルールは**シミュレータ構成と一緒にサーバー側 DB へ保存される**ので、
シミュレータを止めても、サーバーを再起動しても、別端末から開いても同じ挙動が残ります (#76)。

| モード | 挙動 | 主なパラメータ |
| --- | --- | --- |
| `increment` | `step` ずつ加算し、`max` を超えたら `min` へ折り返し | `step` |
| `decrement` | `step` ずつ減算し、`min` を下回ったら `max` へ折り返し | `step` |
| `random` | `min`〜`max` の乱数 | — |
| `sine` | `min`〜`max` を `periodMs` でサイン波描画 | `periodMs` |
| `toggle` | `values` の値を周期ごとに切替（省略時は `min` / `max`） | `values` |
| `sequence` | `values` を先頭から順に適用し、末尾から周回 | `values` |

シナリオファイル（`examples/scenario-dynamic.json`）:

```json
{
  "name": "温度・流量の揺らぎシミュレーション",
  "protocol": "Mitsubishi",
  "devices": [
    { "type": "D", "address": 200, "value": 250, "format": "short" },
    { "type": "M", "address": 20, "value": false }
  ],
  "dynamics": [
    { "id": "temperature", "type": "D", "address": 200, "mode": "sine", "intervalMs": 200, "min": 180, "max": 320, "periodMs": 12000, "format": "short" },
    { "id": "counter", "type": "D", "address": 201, "mode": "increment", "intervalMs": 500, "step": 1, "min": 0, "max": 9999 },
    { "id": "running-lamp", "type": "M", "address": 20, "mode": "toggle", "intervalMs": 1000, "format": "bool" }
  ]
}
```

`simulator.json`（シナリオと同じ形式をインラインで指定）:

```json
{
  "simulators": [
    {
      "protocol": "mitsubishi",
      "tcp": 5000,
      "dynamics": [
        { "type": "D", "address": 100, "mode": "increment", "intervalMs": 1000, "step": 1, "min": 0, "max": 9999 }
      ]
    }
  ]
}
```

共通フィールドは `type` / `address` / `mode` / `intervalMs` / `step` / `min` / `max` / `values` /
`periodMs` / `format` / `size` / `byteOrder` / `wrap` / `enabled` / `id`。`id` を省略すると `{TYPE}{ADDRESS}` になり、
同じ ID のルールは置き換わります。適用順は
**Web GUI の永続ルール → `simulator.json` の `dynamics` → シナリオの `dynamics`** で、
後に適用されたものが同一 ID では優先されます (#76)。

#### 32bit 値（`int` / `float`）

`format` に `int` または `float` を指定すると、ルールは **2 ワード連続**（例: `D100` と `D101`）を確保します (#75)。
`size` を明示するとそれ以上のワード数を確保でき、書式の自然長より小さくはなりません。
`format` を省略（自動）した場合は、`step` / `min` / `max` / `initial` / `values` に小数が含まれていれば
`float`、それ以外は `min` が負なら `short`・それ以外なら `ushort` に解決されます。

`byteOrder` は 32bit 値をワードへ展開する順序で、既定は `little`（三菱 MC 系）です。
Modbus などワイヤ上ビッグエンディアン機器に合わせる場合は `big` を指定します。
指定できる値は `little` / `big` / `littleWordSwap` / `bigWordSwap`。

```json
{
  "id": "temperature-f",
  "type": "D",
  "address": 100,
  "mode": "increment",
  "intervalMs": 500,
  "step": 0.5,
  "min": 0,
  "max": 100,
  "format": "float",
  "byteOrder": "little"
}
```

上記のルールは `D100` / `D101` の 2 ワードに単精度浮動小数を書き込むため、
クライアントが 2 ワード読むと元の値がそのまま復元できます。

```bash
# 起動中のシミュレータへ 2 件反映
curl -X PUT http://localhost:8080/api/dynamics/mitsubishi-0 \
  -H "Content-Type: application/json" \
  -d '[{"type":"D","address":0,"mode":"increment","intervalMs":500,"step":1,"min":0,"max":9999},
       {"type":"D","address":1,"mode":"random","intervalMs":1000,"min":0,"max":255}]'

# ルール 1 件を一時停止
curl -X PATCH http://localhost:8080/api/dynamics/mitsubishi-0/D0 \
  -H "Content-Type: application/json" -d '{"enabled": false}'
```

ルールはシミュレータの起動／停止に追従します（停止中は一時停止、再起動で再開）。
`intervalMs` の分解能は 25 ms が下限です。

#### 構成に保存する（永続ルール）

Web GUI の「値の自動変化」パネルは**シミュレータ構成（行）**を対象にします。
停止中の行でも一覧・編集ができ、適用したルールはサーバー側 DB の
`DynamicRules` テーブル（`SimulatorProfiles` に 1:N）へ保存されます。
次回の起動時に `SimulatorConfig.Dynamics` として注入されるため、新しい注入機構はありません。

| メソッド | パス | 備考 |
| --- | --- | --- |
| GET | `/api/profiles/{id}/dynamics` | 起動状態に依らず取得できる |
| PUT | `/api/profiles/{id}/dynamics` | 一覧ごと置換（空配列で全削除） |
| PATCH | `/api/profiles/{id}/dynamics/{ruleId}` | `enabled` の切り替え |
| DELETE | `/api/profiles/{id}/dynamics/{ruleId}` | 1 件削除 |

```bash
# 停止中の構成 "p-mitsubishi" へルールを保存（この時点で DB に残る）
curl -X PUT http://localhost:8080/api/profiles/p-mitsubishi/dynamics \
  -H "Content-Type: application/json" \
  -d '[{"id":"counter","type":"D","address":100,"mode":"increment","intervalMs":1000,"step":1,"min":0,"max":9999}]'
```

既存の `PUT /api/dynamics/{simulatorId}` は**起動中インスタンスをその場で変化させつつ、
同じ内容を永続ルールへ書き戻します**。起動元が分からないインスタンス（他端末や CLI が起動したもの）へ
適用した場合は、見知らぬ構成へ書き込まないよう DB には触れません。

構成 ID が未指定の起動（`simulator.json` など）では、プロトコル・シリーズ・ポートが
すべて一致する構成がちょうど 1 件のときだけ同じ行とみなして永続ルールを注入します。
複数一致する場合は推測しません。

次実行時刻や現在値などの**実行状態は DB に保存しません**。一覧は常に
`GET /api/dynamics?simulatorId=` の実行状態とマージして返します。

### Docker

Web GUI（フロントエンド）と OPC UA 公開を同一コンテナで起動します。
OPC UA はシミュレータではなく公開レイヤなので、GUI や REST API で起動したシミュレータの値がそのまま `opc.tcp://localhost:4840` に見えます。

コンテナは対話コンソールを持たないため、**管理者パスワードを環境変数で渡す必要があります** (#72)。
`docker compose` は同じディレクトリの `.env` を読むので、最初に 1 回だけ雛形をコピーして設定します。

```bash
cp .env.example .env                    # PowerShell: Copy-Item .env.example .env
$env:UDS_ADMIN_PASSWORD = '...'         # .env を編集しない場合の一時指定
docker compose up --build -d
```

`.env` は `.gitignore` 済みです。管理者が 1 人もいないデータベースに対して `UDS_ADMIN_PASSWORD` が無い場合、
compose 側で即座にエラーになります（コンテナを起動してクラッシュループさせないため）。
管理者が既に存在するデータベースではこの値は無視されます。

| 公開 | アドレス | 内容 |
| --- | --- | --- |
| Web | http://localhost:5080/ | React SPA + REST API（`/api`）+ SignalR（`/hubs/live`） |
| OPC UA | `opc.tcp://localhost:4840/unified-device-simulator` | 起動中シミュレータ全体の公開（OPC 30000 アドレス空間） |

```bash
docker compose ps          # ヘルスチェック状態を確認
docker compose logs -f web # ログ
docker compose down        # 停止（データベースはボリュームに残る）
docker compose down -v     # 停止 + データベース・証明書も削除
```

イメージは個別にもビルドできます（リポジトリ直下の `Dockerfile` が唯一のイメージ定義です）。

```bash
# Web GUI + OPC UA 公開（SPA を多段ビルドで wwwroot に同梱）
docker build -t unified-device-simulator/web .
docker run -e UDS_ADMIN_PASSWORD='...' -p 5080:5080 -p 4840:4840 unified-device-simulator/web
```

ヘルスチェックは匿名で叩ける `GET /api/health` を使います (#70)。
認証で保護された `/api/stats` などを使うと、正常に起動していても常に unhealthy になります。

OPC UA の設定は、GUI の「OPC UA 公開」設定、または `--opcua-port` / `--no-opcua` / `--opcua-pki-root` で行います。

Web ホストはイメージ内で `--bind 0.0.0.0 --port 5080` 固定のため、公開ポートは `-p` か compose で制御します。

> **証明書の注意**: OPC UA の自己署名証明書には生成時のホスト名が SAN として焼き込まれます。
> 証明書ストア（`--opcua-pki-root` / `OPCUA_PKI_ROOT`）をボリュームで永続化する場合は、compose のように `hostname` を固定してください。
> ホスト名が変わるとクライアントが証明書を不正と判定して接続に失敗します。
> 証明書はコンテナ間ではなく **ホスト側から `localhost:4840`** で接続する前提の構成です。

## セキュリティ（認証とロールベース認可）

Web ホストの REST API・SignalR・CLI ブリッジは **Cookie 認証 + ロールベース認可**が必須です (#72)。
`/api/health` と SPA 自体を除く全エンドポイントは未認証だと `401`、ロール不足は `403` を返します（SPA は 401 でログイン画面へ戻ります）。

| ロール | 権限 |
| --- | --- |
| `admin` | 全操作 + 設定・構成変更 + ユーザー管理 + CLI ブリッジ + ログ消去 |
| `operator` | シミュレータ起動・停止、デバイス値の書き込み、ダイナミクス編集、閲覧 |
| `viewer` | 読み取りのみ（一覧・ログ・統計・デバイス値・監査ログ） |

**初回起動時**に `admin` を作成します。既定パスワードは無く、次のいずれでも作成できない場合は起動を中止します。

```bash
UDS_ADMIN_USER=admin UDS_ADMIN_PASSWORD='...' dotnet run --project src/UnifiedDeviceSimulator.Web   # 環境変数
# または対話コンソールから起動（マスク表示で 2 回入力）
```

Docker では対話コンソールが使えないため環境変数のみです。`docker compose` は `.env` を読むので、
`.env.example` をコピーして設定してください（`docker run` なら `-e UDS_ADMIN_PASSWORD=...`）。
パスワードは 8 文字以上で大文字・小文字・数字を各 1 つ以上含む必要があります。

OPC UA 公開 (`opc.tcp://…:4840`) は Identity と別体系のため、**LAN 外に公開しない前提**です (#72)。
`--bind 0.0.0.0` でホスト公開する場合は `-p` のバインド先（例: `127.0.0.1:4840:4840`）やファイアウォールで
4840 を LAN 内に限定してください。LAN 外へ公開する必要が出た場合のみ、セキュアチャネル
（証明書 + ユーザートークン）の導入を Issue #72 で扱います。

> **注意**: OPC UA は `--bind localhost`（既定）でも**全インターフェース**で待ち受けます。
> 加えて匿名 + `MessageSecurityMode.None` とノードの書き込みを既定で許可するため、
> REST API 側が認証で守られていても、同じネットワーク上の誰でもデバイス値を書き換えられます。
> 4 経路（REST / SignalR / OPC UA / CLI ブリッジ）と危険オプションの棚卸し、
> 既定値の是正方針は **[匿名アクセスの棚卸し](docs/security-anonymous-access-audit.md)** にまとめました (#73)。

「誰がいつ何をしたか」は同じ SQLite の `AuditLogs` テーブルに記録され、GUI の実行履歴「監査」タブと
`GET /api/audit`（閲覧ロール以上）で参照できます。監査ログに書き込めない状態でも操作自体は失敗させません。

## 永続化（SQLite）

アプリ設定・シミュレータ構成・ユーザー情報は **1 個の SQLite データベース**に集約されています (#70)。
JSON ファイル時代の「読み込み → 全置換」は同時リクエストで失われた更新を起こすため、
全テーブルに楽観同時実行トークンを付け、他クライアントが先に保存していた場合は `409 Conflict` を返します。

| 項目 | 内容 |
| --- | --- |
| 既定の保存先 | `~/.unified-device-simulator/device-simulator.db` |
| 変更 | `--db <path>` |
| マイグレーションのみ適用 | `--migrate-only`（適用後に終了。Docker 初期化用） |
| 疎通と適用状態 | `GET /api/health` |

WAL モードで開くため、実ファイルは次の 3 点セットになります。バックアップとリストアは **3 つまとめて**扱ってください。

```
device-simulator.db      本体
device-simulator.db-wal  未反映のトランザクションログ
device-simulator.db-shm  WAL の共有インデックス
```

### バックアップ

ファイルコピーは `-wal` を取りこぼす可能性があるため、SQLite の `VACUUM INTO` を推奨します。
実行中のまま、整合性の取れた単一ファイルを作れます。

```bash
sqlite3 ~/.unified-device-simulator/device-simulator.db "VACUUM INTO 'backup-$(date +%F).db';"
```

### 旧 settings.json からの移行

`~/.unified-device-simulator/settings.json`（または `--settings <path>` で指定したファイル）は、
初回起動時に **一度だけ** データベースへ取り込まれます。取り込み後、元ファイルは削除されず
`settings.json.migrated` へリネームされて残ります。JSON が破損していても既定値で起動を継続します (#70)。

### GUI のシミュレータ構成

ダッシュボードの行一覧（プロトコル / シリーズ / ポート）は、従来ブラウザの
`localStorage`（`pls.profiles`）にしか無く、マシン間共有ができませんでした (#71)。
現在はデータベースの `SimulatorProfiles` テーブルに保存され、`/api/profiles` で読み書きします。

| メソッド | パス | 内容 |
| --- | --- | --- |
| GET | `/api/profiles` | 保存済みの構成一覧（表示順） |
| PUT | `/api/profiles` | 一覧ごと置換 |
| POST | `/api/profiles/reset` | 既定の 2 件（三菱 5000 / オムロン 9600）へ戻す |

初回起動時に限り既定の 2 件を投入します。その後すべて削除した場合は空のままなので、
戻したいときは `POST /api/profiles/reset`（GUI の「既定値に戻す」）を使ってください。
監視アドレス・モニタ表示設定・表示言語は、端末ごとの嗜好であるため引き続きブラウザ側に保存されます。

**値の自動変化のルールはこの例外で、構成に紐づくサーバー側データです** (#76)。
`DynamicRules` テーブルに保存され、`/api/profiles/{id}/dynamics` で読み書きします。
構成行を削除するとルールも cascade で削除されます。詳細は
[値の自動変化（dynamics）](#値の自動変化dynamics) を参照してください。

### デバイスモニタの書式（アドレス別）

従来、モニタの表示書式はテーブル全体で 1 つしか選べず、しかも 16bit 1 語前提だったため、
D100 / D101 にまたがる 32bit 値を正しく読めませんでした (#74)。
現在は**監視行ごとに**「書式 / 語数 / 語順」を指定できます。

| 項目 | 選択肢 | 既定 |
| --- | --- | --- |
| 書式 | `ushort` `short` `int` `uint` `float` `hex` `bin` `bool` | `ushort` |
| 語数 | 1 / 2 / 4 ワード | 書式から自動（`int` `uint` `float` は 2、他は 1） |
| 語順 | `little` `big` `littleWordSwap` `bigWordSwap` | `little` |

語順は `UnifiedDeviceSimulator.Core.ByteOrder` に対応し、シミュレータ内部の
リトルエンディアン保存を実機側の並びに読み替えるためのオプションです。
書式を変えると語数が自動で再計算されます（語数を手動変更すればそのまま維持）。

裏側では `GET /api/devices/{id}/{type}/{address}?size=N` が **N ワードぶんの実バイト列**を
返すようになりました。以前は `size` を指定しても先頭 1 語（2 バイト）しか返らず、
32bit 値の表示自体が不可能です (#74)。語数には上限 `SimulatorManager.MaxAccessWords`（256）が
あり、超える値は丸められて返されます。

クライアント画面の「監視に追加」は、選択中の書式・語数をそのまま引き継ぎます。
ブラウザ保存キー `pls.watch` は文字列配列からオブジェクト配列へ変わったため、
旧形式の保存値が見つかった場合は監視リストが既定値に戻ります（書式を推定できないため）。

## ライブラリとして使う

### NuGet

NuGet で配布するのは **`UnifiedDeviceSimulator` の 1 パッケージのみ**です。
シミュレータクラスと全プロトコルの接続クライアントが同梱されています。

```bash
dotnet add package UnifiedDeviceSimulator
```

Web GUI・REST API・永続化・OPC UA 公開レイヤはサーバー運用部分であり、パッケージ化しません
（`IsPackable=false`）。同梱されるアセンブリは次のとおりで、名前空間はプロジェクト単位のままです。

| アセンブリ | 名前空間 | 内容 |
|---|---|---|
| `UnifiedDeviceSimulator.Core` | `UnifiedDeviceSimulator.Core` | 共通抽象（`IDeviceSimulator` / `DeviceAddress` など） |
| `UnifiedDeviceSimulator.Simulators` | `UnifiedDeviceSimulator.Simulators` | デバイスシミュレータ |
| `UnifiedDeviceSimulator.Protocols.Mitsubishi` | `UnifiedDeviceSimulator.Protocols.Mitsubishi` | MC Protocol クライアント |
| `UnifiedDeviceSimulator.Protocols.Omron` | `UnifiedDeviceSimulator.Protocols.Omron` | FINS クライアント |
| `UnifiedDeviceSimulator.Protocols.Keyence` | `UnifiedDeviceSimulator.Protocols.Keyence` | SLMP クライアント |
| `UnifiedDeviceSimulator.Protocols.Modbus` | `UnifiedDeviceSimulator.Protocols.Modbus` | Modbus TCP クライアント |

### コード例

```csharp
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;

// シミュレータ起動
var simulator = new MitsubishiMCSimulator();
simulator.SetDeviceValue(new DeviceAddress("D", 0, 1), BitConverter.GetBytes((short)1234));
await simulator.StartAsync(5000);

// クライアント接続
var client = new MitsubishiMCProtocol();
await client.ConnectAsync("127.0.0.1", 5000);

var data = await client.ReadAsync(new DeviceAddress("D", 0, 1));
Console.WriteLine($"D0 = {data.GetValue<short>()}");  // 1234

await client.WriteAsync(new DeviceAddress("D", 1, 1), BitConverter.GetBytes((short)5678));
await client.DisconnectAsync();
```

## REST API

`/api` 配下の JSON API です。エンドポイント一覧は Web ホスト自身が **OpenAPI 文書**として公開するため、
この README には書き写しません（手書きの表は実装と乖離するため廃止しました）。

```bash
curl http://localhost:5080/openapi/v1.json
```

Postman / Insomnia / OpenAPI Generator はこの URL を直接読み込ませられます。
文書の公開を停止するには `--no-openapi` を指定します。詳細は [docs/index.md](./docs/index.md) を参照してください。

## プロジェクト構造

```
.
├── src/
│   ├── UnifiedDeviceSimulator.Core/              # 共通インターフェース / データモデル
│   ├── UnifiedDeviceSimulator.Protocols.Mitsubishi/
│   ├── UnifiedDeviceSimulator.Protocols.Omron/
│   ├── UnifiedDeviceSimulator.Protocols.Modbus/
│   ├── UnifiedDeviceSimulator.Protocols.Keyence/
│   ├── UnifiedDeviceSimulator.Simulators/        # シミュレータ実装
│   ├── UnifiedDeviceSimulator.Hosting/           # ヘッドレス運用基盤（設定 + REST API）
│   ├── UnifiedDeviceSimulator.Web/               # Web GUI ホスト（SPA + API + SignalR）
│   ├── UnifiedDeviceSimulator.OpcUa/             # OPC UA 公開レイヤ（ゲートウェイ + アドレス空間）
│   ├── UnifiedDeviceSimulator.OpcUaServer/       # OPC UA 単体起動ホスト（Docker 用）
│   └── UnifiedDeviceSimulator.Console/           # コンソールアプリ
├── tests/
│   └── UnifiedDeviceSimulator.Tests/             # 単体・統合テスト
├── frontend/                                  # React フロントエンド（Web GUI）
├── examples/                                  # 設定ファイル例
├── docs/                                      # DocFX ドキュメント
├── Dockerfile                                 # Web GUI + OPC UA 公開イメージ（SPA + API + SignalR）
├── docker-compose.yml                         # Web GUI + OPC UA 公開のローカル検証スタック
└── UnifiedDeviceSimulator.sln
```

## テスト

```bash
# 全テスト実行
dotnet test

# カバレッジ付き
dotnet test --collect:"XPlat Code Coverage"
```

## ドキュメント

- [API リファレンス](https://n-arc-studio.github.io/unified-device-simulator/)
- [リリース一覧](https://github.com/n-arc-studio/unified-device-simulator/releases)

## 対応プロトコル

| プロトコル | 対応状況 |
| --- | --- |
| 三菱 MC Protocol（Q / iQ-R / iQ-F / QnA） | ✅ |
| オムロン FINS（CP / CJ / CS） | ✅ |
| Modbus TCP | ✅ |
| キーエンス KV SLMP | ✅ |
| S7comm（Siemens） | ❌ 対応予定なし |
| EtherNet/IP（Rockwell） | ❌ 対応予定なし |

### OPC UA

OPC UA はシミュレータではなく、起動中のシミュレータ全体を公開するノースバウンドレイヤです。
したがって「対応プロトコル」のシミュレータ一覧には含まれず、設定（GUI / `--opcua-*`）で有効化します。

| 機能 | 対応状況 |
| --- | --- |
| OPC UA Server（公開） | ✅ |
| OPC UA Client | ❌（クライアントモードは MC / FINS / SLMP / Modbus のみ） |

## 開発環境

- .NET 10.0 SDK
- Visual Studio 2022 / VS Code
- xUnit テストランナー

## 貢献

プルリクエストや Issue の報告を歓迎します。

1. このリポジトリをフォーク
2. フィーチャーブランチを作成（`git checkout -b feature/AmazingFeature`）
3. 変更をコミット（`git commit -m 'Add some AmazingFeature'`）
4. ブランチにプッシュ（`git push origin feature/AmazingFeature`）
5. プルリクエストを開く

## ライセンス

[MIT](LICENSE) © n-arc-studio
