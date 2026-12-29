using System.Reflection;
using Microsoft.EntityFrameworkCore;
using UnifiedDeviceSimulator.Data;
using UnifiedDeviceSimulator.Hosting;
using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// ヘルスチェックエンドポイント (#70)。
/// 起動時の準備結果だけでなく、リクエスト時に実際に DB へ触れて状態を判定する。
/// Docker の <code>healthcheck</code> と、設定保存が効かない原因の切り分けに使う。
/// </summary>
/// <remarks>
/// 匿名で読めるのは <c>status</c>・<c>pathRestriction</c>・<c>version</c> だけ (#87)。
/// <c>version</c> は Web GUI 右上のバージョン表記が固定値にならないよう追加したもの (#108)。
/// DB の絶対パス・マイグレーション履歴・例外メッセージは認証を通した
/// <c>GET /api/health/detail</c> に分離した。
/// </remarks>
public static class HealthApiEndpoints
{
    /// <summary>ファイルパス制限が撤廃されていることを示す値 (#87)。</summary>
    public const string UnrestrictedPath = "unrestricted";

    /// <summary>ファイルパス制限が基準ディレクトリ配下へ限定されていることを示す値 (#87)。</summary>
    public const string RestrictedPath = "restricted";

    /// <summary>
    /// 表示用の製品バージョン。アセンブリの InformationalVersion から
    /// Source Link 由来の <c>+&lt;commit&gt;</c> を落とした値 (#108)。
    /// </summary>
    public static string ProductVersion { get; } = ResolveProductVersion();

    private static string ResolveProductVersion()
    {
        var informational = typeof(HealthApiEndpoints).Assembly
            .GetCustomAttributes<AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()
            ?.InformationalVersion;

        if (string.IsNullOrWhiteSpace(informational))
        {
            return typeof(HealthApiEndpoints).Assembly.GetName().Version?.ToString() ?? "unknown";
        }

        var plus = informational.IndexOf('+');
        return plus < 0 ? informational : informational[..plus];
    }

    /// <summary>
    /// <c>GET /api/health</c> と <c>GET /api/health/detail</c> をマッピングする。
    /// </summary>
    /// <param name="app">アプリケーション</param>
    /// <param name="factory">データベースコンテキストのファクトリ</param>
    /// <param name="boot">起動時の準備結果</param>
    /// <param name="databasePath">データベースファイルのパス（詳細エンドポイントのみで公開）</param>
    /// <param name="pathRoot">スナップショット / シナリオの許可ディレクトリ。null で無制限 (#87)</param>
    /// <returns>入力されたアプリケーション（Fluent）</returns>
    public static IApplicationBuilder MapHealthApi(
        this IApplicationBuilder app,
        IDbContextFactory<SimulatorDbContext> factory,
        DatabaseHealth boot,
        string databasePath,
        string? pathRoot)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(boot);

        // MapHealthApi は WebApplication 専用。IApplicationBuilder 経由だとルートがマッピングできない。
        if (app is not IEndpointRouteBuilder endpoints)
        {
            throw new ArgumentException("WebApplication に対して呼び出してください。", nameof(app));
        }

        var pathRestriction = pathRoot is null ? UnrestrictedPath : RestrictedPath;

        // 匿名: Docker の healthcheck が要求するのは状態だけ。誤設定の検出にも pathRestriction を添える (#87)。
        endpoints.MapGet("/api/health", async (CancellationToken cancellationToken) =>
        {
            var state = await ProbeAsync(factory, boot, cancellationToken).ConfigureAwait(false);
            var payload = new
            {
                status = state.Healthy ? "healthy" : "degraded",
                pathRestriction,
                version = ProductVersion,
            };

            return state.Healthy
                ? Results.Ok(payload)
                : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
        })
            .WithTags("Health")
            .WithSummary("稼働状態（匿名で読めるのは status・pathRestriction・version のみ）")
            .AllowAnonymous();

        // 詳細: DB の絶対パス・マイグレーション履歴・例外メッセージを映す (#70)。閲覧権限を要求する (#87)。
        endpoints.MapGet("/api/health/detail", async (CancellationToken cancellationToken) =>
        {
            var state = await ProbeAsync(factory, boot, cancellationToken).ConfigureAwait(false);
            var payload = new
            {
                status = state.Healthy ? "healthy" : "degraded",
                pathRestriction,
                version = ProductVersion,
                pathRoot = pathRoot ?? UnrestrictedPath,
                database = new
                {
                    path = databasePath,
                    connected = state.Connected,
                    provider = "sqlite",
                    migrated = state.Pending.Count == 0,
                    appliedMigrations = boot.Applied,
                    pendingMigrations = state.Pending,
                    settingsImportedFromJson = boot.Imported,
                },
                error = state.Error,
            };

            return state.Healthy
                ? Results.Ok(payload)
                : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
        })
            .RequireAuthorization(SimulatorPolicies.View)
            .WithTags("Health")
            .WithSummary("DB 疎通とマイグレーション適用状態");

        return app;
    }

    /// <summary>リクエスト時に実際に DB へ触れて状態を測る。</summary>
    private static async Task<(bool Healthy, bool Connected, IReadOnlyList<string> Pending, string? Error)> ProbeAsync(
        IDbContextFactory<SimulatorDbContext> factory,
        DatabaseHealth boot,
        CancellationToken cancellationToken)
    {
        var connected = false;
        var error = boot.Error;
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

        return (connected && pending.Count == 0, connected, pending, error);
    }
}
