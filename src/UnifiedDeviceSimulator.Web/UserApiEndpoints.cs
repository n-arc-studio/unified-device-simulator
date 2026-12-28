using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using UnifiedDeviceSimulator.Data;
using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// ユーザー管理エンドポイント (#72)。一覧 / 作成 / ロール変更 / パスワードリセット / 削除。
/// </summary>
/// <remarks>
/// ロール付与はそのまま権限付与になるため、グループ全体を <see cref="SimulatorPolicies.Configure"/>（admin 専用）で守る。
/// 自分自身と最後の admin を削除・降格できなくしているのは、全員の閉じ出し（ロックアウト）を防ぐため。
/// 変更は <see cref="AuditEndpointFilter"/> でまとめて監査ログへ残す。
/// </remarks>
public static class UserApiEndpoints
{
    /// <summary>ユーザー一覧・作成応答の 1 行。</summary>
    public sealed record UserDto(string Id, string UserName, string[] Roles);

    /// <summary>ユーザー作成要求。roles 省略時は viewer。</summary>
    public sealed record CreateUserRequest(string? UserName, string? Password, string[]? Roles);

    /// <summary>ロール差し替え要求。</summary>
    public sealed record ReplaceRolesRequest(string[]? Roles);

    /// <summary>admin によるパスワード再設定要求。</summary>
    public sealed record ResetPasswordRequest(string? Password);

    /// <summary>
    /// <paramref name="app"/> に <c>/api/users/*</c> を登録する。
    /// </summary>
    /// <param name="app">エンドポイントルートビルダー</param>
    /// <param name="audit">変更系を記録する監査ログ。null で記録しない</param>
    /// <returns>入力されたビルダー（Fluent）</returns>
    public static IEndpointRouteBuilder MapUserApi(this IEndpointRouteBuilder app, IAuditLog? audit = null)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/users")
            .RequireAuthorization(SimulatorPolicies.Configure)
            .WithTags("Users");

        if (audit is not null)
        {
            group.AddEndpointFilter(new AuditEndpointFilter(audit));
        }

        // GET /api/users — 一覧
        group.MapGet("/", async (UserManager<ApplicationUser> users) =>
        {
            var list = new List<UserDto>();
            foreach (var user in users.Users)
            {
                var roles = await users.GetRolesAsync(user).ConfigureAwait(false);
                list.Add(new UserDto(user.Id, user.UserName ?? string.Empty, [.. roles]));
            }

            return Results.Ok(list);
        }).WithSummary("ユーザー一覧");

        // POST /api/users — 作成。roles は組み込みロールの部分集合のみ受け付ける。
        group.MapPost("/", async (
            [FromBody] CreateUserRequest body,
            UserManager<ApplicationUser> users,
            RoleManager<IdentityRole> roles) =>
        {
            if (string.IsNullOrWhiteSpace(body.UserName) || string.IsNullOrEmpty(body.Password))
            {
                return Results.BadRequest(new { error = "ユーザー名とパスワードを指定してください。" });
            }

            var requested = NormalizeRoles(body.Roles);
            var invalid = requested.Where(r => !SimulatorRoles.BuiltIn.Contains(r)).ToList();
            if (invalid.Count > 0)
            {
                return Results.BadRequest(new { error = $"未対応のロールです: {string.Join(", ", invalid)}" });
            }

            foreach (var role in requested)
            {
                if (!await roles.RoleExistsAsync(role).ConfigureAwait(false))
                {
                    return Results.BadRequest(new { error = $"ロールが作成されていません: {role}" });
                }
            }

            var result = await users.CreateAsync(new ApplicationUser { UserName = body.UserName.Trim() }, body.Password)
                .ConfigureAwait(false);
            if (!result.Succeeded)
            {
                // 名前重複は 409、パスワードポリシー違反などは 400 に分けると SPA が分岐しやすい。
                var duplicate = result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateUserName));
                var message = JoinErrors(result);
                return duplicate
                    ? Results.Conflict(new { error = message })
                    : Results.BadRequest(new { error = message });
            }

            var created = await users.FindByNameAsync(body.UserName.Trim()).ConfigureAwait(false);
            var added = await users.AddToRolesAsync(created!, requested).ConfigureAwait(false);
            if (!added.Succeeded)
            {
                return Results.Json(new { error = JoinErrors(added) }, statusCode: StatusCodes.Status500InternalServerError);
            }

