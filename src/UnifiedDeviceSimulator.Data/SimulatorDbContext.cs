using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using UnifiedDeviceSimulator.Hosting;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// アプリ設定・シミュレータ構成・ユーザー情報をまとめる 1 データベース (#70)。
/// JSON ファイル時代の「読み込み → 全置換」による失われた更新を、
/// 全エンティティの楽観同時実行トークンで防ぐ。
/// </summary>
public class SimulatorDbContext : IdentityDbContext<ApplicationUser, IdentityRole, string>
{
    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="options">EF Core のオプション。SQLite プロバイダを想定する。</param>
    public SimulatorDbContext(DbContextOptions<SimulatorDbContext> options)
        : base(options)
    {
    }

    /// <summary>アプリ設定の 1 行ドキュメント。</summary>
    public DbSet<AppSettingsEntity> AppSettings => Set<AppSettingsEntity>();

    /// <summary>ダッシュボードに登録するシミュレータ構成。</summary>
    public DbSet<SimulatorProfileEntity> SimulatorProfiles => Set<SimulatorProfileEntity>();

    /// <summary>ダッシュボードで編集する値の自動変化ルール (#76)。</summary>
    public DbSet<DynamicRuleEntity> DynamicRules => Set<DynamicRuleEntity>();

    /// <summary>旧設定ファイルの取り込み済みマーカー。</summary>
    public DbSet<ImportMarkerEntity> ImportMarkers => Set<ImportMarkerEntity>();

    /// <summary>監査ログ (#72)。「誰がいつ何をしたか」。</summary>
    public DbSet<AuditLogEntity> AuditLogs => Set<AuditLogEntity>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AppSettingsEntity>(e =>
        {
            e.ToTable("AppSettings");
            e.HasKey(x => x.Id);
            // 1 行ドキュメントなので主キーは固定値。自動払い出しに任せると
            // 削除→再作成で Id がズレて「設定が消えた」ように見える。
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.RestApiBaseUrl).HasMaxLength(256).IsRequired();
            e.Property(x => x.HubUrl).HasMaxLength(256).IsRequired();
            e.Property(x => x.LogLevel).HasMaxLength(32).IsRequired();
            e.Property(x => x.EnabledProtocols).HasMaxLength(512).IsRequired();
            e.Property(x => x.OpcUaJson).IsRequired();
            Concurrency(e);
        });

        builder.Entity<SimulatorProfileEntity>(e =>
        {
            e.ToTable("SimulatorProfiles");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(128);
            e.Property(x => x.Protocol).HasMaxLength(64).IsRequired();
            e.Property(x => x.Series).HasMaxLength(128);
            e.HasIndex(x => x.Position);
            Concurrency(e);
        });

        builder.Entity<DynamicRuleEntity>(e =>
        {
            e.ToTable("DynamicRules");
            // ルール ID は構成内で一意。サロゲートキーにすると GUI 側の「同一 ID を送る」
            // 操作が重複行になり、起動時にどちらが勝つか決まらない。
            e.HasKey(x => new { x.ProfileId, x.RuleId });
            e.Property(x => x.ProfileId).HasMaxLength(128);
            e.Property(x => x.RuleId).HasMaxLength(128);
            e.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            e.Property(x => x.DeviceType).HasMaxLength(16).IsRequired();
            e.Property(x => x.Params).IsRequired();
            e.HasIndex(x => new { x.ProfileId, x.Position });
            // 構成行を消せば挙動設定も残らないようにする。孤児ルールは起動時に注入されないため、
            // 画面に出ないまま走り続けるいちばん厄介な状態になる。
            e.HasOne(x => x.Profile)
                .WithMany()
                .HasForeignKey(x => x.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);
            Concurrency(e);
        });

        builder.Entity<ImportMarkerEntity>(e =>
        {
            e.ToTable("ImportMarkers");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(64);
            e.Property(x => x.SourcePath).HasMaxLength(1024).IsRequired();
            e.Property(x => x.ImportedAt).HasMaxLength(40).IsRequired();
        });

        builder.Entity<AuditLogEntity>(e =>
        {
            e.ToTable("AuditLogs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.UserId).HasMaxLength(64);
            e.Property(x => x.UserName).HasMaxLength(256);
            e.Property(x => x.Action).HasMaxLength(256).IsRequired();
            e.Property(x => x.Target).HasMaxLength(512);
            e.Property(x => x.Detail).HasMaxLength(1024);
            e.Property(x => x.RemoteIp).HasMaxLength(64);
            // Id は rowid 別名なので、新しい順の読み出しは主キーインデックスで足りる。
        });
    }

    /// <summary>
    /// 保存直前に、変更された行の同時実行トークンを新しい GUID へ差し替える (#70)。
    /// SQLite には自動生成の <c>rowversion</c> が無いため、ここで手当てする。
    /// </summary>
    /// <inheritdoc />
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        TouchRowVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <inheritdoc />
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        TouchRowVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private static void Concurrency<TEntity>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> e)
        where TEntity : class, IRowVersioned
    {
        e.Property(x => x.RowVersion).IsConcurrencyToken();
    }

    private void TouchRowVersions()
    {
        foreach (var entry in ChangeTracker.Entries<IRowVersioned>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Entity.RowVersion = Guid.NewGuid();
            }
        }
    }
}
