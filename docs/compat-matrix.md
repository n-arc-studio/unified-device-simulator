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
| オムロン FINS/TCP | fins¹ | 1.0.5 | ✅² | ✅ | ✅ | **適合 (標準レイアウト、#156)** |
| オムロン FINS/UDP | 生フレーム³ | — | ✅ | — | ✅ | **適合 (標準準拠)** |
| SLMP (Keyence KV) | plc-comm-slmp | 5.2.0 | ✅ | ✅ | ✅ | **適合 (SLMP 3E1/4E1、#157)** |
| OPC UA | node-opcua | 2.159.0 | ✅⁴ | — | — | **適合 (Browse・購読・書込往復、#153/#154)** |

¹ `fins` 1.0.5 の `read()/write()` ハイレベル API は、`FinsResponseFrame` が応答に
  コマンドコードのエコーがあると想定するバグ (データ開始が 2 バイト後ろへずれる) で
  標準応答を解釈できない。そのため TCP 検証はライブラリのトランスポート
  (`TCPFinsConnection.memory_area_read/write`) を使い、返された FINS 応答フレームを
  標準オフセットで検査する**フレームレベル**でおこなう。
² ハンドシェイク → メモリアクセス往復。例外コードは応答フレームの MRC/SRC を検査。
³ `fins` の UDP ハイレベル API は上記¹のバグで不通 (UDP にハンドシェイクはない)。
  UDP は標準 FINS 生フレームで検証している。
⁴ 接続・Browse・ノード数整合・購読通知 (#153)・書込往復 (#154) いずれも動作。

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

### FINS/TCP — 標準レイアウトへ刷新 (#156・旧ハンドシェイク方言は廃止)

かつて UDS の FINS/TCP は、データフレームの配置 (TCP ヘッダ 16 = FINS(4)+領域長(4)+
コマンド(4)+エラー(4)、FINS フレーム @16) は標準準拠だったが、ノードアドレス自動獲得
ハンドシェイクの応答だけ `ClientNode(1)+ServerNode(1)+Reserved(2)+MaxFrame(4)` の
独自形状だった。PyPI `fins` (Omron FINS Driver, Issue 本文の "pyfins" は PyPI 上に
存在しないため本ライブラリで代替) は応答のオフセット 16/20 に 4 バイトのノードアドレスを
想定するため、ハンドシェイク成立後に巨大ノード値を 1 バイトへ詰めようとして
`OverflowError` となり不通だった (#151 で確定)。#156 で応答を
`ClientNode(4, BE)+ServerNode(4, BE)` の標準形状へ刷新した (breaking change、
Release Notes に明記)。

- 応答のノード 4 バイトは big-endian。オムロン公式仕様書は little-endian を示すが、
  実在クライアント (`fins` 1.0.5) は big-endian で解釈するため、実測優先で big-endian にする。
  実機接続で矛盾が出た場合は Issue で再検討。
- TCP/UDP の FINS フレーム (ヘッダ 10 + コマンド) はバイト一致のため、解析・応答生成は
  `ProcessFinsFrame` に一本化し、二重レイアウトを廃止した。
- fins 経由 TCP 往復 (DM/W、32bit 語順 #85) → `test_fins_compat.py` の正式テスト
  (フレームレベル、注¹参照)。ハンドシェイク・データフレームの固定オフセット →
  `test_golden_frames.py`。
- `fins` UDP のハイレベル API はライブラリ側の `FinsResponseFrame` バグ (注¹) で今も不通。
  これは UDS 側では直せないため strict xfail で固定している。

### SLMP — 本家 SLMP (MC プロトコル拡張) へ刷新 (#157・旧「MC 互換モード」は廃止)

かつて Keyence KV シミュレータはサブヘッダ ASCII `"5000"` (応答 `"D000"`)・ヘッダ 11 バイトの
MC 方言で動作し、plc-comm-slmp は接続後に読み取りがタイムアウトした (#151 で確定、#48 の
「SLMP」公開名は名実不一致)。#157 で **本家 SLMP バイナリ通常フレーム**へ刷新した
(breaking change、Release Notes に明記)。

- 正典は 3E1: サブヘッダ `50 00` (要求) / `D0 00` (応答)、ヘッダ 9 バイト・
  要求データ長はオフセット 7・監視タイマ @9・コマンド @11・サブコマンド @13・
  デバイス指定 (番号 3B LE + コード 1B + 点数 2B LE) @15。応答データは
  エンドコード (2) + データ。要求の経路部 (net/sta/io/multi) をエコーする。
- **4E1 (`54 00`/`D4 00`) も受理**し、serial をエコーして同じフレーム形で応答する。
- ビット単位アクセス (サブコマンド `0001`) は SLMP 意味論: デバイス番号は
  **ビット番号** (ワード番号変換なし)、点数はビット数、データは nibble 形式
  (1 バイト 2 点、先頭点=上位ニブル・第2点=下位ニブル、値 0/1 — plc-comm-slmp 実測)。
  書き込みは指定ビットのみ更新 (read-modify-write 廃止)。
- デバイスコードは KV の公開値を維持 (リレー 0x90 / X 0x9C / Y 0x9D / DM 0xA8 /
  TM 0xC2 / CM 0xC5)。plc-comm-slmp 5.2.0 は melsec デバイス表のみ持つため、
  往復テストではスレーブコードを跨いだ対応 (D↔DM、M↔R) で検証する。
- 旧 MC 互換モード (ASCII `"5000"` + 11 バイトヘッダ) は廃止。既知サブヘッダ以外は
  `0xC050` で拒否するゴールデンフレームで回帰防止。
- plc-comm-slmp 往復 (語/ビット/32bit 語順) + 3E1・4E1・ビットアクセス・
  旧方言拒否のゴールデンフレーム → `test_slmp_compat.py` の正式テスト。
- KV 実機適合 (KV Studio 等) は**手動項目**のまま (下記)。KV の MC 互換モード
  (KV Studio 設定) は未サポート — 要求が出たら別チケット (#157 実装案 3)。

### OPC UA — 購読通知 (#153)・書込往復 (#154)、いずれも適合へ

node-opcua 2.159.0 での実測結果:

- **Browse / ノード数整合**: 正常。`Objects/DeviceSet/SimulatorConfiguration/Resources/
  <simId>/GlobalVars` 配下のデバイスノード "<TYPE><addr>" が range と一致。
- **購読通知** (#153・解決): 当初は monitored item の初期値のみ配信され、REST 書き込み
  後の変更が 5s 以内に来なかった。原因は `DeviceNodeManager` が `CustomNodeManager2` の
 既定 (`useSamplingGroups: false`) で構築されており、監視項目が MonitoredNode 起点の
  プッシュ経路に載っていたこと。サンプリング側はアドレス空間のキャッシュ値を見るだ
  けで `OnReadValue` が呼ばれない (ログで実測: 作成時 1 回のみ)。`useSamplingGroups: true`
  で SDK の SamplingGroup がサンプリング周期ごとに Read → `OnReadValue` 経由で正典へ
  引き直すようになり、REST 書き込みが通知されることを compat で正式テスト化。
- **書込往復** (#154・解決): 当初「Good を返すが REST 正典に反映されない」と観測
  されたが、実測の切り分けで原因は二重だった。
  1. **テスト側の罠**: node-opcua 2.x の Variant オプションキーは `dataType`。
     `valueType` は黙って無視され **Null Variant** が届いていた。正しいキーでは
     書き込みは REST 正典へ到達することを確認。
  2. **UDS 側の欠陥**: `OnWriteValue` が `Convert.ToUInt16(value)` を使っており、
     Null Variant が **0 化けて Good** を返していた (Double 等の型違いも丸めて
     通過)。→ 期待型 (`ushort` / `bool`) 以外の書き込みは `BadTypeMismatch` で
     拒否するよう修正。null / 型違い書き込みの拒否も compat で正式テスト化。

## 自動化の境界 (何がテストで、何が手動か)

### 自動化済み (`tests/compat/`)

| 領域 | テスト | 内容 |
| --- | --- | --- |
| Modbus 往復 | `test_modbus_compat.py` | holding 読書・バッチ読込一致・线圈往復・不正 function / 範囲外 |
| Modbus 32bit | 同上 | `word_order` big/little 両方の往復 (#85 回帰防止) |
| MC 往復 (Ethernet 3E) | `test_melsec_compat.py` | pymcprotocol バイナリ/ASCII 往復 + Ethernet 3E・旧方言拒否のゴールデンフレーム |
| FINS | `test_fins_compat.py` | fins 経由 TCP 往復 (フレームレベル、#156) + 標準 FINS/UDP 生フレーム往復・32bit + fins 経由 UDP はライブラリ側バグで strict xfail |
| SLMP 往復 (本家 SLMP) | `test_slmp_compat.py` | plc-comm-slmp 語/ビット/32bit 往復 + 3E1/4E1/ビットアクセス/旧方言拒否のゴールデンフレーム (#157) |
| ゴールデンフレーム | `test_golden_frames.py` | MC/MC-ASCII/FINS ハンドシェイク+FINS/TCP データフレーム/Modbus の固定オフセット・長さ・エラーコード |
| OPC UA | `opcua/compat.test.mjs` | 接続・Browse・ノード数整合・購読通知 (#153)・書込往復 (語/ビット)・不正書き込み拒否 (pass) |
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