            return Results.Created($"/api/users/{created!.Id}", new UserDto(created.Id, created.UserName!, requested));
        }).WithSummary("ユーザー作成");

        // PUT /api/users/{userId}/roles — ロールを丸ごと差し替え。最後の admin を降格しない。
        group.MapPut("/{userId}/roles", async (
            string userId,
            [FromBody] ReplaceRolesRequest body,
            UserManager<ApplicationUser> users,
            HttpContext http) =>
        {
            var user = await users.FindByIdAsync(userId).ConfigureAwait(false);
            if (user is null)
            {
                return Results.NotFound(new { error = $"ユーザーが見つかりません: {userId}" });
            }

            var requested = NormalizeRoles(body.Roles);
            var invalid = requested.Where(r => !SimulatorRoles.BuiltIn.Contains(r)).ToList();
            if (invalid.Count > 0)
            {
                return Results.BadRequest(new { error = $"未対応のロールです: {string.Join(", ", invalid)}" });
            }

            var current = await users.GetRolesAsync(user).ConfigureAwait(false);
            if (current.Contains(SimulatorRoles.Admin) && !requested.Contains(SimulatorRoles.Admin))
            {
                var lockoutError = await LastAdminGuardAsync(users, userId);
                if (lockoutError is not null)
                {
                    return lockoutError;
                }
            }

            if (current.Count > 0)
            {
                var removed = await users.RemoveFromRolesAsync(user, current).ConfigureAwait(false);
                if (!removed.Succeeded)
                {
                    return Results.Json(new { error = JoinErrors(removed) }, statusCode: StatusCodes.Status500InternalServerError);
                }
            }

            if (requested.Length > 0)
            {
                var added = await users.AddToRolesAsync(user, requested).ConfigureAwait(false);
                if (!added.Succeeded)
                {
                    return Results.Json(new { error = JoinErrors(added) }, statusCode: StatusCodes.Status500InternalServerError);
                }
            }

            return Results.Ok(new UserDto(user.Id, user.UserName ?? string.Empty, requested));
        }).WithSummary("ロール差し替え");

        // PUT /api/users/{userId}/password — admin によるパスワード再設定（現パスワード不要）。
        group.MapPut("/{userId}/password", async (string userId, [FromBody] ResetPasswordRequest body, UserManager<ApplicationUser> users) =>
        {
            var user = await users.FindByIdAsync(userId).ConfigureAwait(false);
            if (user is null)
            {
                return Results.NotFound(new { error = $"ユーザーが見つかりません: {userId}" });
            }

            if (string.IsNullOrEmpty(body.Password))
            {
                return Results.BadRequest(new { error = "新しいパスワードを指定してください。" });
            }

            var hasPassword = await users.HasPasswordAsync(user).ConfigureAwait(false);
            if (hasPassword)
            {
                var removed = await users.RemovePasswordAsync(user).ConfigureAwait(false);
                if (!removed.Succeeded)
                {
                    return Results.Json(new { error = JoinErrors(removed) }, statusCode: StatusCodes.Status500InternalServerError);
                }
            }

            var added = await users.AddPasswordAsync(user, body.Password).ConfigureAwait(false);
            return added.Succeeded
                ? Results.NoContent()
                : Results.BadRequest(new { error = JoinErrors(added) });
        }).WithSummary("パスワード再設定（admin）");

        // DELETE /api/users/{userId} — 削除。自分自身と最後の admin は消せない。
        group.MapDelete("/{userId}", async (string userId, UserManager<ApplicationUser> users, HttpContext http) =>
        {
            var self = http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.Equals(self, userId, StringComparison.Ordinal))
            {
                return Results.BadRequest(new { error = "自分自身は削除できません。" });
            }

            var user = await users.FindByIdAsync(userId).ConfigureAwait(false);
            if (user is null)
            {
                return Results.NotFound(new { error = $"ユーザーが見つかりません: {userId}" });
            }

            var current = await users.GetRolesAsync(user).ConfigureAwait(false);
            if (current.Contains(SimulatorRoles.Admin))
            {
                var lockoutError = await LastAdminGuardAsync(users, userId);
                if (lockoutError is not null)
                {
                    return lockoutError;
                }
            }

            var deleted = await users.DeleteAsync(user).ConfigureAwait(false);
            return deleted.Succeeded
                ? Results.NoContent()
                : Results.Json(new { error = JoinErrors(deleted) }, statusCode: StatusCodes.Status500InternalServerError);
        }).WithSummary("ユーザー削除");

        return app;
    }

    /// <summary>
    /// 対象を除いた admin が 0 人になるときのエラーを返す (#72)。null は続行可。
    /// </summary>
    private static async Task<IResult?> LastAdminGuardAsync(UserManager<ApplicationUser> users, string targetId)
    {
        var admins = await users.GetUsersInRoleAsync(SimulatorRoles.Admin).ConfigureAwait(false);
        var remaining = admins.Count(a => !string.Equals(a.Id, targetId, StringComparison.Ordinal));
        return remaining == 0
            ? Results.BadRequest(new { error = "最後の admin を削除・降格できません。先に別のユーザーへ admin を付与してください。" })
            : null;
    }

    private static string[] NormalizeRoles(string[]? roles) =>
        roles is null or { Length: 0 }
            ? [SimulatorRoles.Viewer]
            : [.. roles.Select(r => r.Trim()).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static string JoinErrors(IdentityResult result) =>
        string.Join(" / ", result.Errors.Select(e => e.Description));
}
