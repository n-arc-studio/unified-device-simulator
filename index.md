---
title: Unified Device Simulator
description: マルチプロトコル産業デバイスシミュレータ — ダウンロード・配布状況
---

![Unified Device Simulator](images/hero.svg)

[![CI](https://github.com/n-arc-studio/unified-device-simulator/workflows/CI/badge.svg)](https://github.com/n-arc-studio/unified-device-simulator/actions/workflows/ci.yml)
[![codecov](https://codecov.io/gh/n-arc-studio/unified-device-simulator/branch/master/graph/badge.svg)](https://codecov.io/gh/n-arc-studio/unified-device-simulator)
[![NuGet](https://img.shields.io/nuget/v/UnifiedDeviceSimulator.svg)](https://www.nuget.org/packages/UnifiedDeviceSimulator/)
[![GitHub Release](https://img.shields.io/github/v/release/n-arc-studio/unified-device-simulator.svg)](https://github.com/n-arc-studio/unified-device-simulator/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

三菱 MC / オムロン FINS / キーエンス SLMP / Modbus TCP を **1 つのプロセスで同時に起動**し、
Web GUI・REST API・OPC UA から読み書きできる産業デバイスシミュレータ。
実機の代わりに開発・テスト・デモに使えます。

[![GitHub](https://img.shields.io/badge/GitHub-リポジトリ-181717?logo=github&style=for-the-badge)](https://github.com/n-arc-studio/unified-device-simulator)
[![NuGet](https://img.shields.io/badge/NuGet-Package-004880?logo=nuget&style=for-the-badge)](https://www.nuget.org/packages/UnifiedDeviceSimulator/)
[![Docker](https://img.shields.io/badge/Docker-GHCR-2496ED?logo=docker&style=for-the-badge)](https://github.com/n-arc-studio/unified-device-simulator/pkgs/container/unified-device-simulator)
[![Release](https://img.shields.io/badge/Release-ダウンロード-2ea44f?style=for-the-badge)](https://github.com/n-arc-studio/unified-device-simulator/releases/latest)

## スクリーンショット

Web GUI は React + Vite 製の SPA で、REST API と SignalR を **1 ポート**（既定 `5080`）で配信します。
ダッシュボード・クライアント・ログ・HTTP ランナーを 1 つの画面から操作できます。
クリックでフルサイズ（1920×1080）を別タブで開きます。

<div class="uds-shots">

<a href="images/screenshot-dashboard.png" target="_blank" rel="noopener" title="フルサイズで開く (1920×1080)">
  <img src="images/screenshot-dashboard.png" alt="ダッシュボード — 4 プロトコル同時稼働と OPC UA 公開状況" loading="lazy">
  <span>ダッシュボード — 4 プロトコル同時稼働と OPC UA 公開状況</span>
</a>

<a href="images/screenshot-client.png" target="_blank" rel="noopener" title="フルサイズで開く (1920×1080)">
  <img src="images/screenshot-client.png" alt="クライアント — 実機と同じ手順で接続・読み書き" loading="lazy">
  <span>クライアント — 実機と同じ手順で接続・読み書き</span>
</a>

<a href="images/screenshot-monitor.png" target="_blank" rel="noopener" title="フルサイズで開く (1920×1080)">
  <img src="images/screenshot-monitor.png" alt="デバイスモニタ — 値の自動変化とトレンドグラフ" loading="lazy">
  <span>デバイスモニタ — 値の自動変化とトレンドグラフ</span>
</a>

<a href="images/screenshot-logs.png" target="_blank" rel="noopener" title="フルサイズで開く (1920×1080)">
  <img src="images/screenshot-logs.png" alt="ログ — サーバー側リングバッファをライブ検索" loading="lazy">
  <span>ログ — サーバー側リングバッファをライブ検索</span>
</a>

<a href="images/screenshot-http.png" target="_blank" rel="noopener" title="フルサイズで開く (1920×1080)">
  <img src="images/screenshot-http.png" alt="HTTP ランナー — OpenAPI から自動生成した 40 エンドポイントをその場で実行" loading="lazy">
  <span>HTTP ランナー — OpenAPI から自動生成した 40 エンドポイントをその場で実行</span>
</a>

</div>

## できること

| | 機能 | 詳細 |
| :-: | --- | --- |
| 🔌 | **4 プロトコル対応** | 三菱 MC / オムロン FINS / キーエンス KV SLMP / Modbus TCP。TCP・UDP を並行リッスン |
| 🖥️ | **Web GUI** | ダッシュボード・監視・クライアント・ログ・HTTP ランナー・ユーザー管理 |
| ⚙️ | **ヘッドレス運用** | 設定 JSON + REST API。CI・Docker・スクリプトから完全制御 |
| 📈 | **値の自動変化** | sine / increment / random / toggle / sequence。ルールは DB に永続化 |
| 🌐 | **OPC UA 公開** | 起動中の全デバイスを OPC 30000 / PLCopen アドレス空間へ反映 |
| 🔐 | **認証と監査** | ASP.NET Core Identity + ロール / ポリシー + 監査ログ |
| 📦 | **単一パッケージ** | シミュレータと接続クライアントを NuGet 1 パッケージに同梱 |

## アーキテクチャ

![アーキテクチャ](images/architecture.svg)

## 配布状況

> [!NOTE]
> この表は `v*` タグのリリース後に CI が自動で再生成します。手編集しないでください。

[!INCLUDE [Release info](docs/release-info.md)]

## はじめに

| やりたいこと | 方法 |
| --- | --- |
| 手元で Web GUI を動かす | [README のクイックスタート](https://github.com/n-arc-studio/unified-device-simulator#web-gui)（`dotnet run --project src/UnifiedDeviceSimulator.Web` → http://localhost:5080/ ） |
| Windows にインストール | リリースから `.msi` を実行（Web GUI とコンソール版が同梱） |
| Linux / macOS に展開 | リリースから `*-linux-x64.tar.gz` / `*-osx-arm64.tar.gz` を展開して実行（`.NET` 同梱・SDK 不要） |
| コンテナで動かす | `docker run -d -p 5080:5080 -e UDS_ADMIN_PASSWORD='Setup-Password-1' ghcr.io/n-arc-studio/unified-device-simulator:latest` |
| テストコードからシミュレータを起動する | `dotnet add package UnifiedDeviceSimulator` → [ライブラリとして使う](xref:UnifiedDeviceSimulator.Simulators.MitsubishiMCSimulator) |
| REST API の仕様を見る | 起動中のホストが返す `GET /openapi/v1.json`（一次情報） |
| 設定オプション・認証・OPC UA を調べる | [アーキテクチャと設計方針](docs/architecture.md) |

## 対応プロトコル

| プロトコル | 既定ポート | 対応状況 |
| --- | --- | --- |
| 三菱 MC Protocol（Q / iQ-R / iQ-F / QnA） | 5000 | ✅ |
| オムロン FINS（CP / CJ / CS） | 9600 | ✅ |
| キーエンス KV SLMP | 5001 | ✅ |
| Modbus TCP | 502 | ✅ |

OPC UA はシミュレータではなく、起動中のシミュレータ全体を標準アドレス空間
（OPC 30000 / PLCopen 準拠）として公開するノースバウンドレイヤです（既定ポート 4840）。

## ドキュメント

- [アーキテクチャと設計方針](docs/architecture.md) — 構成・役割・判断基準
- [ログレベルの基準](docs/logging.md) — レベル別の使い分けと既定値
- [Windows サービス運用](docs/windows-service.md) — MSI による常駐化（#94）
- [メモリマップの設計](docs/memory-map.md) — アドレス空間の俯瞰ビュー（#138）
- [API ドキュメント](xref:UnifiedDeviceSimulator.Core) — 型・メンバー一覧（DocFX 自動生成）
- [セキュリティポリシー](SECURITY.md) — 脆弱性の報告手順と対応範囲
- [匿名アクセスの棚卸し](docs/anonymous-access-audit.md) — 実測結果と是正方針
- [サードパーティ互換マトリクス](docs/compat-matrix.md) — 実クライアントとの往復結果（#151）
- [GitHub リポジトリ](https://github.com/n-arc-studio/unified-device-simulator) — ソース・Issue・リリースノート

## ライセンス

[MIT](https://github.com/n-arc-studio/unified-device-simulator/blob/master/LICENSE) © n-arc-studio
