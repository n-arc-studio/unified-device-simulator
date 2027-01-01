using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Simulators;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// 起動中のシミュレータ群を管理する (#29)。
/// 起動・停止・一覧・デバイス読み書き・シナリオ適用を、GUI に依存せず提供する。
/// </summary>
public sealed class SimulatorManager : IAsyncDisposable
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private readonly IProfileStore? _profiles;
    private readonly ConcurrentDictionary<string, RunningSimulator> _running = new();
    private readonly ConcurrentDictionary<string, SimulationScenario> _appliedScenarios = new();
    private readonly object _statsLock = new();
    private long _lastSampleOps;
    private DateTime _lastSampleAt = DateTime.UtcNow;
    private int _counter;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="loggerFactory">ロガーファクトリ</param>
    /// <param name="profiles">
    /// ダッシュボード構成のストア (#76)。指定すると、構成に保存された値の自動変化ルールが
    /// 起動時に注入され、実行中の変更が永続ルールへ書き戻される。
    /// 未指定（ヘッドレス単体運用やテスト）では従来通りメモリ上のみ。
    /// </param>
    public SimulatorManager(ILoggerFactory loggerFactory, IProfileStore? profiles = null)
    {
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = loggerFactory.CreateLogger<SimulatorManager>();
        _profiles = profiles;
    }

    /// <summary>
    /// シミュレータの起動・停止が発生したときに通知される (#47)。
    /// OPC UA ゲートウェイのように起動中のシミュレータ全体を外部へ公開する側が購読する。
    /// ハンドラ内の例外は呼び出し元へ伝播させず、ログに残すだけにする。
    /// </summary>
    public event EventHandler<SimulatorChangedEventArgs>? SimulatorsChanged;

    /// <summary>起動中のシミュレータ一覧を取得する。</summary>
    public IReadOnlyList<RunningSimulatorInfo> List() =>
        _running.Values
            .Select(static s => s.ToInfo())
            .OrderBy(static i => i.Id, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// 起動中シミュレータの実体を取得する (#47)。
    /// デバイス値を外部プロトコルへ中継する側（OPC UA ゲートウェイなど）が、
    /// 一覧のメタ情報では得られない実インスタンスを必要とするためだけに公開している。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <returns>起動中の実体。見つからなければ null。</returns>
    public IDeviceSimulator? GetRunning(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return _running.TryGetValue(id, out var entry) ? entry.Simulator : null;
    }

    /// <summary>
    /// 設定に基づきシミュレータを 1 つ起動する。
    /// </summary>
    /// <param name="config">シミュレータ設定</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <returns>起動したシミュレータの情報（ID を含む）</returns>
    /// <exception cref="SimulatorEndpointInUseException">
    /// 要求したポートが既に他のシミュレータへ割り当てられている場合、
    /// もしくは他プロセスにバインドできず起動できなかった場合
    /// </exception>
    public async Task<RunningSimulatorInfo> StartAsync(SimulatorConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        EnsurePortsAvailable(config);

        var simulator = SimulatorFactory.Create(config, _loggerFactory);
        var registered = false;
        var startedId = (string?)null;
        try
        {
            await StartTransportAsync(simulator, config, cancellationToken).ConfigureAwait(false);

            // DeviceSimulatorBase はバインド失敗を例外にせずログのみで戻ってくるため、ここで稼働状態を
            // 検証する。検証を省くと、一覧に「動かない行」が居座り同一エンドポイントの重複に見える。
            if (!simulator.IsRunning)
            {
                throw new SimulatorEndpointInUseException(
                    $"ポートをバインドできませんでした（他プロセスが使用中の可能性が高い）: {DescribeEndpoints(config)}");
            }

            var id = GenerateId(config.Protocol);
            var entry = new RunningSimulator(id, config, simulator)
            {
                ProfileId = ResolveProfileId(config),
            };
            _running[id] = entry;
            registered = true;
            startedId = id;

            if (!string.IsNullOrWhiteSpace(config.Scenario))
            {
                ApplyScenarioTo(id, config.Scenario!);
            }

            // シナリオ記載の dynamics より後に適用するので、同一 ID は simulator.json 側が優先される (#50)。
            if (config.Dynamics.Count > 0)
            {
                UpsertDynamics(id, config.Dynamics);
            }

            // さらにその後に適用するので、同一 ID はダッシュボードで編集した永続ルールが最優先になる (#76)。
            if (entry.ProfileId is not null)
            {
                var persisted = _profiles!.GetDynamics(entry.ProfileId);
                if (persisted is { Count: > 0 })
                {
                    UpsertDynamics(id, persisted);
                }
            }

            _logger.LogInformation(
                "シミュレータを開始しました: {Id} ({Protocol}) TCP={Tcp} UDP={Udp}",
                id, config.Protocol, config.Tcp, config.Udp);

            var info = entry.ToInfo();
            startedId = null;
            RaiseChanged(info, SimulatorChangeKind.Started);
            return info;
        }
        finally
        {
            // 登録後に失敗した場合（存在しないシナリオなど）、起動済み行を残さない (#101)。
            // 行が残ると「一覧には出ているのに値が適用されていない」状態が居座り、
            // 同じポートを再要求するとポート競合で再起動できなくなる。
            if (startedId is not null)
            {
                _running.TryRemove(startedId, out _);
                _appliedScenarios.TryRemove(startedId, out _);
                registered = false;
            }

            if (!registered)
            {
                await ReleaseAsync(simulator).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 起動済みシミュレータと同じ TCP / UDP ポートを要求していないか検証する。
    /// 重複を許すと後から起動した側がバインドに失敗し、同一エンドポイントの行が一覧に並ぶ。
    /// </summary>
    private void EnsurePortsAvailable(SimulatorConfig config)
    {
        foreach (var existing in _running.Values)
        {
            var tcpConflict = config.Tcp is > 0 && existing.Config.Tcp == config.Tcp;
            var udpConflict = config.Udp is > 0 && existing.Config.Udp == config.Udp;
            if (!tcpConflict && !udpConflict)
            {
                continue;
            }

            throw new SimulatorEndpointInUseException(
                $"ポートがシミュレータ {existing.Id}（{DescribeEndpoints(existing.Config)}）へ既に割り当てられています。先に停止してください。");
        }
    }

    private static string DescribeEndpoints(SimulatorConfig config)
    {
        var parts = new List<string>(2);
        if (config.Tcp.HasValue)
        {
            parts.Add($"TCP {config.Tcp.Value}");
        }

        if (config.Udp.HasValue)
        {
            parts.Add($"UDP {config.Udp.Value}");
        }

        return parts.Count > 0 ? string.Join(" / ", parts) : "自動払い出し";
    }

    /// <summary>起動に失敗したシミュレータが確保したリソースを解放する。</summary>
    private async Task ReleaseAsync(IDeviceSimulator simulator)
    {
        try
        {
            await simulator.StopAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "起動に失敗したシミュレータの停止中にエラー");
        }

        switch (simulator)
        {
            case IAsyncDisposable asyncDisposable:
                await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                break;
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }
    }

    /// <summary>
    /// 指定 ID のシミュレータを停止・破棄する。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <returns>停止できた場合 true、見つからなかった場合 false</returns>
    public async Task<bool> StopAsync(string id)
    {
        if (!_running.TryRemove(id, out var entry))
        {
            return false;
        }

        await entry.Simulator.StopAsync();
        _appliedScenarios.TryRemove(id, out _);
        _logger.LogInformation("シミュレータを停止しました: {Id}", id);
        RaiseChanged(entry.ToInfo(), SimulatorChangeKind.Stopped);
        return true;
    }

    /// <summary>
    /// 1 回のアクセスで許す最大ワード数。`size` はクエリ文字列なので、
    /// 巨大値でメモリを確保されないよう上限を設ける (#74)。
    /// </summary>
    public const int MaxAccessWords = 256;

    /// <summary>
    /// バルク読み 1 回で許す項目数。監視アドレス一覧やメモリマップのウィンドウ読みは
    /// 数百〜数千件になるため、1 往復で解決できる程度に上限を設ける (#131)。
    /// </summary>
    public const int MaxBulkReadItems = 5000;

    /// <summary>
    /// デバイス値を読み取る。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <param name="type">デバイスタイプ（例: "D"）</param>
    /// <param name="address">アドレス番号</param>
    /// <param name="size">アクセスサイズ（ワード単位）</param>
    /// <returns>読み取り結果。シミュレータが見つからない場合は null</returns>
    public DeviceSnapshot? Read(string id, string type, int address, int size = 1)
    {
        if (!_running.TryGetValue(id, out var entry))
        {
            return null;
        }

        var words = Math.Clamp(size, 1, MaxAccessWords);
        return DeviceSnapshot.From(id, type, address, words, ReadBytes(entry.Simulator, type, address, words));
    }

    /// <summary>
    /// 複数の読み取り範囲を 1 回の呼び出しで解決する (#131)。
    /// 監視ポーリングは監視アドレスぶん、メモリマップのウィンドウ読み（#138）はページぶんを
    /// 1 往復で読むため、両方で共用する。結果は要求と同じ順序・同じ件数で返り、
    /// 未設定の範囲は <see cref="DeviceSnapshot"/> の <c>bytes</c> が空になる（1 件読みと同じ意味）。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <param name="items">読み取り範囲の一覧（要求順で結果を返す）</param>
    /// <returns>読み取り結果。シミュレータが見つからない場合は null</returns>
    public IReadOnlyList<DeviceSnapshot>? BulkRead(string id, IReadOnlyList<DeviceReadRequest> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (!_running.TryGetValue(id, out var entry))
        {
            return null;
        }

        var results = new List<DeviceSnapshot>(items.Count);
        foreach (var item in items)
        {
            var words = Math.Clamp(item.Size, 1, MaxAccessWords);
            var bytes = ReadBytes(entry.Simulator, item.Type, item.Address, words);
            results.Add(DeviceSnapshot.From(id, item.Type, item.Address, words, bytes));
        }

        return results;
    }

    /// <summary>
    /// 1 件の読み取り範囲を実シミュレータからバイト列として取り出す (#131 で読み 1 件とバルク読みで共用)。
    /// </summary>
    private static byte[]? ReadBytes(IDeviceSimulator simulator, string type, int address, int words)
    {
        // size > 1 のとき GetDeviceValue だと先頭ワードしか返らず 32bit 値が潰れるため、
        // 語単位アクセスへ切り替える (#74)。語単位非対応の実装は従来どおり先頭語のみ。
        return words == 1
            ? simulator.GetDeviceValue(new DeviceAddress(type, address, words))
            : simulator is DeviceSimulatorBase worded
                ? worded.GetDeviceWords(type, address, words)
                : simulator.GetDeviceValue(new DeviceAddress(type, address, words));
    }

    /// <summary>
    /// デバイス値を設定する。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <param name="type">デバイスタイプ</param>
    /// <param name="address">アドレス番号</param>
    /// <param name="value">設定するバイト列</param>
    /// <param name="size">アクセスサイズ（ワード単位）</param>
    /// <returns>設定できた場合 true、シミュレータが見つからない場合 false</returns>
    public bool Write(string id, string type, int address, byte[] value, int size = 1)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (!_running.TryGetValue(id, out var entry))
        {
            return false;
        }

        var words = Math.Clamp(size, 1, MaxAccessWords);
        // size とバイト長の不一致を吸収し、必ず words*2 バイト (ワード境界に揃う長さ) で
        // 保存する。不足はゼロ埋め、超過は切り捨て (#177)。
        var normalized = new byte[words * 2];
        Array.Copy(value, normalized, Math.Min(value.Length, normalized.Length));
        if (words == 1 || entry.Simulator is not DeviceSimulatorBase worded)
        {
            entry.Simulator.SetDeviceValue(new DeviceAddress(type, address, words), normalized);
        }
        else
        {
            // 語ごとに別キーを持つシミュレータでも 32bit 値が正しいアドレスへ届くようにする (#74)。
            worded.SetDeviceWords(type, address, normalized);
        }

        return true;
    }

    /// <summary>
    /// シナリオファイルを読み込み、指定シミュレータへ適用する。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <param name="path">シナリオファイルのパス</param>
    /// <exception cref="KeyNotFoundException">シミュレータが見つからない場合</exception>
    public void ApplyScenarioTo(string id, string path)
    {
        if (!_running.TryGetValue(id, out var entry))
        {
            throw new KeyNotFoundException($"シミュレータが見つかりません: {id}");
        }

        var scenario = ScenarioIO.LoadScenario(path);
        ScenarioIO.ApplyScenario(entry.Simulator, scenario);
        _appliedScenarios[id] = scenario;

        _logger.LogInformation(
            "シナリオ '{Name}' を適用しました: {Id}（{Count} デバイス）",
            scenario.Name, id, scenario.Devices.Count);
    }

    /// <summary>適用中のシナリオ一覧を取得する。</summary>
    public IReadOnlyList<ScenarioInfo> ListScenarios() =>
        _appliedScenarios
            .Select(kv => new ScenarioInfo(
                kv.Key,
                kv.Value.Name,
                kv.Value.Protocol,
                kv.Value.Devices.Count,
                DynamicCount(kv.Key)))
            .OrderBy(static s => s.SimulatorId, StringComparer.Ordinal)
            .ToList();

    // --- 値の自動変化（ダイナミクス） (#50) --------------------------------

    /// <summary>
    /// 起動中シミュレータに設定されたダイナミクスルールの一覧を取得する。
    /// </summary>
    /// <param name="simulatorId">対象シミュレータ ID。null または空なら全シミュレータ。</param>
    /// <returns>ルールと実行状態の一覧。ID 指定時に見つからなければ null。</returns>
    public IReadOnlyList<DynamicValueDto>? ListDynamics(string? simulatorId = null)
    {
        if (string.IsNullOrWhiteSpace(simulatorId))
        {
            return _running.Values
                .SelectMany(static e => Engines(e).Select(r => DynamicValueDto.From(e.Id, r)))
                .OrderBy(static d => d.SimulatorId, StringComparer.Ordinal)
                .ThenBy(static d => d.Id, StringComparer.Ordinal)
                .ToList();
        }

        if (!_running.TryGetValue(simulatorId, out var entry))
        {
            return null;
        }

        return Engines(entry)
            .Select(r => DynamicValueDto.From(entry.Id, r))
            .OrderBy(static d => d.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// シミュレータのダイナミクスルールをまとめて置き換える。
    /// 起動元のプロファイルが解決できる場合は、永続ルールへも同じ内容を書き戻す (#76)。
    /// </summary>
    /// <param name="simulatorId">対象シミュレータ ID</param>
    /// <param name="rules">新しいルール群。空なら全削除と同じ。</param>
    /// <returns>適用後の一覧。シミュレータが見つからなければ null</returns>
    /// <exception cref="ArgumentException">ルールが不正な場合</exception>
    /// <exception cref="ConcurrentUpdateException">永続ルールを他クライアントが先に更新していた場合</exception>
    public IReadOnlyList<DynamicValueDto>? ReplaceDynamics(string simulatorId, IEnumerable<DynamicValueRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        if (!_running.TryGetValue(simulatorId, out var entry))
        {
            return null;
        }

        var normalized = rules.Select(static r => r.Normalize()).ToList();
        var applied = RequireEngine(entry).Replace(normalized);
        PersistDynamics(entry);

        _logger.LogInformation(
            "ダイナミクスルールを {Count} 件適用しました: {Id}",
            applied.Count, simulatorId);

        return applied
            .Select(r => DynamicValueDto.From(simulatorId, r))
            .OrderBy(static d => d.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// ルールの有効 / 無効を切り替える。永続ルールにも反映する (#76)。
    /// </summary>
    /// <param name="simulatorId">対象シミュレータ ID</param>
    /// <param name="ruleId">ルール ID</param>
    /// <param name="enabled">有効にするか</param>
    /// <returns>切り替え結果。シミュレータまたはルールが見つからなければ false</returns>
    /// <exception cref="ConcurrentUpdateException">永続ルールを他クライアントが先に更新していた場合</exception>
    public bool SetDynamicEnabled(string simulatorId, string ruleId, bool enabled)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        if (!_running.TryGetValue(simulatorId, out var entry) || !RequireEngine(entry).SetEnabled(ruleId, enabled))
        {
            return false;
        }

        PersistDynamics(entry);
        return true;
    }

    /// <summary>
    /// ルールを 1 件削除する。永続ルールからも削除する (#76)。
    /// </summary>
    /// <param name="simulatorId">対象シミュレータ ID</param>
    /// <param name="ruleId">ルール ID</param>
    /// <returns>削除結果。シミュレータまたはルールが見つからなければ false</returns>
    /// <exception cref="ConcurrentUpdateException">永続ルールを他クライアントが先に更新していた場合</exception>
    public bool RemoveDynamic(string simulatorId, string ruleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        if (!_running.TryGetValue(simulatorId, out var entry) || !RequireEngine(entry).Remove(ruleId))
        {
            return false;
        }

        PersistDynamics(entry);
        return true;
    }

    /// <summary>
    /// シミュレータの全ダイナミクスルールを削除する。永続ルールからも削除する (#76)。
    /// </summary>
    /// <param name="simulatorId">対象シミュレータ ID</param>
    /// <returns>削除件数。シミュレータが見つからなければ null</returns>
    /// <exception cref="ConcurrentUpdateException">永続ルールを他クライアントが先に更新していた場合</exception>
    public int? ClearDynamics(string simulatorId)
    {
        if (!_running.TryGetValue(simulatorId, out var entry))
        {
            return null;
        }

        var cleared = RequireEngine(entry).Clear();
        PersistDynamics(entry);
        _logger.LogInformation("ダイナミクスルールを {Count} 件削除しました: {Id}", cleared, simulatorId);
        return cleared;
    }

    private void UpsertDynamics(string id, IEnumerable<DynamicValueRule> rules)
    {
        if (!_running.TryGetValue(id, out var entry))
        {
            return;
        }

        var engine = RequireEngine(entry);
        foreach (var rule in rules)
        {
            engine.Upsert(rule);
        }

        _logger.LogInformation("ダイナミクスルールを {Count} 件登録しました: {Id}", engine.Count, id);
    }

    /// <summary>
    /// 起動設定が参照するダッシュボード構成の ID を解決する (#76)。
    /// </summary>
    /// <param name="config">起動設定</param>
    /// <returns>構成 ID。ストア未設定や特定ができない場合は null</returns>
    /// <remarks>
    /// GUI からの起動は <see cref="SimulatorConfig.ProfileId"/> を直接送ってくる。
    /// <c>simulator.json</c> 由来の起動は ID を持たないため、プロトコル・シリーズ・ポートが
    /// すべて一致する構成がちょうど 1 件のときだけ同じ行とみなす。複数一致は推測しない。
    /// </remarks>
    private string? ResolveProfileId(SimulatorConfig config)
    {
        if (_profiles is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(config.ProfileId))
        {
            return config.ProfileId;
        }

        var matches = _profiles.Get()
            .Where(p => string.Equals(p.Protocol, config.Protocol, StringComparison.OrdinalIgnoreCase)
                     && string.Equals(p.Series ?? string.Empty, config.Series ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                     && p.Tcp == config.Tcp
                     && p.Udp == config.Udp)
            .Select(p => p.Id)
            .ToList();

        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>
    /// 実行中のダイナミクスルールを、起動元プロファイルの永続ルールへ書き戻す (#76)。
    /// 構成が解決できない場合（他クライアントや CLI からの起動、ストア未設定）は何もしない。
    /// </summary>
    /// <param name="entry">対象の起動中シミュレータ</param>
    /// <exception cref="ConcurrentUpdateException">永続ルールを他クライアントが先に更新していた場合</exception>
    private void PersistDynamics(RunningSimulator entry)
    {
        if (_profiles is null || entry.ProfileId is null)
        {
            return;
        }

        var rules = Engines(entry).Select(static r => r.Rule).ToList();
        if (_profiles.ReplaceDynamics(entry.ProfileId, rules) is null)
        {
            _logger.LogWarning(
                "ダイナミクスルールを保存できませんでした。起動後のプロファイルが消えています: {Id} → {ProfileId}",
                entry.Id, entry.ProfileId);
        }
    }

    private static IEnumerable<DynamicValueRuntime> Engines(RunningSimulator entry) =>
        entry.Simulator is DeviceSimulatorBase simulator ? simulator.ListDynamics() : [];

    private static DynamicValueEngine RequireEngine(RunningSimulator entry) =>
        (entry.Simulator as DeviceSimulatorBase)?.Dynamics ??
        throw new InvalidOperationException($"シミュレータ {entry.Id} は値の自動変化に対応していません");

    private int DynamicCount(string simulatorId) =>
        _running.TryGetValue(simulatorId, out var entry) ? Engines(entry).Count() : 0;

    /// <summary>
    /// ホスト設定に従い、全シミュレータを起動する (#29, #33)。
    /// 個別のシナリオ指定が無いシミュレータには、プロトコルが一致する最初のものへ
    /// 全体共通シナリオを適用する。
    /// </summary>
    /// <param name="config">ホスト設定</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public async Task StartFromConfigAsync(HostConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        SimulationScenario? topLevelScenario = null;
        var topLevelLoaded = false;
        var topLevelApplied = false;

        foreach (var simulatorConfig in config.Simulators)
        {
            if (string.IsNullOrWhiteSpace(simulatorConfig.Scenario)
                && !string.IsNullOrWhiteSpace(config.Scenario)
                && !topLevelApplied)
            {
                topLevelScenario ??= TryLoadScenario(config.Scenario!, out topLevelLoaded);

                if (topLevelScenario is not null
                    && ProtocolMatches(topLevelScenario.Protocol, simulatorConfig.Protocol))
                {
                    simulatorConfig.Scenario = config.Scenario;
                    topLevelApplied = true;
                }
                else if (topLevelLoaded && topLevelScenario is null)
                {
                    _logger.LogWarning("全体共通シナリオを読み込めません: {Path}", config.Scenario);
                }
            }

            await StartAsync(simulatorConfig, cancellationToken).ConfigureAwait(false);
        }
    }

    private SimulationScenario? TryLoadScenario(string path, out bool loaded)
    {
        loaded = true;
        try
        {
            return ScenarioIO.LoadScenario(path);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "シナリオを読み込めません: {Path}", path);
            return null;
        }
    }

    private static bool ProtocolMatches(string scenarioProtocol, string simulatorProtocol)
    {
        if (string.IsNullOrWhiteSpace(scenarioProtocol))
        {
            // シナリオにプロトコル指定が無ければ適用対象とみなす。
            return true;
        }

        return string.Equals(
            SimulatorFactory.Normalize(scenarioProtocol),
            SimulatorFactory.Normalize(simulatorProtocol),
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// システム全体の稼働統計を取得する (#33)。
    /// <paramref name="throughputPerSec"/> は前回呼び出しからの差分を秒速に換算した値のため、
    /// 一定間隔で呼び出して時系列として利用する。
    /// </summary>
    public RuntimeStatsDto Stats()
    {
        var infos = _running.Values.Select(static s => s.ToInfo()).ToList();
        var reads = infos.Sum(static i => i.ReadOperations);
        var writes = infos.Sum(static i => i.WriteOperations);
        var total = reads + writes;

        var now = DateTime.UtcNow;
        double perSec;
        lock (_statsLock)
        {
            var elapsed = (now - _lastSampleAt).TotalSeconds;
            perSec = elapsed > 0.2 ? Math.Max(0, total - _lastSampleOps) / elapsed : 0d;
            _lastSampleAt = now;
            _lastSampleOps = total;
        }

        return new RuntimeStatsDto(
            infos.Any(static i => i.Running),
            infos.Count(static i => i.Running),
            infos.Count,
            infos.Sum(static i => i.Connections),
            reads,
            writes,
            Math.Round(perSec, 2),
            now);
    }

    /// <summary>
    /// 指定シミュレータの全デバイス値をスナップショットファイルへ書き出す (#33)。
    /// </summary>
    /// <param name="id">シミュレータ ID</param>
    /// <param name="path">保存先パス。<c>{timestamp}</c> を含める場合は現在時刻へ展開する</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <returns>実際に書き出した絶対パス。シミュレータが見つからない場合は null</returns>
    /// <exception cref="InvalidOperationException">対象シミュレータがスナップショット非対応の場合</exception>
    public async Task<string?> SnapshotAsync(string id, string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!_running.TryGetValue(id, out var entry))
        {
            return null;
        }

        if (entry.Simulator is not DeviceSimulatorBase simulator)
        {
            throw new InvalidOperationException($"シミュレータ {id} はスナップショット保存に対応していません");
        }

        var resolved = path.Replace(
            "{timestamp}",
            DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture),
            StringComparison.OrdinalIgnoreCase);

        var full = Path.GetFullPath(resolved);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        await simulator.SaveSnapshotAsync(full, $"snapshot-{id}").ConfigureAwait(false);
        _logger.LogInformation("スナップショットを保存しました: {Id} -> {Path}", id, full);

        return full;
    }

    /// <summary>全シミュレータを停止する。</summary>
    public async ValueTask DisposeAsync()
    {
        foreach (var entry in _running.Values.ToList())
        {
            try
            {
                await entry.Simulator.StopAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "シミュレータ {Id} の停止中にエラー", entry.Id);
            }

            RaiseChanged(entry.ToInfo(), SimulatorChangeKind.Stopped);
        }

        _running.Clear();
        _appliedScenarios.Clear();
    }

    /// <summary>
    /// 公開側の購読エラーがシミュレータ制御を止めないよう、例外をログへ閉じ込めて通知する (#47)。
    /// </summary>
    private void RaiseChanged(RunningSimulatorInfo info, SimulatorChangeKind kind)
    {
        try
        {
            SimulatorsChanged?.Invoke(this, new SimulatorChangedEventArgs(info, kind));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "シミュレータ変更通知の処理に失敗しました: {Id}", info.Id);
        }
    }

    private static async Task StartTransportAsync(IDeviceSimulator simulator, SimulatorConfig config, CancellationToken cancellationToken)
    {
        if (config.Tcp.HasValue && config.Udp.HasValue && config.Udp.Value > 0)
        {
            await simulator.StartBothAsync(config.Tcp.Value, config.Udp.Value, cancellationToken);
        }
        else if (config.Tcp.HasValue)
        {
            await simulator.StartAsync(config.Tcp.Value, cancellationToken);
        }
        else if (config.Udp.HasValue)
        {
            await simulator.StartUdpAsync(config.Udp.Value, cancellationToken);
        }
        else
        {
            // ポート未指定 → OS に払い出しを依頼（テストで競合回避）。
            await simulator.StartAsync(0, cancellationToken);
        }
    }

    private string GenerateId(string protocol)
    {
        var index = Interlocked.Increment(ref _counter) - 1;
        return $"{SimulatorFactory.Normalize(protocol)}-{index}";
    }
}
