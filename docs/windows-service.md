# Windows サービス運用（#94）

MSI（GitHub Release の `unified-device-simulator-v<version>-win-x64.msi`）をインストールすると、
Web GUI / REST API が **Windows サービス `UnifiedDeviceSimulatorWeb`**（表示名
「Unified Device Simulator (Web)」）として登録され、**自動** で開始します。
ログオンしなくても PC の起動だけで `http://localhost:<ポート>/` に到達できます。

## サービス情報

| 項目 | 値 |
| --- | --- |
| サービス名 | `UnifiedDeviceSimulatorWeb` |
| 実行アカウント | `NT AUTHORITY\LocalService`（権限は最小。データは ProgramData のみアクセス可） |
| 起動 | 自動（MSI の「ポート」ダイアログで指定したポート、既定 5080） |
| データベース | `C:\ProgramData\Unified Device Simulator\device-simulator.db` |
| ログ | `C:\ProgramData\Unified Device Simulator\logs\uds-yyyyMMdd.log`（日次ローテーション） |
| 引数 | `--port <ポート> --db <上記 DB>`（`sc qc UnifiedDeviceSimulatorWeb` で確認） |

サービス実行時はコンソール出力が使えないため、ログは上記ファイルへ書き込まれます。
サービスではブラウザ自動起動（`--open`）は行われません。

## 運用コマンド

```powershell
# 状態確認 / 起動 / 停止 / 再起動（いずれも管理者権限の PowerShell）
sc.exe query UnifiedDeviceSimulatorWeb
net start UnifiedDeviceSimulatorWeb
net stop UnifiedDeviceSimulatorWeb
Restart-Service UnifiedDeviceSimulatorWeb

# 設定された起動コマンドラインとサービスアカウントの確認
sc.exe qc UnifiedDeviceSimulatorWeb

# ログの末尾を追う
Get-Content 'C:\ProgramData\Unified Device Simulator\logs\uds-*.log' -Wait -Tail 20
```

GUI で操作する場合は `services.msc` の一覧から「Unified Device Simulator (Web)」を開いてください。

## ポートの変更

ポートは MSI インストール時の「ポート」ダイアログ（またはプロパティ `WEB_PORT`）で決まり、
サービス引数に焼き込まれます。後から変更する方法：

1. **推奨:** MSI を再適用する（コントロールパネル →「アプリと機能」→ 変更、または
   `msiexec /i unified-device-simulator-v<version>-win-x64.msi WEB_PORT=9080`）。
   サービスは停止 → 設定更新 → 起動されます。
2. 急場しのぎ: `sc.exe config UnifiedDeviceSimulatorWeb binPath= "..."` は設定が壊れるため
   **使わないでください**（次回 MSI 操作で不整合になります）。

## アップグレード / アンインストール

- **アップグレード:** 新しい MSI を適用すると、サービスは自動的に
  停止 → ファイル更新 → 起動します（`ServiceControl Stop="both"`）。DB・ログは
  ProgramData にあるためそのまま引き継がれます。
- **アンインストール:** サービスは停止後に削除されます（`sc query UnifiedDeviceSimulatorWeb`
  が「存在しません」になれば削除完了）。DB・ログはユーザーデータとして残るため、
  不要なら `C:\ProgramData\Unified Device Simulator\` を手動で削除してください。

## 初期管理者アカウント

サービス起動前に MSI へ `UDS_ADMIN_USER` / `UDS_ADMIN_PASSWORD` を渡すと、
シードファイル経由で初回サービス起動時に管理者が作成されます（#95）。
サービス実行中は対話コンソールが使えないため、この方法でのみ初期管理者を作れます：

```powershell
msiexec /i unified-device-simulator-v<version>-win-x64.msi UDS_ADMIN_USER=opsadmin UDS_ADMIN_PASSWORD=*******
```

## トラブルシューティング

| 症状 | 確認事項 |
| --- | --- |
| サービスが存在しない | MSI のインストールが完走したか（「アプリと機能」に一覧されるか） |
| 起動しない / すぐ止まる | 上記ログファイルと、イベントビューアー「システム」の Service Control Manager イベントを確認 |
| ブラウザで繋がらない | `sc query` が RUNNING か、ポートが正しいか（`netstat -ano \| findstr <ポート>`） |
| ポート競合 | 別のプロセスが使用中。MSI 再適用で別ポートへ変更 |
