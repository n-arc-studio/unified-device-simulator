using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UnifiedDeviceSimulator.Hosting;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// <see cref="IProfileStore"/> の SQLite / EF Core 実装 (#70)。
/// 一覧ごと置換する。既存行の削除は同時実行トークン付きの DELETE になるため、
/// 読み取り後に他クライアントが同じ行を編集していれば 409 相当になる。
/// </summary>
public sealed class EfProfileStore : IProfileStore
{
    private readonly IDbContextFactory<SimulatorDbContext> _factory;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="factory">データベースコンテキストのファクトリ</param>
    public EfProfileStore(IDbContextFactory<SimulatorDbContext> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
    }

    /// <inheritdoc />
    public IReadOnlyList<SimulatorProfile> Get()
    {
        using var db = _factory.CreateDbContext();
        return db.SimulatorProfiles.AsNoTracking()
            .OrderBy(x => x.Position)
            .ThenBy(x => x.Id)
            .AsEnumerable()
            .Select(ToDto)
            .ToList();
    }

    /// <inheritdoc />
    public IReadOnlyList<SimulatorProfile> Set(IReadOnlyList<SimulatorProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        Validate(profiles);

        using var db = _factory.CreateDbContext();
        // 一覧ごと置換といっても、行を全削除して再追加すると同一 ID の DELETE より先に
        // INSERT が走るため主キー制約で失敗する。既存行は更新し、増減だけを反映する。
        var remaining = db.SimulatorProfiles.ToDictionary(x => x.Id, StringComparer.Ordinal);

        var position = 0;
        foreach (var profile in profiles)
        {
            if (remaining.TryGetValue(profile.Id, out var row))
            {
                remaining.Remove(profile.Id);
                row.Protocol = profile.Protocol;
                row.Series = profile.Series;
                row.Tcp = profile.Tcp;
                row.Udp = profile.Udp;
                row.Position = position++;
                continue;
            }

            var entity = ToEntity(profile);
            entity.Position = position++;
            db.SimulatorProfiles.Add(entity);
        }

        foreach (var stale in remaining.Values)
        {
            db.SimulatorProfiles.Remove(stale);
        }

        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrentUpdateException(
                "シミュレータ構成が他のクライアントによって更新されました。最新の一覧を取得してから再度保存してください", ex);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            // 主キー重複は、同一 ID を持つ行を他クライアントが同時に追加した場合に起こる。
            throw new ConcurrentUpdateException(
                "同じ ID のシミュレータ構成が同時に追加されました。最新の一覧を取得してから再度保存してください", ex);
        }

        return Get();
    }

    /// <inheritdoc />
    public IReadOnlyList<SimulatorProfile> Reset() => Set(SimulatorProfile.CreateDefaults());

    private static void Validate(IReadOnlyList<SimulatorProfile> profiles)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in profiles)
        {
            if (string.IsNullOrWhiteSpace(profile.Id))
            {
                throw new ArgumentException("シミュレータ構成に ID が指定されていません", nameof(profiles));
            }

            if (!seen.Add(profile.Id))
            {
                throw new ArgumentException($"シミュレータ構成の ID が重複しています: {profile.Id}", nameof(profiles));
            }

            if (profile.Tcp is < 0 or > 65535)
            {
                throw new ArgumentOutOfRangeException(nameof(profiles), $"TCP ポートが範囲外です: {profile.Tcp}");
            }

            if (profile.Udp is < 0 or > 65535)
            {
                throw new ArgumentOutOfRangeException(nameof(profiles), $"UDP ポートが範囲外です: {profile.Udp}");
            }
        }
    }

    private static SimulatorProfileEntity ToEntity(SimulatorProfile profile) => new()
    {
        Id = profile.Id,
        Protocol = profile.Protocol,
        Series = profile.Series,
        Tcp = profile.Tcp,
        Udp = profile.Udp,
        Position = profile.Position,
    };

    private static SimulatorProfile ToDto(SimulatorProfileEntity row) => new()
    {
        Id = row.Id,
        Protocol = row.Protocol,
        Series = row.Series,
        Tcp = row.Tcp,
        Udp = row.Udp,
        Position = row.Position,
    };
}
