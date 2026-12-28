using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Hosting;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// <see cref="IProfileStore"/> の SQLite / EF Core 実装 (#70)。
/// 一覧ごと置換する。既存行の削除は同時実行トークン付きの DELETE になるため、
/// 読み取り後に他クライアントが同じ行を編集していれば 409 相当になる。
/// </summary>
public sealed class EfProfileStore : IProfileStore
{
    /// <summary>
    /// <c>Params</c> JSON の読み書き設定。インバリアントカルチャ依存を避け、
    /// 数値は常にカルチャ非依存の形式で保存する。
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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

    /// <inheritdoc />
    public IReadOnlyList<DynamicValueRule>? GetDynamics(string profileId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);

        using var db = _factory.CreateDbContext();
        if (!db.SimulatorProfiles.Any(x => x.Id == profileId))
        {
            return null;
        }

        return db.DynamicRules.AsNoTracking()
            .Where(x => x.ProfileId == profileId)
            .OrderBy(x => x.Position)
            .ThenBy(x => x.RuleId)
            .AsEnumerable()
            .Select(ToRule)
            .ToList();
    }

    /// <inheritdoc />
    public IReadOnlyList<DynamicValueRule>? ReplaceDynamics(string profileId, IEnumerable<DynamicValueRule> rules)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        ArgumentNullException.ThrowIfNull(rules);

        // 正規化しないと ResolvedId が決まらず、主キー決定的に保存できない。
        var incoming = rules.Select(static r => r.Normalize()).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in incoming)
        {
            if (!seen.Add(rule.ResolvedId))
            {
                throw new ArgumentException($"ルール ID が重複しています: {rule.ResolvedId}", nameof(rules));
            }
        }

        using var db = _factory.CreateDbContext();
        if (!db.SimulatorProfiles.Any(x => x.Id == profileId))
        {
            return null;
        }

        // 一覧ごと置換でも行を全削除→再追加はできない（同一主キーの DELETE より先に INSERT が走る）。
        var remaining = db.DynamicRules
            .Where(x => x.ProfileId == profileId)
            .ToDictionary(x => x.RuleId, StringComparer.OrdinalIgnoreCase);

        var position = 0;
        foreach (var rule in incoming)
        {
            var id = rule.ResolvedId;
            if (remaining.TryGetValue(id, out var row))
            {
                remaining.Remove(id);
                ApplyRule(row, rule, position++);
                continue;
            }

            db.DynamicRules.Add(ToEntity(profileId, rule, position++));
        }

        foreach (var stale in remaining.Values)
        {
            db.DynamicRules.Remove(stale);
        }

        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrentUpdateException(
                "値の自動変化ルールが他のクライアントによって更新されました。最新の一覧を取得してから再度保存してください", ex);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            throw new ConcurrentUpdateException(
                "同じ ID の値の自動変化ルールが同時に追加されました。最新の一覧を取得してから再度保存してください", ex);
        }

        return GetDynamics(profileId)!;
    }

    /// <inheritdoc />
    public DynamicRuleOutcome SetDynamicEnabled(string profileId, string ruleId, bool enabled)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);

        using var db = _factory.CreateDbContext();
        var row = db.DynamicRules.FirstOrDefault(x => x.ProfileId == profileId && x.RuleId == ruleId);
        if (row is null)
        {
            return ProfileExists(db, profileId) ? DynamicRuleOutcome.RuleNotFound : DynamicRuleOutcome.ProfileNotFound;
        }

        row.Enabled = enabled;
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrentUpdateException(
                "値の自動変化ルールが他のクライアントによって更新されました。最新の一覧を取得してから再度保存してください", ex);
        }

        return DynamicRuleOutcome.Updated;
    }

    /// <inheritdoc />
    public DynamicRuleOutcome RemoveDynamic(string profileId, string ruleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);

        using var db = _factory.CreateDbContext();
        var row = db.DynamicRules.FirstOrDefault(x => x.ProfileId == profileId && x.RuleId == ruleId);
        if (row is null)
        {
            return ProfileExists(db, profileId) ? DynamicRuleOutcome.RuleNotFound : DynamicRuleOutcome.ProfileNotFound;
        }

        db.DynamicRules.Remove(row);
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrentUpdateException(
                "値の自動変化ルールが他のクライアントによって更新されました。最新の一覧を取得してから再度保存してください", ex);
        }

        return DynamicRuleOutcome.Updated;
    }

    private static bool ProfileExists(SimulatorDbContext db, string profileId) =>
        db.SimulatorProfiles.Any(x => x.Id == profileId);

    private static void ApplyRule(DynamicRuleEntity row, DynamicValueRule rule, int position)
    {
        row.RuleId = rule.ResolvedId;
        row.Kind = rule.Mode;
        row.DeviceType = rule.Type;
        row.Address = rule.Address;
        row.IntervalMs = rule.IntervalMs;
        row.Params = SerializeParams(rule);
        row.Enabled = rule.Enabled;
        row.Position = position;
    }

    private static DynamicRuleEntity ToEntity(string profileId, DynamicValueRule rule, int position)
    {
        var entity = new DynamicRuleEntity
        {
            ProfileId = profileId,
            RuleId = rule.ResolvedId,
        };
        ApplyRule(entity, rule, position);
        return entity;
    }

    private static string SerializeParams(DynamicValueRule rule) =>
        JsonSerializer.Serialize(
            new RuleParams
            {
                Step = rule.Step,
                Min = rule.Min,
                Max = rule.Max,
                Wrap = rule.Wrap,
                Format = rule.Format,
                Size = rule.Size,
                ByteOrder = rule.ByteOrder,
                Values = rule.Values,
                PeriodMs = rule.PeriodMs,
                Initial = rule.Initial,
            },
            JsonOptions);

    private static DynamicValueRule ToRule(DynamicRuleEntity row)
    {
        var parameters = DeserializeParams(row.Params);
        return new DynamicValueRule
        {
            Id = row.RuleId,
            Type = row.DeviceType,
            Address = row.Address,
            Mode = row.Kind,
            IntervalMs = row.IntervalMs,
            Step = parameters.Step,
            Min = parameters.Min,
            Max = parameters.Max,
            Wrap = parameters.Wrap,
            Format = parameters.Format,
            Size = parameters.Size,
            ByteOrder = parameters.ByteOrder,
            Values = [.. parameters.Values],
            PeriodMs = parameters.PeriodMs,
            Initial = parameters.Initial,
            Enabled = row.Enabled,
        };
    }

    private static RuleParams DeserializeParams(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new RuleParams();
        }

        try
        {
            return JsonSerializer.Deserialize<RuleParams>(json, JsonOptions) ?? new RuleParams();
        }
        catch (JsonException)
        {
            // 手編集や旧バージョンの残骸で読めない場合も、一覧が真っ白になるよりマシな
            // 既定値で返す。保存し直せば正規の JSON になる。
            return new RuleParams();
        }
    }

    /// <summary>
    /// 一覧やクエリに使わない種別固有パラメータだけをまとめた JSON の形 (#76)。
    /// </summary>
    private sealed class RuleParams
    {
        [JsonPropertyName("step")]
        public double Step { get; set; } = 1d;

        [JsonPropertyName("min")]
        public double Min { get; set; }

        [JsonPropertyName("max")]
        public double Max { get; set; } = 65535d;

        [JsonPropertyName("wrap")]
        public bool Wrap { get; set; } = true;

        [JsonPropertyName("format")]
        public string? Format { get; set; }

        [JsonPropertyName("size")]
        public int? Size { get; set; }

        [JsonPropertyName("byteOrder")]
        public string? ByteOrder { get; set; }

        [JsonPropertyName("values")]
        public List<double> Values { get; set; } = [];

        [JsonPropertyName("periodMs")]
        public int PeriodMs { get; set; } = 10_000;

        [JsonPropertyName("initial")]
        public double? Initial { get; set; }
    }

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
