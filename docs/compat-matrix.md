# サードパーティ互換マトリクス (#151)

UDS が話すプロトコルを、実在のサードパーティクライアントで検証した結果のマトリクス。
実施ログはリリース Issue / Release Notes に書き、このファイルは**設計と既知の不適合の記録**だけを保つ。

- 実行: `bash tests/compat/run.sh` (compose up → テスト → `down -v` を一コマンドで完結)
- CI: `.github/workflows/compat.yml`。**`workflow_dispatch` のみ**（手動ゲート）。
  失敗時はアーティファクトを保存するだけで、他ジョブの合否に影響しない。
- クライアント側バージョンは `tests/compat/requirements.lock` と
  `tests/compat/opcua/package.json` で固定（CI と同一バージョンを保証）。
- 不適合は pytest の **strict xfail**（直れば XPASS として失敗し、通知する）。
  node-opcua 側は同 semantics の `xfails()` ヘルパー。

## プロトコル互換マトリクス

| プロトコル | クライアント | 版 | 往復 | 例外コード | 32bit 語順 | 判定 |
| --- | --- | --- | --- | --- | --- | --- |
| Modbus/TCP | pymodbus | 3.17.0 | ✅ | ✅ | ✅ | **適合** |
| MELSEC MC/TCP | pymcprotocol | 0.3.0 | ✅ | ✅ | ✅ | **適合 (Ethernet 3E、#155)** |
| オムロン FINS/TCP | fins | 1.0.5 | ❌ | — | — | **不適合 (レイアウト)** |
| オムロン FINS/UDP | 生フレーム¹ | — | ✅ | — | ✅ | **適合 (標準準拠)** |
| SLMP (Keyence KV) | plc-comm-slmp | 5.2.0 | ❌ | — | — | **不適合 (ダイアレクト)** |
| OPC UA | node-opcua | 2.159.0 | 部分² | — | — | **Browse 適合 / 購読・書込に欠陥** |

¹ `fins` ライブラリは UDP ハンドシェイク応答のノードアドレス解釈 (4 バイト化) で
  `OverflowError` になるため、UDP は標準 FINS 生フレームで検証している。
² 接続・Browse・ノード数整合は動作。購読通知と書込往復は下記参照。

## 既知の不適合 (UDS 側の事情で直せない / 直さない)

### MC/TCP — Ethernet 3E 準拠へ刷新 (#155・旧「シリアル 3E 方言」は廃止)

かつて UDS の MC/TCP はサブヘッダ ASCII `"5000"` (応答 `"D000"`)・ヘッダ 11 バイトの
独自方言を話しており、標準クライアントと不通だった (#151 で確定)。#155 で
**Ethernet 3E 標準準拠**へ刷新した (breaking change、Release Notes に明記)。

- バイナリ正典: サブヘッダ `D0 00` (要求) / `D0 01` (応答)、ヘッダ 9 バイト、
  データ長はオフセット 7、コマンドはオフセット 9。応答は要求ヘッダをエコーバック。
- pymcprotocol 0.3.0 が実際に送る**シリアル 3E バイナリ形** (サブヘッダ `50 00`・
  timer@9・cmd@11・headNo@15・code@18・count@19) も受理する。応答は常に正典形で
  返す (pymcprotocol は応答サブヘッダを検査しない)。
- ASCII: `D000`/`D001` の Ethernet 3E ASCII を正典とし、pymcprotocol のシリアル 3E
  ASCII (`5000` + timer + 英字デバイスコード "D*"・10 進番号) も受理する。
- 旧方言そのもの (ASCII "5000" + 11 バイトヘッダ) は廃止。既知サブヘッダ以外は
  `0xC050` で拒否するゴールデンフレームで回帰防止。
- pymcprotocol 往復 (word/bit/32bit 語順/ASCII) → `test_melsec_compat.py` の正式テスト。
- MC の実機適合 (MELSOFT 等) は**手動項目**のまま (下記)。

### FINS/TCP — コマンドが TCP フレームオフセット 26 の独自レイアウト

UDS の FINS/TCP は要求フレーム全体で command を `request[26]/[27]`、area を `[28]`、
アドレスを `[29..30]` に読む (TCP ヘッダ 16 + 10)。**標準 FINS/TCP は 8+10 バイト
ヘッダでコマンドはオフセット 18** であり、`fins` ライブラリ (PyPI の Omron FINS
Driver, Issue 本文の "pyfins" は PyPI 上に存在しないため本ライブラリで代替) とは
フレームが一致しない。UDP 側は標準レイアウト (10 バイト FINS ヘッダ) で適合。

- fins クライアント経由の TCP/UDP 往復 → strict xfail
- 標準 FINS/UDP 往復・32bit 語順・未設定=0 → ゴールデンフレーム化済み
- FINS/TCP を標準準拠へ直すかは**設計判断として未決** (実機 FINS/TCP との接続
  実績があれば Issue 化して検討)

### SLMP — KV は MC 互換モード (サブヘッダ 5000/D000)

Keyence KV シミュレータは本家 SLMP (サブヘッダ `02 00`、語順・アドレス形式が MC と
異なる) ではなく、Mitsubishi と同型のサブヘッダ `5000`/`D000` の MC 方言で動作する。
plc-comm-slmp は接続後に読み取りがタイムアウトする。

- plc-comm-slmp 往復 → `test_slmp_compat.py` strict xfail
- UDS 実装 (DM=0xA8) の wire 仕様 → `test_keyence_dm_read_golden_frame` で固定

### OPC UA — 購読通知と書込往復が機能しない (実測)

node-opcua 2.159.0 での実測結果:

- **Browse / ノード数整合**: 正常。`Objects/DeviceSet/SimulatorConfiguration/Resources/
  <simId>/GlobalVars` 配下のデバイスノード "<TYPE><addr>" が range と一致。
- **購読通知**: monitored item の**初期値は配信されるが、REST 書き込み後の変更が
  5s 以内に来ない**。`session.readVariableValue` では新値が見えるため、値の正典
  同期自体は生きており、MonitoredItem の再サンプリングが `DeviceNodeManager` の
  `OnReadValue` を呼んでいない (呼んでも差分検知していない) 可能性が高い。
- **書込往復**: `session.write` は Good を返すが、REST 正典 (`GET /api/devices/...`)
  に反映されない。`writeAccess: true` 設定時のみ発生 (書き込み拒否は正しく
  `BadNotWritable`)。

→ 両方とも `tests/compat/opcua/compat.test.mjs` で strict xfail。**修正は UDS 側
の作業**であり、直れば XPASS として失敗して合図する。購読・書込の実機連携
(UaExpert から見た変化通知) を要求する声が上がったら Issue を切る。

## 自動化の境界 (何がテストで、何が手動か)

### 自動化済み (`tests/compat/`)

| 領域 | テスト | 内容 |
| --- | --- | --- |
| Modbus 往復 | `test_modbus_compat.py` | holding 読書・バッチ読込一致・线圈往復・不正 function / 範囲外 |
| Modbus 32bit | 同上 | `word_order` big/little 両方の往復 (#85 回帰防止) |
| MC 往復 (Ethernet 3E) | `test_melsec_compat.py` | pymcprotocol バイナリ/ASCII 往復 + Ethernet 3E・旧方言拒否のゴールデンフレーム |
| FINS | `test_fins_compat.py` | fins 経由 strict xfail + 標準 FINS/UDP 生フレーム往復・32bit |
| SLMP 不適合固定 | `test_slmp_compat.py` | plc-comm-slmp strict xfail + KV (DM=0xA8) ゴールデンフレーム |
| ゴールデンフレーム | `test_golden_frames.py` | MC/MC-ASCII/FINS ハンドシェイク/Modbus の固定オフセット・長さ・エラーコード |
| OPC UA | `opcua/compat.test.mjs` | 接続・Browse・ノード数整合 (pass) / 購読通知・書込往復 (strict xfail) |
| スタック | `conftest.py` + `run.sh` | 固定ポート compose → ヘルスチェック → テスト → `down -v` |

### 手動項目のまま (自動化しない / できない)

- **実機接続**: 実 PLC (Mitsubishi / Omron / Keyence) との接続・MELSOFT / CX-Server /
  KV Studio からの監視は物理機材が必要なため手動。
- **UaExpert GUI 操作**: 証明書初回信頼ダイアログ、セキュリティポリシー (None 以外)
  の実接続、サブスクリプションの GUI 表示確認。
- **Wireshark 目視**: ゴールデンフレームテストが仕様アサートを持つため、パケット
  目視はトラブルシュート専用 (定期実施しない)。
- **QModMaster / ModScan 等の GUI クライアント**: pymodbus が同一プロトコルを
  話すため回帰はテスト側で担保し、GUI 確認はリリース時のみ。

## 運用ルール

- compat は**既存の `test` ジョブ (ci.yml) に混ぜない**。失敗してもマージを止めない。
- ゲート化したい場合は偽陽性率を最低 10 回分の dispatch で実測してから、別チケットで判断する。
- strict xfail を**緩い xfail にしない**。直ったら XPASS で失敗させ、必ず xfail 解除の
  コミットを残す。
- クライアントのバージョンアップは `requirements.lock` / `package.json` の更新として
  明示的に行い、その PR でマトリクス表の版を書き換える。
