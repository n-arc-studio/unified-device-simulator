using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace UnifiedDeviceSimulator.Hosting.Security;

/// <summary>
/// ミューテーション系エンドポイントをまとめて監査ログへ残すエンドポイントフィルター (#72)。
/// </summary>
/// <remarks>
/// GET / HEAD / OPTIONS は読み取りなので記録しない（ログ画面が自作用の読み取りで埋まるため）。
/// 書き込みは「HTTP メソッド + リクエストパス」を操作識別子にし、ルート値を対象リソースとして残す。
/// 書き込み値などルート値に現れない情報は、エンドポイントが
/// <see cref="DetailItemKey"/> 経由で <c>HttpContext.Items</c> に補足を設定できる。
/// </remarks>
public sealed class AuditEndpointFilter : IEndpointFilter
{
    /// <summary>エンドポイントが監査詳細（書き込み値など）を渡すための <c>HttpContext.Items</c> キー。</summary>
    public const string DetailItemKey = "uds.audit.detail";

    /// <summary>
    /// 意味的に読み取りの POST を監査から外すための <c>HttpContext.Items</c> キー (#131)。
    /// バルク読みはメソッドが POST でも中身は読み取りで、監視ポーリングごとに走るため、
    /// 素通りさせるとログ画面と監査ログが自作用の読み取りで埋まる。
    /// </summary>
    public const string SkipAuditItemKey = "uds.audit.skip";

    /// <summary>対象リソースとして拾うルート値のパラメータ名（優先順）。</summary>
    private static readonly string[] TargetKeys = ["id", "simulatorId", "type", "address", "ruleId", "userId"];

    private readonly IAuditLog _audit;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="audit">書き込み先の監査ログ</param>
    public AuditEndpointFilter(IAuditLog audit)
    {
        ArgumentNullException.ThrowIfNull(audit);
        _audit = audit;
    }

    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var startedAt = DateTimeOffset.UtcNow;
        object? result;

        try
        {
            result = await next(context).ConfigureAwait(false);
        }
        catch
        {
            await TryRecordAsync(context, startedAt, success: false).ConfigureAwait(false);
            throw;
        }

        await TryRecordAsync(context, startedAt, context.HttpContext.Response.StatusCode < StatusCodes.Status400BadRequest)
            .ConfigureAwait(false);

        return result;
    }

    private async Task TryRecordAsync(EndpointFilterInvocationContext context, DateTimeOffset startedAt, bool success)
    {
        if (IsReadOnly(context.HttpContext.Request.Method) || IsSkipped(context.HttpContext))
        {
            return;
        }

        try
        {
            await _audit.RecordAsync(Build(context, startedAt, success), context.HttpContext.RequestAborted)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 監査が書けないことを理由に操作を失敗させない。代わりにサーバーログだけ残す。
            context.HttpContext.RequestServices
                .GetService<ILoggerFactory>()?
                .CreateLogger(nameof(AuditEndpointFilter))
                .LogWarning(ex, "監査ログの書き込みに失敗しました。");
        }
    }

    private static AuditEntry Build(EndpointFilterInvocationContext context, DateTimeOffset startedAt, bool success)
    {
        var http = context.HttpContext;
        var request = http.Request;
        var user = http.User;
        var detail = http.Items[DetailItemKey]?.ToString();
        var status = http.Response.StatusCode;

        if (string.IsNullOrEmpty(detail))
        {
            detail = $"HTTP {status}";
        }
        else if (!detail.Contains("HTTP ", StringComparison.Ordinal))
        {
            detail = $"{detail} (HTTP {status})";
        }

        return new AuditEntry
        {
            Timestamp = startedAt,
            UserId = user.Identity?.IsAuthenticated == true
                ? user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value ?? user.Identity.Name
                : null,
            UserName = user.Identity?.IsAuthenticated == true ? user.Identity.Name : null,
            Action = $"{request.Method} {request.Path}",
            Target = BuildTarget(request),
            Detail = detail,
            RemoteIp = http.Connection.RemoteIpAddress?.ToString(),
            Success = success,
        };
    }

    private static string? BuildTarget(HttpRequest request)
    {
        if (request.RouteValues.Count == 0)
        {
            return null;
        }

        var parts = new List<string>(TargetKeys.Length);

        foreach (var key in TargetKeys)
        {
            if (request.RouteValues.TryGetValue(key, out var value) && value is not null)
            {
                parts.Add(value.ToString() ?? string.Empty);
            }
        }

        return parts.Count == 0 ? null : string.Join('/', parts);
    }

    private static bool IsReadOnly(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

    /// <summary>エンドポイントが <see cref="SkipAuditItemKey"/> で読み取り扱いを宣言しているか。</summary>
    private static bool IsSkipped(HttpContext http) =>
        http.Items.TryGetValue(SkipAuditItemKey, out var value) && value is true;
}
