namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// 監査ログの行 (#72)。「誰がいつ何をしたか」をアプリ設定と同じ DB に残す。
/// </summary>
public sealed class AuditLogEntity
{
    /// <summary>行 ID。挿入順に単調増加する。</summary>
    public long Id { get; set; }

    /// <summary>発生時刻（UTC）。</summary>
    public DateTimeOffset Timestamp { get; set; }

    /// <summary>操作者のユーザー ID。匿名操作は null。</summary>
    public string? UserId { get; set; }

    /// <summary>操作者のユーザー名。ユーザー削除後も追跡できるよう複製して持つ。</summary>
    public string? UserName { get; set; }

    /// <summary>操作識別子（HTTP メソッド + ルートパターン）。</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>対象リソース。</summary>
    public string? Target { get; set; }

    /// <summary>補足情報。</summary>
    public string? Detail { get; set; }

    /// <summary>接続元アドレス。</summary>
    public string? RemoteIp { get; set; }

    /// <summary>操作が成功したかどうか。</summary>
    public bool Success { get; set; } = true;
}
