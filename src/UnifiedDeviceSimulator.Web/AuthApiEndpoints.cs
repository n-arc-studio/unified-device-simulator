using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using UnifiedDeviceSimulator.Data;
using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// 認証エンドポイント (#72)。Cookie 認証のログイン / ログアウト / 自分情報 / パスワード変更。
/// </summary>
/// <remarks>
/// ログイン系は <c>/api</c> グループの閲覧ポリシーを課さない（未認証で到達する必要があるため、
/// <see cref="UnifiedDeviceSimulator.Hosting.SimulatorApiEndpoints.MapSimulatorApi"/> とは別のグループとして登録する）。
/// 401 / 403 はリダイレクトではなく JSON を返す（SPA がステータスで分岐する前提、Program 参照）。
/// </remarks>
public static class AuthApiEndpoints
{
    /// <summary>ログイン要求。SPA からの JSON ボディ。</summary>
    public sealed record LoginRequest(string? UserName, string? Password);

    /// <summary>パスワード変更要求。</summary>
    public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

    /// <summary>自分の情報。SPA は roles で UI の表示・制御を切り替える。</summary>
    public sealed record AuthUserDto(string Id, string UserName, string[] Roles);

    /// <summary>
    /// <paramref name="app"/> に <c>/api/auth/*</c> を登録する。
    /// </summary>
    /// <param name="app">エンドポイントルートビルダー</param>
    /// <param name="audit">ログイン / ログアウトを記録する監査ログ。null で記録しない</param>
    /// <returns>入力されたビルダー（Fluent）</returns>
    public static IEndpointRouteBuilder MapAuthApi(this IEndpointRouteBuilder app, IAuditLog? audit = null)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/auth").WithTags("Auth");

        // POST /api/auth/login — Cookie を発行して自分を返す (#72)。
        // ユーザー存在の有無を攻撃者に悟らせないため、存在しない場合も同じ 401 を返す。
        group.MapPost("/login", async (
            [FromBody] LoginRequest body,
            SignInManager<ApplicationUser> signIn,
            UserManager<ApplicationUser> users,
            HttpContext http,
            CancellationToken cancellationToken) =>
        {
            var userName = body.UserName?.Trim();
            if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrEmpty(body.Password))
            {
                return Results.BadRequest(new { error = "ユーザー名とパスワードを指定してください。" });
            }

            var user = await users.FindByNameAsync(userName).ConfigureAwait(false);
            if (user is not null)
            {
                var result = await signIn
                    .PasswordSignInAsync(user, body.Password, isPersistent: false, lockoutOnFailure: true)
                    .ConfigureAwait(false);

                if (result.IsLockedOut)
                {
                    await RecordAsync(audit, http, userName, success: false, detail: "アカウントロック中").ConfigureAwait(false);
                    return Results.Json(new { error = "試行回数上限のため一定時間ロックされています。" }, statusCode: StatusCodes.Status429TooManyRequests);
                }

                if (!result.Succeeded)
                {
                    await RecordAsync(audit, http, userName, success: false, detail: "パスワード不一致").ConfigureAwait(false);
                    return Results.Unauthorized();
                }

                await RecordAsync(audit, http, userName, success: true, detail: "ログイン成功").ConfigureAwait(false);
                return Results.Ok(await BuildMeAsync(users, user).ConfigureAwait(false));
            }

            await RecordAsync(audit, http, userName, success: false, detail: "ユーザー不明").ConfigureAwait(false);
            return Results.Unauthorized();
        }).AllowAnonymous().WithSummary("ログイン（Cookie 発行）");

        // POST /api/auth/logout — Cookie を破棄する (#72)。
        group.MapPost("/logout", async (SignInManager<ApplicationUser> signIn, HttpContext http) =>
        {
            var name = http.User.Identity?.Name;
            await signIn.SignOutAsync().ConfigureAwait(false);
            await RecordAsync(audit, http, name, success: true, detail: "ログアウト").ConfigureAwait(false);
            return Results.NoContent();
        }).AllowAnonymous().WithSummary("ログアウト");

        // GET /api/auth/me — 現在のユーザー (#72)。SPA は起動時と 401 復帰の判定に使う。
        group.MapGet("/me", async (UserManager<ApplicationUser> users, HttpContext http) =>
        {
            var userId = http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var user = userId is null ? null : await users.FindByIdAsync(userId).ConfigureAwait(false);
            return user is null
                ? Results.Unauthorized()
                : Results.Ok(await BuildMeAsync(users, user).ConfigureAwait(false));
        }).AllowAnonymous().WithSummary("現在のユーザー（未認証は 401）");

        // PUT /api/auth/password — 自分のパスワード変更 (#72)。
        // ChangePasswordAsync はセキュリティスタンプを更新して既存 Cookie を無効化するため、
        // 変更後すぐに自分の Cookie で再認証してセッションを維持する。
        group.MapPut("/password", async (
            [FromBody] ChangePasswordRequest body,
            SignInManager<ApplicationUser> signIn,
            UserManager<ApplicationUser> users,
            HttpContext http) =>
        {
            var userId = http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var user = userId is null ? null : await users.FindByIdAsync(userId).ConfigureAwait(false);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            if (string.IsNullOrEmpty(body.CurrentPassword) || string.IsNullOrEmpty(body.NewPassword))
            {
                return Results.BadRequest(new { error = "現在のパスワードと新しいパスワードを指定してください。" });
            }

            if (string.Equals(body.CurrentPassword, body.NewPassword, StringComparison.Ordinal))
            {
                return Results.BadRequest(new { error = "新しいパスワードは現在のパスワードと違うものを指定してください。" });
            }

            var changed = await users.ChangePasswordAsync(user, body.CurrentPassword, body.NewPassword).ConfigureAwait(false);
            if (!changed.Succeeded)
            {
                return Results.BadRequest(new { error = JoinErrors(changed) });
            }

            await RecordAsync(audit, http, user.UserName, success: true, detail: "パスワード変更").ConfigureAwait(false);
            await signIn.SignInAsync(user, isPersistent: false).ConfigureAwait(false);
            return Results.NoContent();
        }).RequireAuthorization().WithSummary("自分のパスワード変更");

        return app;
    }

    private static async Task<AuthUserDto> BuildMeAsync(UserManager<ApplicationUser> users, ApplicationUser user)
    {
        var roles = await users.GetRolesAsync(user).ConfigureAwait(false);
        return new AuthUserDto(user.Id, user.UserName ?? string.Empty, [.. roles]);
    }

    private static async Task RecordAsync(IAuditLog? audit, HttpContext http, string? userName, bool success, string detail)
    {
        if (audit is null)
        {
            return;
        }

        try
        {
            await audit.RecordAsync(new AuditEntry
            {
                UserId = http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value,
                UserName = http.User.Identity?.IsAuthenticated == true ? http.User.Identity.Name : userName,
                Action = $"POST {http.Request.Path}",
                Target = userName,
                Detail = detail,
                RemoteIp = http.Connection.RemoteIpAddress?.ToString(),
                Success = success,
            }, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 監査が書けないことを理由に認証を失敗させない (#72 の設計方針と同じ)。
            http.RequestServices.GetService<ILoggerFactory>()?.CreateLogger(nameof(AuthApiEndpoints))
                .LogWarning(ex, "ログイン監査の書き込みに失敗しました。");
        }
    }

    private static string JoinErrors(IdentityResult result) =>
        string.Join(" / ", result.Errors.Select(e => e.Description));
}
