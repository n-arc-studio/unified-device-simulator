using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UnifiedDeviceSimulator.Hosting;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// <see cref="IAppSettingsStore"/> の SQLite / EF Core 実装 (#70)。
/// 設定は常に 1 行。読み取りは毎回データベースから取得し、
/// 書き込みは楽観同時実行トークン付きの UPDATE で「黙って上書き」を防ぐ。
/// </summary>
public sealed class EfAppSettingsStore : IAppSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IDbContextFactory<SimulatorDbContext> _factory;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="factory">データベースコンテキストのファクトリ</param>
    public EfAppSettingsStore(IDbContextFactory<SimulatorDbContext> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
    }

    /// <inheritdoc />
    public UiSettings Get()
    {
        using var db = _factory.CreateDbContext();
        var row = db.AppSettings.AsNoTracking().FirstOrDefault(x => x.Id == AppSettingsEntity.SingletonId);
        return row is null ? new UiSettings() : ToDto(row);
    }

    /// <inheritdoc />
    public UiSettings Set(UiSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Validate(settings);

        using var db = _factory.CreateDbContext();
        var row = db.AppSettings.Find(AppSettingsEntity.SingletonId);
        if (row is null)
        {
            row = new AppSettingsEntity { Id = AppSettingsEntity.SingletonId };
            db.AppSettings.Add(row);
        }

        // クライアントが返してきたトークンを EF の「読み取り時値」として注入する。
        // これで UPDATE の WHERE 条件がその値になり、途中で他プロセスが保存していれば
        // 0 行更新 → DbUpdateConcurrencyException となる（チェックと保存に隙間が無い）。
        if (row.Id == AppSettingsEntity.SingletonId && TryParseRevision(settings.Revision, out var expected))
        {
            db.Entry(row).Property(x => x.RowVersion).OriginalValue = expected;
        }

        Apply(row, settings);

        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrentUpdateException(
                "設定が他のクライアントによって更新されました。最新の設定を取得してから再度保存してください", ex);
        }

        return ToDto(row);
    }

    /// <inheritdoc />
    public UiSettings Reset() => Set(new UiSettings());

    private static void Validate(UiSettings settings)
    {
        if (settings.RefreshIntervalMs < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "更新間隔は 1ms 以上を指定してください");
        }

        if (settings.LogBufferLimit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "ログバッファ上限は 1 以上を指定してください");
        }

        if (settings.OpcUa.Port is < 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "OPC UA ポートは 0〜65535 で指定してください");
        }

        if (settings.OpcUa.Range < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "OPC UA の公開アドレス数は 1 以上を指定してください");
        }
    }

    private static void Apply(AppSettingsEntity row, UiSettings settings)
    {
        row.AutoRefresh = settings.AutoRefresh;
        row.RefreshIntervalMs = settings.RefreshIntervalMs;
        row.LogBufferLimit = settings.LogBufferLimit;
        row.RestoreOnStartup = settings.RestoreOnStartup;
        row.RestApiBaseUrl = settings.RestApiBaseUrl;
        row.HubUrl = settings.HubUrl;
        row.LogLevel = settings.LogLevel;
        row.EnabledProtocols = string.Join(',', settings.EnabledProtocols);
        row.OpcUaJson = JsonSerializer.Serialize(settings.OpcUa, SerializerOptions);
    }

    private static bool TryParseRevision(string? revision, out Guid value)
    {
        if (string.IsNullOrWhiteSpace(revision))
        {
            value = Guid.Empty;
            return false;
        }

        // クライアントがエスケープ付きで送ってくる場合があるため、引用符と "W/" 接頭辞は落として扱う。
        var raw = revision.Trim().Trim('"');
        if (raw.StartsWith("W/", StringComparison.Ordinal))
        {
            raw = raw[2..];
        }

        return Guid.TryParse(raw, out value);
    }

    private static UiSettings ToDto(AppSettingsEntity row) => new()
    {
        AutoRefresh = row.AutoRefresh,
        RefreshIntervalMs = row.RefreshIntervalMs,
        LogBufferLimit = row.LogBufferLimit,
        RestoreOnStartup = row.RestoreOnStartup,
        RestApiBaseUrl = row.RestApiBaseUrl,
        HubUrl = row.HubUrl,
        LogLevel = row.LogLevel,
        EnabledProtocols = row.EnabledProtocols
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList(),
        OpcUa = DeserializeOpcUa(row.OpcUaJson),
        Revision = row.RowVersion.ToString("N"),
    };

    private static OpcUaSettings DeserializeOpcUa(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<OpcUaSettings>(json, SerializerOptions) ?? new OpcUaSettings();
        }
        catch (JsonException)
        {
            // 過去に書き込んだ JSON が壊れていても起動は止めない（旧ストアと同じ方針）。
            return new OpcUaSettings();
        }
    }
}
