# Unified Device Simulator

## プロジェクト概要
C#で開発されたマルチプロトコル産業デバイスシミュレータ。以下のプロトコルに対応：
- 三菱Q・iQシリーズ（MC Protocol）
- オムロンFINS（FINS Protocol）
- キーエンスKV（SLMP Protocol）
- Modbus TCP
- OPC UA サーバ（OPC 30000 / PLCopen 準拠アドレス空間）

PLC に限らず Modbus 機器なども模擬対象。`PLC` を名前に残すのはベンダ固有の型
（`MitsubishiPLCSeries` など）と OPC 規格名 `PLCopen` のみで、共通抽象は `Device*` 接頭辞。

## 機能
- デバイスの読み取り（Read）/ 書き込み（Write）
- 複数プロトコルの同時起動（TCP / UDP 並行リッスン）
- Web GUI（React SPA + REST API + SignalR）とヘッドレス運用（設定 JSON + REST API）
- シナリオ適用・スナップショット・ログ検索・クライアントモード

## 開発進捗
- [x] プロジェクト要件の確認完了
- [x] プロジェクト構造のセットアップ完了
- [x] 基本クラス設計完了
- [x] プロトコル実装完了（三菱MC、オムロンFINS、キーエンスSLMP、Modbus TCP、OPC UA）
- [x] テスト実装完了
- [x] ドキュメント作成完了

## 技術スタック
- .NET 10.0
- C# 14
- TCP/UDP通信
- 非同期プログラミング

## プロジェクト構造
```
unified-device-simulator/
├── src/
│   ├── UnifiedDeviceSimulator.Core/                 # コアライブラリ（共通インターフェース/データ）
│   ├── UnifiedDeviceSimulator.Protocols.Mitsubishi/ # 三菱 MC Protocol
│   ├── UnifiedDeviceSimulator.Protocols.Omron/      # オムロン FINS Protocol
│   ├── UnifiedDeviceSimulator.Protocols.Keyence/    # キーエンス SLMP Protocol
│   ├── UnifiedDeviceSimulator.Protocols.Modbus/     # Modbus TCP Protocol
│   ├── UnifiedDeviceSimulator.Simulators/           # シミュレータ実装
│   ├── UnifiedDeviceSimulator.Hosting/              # ヘッドレス運用基盤（設定 + REST API）
│   ├── UnifiedDeviceSimulator.OpcUa/                # OPC UA サーバ
│   ├── UnifiedDeviceSimulator.OpcUaServer/          # OPC UA 起動ホスト（Docker 用）
│   ├── UnifiedDeviceSimulator.Web/                  # Web GUI ホスト（SPA + API + SignalR）
│   └── UnifiedDeviceSimulator.Console/              # コンソール版（事実上のサンプル）
├── tests/
│   └── UnifiedDeviceSimulator.Tests/                # xUnit テスト
├── frontend/                                     # React フロントエンド（Web GUI）
├── docs/                                         # DocFX 用ドキュメント
├── .github/                                      # ワークフロー / テンプレート
├── UnifiedDeviceSimulator.sln
├── README.md
├── docfx.json
├── CodeCoverage.runsettings
└── Directory.Build.props
```