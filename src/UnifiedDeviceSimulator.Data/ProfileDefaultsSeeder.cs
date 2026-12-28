using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Hosting;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// 空のデータベースへ既定のシミュレータ構成を一度だけ投入する (#71)。
/// 従来はフロントが <c>localStorage</c> が空のたびに <c>defaultProfiles</c> を作っていたが、
/// サーバー側へ移した後は「意図的に空」状態と区別する必要があるためマーカーで制御する。
/// </summary>
public static class ProfileDefaultsSeeder
{
    /// <summary>マーカーテーブルで使うキー。</summary>
    public const string MarkerKey = "profile-defaults";

    /// <summary>
    /// 構成一覧が空でかつ未投入のときだけ既定構成を書き込む。
    /// </summary>
    /// <param name="db">対象のデータベースコンテキスト</param>
    /// <param name="logger">進捗を書き出すロガー。null なら出力しない。</param>
    /// <param name="cancellationToken">取り消しトークン</param>
    /// <returns>投入を行った場合は true。</returns>
    public static async Task<bool> SeedIfNeededAsync(
        SimulatorDbContext db,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        if (await db.ImportMarkers.FindAsync([MarkerKey], cancellationToken).ConfigureAwait(false) is not null)
        {
            return false;
        }

        if (await db.SimulatorProfiles.AsNoTracking().AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            // 既に構成がある＝新しい方式で保存済み。二度と既定値を混ぜない。
            await MarkAsync(db, logger, cancellationToken).ConfigureAwait(false);
            return false;
        }

        var defaults = SimulatorProfile.CreateDefaults();
        foreach (var profile in defaults)
        {
            db.SimulatorProfiles.Add(new SimulatorProfileEntity
            {
                Id = profile.Id,
                Protocol = profile.Protocol,
                Series = profile.Series,
                Tcp = profile.Tcp,
                Udp = profile.Udp,
                Position = profile.Position,
            });
        }

        await MarkAsync(db, logger, cancellationToken).ConfigureAwait(false);
        logger?.LogInformation("既定のシミュレータ構成 {Count} 件をデータベースへ投入しました", defaults.Count);
        return true;
    }

    private static async Task MarkAsync(SimulatorDbContext db, ILogger? logger, CancellationToken cancellationToken)
    {
        db.ImportMarkers.Add(new ImportMarkerEntity
        {
            Key = MarkerKey,
            SourcePath = "SimulatorProfile.CreateDefaults",
            ImportedAt = DateTimeOffset.UtcNow.ToString("O"),
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: 19 })
        {
            // 並列起動でマーカーが二重插入された程度は致命的ではない。
            logger?.LogDebug("既定構成の投入マーカー書き込みに失敗しました（二重起動の可能性）: {Message}", ex.Message);
        }
    }
}
