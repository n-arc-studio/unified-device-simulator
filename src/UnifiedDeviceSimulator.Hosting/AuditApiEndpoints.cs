using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// 監査ログの読み取りエンドポイント (#72)。
/// 書き込みは <see cref="AuditEndpointFilter"/> が変更系をまとめて行うため、ここでは絞り込み取得のみ提供する。
/// </summary>
/// <remarks>
/// 閲覧は <see cref="SimulatorPolicies.View"/>（admin / operator / viewer）。
/// 操作の追跡は運用と監査の両面で見せる必要があり、消去（admin 限定）とは権限を分けている。
/// </remarks>
public static class AuditApiEndpoints
{
    /// <summary>1 回の取得で返す最大件数。</summary>
    private const int MaxTake = 2000;

    /// <summary>既定の取得件数。</summary>
    private const int DefaultTake = 200;

    /// <summary>
    /// <paramref name="app"/> に <c>GET /api/audit</c> を登録する。
    /// </summary>
    /// <param name="app">エンドポイントルートビルダー</param>
    /// <param name="audit">読み出し元の監査ログ</param>
    /// <returns>入力されたビルダー（Fluent）</returns>
    public static IEndpointRouteBuilder MapAuditApi(this IEndpointRouteBuilder app, IAuditLog audit)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(audit);

        // GET /api/audit — 絞り込み取得（新しい順）
        app.MapGet("/api/audit", (int take = DefaultTake, string? since = null, string? user = null, string? action = null) =>
        {
            if (take is <= 0)
            {
                take = DefaultTake;
            }

            DateTimeOffset? sinceAt = null;
            if (!string.IsNullOrWhiteSpace(since))
            {
                if (!DateTimeOffset.TryParse(since, out var parsed))
                {
                    return Results.BadRequest(new { error = $"since は ISO 8601 の日時で指定してください: {since}" });
                }

                sinceAt = parsed;
            }

            return Results.Ok(audit.Query(Math.Min(take, MaxTake), sinceAt, user, action));
        }).RequireAuthorization(SimulatorPolicies.View).WithTags("Audit").WithSummary("監査ログの絞り込み取得（新しい順）");

        return app;
    }
}
