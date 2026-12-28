using Microsoft.EntityFrameworkCore;
using UnifiedDeviceSimulator.Data;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// 起動時のデータベース準備結果 (#70)。<see cref="HealthApiEndpoints"/> へ渡して <c>/api/health</c> に映す。
/// </summary>
/// <param name="Ok">準備が完了しているかどうか。</param>
/// <param name="Applied">適用済みマイグレーション名。</param>
/// <param name="Pending">未適用マイグレーション名。</param>
/// <param name="Imported">旧 <c>settings.json</c> から取り込みを行ったかどうか。</param>
/// <param name="Error">失敗理由。成功時は null。</param>
public sealed record DatabaseHealth(bool Ok, IReadOnlyList<string> Applied, IReadOnlyList<string> Pending, bool Imported, string? Error);

/// <summary>
/// マイグレーション適用と旧設定ファイルの取り込みを担う起動処理 (#70)。
/// 失敗を例外で伝播させず、結果として返す。シミュレータ本体は DB が無くても動くため、
/// 永続化の障害で GUI と REST API を止めないことが目的。
/// </summary>
public static class DatabaseBootstrapper
{
    /// <summary>
    /// マイグレーションを適用し、必要なら旧 <c>settings.json</c> を取り込む。
    /// </summary>
    /// <param name="services">ビルド済みのサービスプロバイダ</param>
    /// <param name="legacySettingsPath">旧設定ファイルの探索パス</param>
    /// <param name="logger">進捗と警告を書き出すロガー</param>
    /// <param name="cancellationToken">取り消しトークン</param>
    /// <returns>準備結果</returns>
    public static async Task<DatabaseHealth> PrepareAsync(
        IServiceProvider services,
        string legacySettingsPath,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(logger);

        var factory = services.GetRequiredService<IDbContextFactory<SimulatorDbContext>>();
        var applied = new List<string>();
        var pending = new List<string>();
        var imported = false;

        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

            applied.AddRange(await db.Database.GetAppliedMigrationsAsync(cancellationToken).ConfigureAwait(false));
            pending.AddRange(await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false));

            if (pending.Count > 0)
            {
                await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
                logger.LogInformation("データベースのマイグレーションを {Count} 件適用しました", pending.Count);
                applied.AddRange(pending);
                pending.Clear();
            }

            imported = await SettingsJsonImporter.ImportIfNeededAsync(db, legacySettingsPath, logger).ConfigureAwait(false);
            await ProfileDefaultsSeeder.SeedIfNeededAsync(db, logger, cancellationToken).ConfigureAwait(false);
            return new DatabaseHealth(true, applied, pending, imported, null);
        }
        catch (Exception ex)
        {
            // 設定ファイル時代の「読み込みに失敗しても起動する」を踏襲。原因は /api/health とログに残す。
            logger.LogError(ex, "データベースの準備に失敗しました。永続化しないまま起動を継続します");
            return new DatabaseHealth(false, applied, pending, imported, ex.Message);
        }
    }
}
