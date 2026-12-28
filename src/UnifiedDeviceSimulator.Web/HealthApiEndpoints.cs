using Microsoft.EntityFrameworkCore;
using UnifiedDeviceSimulator.Data;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// ヘルスチェックエンドポイント (#70)。
/// 起動時の準備結果だけでなく、リクエスト時に実際に DB へ触れて状態を判定する。
/// Docker の <code>healthcheck</code> と、設定保存が効かない原因の切り分けに使う。
/// </summary>
public static class HealthApiEndpoints
{
    /// <summary>
    /// <c>GET /api/health</c> をマッピングする。
    /// </summary>
    /// <param name="app">アプリケーション</param>
    /// <param name="factory">データベースコンテキストのファクトリ</param>
    /// <param name="boot">起動時の準備結果</param>
    /// <param name="databasePath">データベースファイルのパス</param>
    /// <returns>入力されたアプリケーション（Fluent）</returns>
    public static IApplicationBuilder MapHealthApi(
        this IApplicationBuilder app,
        IDbContextFactory<SimulatorDbContext> factory,
        DatabaseHealth boot,
        string databasePath)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(boot);

        // MapHealthApi は WebApplication 専用。IApplicationBuilder 経由だとルートがマッピングできない。
        if (app is not IEndpointRouteBuilder endpoints)
        {
            throw new ArgumentException("WebApplication に対して呼び出してください。", nameof(app));
        }

        endpoints.MapGet("/api/health", async (CancellationToken cancellationToken) =>
        {
            var connected = false;
            string? error = boot.Error;
            var pending = boot.Pending;

            try
            {
                await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                connected = await db.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false);
                pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
                error = null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            var healthy = connected && pending.Count == 0;
            var payload = new
            {
                status = healthy ? "healthy" : "degraded",
                database = new
                {
                    path = databasePath,
                    connected,
                    provider = "sqlite",
                    migrated = pending.Count == 0,
                    appliedMigrations = boot.Applied,
                    pendingMigrations = pending,
                    settingsImportedFromJson = boot.Imported,
                },
                error,
            };

            return healthy ? Results.Ok(payload) : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
        })
            .WithTags("Health")
            .WithSummary("DB 疎通とマイグレーション適用状態")
            .AllowAnonymous();

        return app;
    }
}
