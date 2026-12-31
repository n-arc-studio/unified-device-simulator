using Microsoft.Extensions.Logging;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// 旧ユーザープロファイル配下 (<c>%USERPROFILE%\.unified-device-simulator</c>) のデータベースを、
/// インストール構成が既定とする保存先（通常は <c>%ProgramData%\Unified Device Simulator</c>）へ
/// 一度だけコピーする移行処理 (#95)。
/// </summary>
/// <remarks>
/// 判定は「移行先が存在しない &amp;&amp; 移行元が存在する」のみ。既存のデータを絶対に上書きしないため、
/// 移行後の編集が失われることはない。コピー失敗は警告にとどめ、起動自体は止めない
/// （DatabaseBootstrapper と同じ「永続化の障害で GUI を止めない」方針）。
/// </remarks>
public static class UserProfileDatabaseMigration
{
    /// <summary>
    /// 必要なら旧プロファイル配下のデータベースへ誘導し、移行先へコピーする。
    /// </summary>
    /// <param name="targetPath">実際に開くデータベースファイルのパス（<c>--db</c> の解決値）。</param>
    /// <param name="logger">進捗と警告を書き出すロガー。</param>
    /// <param name="sourcePath">移行元パス。省略時は <see cref="SimulatorDatabase.DefaultPath"/>（テスト用に上書き可能）。</param>
    /// <returns>コピーを行った場合は true。</returns>
    public static bool TryMigrate(string targetPath, ILogger logger, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNullOrWhiteSpace(targetPath);
        ArgumentNullException.ThrowIfNull(logger);

        var source = sourcePath ?? SimulatorDatabase.DefaultPath;
        var target = Path.GetFullPath(targetPath);

        // 対話実行の既定（同一ファイル）や、すでにデータがある環境では何もしない。
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase) || File.Exists(target))
        {
            return false;
        }

        if (!File.Exists(source))
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: false);

            // WAL 運用の名残（sidecar）も併せて運ぶ。本体だけをコピーすると未チェックポイントの書き込みを失う。
            foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
            {
                var sidecar = source + suffix;
                if (File.Exists(sidecar) && !File.Exists(target + suffix))
                {
                    File.Copy(sidecar, target + suffix, overwrite: false);
                }
            }

            logger.LogInformation(
                "旧バージョンのデータベースを {Source} から {Target} へ移行しました。以降は {Target} が正本です。",
                source, target, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 権限不足やロックでは失敗しても起動は継続する（新規の空 DB で動く）。
            logger.LogWarning(
                ex, "旧データベース {Source} の移行に失敗しました。{Target} は新規作成されます。" +
                "既存データを使う場合は手動でコピーするか、--db で旧パスを直接指定してください。",
                source, target);
            return false;
        }
    }
}
