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
- **434 テスト** - 単体テスト + REST API / クライアント↔シミュレータ往復 / OPC UA 公開の統合テスト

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
その他のオプション（`--port` / `--bind` / `--config` / `--settings` / `--log-level` / `--no-cli-bridge` / `--path-root` / `--allow-any-path`）と REST API 一覧は [docs/index.md](./docs/index.md) を参照してください。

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
`periodMs` / `format` / `wrap` / `enabled` / `id`。`id` を省略すると `{TYPE}{ADDRESS}` になり、
同じ ID のルールは置き換わります。シナリオの `dynamics` を適用した後に
`simulator.json` の `dynamics` が重ねて適用されるため、同一 ID では `simulator.json` 側が優先されます。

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

### Docker

Web GUI（フロントエンド）と OPC UA 公開を同一コンテナで起動します。
OPC UA はシミュレータではなく公開レイヤなので、GUI や REST API で起動したシミュレータの値がそのまま `opc.tcp://localhost:4840` に見えます。

```bash
docker compose up --build -d
```

| 公開 | アドレス | 内容 |
| --- | --- | --- |
| Web | http://localhost:5080/ | React SPA + REST API（`/api`）+ SignalR（`/hubs/live`） |
| OPC UA | `opc.tcp://localhost:4840/unified-device-simulator` | 起動中シミュレータ全体の公開（OPC 30000 アドレス空間） |

```bash
docker compose ps          # ヘルスチェック状態を確認
docker compose logs -f web # ログ
docker compose down        # 停止（ボリュームは残る）
docker compose down -v     # 停止 + UI 設定・証明書も削除
```

イメージは個別にもビルドできます。

```bash
# Web GUI + OPC UA 公開（SPA を多段ビルドで wwwroot に同梱）
docker build -f Dockerfile.web -t unified-device-simulator/web .
docker run -p 5080:5080 -p 4840:4840 unified-device-simulator/web

# OPC UA 単体（シミュレータを内蔵した専用イメージ）
docker build -t unified-device-simulator/opcua .
docker run -p 4840:4840 unified-device-simulator/opcua
```

設定方法の違い:

| イメージ | 設定方法 |
| --- | --- |
| `Dockerfile.web` | GUI の「OPC UA 公開」設定、または `--opcua-port` / `--no-opcua` / `--opcua-pki-root` |
| `Dockerfile`（単体） | 環境変数 `OPCUA_PORT` / `OPCUA_PKI_ROOT` / `OPCUA_RANGE` |

Web ホストはイメージ内で `--bind 0.0.0.0 --port 5080` 固定のため、公開ポートは `-p` か compose で制御します。

> **証明書の注意**: OPC UA の自己署名証明書には生成時のホスト名が SAN として焼き込まれます。
> 証明書ストア（`--opcua-pki-root` / `OPCUA_PKI_ROOT`）をボリュームで永続化する場合は、compose のように `hostname` を固定してください。
> ホスト名が変わるとクライアントが証明書を不正と判定して接続に失敗します。
> 証明書はコンテナ間ではなく **ホスト側から `localhost:4840`** で接続する前提の構成です。

## ライブラリとして使う

### NuGet

```bash
dotnet add package UnifiedDeviceSimulator.Core
dotnet add package UnifiedDeviceSimulator.Protocols.Mitsubishi
dotnet add package UnifiedDeviceSimulator.Protocols.Omron
dotnet add package UnifiedDeviceSimulator.Simulators
```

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

| メソッド | パス | 説明 |
| --- | --- | --- |
| GET | `/api/simulators` | 起動中のシミュレータ一覧 |
| POST | `/api/simulators` | シミュレータ起動 |
| DELETE | `/api/simulators/{id}` | シミュレータ停止 |
| GET | `/api/devices/{id}/{type}/{address}` | デバイス値読み取り |
| PUT | `/api/devices/{id}/{type}/{address}` | デバイス値設定 |
| GET | `/api/scenarios` | 適用中シナリオ一覧 |
| POST | `/api/scenarios` | シナリオ読込・適用 |
| GET | `/api/dynamics?simulatorId=<id>` | 値の自動変化ルール一覧（ID 指定時は 1 件） |
| PUT | `/api/dynamics/{simulatorId}` | ルールの置換（配列をそのまま POST） |
| PATCH | `/api/dynamics/{simulatorId}/{ruleId}` | ルールの有効 / 無効切替（`{"enabled": true}`） |
| DELETE | `/api/dynamics/{simulatorId}/{ruleId}` | ルール 1 件を解除 |
| DELETE | `/api/dynamics/{simulatorId}` | ルールを全解除 |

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
├── Dockerfile                                 # OPC UA 単体イメージ（シミュレータ内蔵）
├── Dockerfile.web                             # Web GUI + OPC UA 公開イメージ（SPA + API）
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
