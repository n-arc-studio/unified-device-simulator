# セキュリティポリシー / Security Policy

**日本語** / [English](#security-policy-english)

本ポリシーは、Unified Device Simulator における脆弱性の報告手順、対応範囲、および仕様として
想定されているアクセス制御の境界を定めるものである。報告者および利用者は、報告を行う前に
本ポリシーを確認するものとする。

## 1. 適用範囲とサポート対象バージョン

セキュリティ更新は、最新の安定リリース（`v*` タグのうち最新のもの）に対してのみ実施する。
それ以前のバージョンについては、いかなる更新も保証しない。

| Version | サポート |
| --- | :-: |
| latest（`v*` の最新安定版） | ✅ |
| それ以前 | ❌ |

Issue #72 以降、Web ホストが提供する `/api` 配下および SignalR ハブは、認証済みユーザーのみが
利用できる。ロールとポリシーの対応関係は
[API リファレンスの「認証と認可」](docs/api-reference.md#認証と認可)を参照すること。

## 2. 脆弱性の報告

脆弱性を発見した場合は、**公開 Issue にてその詳細を記載してはならない。**
次のいずれかの手段により、非公開で報告するものとする。

1. GitHub の
   [Security Advisories](https://github.com/n-arc-studio/unified-device-simulator/security/advisories/new)
   より、非公開のセキュリティアドバイザリを作成する
2. 上記を利用できない場合は、リポジトリの管理者に直接連絡する

報告者に対しては、受領の事実および影響度の評価結果を返答する。対応の完了をもって、
当該報告を公開 Issue または公開セキュリティアドバイザリへ移行することができる。

### 報告時に必要な情報

- 対象バージョン（`git describe --tags` の出力、または NuGet パッケージのバージョン）
- 起動コマンドおよび主要な起動オプション（`--bind` / `--opcua-*` / `--allow-any-path` など）
- 再現手順、および当該事象が未認証状態と認証済み状態のいずれで成立するか
- 想定される影響の範囲、および可能であれば修正案

## 3. 対応方針

本リポジトリは個人により維持されており、契約に基づく対応時間（SLA）は設定していない。
受領連絡、評価、修正の各段階について、対応期限を保証するものではない。

修正は影響度に応じて最新の安定リリースへ反映する。暫定的な回避策が特定された場合は、
修正の提供に先立ち、本ポリシーおよび関連ドキュメントにその内容を記載する。

## 4. 法人向けサポートについて

組織・法人としての利用に伴い、契約に基づくサポート、対応期限の設定、またはセキュリティ更新の
確実性を必要とする場合は、所属する企業を通じて連絡するものとする。個別の契約条件については、
当該連絡をもって協議する。

無償のコミュニティサポートと、契約に基づくサポートの範囲は異なる。契約を締結していない利用者
に対しては、前項のとおり対応期限を保証しない。

## 5. 仕様として想定されている匿名アクセスの範囲

本シミュレータは、以下の挙動を仕様として定めている。脆弱性ではなく、設計上の決定である。
報告の前に本項を確認すること。

| 挙動 | 内容 |
| --- | --- |
| `--allow-any-path` | 明示的に指定した場合に限り、スナップショットおよびシナリオの書き込み先が制限されなくなる。既定では `--path-root` の配下に限定され、範囲外のパスに対しては 403 を返す |
| `POST /api/cli`（CLI ブリッジ） | 既定で有効であるが、`admin` ロールを要求し、実行可能なコマンドは許可リストにより制限される。`--no-cli-bridge` により無効化できる |
| `GET /openapi/v1.json`（匿名） | 全エンドポイントおよびスキーマを意図的に公開する。`--no-openapi` により停止できる |
| `GET /api/health`（匿名） | Docker のヘルスチェックが依存する、唯一の匿名エンドポイントである |

OPC UA 公開レイヤのバインドアドレスおよびセキュリティモードについては、
[#86](https://github.com/n-arc-studio/unified-device-simulator/issues/86) にて修正を進めている。
匿名アクセス 4 経路（REST / SignalR / OPC UA / CLI ブリッジ）の実測結果および是正方針は、
[匿名アクセスの棚卸し](docs/anonymous-access-audit.md)（#73）に記録している。

## 6. 運用上の注意事項

- **既定のバインドアドレスは `localhost` である。** `--bind` に非 loopback アドレスを指定した場合、
  REST API および OPC UA が当該ネットワーク全体に露出する。外部公開を行う場合は、HTTPS を終端する
  リバースプロキシを経由する構成とすること
- **既定の共通パスワードは用意していない。** 初回起動時に管理者ユーザーを作成する。コンテナおよび
  サービスとして起動する場合は `UDS_ADMIN_USER` および `UDS_ADMIN_PASSWORD` の設定を要し、
  未設定の場合は起動を中止する。パスワードは 8 文字以上で、大文字・小文字・数字を含むこと
- **`UDS_ADMIN_PASSWORD` をリポジトリへコミットしてはならない。** `.env` は `.gitignore` および
  `.dockerignore` の対象である
- **変更を伴う操作は監査ログへ記録される。** `GET /api/audit` または Web GUI の「監査」タブにより
  確認できる
- **依存パッケージの脆弱性**は Dependabot により検知している。発行される更新 Pull Request の
  適用を推奨する

---

## Security Policy (English)

This policy defines the procedure for reporting vulnerabilities, the scope of support, and the
access-control boundaries that Unified Device Simulator treats as intended behaviour. Reporters and
users are expected to read this policy before submitting a report.

### 1. Scope and Supported Versions

Security updates are provided only for the latest stable release (the newest `v*` tag). No updates
are guaranteed for any earlier version.

| Version | Supported |
| --- | :-: |
| latest (newest `v*` stable tag) | ✅ |
| earlier | ❌ |

Since #72, everything under `/api` and the SignalR hub requires an authenticated user. The role and
policy matrix is documented in the API reference.

### 2. Reporting a Vulnerability

**Do not disclose vulnerability details in a public issue.** Submit the report privately through one
of the following channels:

1. Create a private security advisory from
   [Security Advisories](https://github.com/n-arc-studio/unified-device-simulator/security/advisories/new)
2. If that is unavailable, contact a repository maintainer directly

Reporters receive an acknowledgement and the results of the impact assessment. Once remediation is
complete, the report may be moved to a public issue or a public security advisory.

Required information:

- Affected version (output of `git describe --tags`, or the NuGet package version)
- Startup command and relevant options (`--bind`, `--opcua-*`, `--allow-any-path`, ...)
- Steps to reproduce, and whether the issue is reachable unauthenticated or authenticated
- Expected impact and, where possible, a proposed fix

### 3. Response

This repository is maintained by an individual. No contractual response time (SLA) is established,
and no deadline is guaranteed for acknowledgement, assessment, or remediation.

Fixes are released in the latest stable release, scaled by severity. Where a temporary workaround is
identified, it is documented in this policy and the related documentation before a fix is provided.

### 4. Commercial Support

Organisations that require contractual support, agreed response times, or assured security updates
should make contact **through their employer**. Individual contract terms are negotiated through
that channel.

Community support and contractual support differ in scope. No response time is guaranteed for users
who have not entered into an agreement.

### 5. Anonymous Access Defined by Specification

The following behaviours are specified, not defects. Review this section before reporting.

| Behaviour | Description |
| --- | --- |
| `--allow-any-path` | Removes the write-path restriction for snapshots and scenarios, and only when explicitly requested. By default writes are limited to `--path-root`; out-of-range paths return 403 |
| `POST /api/cli` (CLI bridge) | Enabled by default, but requires the `admin` role and a command allow-list. Disable with `--no-cli-bridge` |
| `GET /openapi/v1.json` (anonymous) | Publishes all endpoints and schemas by design. Disable with `--no-openapi` |
| `GET /api/health` (anonymous) | The only anonymous endpoint; the Docker healthcheck depends on it |

The bind address and security mode of the OPC UA publishing layer are being addressed in
[#86](https://github.com/n-arc-studio/unified-device-simulator/issues/86). Measured results and
remediation proposals for all four anonymous surfaces (REST / SignalR / OPC UA / CLI bridge) are
recorded in [the anonymous access audit](docs/anonymous-access-audit.md) (#73).

### 6. Operational Guidance

- **The default bind address is `localhost`.** Specifying a non-loopback address with `--bind`
  exposes the REST API and OPC UA to the entire network. External publication must be placed behind a
  reverse proxy that terminates TLS.
- **No default shared password is provided.** An administrator account is created on first start.
  Containers and services require `UDS_ADMIN_USER` and `UDS_ADMIN_PASSWORD`; startup aborts if they
  are absent. Passwords must be at least 8 characters and contain uppercase, lowercase, and digits.
- **Never commit `UDS_ADMIN_PASSWORD`.** `.env` is covered by `.gitignore` and `.dockerignore`.
- **Mutating operations are recorded in the audit log.** Review them via `GET /api/audit` or the
  Audit tab of the Web GUI.
- **Dependency vulnerabilities** are detected by Dependabot. Applying the generated update pull
  requests is recommended.
