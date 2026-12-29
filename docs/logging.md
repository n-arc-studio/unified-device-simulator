# ログレベルの基準

ログ画面（Web GUI・`GET /api/logs`）とコンソールは、同じレベル体系を共有します。
「1 リクエスト／1 接続ごとに `Information` が出る」状態を避け、既定レベルで運用可能な出力にするための基準をここに定めます (#99)。

## レベルの定義

| レベル | 使う場面 | 例 |
| --- | --- | --- |
| `Critical` | プロセスが継続できない | ホストの異常終了 |
| `Error` | **処理が完了しなかった** | 例外、通信失敗、不正アドレス、受け入れループの異常終了 |
| `Warning` | **処理は完了したが異常事態** | PLC からのエラー応答、タイムアウト、再接続、ポート競合で続行、誤設定の検出 |
| `Information` | **ライフサイクルのみ** | ホスト／シミュレータ／OPC UA の起動・停止、設定変更、シナリオ・スナップショットの読み書き、値の自動変化ルールの適用 |
| `Debug` | 1 リクエスト／1 接続／1 読み書き単位の追跡 | TCP クライアントの接続・切断、`SetDeviceValue`、要求の解析結果、キャンセル、複数読み書きの件数 |
| `Trace` | フレーム・バイト列などペイロードレベル | 受信パケットのダンプ、MC 要求バイト列、デバイスごとの読み書きバイト列 |

判断に迷うときの規則は 2 つだけです。

1. **同じログが 1 秒に複数回出うるなら、それは `Information` ではない。**
   接続・切断・読み書き・要求解析はすべて `Debug` 以下へ置きます。
2. **キャンセルは異常ではありません。** `Error` でも `Information` でもなく `Debug` です。
   タイムアウト（`RequestTimeout` による打ち切り）は異常事態なので `Warning` の対象ですが、
   呼び出し側の `CancellationToken` による取り消しは通常運用の一部です。

## 既定レベル

| ホスト | 既定 | 指定方法 |
| --- | --- | --- |
| Web | `Information` | `--log-level <lvl>` |
| ヘッドレス | `Information` | `simulator.json` の `logging.level` |
| コンソール | `Information` | 固定 |

3 つとも既定は `Information` です。以前はヘッドレスの `SimulatorApiHost.StartAsync` だけ既定が
`Warning` で、同じ `logging.level` を読むくせに呼び出し方によって沈黙していました (#99)。

`None` を指定するとログ出力そのものを停止できます（ヘッドレスのみ）。

## ASP.NET Core のリクエストログ

`Microsoft.AspNetCore` のカテゴリは、既定レベルが `Information` 以上のとき `Warning` へ引き上げられます。
「`INFO: HTTP GET /api/devices 200`」が 1 リクエストごとに並び、シミュレータ自身の重要情報を埋めるためです。
`--log-level Debug` を明示したときは戻ります（意図的に詳細を見ている状態なので）。

## 出力先

| 出力先 | 内容 |
| --- | --- |
| コンソール | `AddSimpleConsole`。Web は 1 行 + `HH:mm:ss` 形式 |
| メモリ内リングバッファ | `InMemoryLogSink`。`GET /api/logs` と SignalR が読む。保持上限は UI 設定の `logBufferLimit` |

リングバッファはホストと同じ最低レベルでフィルタされるため、`Debug` を見たければ
`--log-level Debug` で起動し直します。GUI のログ画面にレベル絞り込みがあり、
`GET /api/logs?level=Debug` でも取得できます。

## 追加・変更するときの確認

- 出力頻度を見積もる（接続ごと・書き込みごとに該当するなら `Debug` 以下）
- ペイロード（バイト列）を文字列化しているなら `Trace`
- 例外を伴うなら `Error`、例外なしで異常なら `Warning`、それ以外で常時出す価値があるか考える
- リスナーの停止は正常終了。`TcpListener.Stop()` / `UdpClient.Close()` は .NET 10 では
  `ObjectDisposedException` ではなく `SocketException`（`Interrupted` / `OperationAborted`）として届くため、
  前者だけを捕まえると正常な停止が `Error` になる (#99)
- `LoggerMessage` ジェネレータは未使用です。既存コードに合わせる限りは `_logger.LogXxx` で構いません
