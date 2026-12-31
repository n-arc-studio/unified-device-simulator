using Microsoft.AspNetCore.Identity;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// 認証ユーザー (#70)。
/// ASP.NET Core Identity の既定フィールドに加え、GUI 一覧で使う表示名だけを追加する。
/// </summary>
public class ApplicationUser : IdentityUser
{
    /// <summary>GUI 表示用の名前。未設定なら <see cref="Microsoft.AspNetCore.Identity.IdentityUser.UserName"/> を使う。</summary>
    public string? DisplayName { get; set; }
}
