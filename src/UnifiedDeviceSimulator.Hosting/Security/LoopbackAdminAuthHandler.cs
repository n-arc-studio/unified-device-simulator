using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace UnifiedDeviceSimulator.Hosting.Security;

/// <summary>
/// ループバック接続だけを <see cref="SimulatorRoles.Admin"/> として認証するハンドラ (#72)。
/// </summary>
/// <remarks>
/// 組み込み API（<see cref="SimulatorApiHost"/>）は対話的なログイン画面を持たないため、
/// Identity の代わりに「同じマシンからの接続 = ローカルプロセス」という信頼境界で認める。
/// ハンドラはループバック以外を必ず匿名にするので、待ち受けアドレスをループバックから広げた瞬間に
/// このホストは全エンドポイント 401 になる（黙って外部に開かない）。
/// 外部公開が必要な場合は Web ホストの Cookie 認証を使うこと。
/// </remarks>
public sealed class LoopbackAdminAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    /// <summary>スキーム名。</summary>
    public const string SchemeName = "UdsLoopback";

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="options">スキームオプション</param>
    /// <param name="logger">ログファクトリ</param>
    /// <param name="encoder">URL エンコーダ</param>
    public LoopbackAdminAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var remote = Context.Connection.RemoteIpAddress;

        if (remote is null || !IPAddress.IsLoopback(remote))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        // IPv4 がループバックでも IPv6 で接続してきた場合などに備え、IsLoopback だけで判定している。
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "loopback"),
                new Claim(ClaimTypes.Name, "loopback"),
                new Claim(ClaimTypes.Role, SimulatorRoles.Admin),
            ],
            SchemeName);

        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
