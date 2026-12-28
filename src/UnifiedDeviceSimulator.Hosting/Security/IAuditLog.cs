namespace UnifiedDeviceSimulator.Hosting.Security;

/// <summary>
/// 監査ログ 1 件 (#72)。「誰がいつ何をしたか」を REST / SignalR どちらの経路でも同じ形で残す。
/// </summary>
public sealed record AuditEntry
{
    /// <summary>保存済み行の ID。新規登録時は 0。</summary>
    public long Id { get; init; }

    /// <summary>発生時刻（UTC）。</summary>
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>操作者のユーザー ID。匿名の場合は null。</summary>
    public string? UserId { get; init; }

    /// <summary>操作者のユーザー名。表示用に残す（ユーザー削除後も追跡できるため）。</summary>
    public string? UserName { get; init; }

    /// <summary>操作識別子。例: <c>PUT /api/devices/sim-0/D/100</c>。</summary>
    public required string Action { get; init; }

    /// <summary>対象リソース。例: <c>sim-0/D/100</c>。</summary>
    public string? Target { get; init; }

    /// <summary>補足情報。書き込み値や結果ステータスなど。</summary>
    public string? Detail { get; init; }

    /// <summary>接続元アドレス。</summary>
    public string? RemoteIp { get; init; }

    /// <summary>操作が成功したかどうか（HTTP 4xx/5xx 以外）。</summary>
    public bool Success { get; init; } = true;
}

/// <summary>
/// 監査ログの永続化抽象 (#72)。EF 依存を Hosting から切り離すため、Data 側が実装する。
/// </summary>
public interface IAuditLog
{
    /// <summary>
    /// 1 件を追記する。保持上限を超えた場合は古い行を間引く。
    /// </summary>
    /// <param name="entry">追記するエントリ</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <returns>完了を表すタスク</returns>
    Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// 新しい順に読み出す。
    /// </summary>
    /// <param name="take">最大件数</param>
    /// <param name="since">この時刻以降に絞る（省略可）</param>
    /// <param name="user">ユーザー名部分一致（省略可）</param>
    /// <param name="action">操作識別子の部分一致（省略可）</param>
    /// <returns>新しい順のエントリ一覧</returns>
    IReadOnlyList<AuditEntry> Query(int take = 200, DateTimeOffset? since = null, string? user = null, string? action = null);
}
