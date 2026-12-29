# 匿名アクセスの棚卸し: CLI ブリッジ / `--bind` / OPC UA / SignalR

Issue #73 の成果物。Web ホストが公開している 4 経路（REST / SignalR / OPC UA / CLI ブリッジ）の
匿名アクセスと危険オプションを棚卸しし、既定値の是正方針を提案する。
**本書は調査と是正提案まで**であり、実装は行っていない。

- 対象コミット: `4e122f0`（`master`）
- 対象: `UnifiedDeviceSimulator.Web` / `UnifiedDeviceSimulator.Hosting` / `UnifiedDeviceSimulator.OpcUa`
- 前提: 認証基盤（#72）と SQLite 集約（#70）は既に導入済み

---

## 1. 結論サマリ

| # | 経路・オプション | 現状 | 影響 | 推奨 | 要決定 |
| --- | --- | --- | --- | --- | --- |
| 1 | **OPC UA 公開** | **全インターフェースにバインド**（`0.0.0.0:4840`）。`MessageSecurityMode.None` + 匿名 ID を既定で提供。`Enabled = true` | **未認証の LAN クライアントが全デバイス値を閲覧・書き換え可能**。#72 のロールモデルを完全に迂回する | バインドを `--bind` に追従（既定 loopback）。`None` をオプトイン化 | **はい**（D3） |
| 2 | **CLI ブリッジ** `POST /api/cli` | 既定**有効**。ただし `admin` ロール必須、コマンドは 4 種の許可リスト、プロセス起動なし | 限定される。`admin` のパスワードが弱い／漏れた場合にホスト内部への発接続（SSRF）に使える | 既定は維持しつつ、非 loopback バインド時に起動ログで明示警告 | いいえ（推奨で確定可） |
| 3 | **`--bind`** | 既定 `localhost`。非 loopback 指定時の**警告なし**。CORS は `localhost:5173` のみ | 誤設定に気づけない。ただし CORS は許可リスト制なので CORS 起因の漏えいは無い | 非 loopback 時に `LogWarning` を出力（必須化） | **はい**（D2）。**対応済み (#87)** |
| 4 | **SignalR `/hubs/live`** | `RequireAuthorization(View)` 済み（#72） | なし（Issue 本文の懸念は解消済み） | 現状維持 | いいえ |
| 5 | **`--allow-any-path`** | 指定するとスナップショット / シナリオの書き込み先が**無制限** | 認証済み `operator` 以上が任意パスへファイルを書ける | 既定は有効のまま。指定時に警告 + `/api/health` に露出 | いいえ。**対応済み (#87)** |
| 6 | **`GET /api/health`（匿名）** | `AllowAnonymous`。DB の**絶対パス**とマイグレーション名を返す | 情報漏えい（低）。Docker healthcheck が依存 | 匿名は `status` のみに絞る。詳細は `View` 以上 | はい（軽微）。**対応済み (#87)** |
| 7 | **`GET /openapi/v1.json`（匿名）** | 既定で公開。全エンドポイントとスキーマが読める | 攻撃面の下調べを容易にする（低）。意図的な仕様 | 現状維持（`--no-openapi` で停止可） | いいえ |
| 8 | **Cookie セッション** | `HttpOnly` / `SameSite=Lax` / `SecurePolicy=SameAsRequest` / 8h 滑走。ログイン失敗ロックアウト有効 | HTTP で運用すると Cookie が平文で流れる | HTTPS リバースプロキシの案内を文書化 | いいえ。**対応済み (#87)** |

**最重要は 1（OPC UA）のみ。** 認証を全経路に適用した #72 の後も、OPC UA だけが
「認証なしでデバイス値を書ける裏口」として全インターフェースに開いている。
Issue 本文が挙げた 5 項目のうち、2〜5 は #72 の実装でリスクが大幅に低下しており、
残る実質的な穴は OPC UA と、設定の誤りに気づけない点（3）である。

---

## 2. 調査方法

コード読解に加え、実際に Web ホストを起動して計測した。

```powershell
$env:UDS_ADMIN_PASSWORD='...'; dotnet run --project src/UnifiedDeviceSimulator.Web -- `
  --port 5201 --db "$env:TEMP\uds73.db" --opcua-port 4851
```

### 2.1 匿名 GET の実測（認証 Cookie なし）

| パス | 結果 |
| --- | --- |
| `/api/health` | **200** |
| `/openapi/v1.json` | **200** |
| `/api/devices/mitsubishi-0/D/100` | 401 |
| `/api/simulators` | 401 |
| `/api/logs?take=1` | 401 |
| `/api/opcua` | 401 |
| `/api/cli/commands` | 401 |
| `/api/profiles` | 401 |
| `/api/catalog/protocols` | 401 |
| `/api/settings` | 401 |
| `POST /hubs/live/negotiate?negotiateVersion=1` | 401 |

`/api` グループ全体に `SimulatorPolicies.View` が掛かっている
（[SimulatorApiEndpoints.cs](../src/UnifiedDeviceSimulator.Hosting/SimulatorApiEndpoints.cs) のグループ登録）。
Issue 本文が懸念した「デバイス値の匿名読み取り」は発生していない。
SignalR もハンドシェイク（negotiate）が 401 を返し、匿名購読は確立しない。

### 2.2 リッスンアドレスの実測（`Get-NetTCPConnection -State Listen`）

```
LocalAddress  LocalPort
-----------   ---------
::1             5201      ← Web（--bind localhost）
127.0.0.1       5201
::              4851      ← OPC UA
0.0.0.0         4851
```

**Web は loopback のみ、OPC UA は全インターフェース。** `--bind localhost` を指定しても OPC UA は守られない。

---

## 3. 詳細

### 3.1 OPC UA 公開 — **High / 要対応**

#### 現状

| 項目 | 値 | 出典 |
| --- | --- | --- |
| 既定で有効 | `Enabled = true`、`Port = 4840` | `OpcUaSettings.cs` |
| バインド | `BaseAddresses = ["opc.tcp://localhost:4840/…"]` だが実測で `0.0.0.0` | `OpcUaServerHost.BuildConfiguration()` |
| セキュリティポリシー | `None` と `Basic256Sha256 (SignAndEncrypt)` を**両方**広告 | 同上 |
| ユーザートークン | 未設定 → SDK 既定で**匿名**が通る | `OpcUaSimulatorServer` は `StandardServer` のみ |
| 証明書検証 | `AutoAcceptUntrustedCertificates = true` | `OpcUaServerHost.cs` |
| ノードの書き込み権 | `AccessLevel = UserAccessLevel = CurrentReadOrWrite` | `DeviceNodeManager.cs` |
| 書き込み先 | `OnWriteValue` → `simulator.SetDeviceValue(...)` | 同上 |

匿名 + `None` のセッションが実際に張れることは、統合テスト
`OpcUaRoundTripTests.ConnectAsync` が
`new UserIdentity(new AnonymousIdentityToken())` で接続していることでも確認できる。

#### 影響

`dotnet run --project src/UnifiedDeviceSimulator.Web` を LAN ケーブルを差した端末で実行するだけで、
そのネットワーク上の**誰でも**次のことができる。

- 全シミュレータの全デバイス値を閲覧する（`D0..D99` / `M0..M99` 等、`Range` 分）
- **デバイス値を書き換える**（`operator` ロール相当の権限が未認証で得られる）
- シミュレータを起動中のホストとして、OPC UA クライアントから見える

`--bind localhost`（既定）でも防げない。REST 側が完璧に認証で守られていても、
OPC UA 経由で同じメモリに書き込めるため、**#72 のロールモデルは形骸化する**。
産業ネットワーク上のテスト環境を想定すると、これは「テストデータが誰かに壊される」以上の、
実機に接続した瞬間に同型の穴が実機側へ開く設計である。

`AutoAcceptUntrustedCertificates = true` は、`Basic256Sha256` を選んでも
中間者を検出できないことを意味する。暗号化はされるが認証はされない。

#### 推奨

1. **バインドを `--bind` に追従させる**（最優先・低コスト）
   `OpcUaServerHost` にバインドホストを渡す。既定は `localhost` のまま。
   `--bind 0.0.0.0` を明示した時だけ全インターフェースで待ち受け、
   エンドポイント URL のホスト名も実際のバインドに合わせる
   （現状 `localhost` 固定のため、対外公開時にクライアントが接続先を推定できない）。
2. **`MessageSecurityMode.None` をオプトインにする**
   既定は `Basic256Sha256` のみ。`--opcua-allow-insecure` のような明示フラグで `None` を追加。
   テストとローカル開発ではフラグを付ける運用に分ける。
3. **`AutoAcceptUntrustedCertificates` は対外公開時に `false`**
   `--bind` が非 loopback の場合、自動承認なら起動時に警告を出す。
4. **書き込みを閉じる選択肢を用意する**
   `OpcUaSettings` に `WriteAccess`（既定 `false`）を追加し、読み取り専用公開を既定にする。
   ノースバウンドの「公開レイヤ」という位置づけ（README の記述）とは、
   書き込みが既定で開いていることが一致していない。

**決定が必要か: はい。** 上記 1 はバグ修正の性質が強く、方針決定なしに実施してよい。
2 と 4 は「テスト用途の利便性」と「安全性」のトレードオフなので、どちらを既定にするか決める必要がある。

---

### 3.2 CLI ブリッジ `POST /api/cli` — **Low（Issue 本文の懸念は過大）**

#### 現状

Issue 本文は「任意コマンド実行ブリッジ」「認証以前にリモートから任意コード実行が可能」とするが、
実装は異なる。

- コマンドは `AllowedCommands = ["read", "write", "list-devices", "status"]` の**許可リスト**
  （[CliApiEndpoints.cs](../src/UnifiedDeviceSimulator.Hosting/CliApiEndpoints.cs)）。リスト外は `400`
- **プロセスは起動しない**。`CliClient.RunAsync` をインプロセスで呼ぶ
- `group.RequireAuthorization(SimulatorPolicies.Cli)` により **`admin` ロール専用**（#72）
- 実行内容は引数付きで `AuditLogs` に記録される
- `--no-cli-bridge` で無効化可（既定は有効）

#### 影響

未認証での実行は不可能。残るリスクは次の 2 つに縮む。

- `admin` のパスワードが弱い、または漏えいした場合、**ホストマシンから任意の
  `host:port` への発接続**ができる（`read` / `write` は `--host` / `--port` を受け付ける）。
  社内ネットワークのポートスキャンに悪用され得る（SSRF 相当）
- `admin` に PLC 書き込み権限がある以上、`write` によるデバイス操作は権限内の動作

#### 推奨

Issue が問う「既定無効（オプトイン）にするか、非 localhost バインド時に自動無効化するか」には、
**どちらも採らない**ことを推奨する。

- GUI の CLI タブはこのブリッジに依存しており、既定無効にすると既定の体験が壊れる
- 自動無効化は「動かない」原因が分かりにくく、`--no-cli-bridge` の明示指定より悪手
- 実リスクは `admin` 認証の強度に帰着するため、ブリッジ側の开关では解決しない

代わりに:

1. **非 loopback バインド時に CLI ブリッジが有効である旨を起動ログに出す**（現状も `CLI API: 有効` とは出るが、
   公開範囲の警告と紐付けない）。`--bind` 警告（3.3）に含める
2. `--host` / `--port` の宛先を `--path-root` に相当する**送信先許可リスト**で絞るオプションを検討する
   （優先度低。`admin` 限定であり、必要になるのは多租户運用時）

**決定が必要か: いいえ。** 上記 1 を `--bind` 警告に含めることで十分と判断する。

---

### 3.3 `--bind` と CORS — **Medium（運用面の欠落）**

#### 現状

- `--bind` 既定は `localhost`。`WebHostOptions` に検証・警告は**無い**
- CORS は `http://localhost:5173` と `http://127.0.0.1:5173` のみ、`AllowCredentials()` 付き
  （[Program.cs](../src/UnifiedDeviceSimulator.Web/Program.cs)）。**ワイルドカードではない**
- `--bind 0.0.0.0` 時に出力される警告は**存在しない**（grep で確認）
- `docker-compose.yml` は `4840:4840` / `5080:5080` を公開する（ホスト側は全インターフェース）

#### 影響

CORS は許可リスト制なので、`--bind 0.0.0.0` でも CORS 起因の漏えいは発生しない
（`SameSite=Lax` と合わせて CSRF も抑止されている）。
問題は「**外部公開したことを誰も教えてくれない**」ことと、README の注意が
Docker の `-p` の話に留まっており、`dotnet run` で直接起動する場合の記述が無いこと。

OPC UA（3.1）が `--bind` を無視して全公開しているため、
「`--bind localhost` にしたから安全」という直感が裏切られるのが特に危険。

#### 推奨

1. **`--bind` が loopback 以外の場合、起動時に `LogWarning` を必須化する**

   ```
   警告: --bind 0.0.0.0 で起動しました。REST API と SignalR は認証で保護されますが、
   OPC UA 公開は同じネットワークの誰でも接続できます。LAN 外へ公開する場合は
   docs/anonymous-access-audit.md の手順を確認してください。
   ```

   出力先はコンソールとログシンクの両方（GUI のログ画面にも残す）。
2. **README の「セキュリティ」節に `dotnet run` 直接起動時の公開手順を追記する**
   （Windows ファイアウォール、`--bind` と OPC UA の関係、HTTPS リバースプロキシ）
3. **`docker-compose.yml` の `4840:4840` を `127.0.0.1:4840:4840` に変更するか検討する**
   （README の既存の注意書きと実ファイルが食い違っている。OPC UA を LAN 公開したい需要があるので、
   コメントで「LAN 公開時はこの行を変える」と明記するだけでもよい）

**決定が必要か: はい（警告の必須化）。** 出力コストはほぼゼロで、誤公開の主な原因を塞げる。

> **対応状況 (#87):** 実施済み。`--bind` が非 loopback のとき `LogWarning` を出力する
> （実際のバインドアドレス、CLI ブリッジの状態、`--allow-any-path` の有無を含む）。
> 判定は `UnifiedDeviceSimulator.Hosting/LoopbackBind.cs` に集約し、コンソールとログシンクの両方に流す。
> README / README.en.md に「公開設定と HTTPS」節を追加し、`docker-compose.yml` の `4840` は
> `127.0.0.1:4840:4840` へ変更（LAN 公開手順はコメントに明記）。

---

### 3.4 SignalR `/hubs/live` — **解消済み**

Issue 本文は「`LiveHub` は匿名購読。ログと全デバイス値が漏れる」だが、#72 で対応済み。

```csharp
app.MapHub<LiveHub>("/hubs/live").RequireAuthorization(SimulatorPolicies.View);
```

`UseAuthentication` → `UseAuthorization` の後にマッピングされており、
WebSocket ハンドシェイクの Cookie も `SameSite=Lax` で守られる。
実測でも `/hubs/live` への未認証接続は確立しない（`View` ロールが必要）。

**推奨:** 現状維持。読み取り専用トークンの先行導入は不要（`viewer` ロールが既にその役割を持つ）。
**決定が必要か: いいえ。**

---

### 3.5 `--allow-any-path` — **Medium**

#### 現状

`WebHostOptions.AllowedPathRoot` は既定で起動時のカレントディレクトリ。
`--allow-any-path` はこれを **`null`** にする。
`SimulatorApiEndpoints` の解決関数は `pathRoot is null` のとき**検証を一切行わず**パスを素通しする。

#### 影響

認証を通過した `operator` 以上が、**ホストマシンの任意パスへファイルを書き込める**
（スナップショット保存・シナリオ読み込み）。`admin` であれば
`~/.unified-device-simulator/device-simulator.db` への overwrite も可能。
「認証済み = 信頼済み」の範囲を超えている。

#### 推奨

1. `--allow-any-path` 指定時に**起動ログへ警告**を出す（`--bind` と同様に）
2. `/api/health` の応答に `pathRestriction: "unrestricted"` を含め、誤設定を外部から検出できるようにする
3. `--path-root` の既定が「起動時のカレントディレクトリ」であることも、
   `cd` した場所次第で意図しない範囲（リポジトリ全体など）になり得る。README に明記する

**決定が必要か: いいえ。** 警告と可視化で足りる。既定を変える必要はない。

> **対応状況 (#87):** 実施済み。`--allow-any-path` 指定時は起動時に警告を出す。
> `/api/health` は `pathRestriction: "restricted" | "unrestricted"` を返す。
> 絶対パスそのものは匿名に出さない（漏えいそのものを消すため、判定結果のみを公開する形にした）。

---

### 3.6 匿名で到達できるエンドポイント — **Low**

#### `GET /api/health`（`AllowAnonymous`）

実測レスポンス:

```json
{"status":"healthy","database":{"path":"C:\\Users\\...\\uds73.db","connected":true,
 "provider":"sqlite","migrated":true,
 "appliedMigrations":["20261228054244_InitialCreate","20261228080830_AddAuditLog","20261228112323_AddDynamicRules"],
 "pendingMigrations":[],"settingsImportedFromJson":false},"error":null}
```

DB の**絶対パス**、適用済みマイグレーション名（＝開発履歴と実装時期）、
DB エラー発生時の例外メッセージが匿名で読める。Docker の healthcheck がこのエンドポイントに依存している
（`docker-compose.yml`）ため、認証を掛ける単純な修正はできない。

**推奨:** 匿名には `{ "status": "healthy" | "degraded" }` のみを返し、
詳細（パス・マイグレーション・エラー）は `View` 以上の `GET /api/health/detail` へ移す。
healthcheck は `status` だけ見れば足りる。

> **対応状況 (#87):** 実施済み。匿名は `{ status, pathRestriction, version }` のみ（不健康時は `503`）。
> `GET /api/health/detail` が `View` 以上で DB の絶対パス・マイグレーション・エラーを返す。
>
> **追記 (#116):** `version` を追加した。Web GUI 右上の表記が i18n 辞書の固定値だったため、
> アセンブリのバージョンを唯一の情報源に寄せたい。露出は製品バージョン文字列 1 本のみのため、
> `/openapi/v1.json` を匿名公開している既存の許容方針と同じ扱いとする。
> DB パス・マイグレーション履歴・障害理由を匿名へ戻してはいけない方針は不変。

#### `GET /openapi/v1.json`

全エンドポイント・パラメータ・スキーマが匿名で読める。意図的な仕様（GUI の HTTP ランナーが読む）で、
`--no-openapi` / `api.exposeOpenApi=false` で停止できる。情報漏えいというより攻撃面の下調べを助ける程度。

**推奨:** 現状維持。外部公開時のチェックリストで `--no-openapi` を案内する。

---

### 3.7 セッションと CSRF — **Low**

| 項目 | 現状 |
| --- | --- |
| Cookie | `uds.auth` / `HttpOnly` / `SameSite=Lax` / `SecurePolicy=SameAsRequest` / 8 時間滑走 |
| ログイン | `PasswordSignInAsync(..., lockoutOnFailure: true)`。Identity 既定で 5 回失敗 → 15 分ロック |
| パスワードポリシー | 8 文字以上、大文字・小文字・数字各 1 つ以上（`RequireNonAlphanumeric = false`） |
| CSRF | 状態変更はすべて `POST` / `PUT` / `DELETE` + `SameSite=Lax` + CORS 許可リスト。antiforgery トークンは無し |
| 既定パスワード | 無し。作成不能なら起動中止（`AdminUserBootstrapper`） |

`SameAsRequest` は、HTTP で直接運用すると Cookie が平文で流れることを意味する。
これは「HTTPS を終端するリバースプロキシを前置する」前提を文書化すれば足りる。
SPA が同一オリジン配信である限り、抗forgery トークンを追加しなくても CSRF の主要経路は塞がれている。

**推奨:** README に HTTPS リバースプロキシ（nginx / Caddy / IIS）の設定例を 1 節追加する。
**決定が必要か: いいえ。**

---

## 4. 是正方針の提案（決定が必要な 4 点）

Issue が明示的に判断を求めている項目への回答。

### D1. CLI ブリッジを既定無効にするか、非 localhost で自動無効化するか

**どちらも採らない。** 許可リスト + インプロセス実行 + `admin` 限定で、
Issue 本文が想定した「任意コード実行」にはなっていない。
既定無効は GUI の CLI タブを壊し、自動無効化は原因調査を困難にする。
代わりに **D2 の警告に CLI ブリッジの状態を含める**。

### D2. `--bind` が localhost 以外の場合に警告を出力することを必須にするか

**必須にする。** 実装コストは数行、リスク低減は大きい。
警告には (a) 実際のバインドアドレス、(b) OPC UA が同じ範囲で公開されること、
(c) CLI ブリッジが有効であること、(d) `--allow-any-path` が指定されている場合はその旨を含める。
コンソールとログシンクの両方に出す（GUI のログ画面・`GET /api/logs` から見えるようにする）。

### D3. OPC UA を LAN 外に公開しない前提を README / docs に固定するか

**前提の明記だけでは足りない。** 現状は「`--bind localhost` でも全インターフェースに開く」ため、
文書で守れる性質のものではない。次の 2 段で対応する。

1. **バインドを `--bind` に追従させる**（バグ修正として実施。既定 loopback）
2. その上で、README / `docs/api-reference.md` に
   「OPC UA は #72 の Identity と別体系。`None` + 匿名が既定であり、**LAN 外に出してはならない**」
   を明記し、対外公開が必要な場合の要件（`Basic256Sha256` のみ + 証明書 + ユーザートークン）を
   未実装の残課題として書く

`MessageSecurityMode.None` を既定から外すか（オプトイン化）は、
テスト・ローカル開発の利便性とトレードオフ。**テストは `--opcua-allow-insecure` を付ける**
方向で統一することを推奨する（統合テストは同一プロセス内接続なので、そもそも `None` が要るかも要確認）。

### D4. SignalR に `Authorize` を付与する時期

**既に付与済み（#72）。** 読み取り専用トークンの先行導入も不要 —
`viewer` ロールが同等の役割を持つ。

---

## 5. 実装タスクへの分解

優先度順。Issue 化の際はこの粒度で切る。

| 優先 | タスク | 規模 | 備考 |
| --- | --- | --- | --- |
| **P0** | OPC UA のバインドを `--bind` に追従させる。既定 loopback。`--opcua-bind` で明示上書き可 | S | **対応済み (#86)**。`OpcUaHostOptions.BindHost` を追加し、`localhost` は `127.0.0.1` へ正規化。`--bind` を明示指定したときは OPC UA も追従する |
| **P0** | `--bind` が非 loopback のとき起動時に警告（コンソール + ログシンク）。OPC UA / CLI / `--allow-any-path` の状態を含む | S | D2。**対応済み (#87)**。OPC UA 側の警告は **#86** で `OpcUaServerHost.SecurityWarnings` として実装（ゲートウェイが警告ログへ出す） |
| **P1** | `OpcUaSettings.WriteAccess`（既定 `false`）を追加。`DeviceNodeManager` の `AccessLevel` / `UserAccessLevel` を反映。GUI・`PUT /api/opcua` から設定可 | M | **対応済み (#86)**。無効時は `OnWriteValue` も `BadNotWritable` を返す |
| **P1** | `GET /api/health` を匿名は `status` のみに縮小。詳細は `View` 以上へ分離。healthcheck を追従 | S | **対応済み (#87)** |
| **P2** | `MessageSecurityMode.None` をオプトイン化（`--opcua-allow-insecure`）。既定は `Basic256Sha256` のみ | M | **対応済み (#86)**。統合テストは `OpcUaHostOptions.AllowInsecure` で明示的に None を有効化して通した |
| **P2** | `--allow-any-path` 指定時に警告 + `/api/health` に `pathRestriction` を追加 | S | **対応済み (#87)** |
| **P2** | `docker-compose.yml` の `4840:4840` を `127.0.0.1:4840:4840` に変更、またはコメントで LAN 公開手順を明記 | S | README の注意書きと実ファイルの食い違いを解消。**対応済み (#87)** |
| **P3** | README に HTTPS リバースプロキシ設定例、`dotnet run` 直接起動時の公開チェックリスト | S | 文書のみ。**対応済み (#87)** |
| **P3** | OPC UA のユーザートークン（UserName /証明書）導入。対外公開要件 | L | #72 の残課題として分離済み |

---

## 6. 「LAN 内利用前提だから不要」を採らない理由

Issue 本文の Alternative Solutions と同じ結論を、実測に基づいて補強する。

- `--bind` は**明示的に許可されている**オプションであり、許可した以上は誤用の責任が
  利用者に回る。現状は警告すら出ない（3.3）
- より重要なのは、**`--bind` を触らなくても OPC UA が全インターフェースに開いている**こと。
  「LAN 内利用前提」を前提として成立させるには、既定が loopback である必要がある（3.1）
- 産業ネットワークのテスト環境は「隔離されている」ことが多く、その隔離は**テスト終了後に外れる**。
  隔離が外れた瞬間に、未認証で書き込み可能な OPC UA サーバが残る

---

## 付録 A. 現状の認可マトリクス（実測 + コード）

| 経路 | 匿名 | `viewer` | `operator` | `admin` |
| --- | --- | --- | --- | --- |
| SPA 静的ファイル | 200 | 200 | 200 | 200 |
| `GET /api/health` | **200**（`status`・`pathRestriction`・`version` のみ、#116） | 200 | 200 | 200 |
| `GET /api/health/detail` | 401 | 200 | 200 | 200 |
| `GET /openapi/v1.json` | **200** | 200 | 200 | 200 |
| `POST /api/auth/login` / `logout` / `me` | 200 / 204 / 401 | — | — | — |
| `GET /api/devices/...`（読み取り） | 401 | 200 | 200 | 200 |
| `PUT /api/devices/...`（書き込み） | 401 | 403 | 200 | 200 |
| `GET /api/logs` | 401 | 200 | 200 | 200 |
| `DELETE /api/logs`（消去） | 401 | 403 | 403 | 200 |
| `PUT /api/settings` / `/api/profiles` | 401 | 403 | 403 | 200 |
| `POST /api/cli` | 401 | 403 | 403 | 200 |
| `/api/users` | 401 | 403 | 403 | 200 |
| `GET /api/audit` | 401 | 200 | 200 | 200 |
| `/hubs/live`（SignalR） | 401 | 購読可 | 購読可 | 購読可 |
| OPC UA `opc.tcp://…:4840`（#86 以降の既定） | 閲覧可（loopback 限定・書込 `BadNotWritable`） | 同左 | 同左 | 同左 |
| ~~**OPC UA `opc.tcp://…:4840`**（#86 対応前）~~ | ~~**閲覧・書込可**~~ | ~~閲覧・書込可~~ | ~~閲覧・書込可~~ | ~~閲覧・書込可~~ |

~~最終行が本レポートの要点。他の全経路はロールで守られており、OPC UA だけが認証体系の外にある。~~
→ **#86 で解消**。OPC UA は既定でループバックのみ・書き込み閉鎖・`Basic256Sha256` のみとなり、
対外公開と書き込みは明示的なオプトインになった。OPC UA のユーザートークン導入は #72 の残課題として引き続き未対応。

## 付録 B. 再現手順

```powershell
# 1. 起動（既定の --bind localhost のまま）
$env:UDS_ADMIN_PASSWORD='...'; dotnet run --project src/UnifiedDeviceSimulator.Web

# 2. リッスンアドレスを確認（OPC UA だけ 0.0.0.0 になる）
Get-NetTCPConnection -State Listen -LocalPort 5080,4840 |
  Select-Object LocalAddress, LocalPort

# 3. 匿名 GET（/api/health と /openapi/v1.json だけ 200）
foreach ($p in '/api/health','/openapi/v1.json','/api/devices/mitsubishi-0/D/100') {
  try   { (Invoke-WebRequest "http://127.0.0.1:5080$p" -UseBasicParsing).StatusCode }
  catch { $_.Exception.Response.StatusCode.value__ }
}
```

OPC UA の匿名読み書きは `tests/UnifiedDeviceSimulator.Tests/Integration/OpcUaRoundTripTests.cs` が
`new UserIdentity(new AnonymousIdentityToken())` で同じコードパスを通している。
