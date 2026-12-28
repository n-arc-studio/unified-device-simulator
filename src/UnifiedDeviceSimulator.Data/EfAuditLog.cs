using Microsoft.EntityFrameworkCore;
using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// <see cref="IAuditLog"/> の SQLite / EF Core 実装 (#72)。
/// </summary>
/// <remarks>
/// 産業用ホストは数か月止めっぱなしで動くため、保持件数に上限を置く。
/// 上限超過分は挿入のたびにまとめて古い行から削除する（毎回だと書き込みが 2 倍になるため、
/// <see cref="PruneInterval"/> 回に 1 回の間隔で間引く）。
/// </remarks>
public sealed class EfAuditLog : IAuditLog
{
    /// <summary>既定の保持件数。</summary>
    public const int DefaultRetention = 5000;

    /// <summary>この回の挿入ごとに保持上限まで間引く。</summary>
    private const int PruneInterval = 200;

    private readonly IDbContextFactory<SimulatorDbContext> _factory;
    private readonly int _retention;
    private int _sinceLastPrune;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="factory">データベースコンテキストのファクトリ</param>
    /// <param name="retention">保持する最大件数。これを超えた古い行を削除する。</param>
    public EfAuditLog(IDbContextFactory<SimulatorDbContext> factory, int retention = DefaultRetention)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentOutOfRangeException.ThrowIfLessThan(retention, 1);
        _factory = factory;
        _retention = retention;
    }

    /// <inheritdoc />
    public async Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        db.AuditLogs.Add(ToEntity(entry));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (Interlocked.Increment(ref _sinceLastPrune) >= PruneInterval)
        {
            Interlocked.Exchange(ref _sinceLastPrune, 0);
            await PruneAsync(db, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<AuditEntry> Query(int take = 200, DateTimeOffset? since = null, string? user = null, string? action = null)
    {
        using var db = _factory.CreateDbContext();
        var query = db.AuditLogs.AsNoTracking();

        // SQLite の DateTimeOffset は TEXT 比較になるため、必ず UTC に揃えてから比較する。
        if (since is not null)
        {
            var sinceUtc = since.Value.ToUniversalTime();
            query = query.Where(x => x.Timestamp >= sinceUtc);
        }

        if (!string.IsNullOrWhiteSpace(user))
        {
            query = query.Where(x => x.UserName != null && x.UserName.Contains(user));
        }

        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(x => x.Action.Contains(action));
        }

        return query
            .OrderByDescending(x => x.Id)
            .Take(Math.Clamp(take, 1, 5000))
            .AsEnumerable()
            .Select(ToDto)
            .ToList();
    }

    private async Task PruneAsync(SimulatorDbContext db, CancellationToken cancellationToken)
    {
        // 主キーが単調増加なので、最大 ID から保持件数を引いた位置以下をまとめて消す。
        var maxId = await db.AuditLogs.MaxAsync(x => (long?)x.Id, cancellationToken).ConfigureAwait(false);
        if (maxId is null)
        {
            return;
        }

        var cutoff = maxId.Value - _retention;
        if (cutoff > 0)
        {
            await db.AuditLogs.Where(x => x.Id <= cutoff).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static AuditLogEntity ToEntity(AuditEntry entry) => new()
    {
        Timestamp = entry.Timestamp.ToUniversalTime(),
        UserId = entry.UserId,
        UserName = entry.UserName,
        Action = entry.Action,
        Target = entry.Target,
        Detail = entry.Detail,
        RemoteIp = entry.RemoteIp,
        Success = entry.Success,
    };

    private static AuditEntry ToDto(AuditLogEntity row) => new()
    {
        Id = row.Id,
        Timestamp = row.Timestamp,
        UserId = row.UserId,
        UserName = row.UserName,
        Action = row.Action,
        Target = row.Target,
        Detail = row.Detail,
        RemoteIp = row.RemoteIp,
        Success = row.Success,
    };
}
