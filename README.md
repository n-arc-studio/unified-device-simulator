# Unified Device Simulator

[![CI](https://github.com/n-arc-studio/unified-device-simulator/workflows/CI/badge.svg)](https://github.com/n-arc-studio/unified-device-simulator/actions/workflows/ci.yml)
[![codecov](https://codecov.io/gh/n-arc-studio/unified-device-simulator/branch/master/graph/badge.svg)](https://codecov.io/gh/n-arc-studio/unified-device-simulator)
[![NuGet](https://img.shields.io/nuget/v/UnifiedDeviceSimulator.svg)](https://www.nuget.org/packages/UnifiedDeviceSimulator/)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

**日本語** / [English](./README.en.md)

マルチプロトコル産業デバイスシミュレータ。三菱 MC / オムロン FINS / キーエンス SLMP / Modbus TCP を
1 つのプロセスで同時に起動し、Web GUI・REST API・OPC UA から読み書きできます。

## 特徴

- **4 プロトコル対応** — 三菱 MC Protocol / オムロン FINS / キーエンス KV SLMP / Modbus TCP
- **同時起動** — 複数シミュレータを TCP・UDP 並行リッスンで同時に稼働
- **Web GUI** — React + Vite 製の SPA（REST API + SignalR を 1 ポートで配信）
- **ヘッドレス運用** — 設定 JSON + REST API で CI / Docker / スクリプトから制御
- **OPC UA 公開** — シミュレータではなく公開レイヤ。起動中の全デバイスを標準アドレス空間へ反映
- **クライアントモード** — 実機や他シミュレータへの接続・読み書き・監視

## クイックスタート

### インストーラ（SDK 不要）

[最新リリース](https://github.com/n-arc-studio/unified-device-simulator/releases/latest) から各 OS 向けの自己完結パッケージをダウンロードできます。.NET ランタイム同梱のため SDK のインストールは不要です。

| OS | ファイル | 展開 / インストール |
| --- | --- | --- |
| Windows x64 | `unified-device-simulator-<tag>-win-x64.msi` | MSI を実行 |
| Linux x64 | `unified-device-simulator-<tag>-linux-x64.tar.gz` | `tar -xzf <file>` → `./app/UnifiedDeviceSimulator.Web` |
| macOS (Apple Silicon) | `unified-device-simulator-<tag>-osx-arm64.tar.gz` | `tar -xzf <file>` → `./app/UnifiedDeviceSimulator.Web` |

```bash
tar -xzf unified-device-simulator-v1.1.0-osx-arm64.tar.gz
./app/UnifiedDeviceSimulator.Web --port 5080
# → http://localhost:5080/
```

> [!NOTE]
> macOS は Apple Silicon のみ提供しています。Intel Mac は `dotnet run` か Docker を利用してください。
> 初回起動時に Gatekeeper の確認が出る場合は `xattr -dr com.apple.quarantine app` で解除できます。

### 前提条件

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Node.js（Web GUI をビルドする場合のみ）

### Web GUI

```bash
git clone https://github.com/n-arc-studio/unified-device-simulator.git
cd unified-device-simulator

cd frontend && npm install && npm run build && cd ..   # SPA を Web ホストへ取り込み
dotnet run --project src/UnifiedDeviceSimulator.Web
# → http://localhost:5080/
```

初回起動時に管理者アカウントを作成します（環境変数 `UDS_ADMIN_USER` / `UDS_ADMIN_PASSWORD`、
または対話コンソールから）。

### コンソール版

```bash
dotnet run --project src/UnifiedDeviceSimulator.Console              # インタラクティブ
dotnet run --project src/UnifiedDeviceSimulator.Console -- mitsubishi --port 5000
dotnet run --project src/UnifiedDeviceSimulator.Console -- omron     # 9600
dotnet run --project src/UnifiedDeviceSimulator.Console -- modbus    # 502
dotnet run --project src/UnifiedDeviceSimulator.Console -- keyence   # 5001
```

### ヘッドレス（設定ファイル + REST API）

```bash
dotnet run --project src/UnifiedDeviceSimulator.Console -- --config examples/simulator.json

curl http://localhost:8080/api/simulators
curl -X PUT http://localhost:8080/api/devices/mitsubishi-0/D/0 \
  -H "Content-Type: application/json" -d '{"word": 1234}'
curl http://localhost:8080/api/devices/mitsubishi-0/D/0
```

### Docker

```bash
Copy-Item .env.example .env      # UDS_ADMIN_PASSWORD を設定
docker compose up --build -d
# Web    http://localhost:5080/
# OPC UA opc.tcp://localhost:4840/unified-device-simulator
```

## ライブラリとして使う

```bash
dotnet add package UnifiedDeviceSimulator
```

シミュレータクラスと全プロトコルの接続クライアントを 1 つのパッケージに同梱しています。

```csharp
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;

var simulator = new MitsubishiMCSimulator();
simulator.SetDeviceValue(new DeviceAddress("D", 0, 1), BitConverter.GetBytes((short)1234));
await simulator.StartAsync(5000);

var client = new MitsubishiMCProtocol();
await client.ConnectAsync("127.0.0.1", 5000);

var data = await client.ReadAsync(new DeviceAddress("D", 0, 1));
Console.WriteLine($"D0 = {data.GetValue<short>()}");  // 1234

await client.DisconnectAsync();
```

パッケージの詳細は [nuget/README.md](./nuget/README.md) を参照してください。

## REST API

エンドポイント一覧は Web ホスト自身が OpenAPI 文書として公開します。

```bash
curl http://localhost:5080/openapi/v1.json
```

## 対応プロトコル

| プロトコル | 対応状況 |
| --- | --- |
| 三菱 MC Protocol（Q / iQ-R / iQ-F / QnA） | ✅ |
| オムロン FINS（CP / CJ / CS） | ✅ |
| キーエンス KV SLMP | ✅ |
| Modbus TCP | ✅ |

OPC UA はシミュレータではなく、起動中のシミュレータ全体を公開するノースバウンドレイヤです
（GUI または `--opcua-*` で有効化）。

## プロジェクト構造

```
.
├── src/                       # Core / Protocols.* / Simulators / Hosting / Web / OpcUa / Console
├── tests/                     # 単体・統合テスト
├── frontend/                  # React フロントエンド（Web GUI）
├── examples/                  # 設定ファイル例
├── docs/                      # DocFX ドキュメント
├── Dockerfile
└── docker-compose.yml
```

## テスト

```bash
dotnet test
dotnet test --collect:"XPlat Code Coverage"
```

## ドキュメント

- [API リファレンス](https://n-arc-studio.github.io/unified-device-simulator/reference/)
- [リリース一覧](https://github.com/n-arc-studio/unified-device-simulator/releases)
- [セキュリティポリシー](SECURITY.md) — 脆弱性の報告手順と対応範囲

## 公開設定と HTTPS

既定の起動はこの端末専用です。意図して外部へ開く場合だけ、次の設定を変えます。

| 起動オプション | 既定 | 外部へ開くとき |
| --- | --- | --- |
| `--bind <addr>` | `localhost` | `0.0.0.0` などにすると同一ネットワークから到達可能。起動時に警告ログが出る |
| `--path-root <dir>` | **起動時のカレントディレクトリ** | スナップショットとシナリオの読み書きをこの配下へ限定する |
| `--allow-any-path` | 指定なし | 制限を撤廃する。任意の場所へファイルが書けるため警告ログが出る |
| `--no-cli-bridge` | 指定なし（CLI ブリッジ有効） | `POST /api/cli` はホスト上でコマンドを実行する。対外公開時は必ず無効化 |

`--bind` をループバック以外にすると、コンソールとログ画面（`GET /api/logs`）の両方に警告が出ます。
`GET /api/health` は認証なしで読めますが、返るのは `status`・`pathRestriction`（`restricted` / `unrestricted`）・`version`（サーバーのバージョン。Web GUI 右上の表記に使う）だけです。
DB の絶対パス・マイグレーション履歴・障害理由は `GET /api/health/detail`（ログイン必須）に移しています。

### HTTPS を終端させる

Cookie の `SecurePolicy` は `SameAsRequest` なので、HTTP 直接運用では認証 Cookie が平文で流れます。
SPA は同一オリジン配信のため antiforgery トークンは不要ですが、LAN へ公開する場合は HTTPS を終端させるリバースプロキシを前に置いてください。

nginx:

```nginx
server {
    listen 443 ssl;
    server_name uds.example.com;

    ssl_certificate     /etc/letsencrypt/live/uds.example.com/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/uds.example.com/privkey.pem;

    location / {
        proxy_pass         http://127.0.0.1:5080;
        proxy_http_version 1.1;
        # SignalR の WebSockets に必須
        proxy_set_header   Upgrade    $http_upgrade;
        proxy_set_header   Connection "upgrade";
        proxy_set_header   Host       $host;
        proxy_set_header   X-Forwarded-For   $proxy_add_x_forwarded_for;
        proxy_set_header   X-Forwarded-Proto $scheme;
    }
}
```

Caddy（証明書は自動取得）:

```caddyfile
uds.example.com {
    reverse_proxy 127.0.0.1:5080
}
```

IIS の場合は URL Rewrite + ARR で同じ設定を `web.config` に書きます。
いずれも、アプリ自体は `--bind localhost` のままにし、プロキシだけが外部ポートを持つ形を推奨します。

### 公開前のチェックリスト

- [ ] `--bind` を変えた理由を説明できる（変えていないなら `localhost`）
- [ ] `--no-cli-bridge` を付けた
- [ ] `--path-root` を意図したディレクトリへ明示的に固定した（`--allow-any-path` は使っていない）
- [ ] HTTPS を終端させ、`http://` はプロキシ経由のみを通す
- [ ] OPC UA を公開する場合、同じネットワーク上の誰でも接続できる状態になっていないか確認した（`docs/anonymous-access-audit.md`）
- [ ] 管理者アカウントに十分な強度のパスワードを設定した（既定のパスワードは無い）
- [ ] `GET /api/health` が `restricted` を返すことを確認した

## セキュリティ

Web GUI・REST API・SignalR は認証済みユーザーのみが利用できる。OPC UA 公開レイヤは REST API とは
別体系だが、既定では **ループバックのみで待ち受け、書き込みと `MessageSecurityMode.None` を閉じた**
読み取り専用の公開になる (#86)。対外公開するには `--opcua-bind`（または `--bind` の追従）で
アドレスを指定し、必要に応じて「設定」画面から書き込みと None を有効化する。
脆弱性の報告手順、サポート対象バージョン、
および仕様として想定している匿名アクセスの範囲は [SECURITY.md](SECURITY.md) を参照すること。

本リポジトリは個人により維持されており、契約に基づく対応時間（SLA）は設定していない。契約に基づく
サポートを必要とする場合は、所属する企業を通じて連絡すること。

## ライセンス

[MIT](LICENSE) © n-arc-studio
