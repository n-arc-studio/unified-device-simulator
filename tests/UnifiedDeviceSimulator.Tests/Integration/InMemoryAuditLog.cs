using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// <see cref="IAuditLog"/> のインメモリ実装 (#72)。
/// 監査 API のテスト用に、SQLite を起動せず追記と絞り込み読み出しだけ提供する。
/// </summary>
internal sealed class InMemoryAuditLog : IAuditLog
{
    private readonly List<AuditEntry> _entries = [];

    /// <inheritdoc />
    public Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entries.Add(entry);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public IReadOnlyList<AuditEntry> Query(int take = 200, DateTimeOffset? since = null, string? user = null, string? action = null)
        => _entries
            .AsEnumerable()
            .Reverse()
            .Where(e => since is null || e.Timestamp >= since)
            .Where(e => string.IsNullOrWhiteSpace(user) || (e.UserName?.Contains(user, StringComparison.OrdinalIgnoreCase) ?? false))
            .Where(e => string.IsNullOrWhiteSpace(action) || e.Action.Contains(action, StringComparison.OrdinalIgnoreCase))
            .Take(Math.Max(take, 1))
            .ToList();
}
