namespace UnifiedDeviceSimulator.Simulators;

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Core;

/// <summary>
/// 実行中のダイナミクスルール 1 件の状態 (#50)。
/// </summary>
/// <param name="Rule">ルールそのもの。</param>
/// <param name="LastValue">最後に書き込んだ値。まだ書き込んでいなければ null。</param>
/// <param name="LastAppliedAt">最後に書き込んだ時刻 (UTC)。</param>
/// <param name="AppliedCount">書き込み回数。</param>
public sealed record DynamicValueRuntime(
    DynamicValueRule Rule,
    double? LastValue,
    DateTime? LastAppliedAt,
    long AppliedCount);

/// <summary>
/// シナリオや <c>simulator.json</c> に定義された「値の自動変化」を実行するエンジン (#50)。
/// シミュレータに 1 つ専属し、ルールごとの間隔でデバイスメモリへ値を書き換える。
/// タイマ・カウンタの挙動ループ (<see cref="IDeviceBehavior"/>) とは独立して動くため、
/// <see cref="DeviceSimulatorBase.AutoActionEnabled"/> の設定に左右されない。
/// </summary>
public sealed class DynamicValueEngine : IDisposable
{
    /// <summary>スケジューラの分解能。ルール間隔はこの値未満に切り下げられる。</summary>
    public const int SchedulerResolutionMs = 25;

    private readonly DeviceSimulatorBase _simulator;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<string, Slot> _slots = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private bool _disposed;

    internal DynamicValueEngine(DeviceSimulatorBase simulator, ILogger logger)
    {
        _simulator = simulator;
        _logger = logger;
    }

    /// <summary>ルールを実行するループが動いているか。</summary>
    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _loop is not null;
            }
        }
    }

    /// <summary>登録済みルールの数。</summary>
    public int Count => _slots.Count;

    /// <summary>登録済みルールの状態を一覧化する。</summary>
    public IReadOnlyList<DynamicValueRuntime> Snapshot() =>
        _slots.Values
            .Select(static s => s.ToRuntime())
            .OrderBy(static r => r.Rule.ResolvedId, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// ルールを追加、または同一 ID のルールを置き換える。
    /// </summary>
    /// <param name="rule">追加するルール（この時点で正規化される）</param>
    /// <returns>登録後の状態</returns>
    /// <exception cref="ArgumentException">ルールが不正な場合</exception>
    public DynamicValueRuntime Upsert(DynamicValueRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        rule.Normalize();

        var slot = new Slot(rule);
        _slots[slot.Id] = slot;
        StartIfRunning();

        _logger.LogInformation(
            "ダイナミクスルールを登録しました: {Id} ({Mode} {Interval}ms)",
            slot.Id, rule.Mode, rule.IntervalMs);

        return slot.ToRuntime();
    }

    /// <summary>
    /// 既存ルールをまとめて置き換える（シナリオ適用時の挙動）。
    /// </summary>
    /// <param name="rules">新しいルール群</param>
    /// <returns>登録後の状態一覧</returns>
    public IReadOnlyList<DynamicValueRuntime> Replace(IEnumerable<DynamicValueRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var next = new ConcurrentDictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            rule.Normalize();
            var slot = new Slot(rule);
            next[slot.Id] = slot;
        }

        _slots.Clear();
        foreach (var (key, slot) in next)
        {
            _slots[key] = slot;
        }

        if (_slots.IsEmpty)
        {
            Stop();
        }
        else
        {
            StartIfRunning();
        }

        return Snapshot();
    }

    /// <summary>
    /// 有効 / 無効を切り替える。
    /// </summary>
    /// <param name="id">ルール ID</param>
    /// <param name="enabled">有効にするか</param>
    /// <returns>切り替えできた場合 true、ルールが見つからなければ false</returns>
    public bool SetEnabled(string id, bool enabled)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (!_slots.TryGetValue(id, out var slot))
        {
            return false;
        }

        slot.Rule.Enabled = enabled;
        if (enabled)
        {
            StartIfRunning();
        }

        return true;
    }

    /// <summary>
    /// ルールを 1 件削除する。
    /// </summary>
    /// <param name="id">ルール ID</param>
    /// <returns>削除できた場合 true、見つからなければ false</returns>
    public bool Remove(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var removed = _slots.TryRemove(id, out _);
        if (removed && _slots.IsEmpty)
        {
            Stop();
        }

        return removed;
    }

    /// <summary>全ルールを削除する。</summary>
    /// <returns>削除件数</returns>
    public int Clear()
    {
        var count = _slots.Count;
        _slots.Clear();
        Stop();
        return count;
    }

    /// <summary>
    /// ループを開始する。既に起動していれば何もしない。
    /// シミュレータの起動・停止に連動して呼ばれるほか、手動でも呼び出せる。
    /// </summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _loop is not null || _slots.IsEmpty)
            {
                return;
            }

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loop = Task.Run(() => RunAsync(token), CancellationToken.None);
        }
    }

    /// <summary>
    /// ルールを実行中にする。シミュレータが起動している場合のみループを回す (#50)。
    /// 停止中に登録したルールは、<see cref="DeviceSimulatorBase.StartAsync"/> で自動的に走り出す。
    /// </summary>
    private void StartIfRunning()
    {
        if (_simulator.IsRunning)
        {
            Start();
        }
    }

    /// <summary>
    /// ループを停止する。ルール登録は保持されるため、再起動すれば続きから動く。
    /// </summary>
    public void Stop()
    {
        Task? loop;
        lock (_gate)
        {
            loop = _loop;
            _loop = null;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }

        if (loop is null)
        {
            return;
        }

        try
        {
            // 数スケジュール分だけ待つ。応答性を優先し、待機を超えたら放置する。
            loop.Wait(TimeSpan.FromMilliseconds(SchedulerResolutionMs * 4));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "ダイナミクスエンジンの停止中にエラー");
        }
    }

    private async Task RunAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(SchedulerResolutionMs));
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                Tick(TimeSpan.FromMilliseconds(SchedulerResolutionMs));
            }
        }
        catch (OperationCanceledException)
        {
            // 正常停止
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ダイナミクスエンジンのループが異常終了しました");
        }
    }

    /// <summary>
    /// 全ルールの経過時間を進め、間隔に達したルールを適用する。
    /// タイマー駆動のほか、テストや手動送りでも直接呼び出せる。
    /// </summary>
    public void Tick(TimeSpan elapsed)
    {
        foreach (var slot in _slots.Values)
        {
            if (!slot.Rule.Enabled)
            {
                continue;
            }

            slot.ElapsedMs += elapsed.TotalMilliseconds;
            if (slot.ElapsedMs < slot.Rule.IntervalMs)
            {
                continue;
            }

            // 長時間停止後の巻き戻しを避け、高々 1 回分だけ進める。
            slot.ElapsedMs = 0d;
            Apply(slot);
        }
    }

    private void Apply(Slot slot)
    {
        var rule = slot.Rule;
        try
        {
            // 32bit 値は複数ワードにまたがるため、語単位で読み書きする (#75)。
            var bytes = _simulator.GetDeviceWords(rule.Type, rule.Address, rule.ResolvedSize);

            // メモリが未設定、または書式違いで解读できない場合はエンジン側の直前値を継続利用する。
            var current = rule.TryDecode(bytes, out var decoded)
                ? decoded
                : slot.LastValue ?? rule.Initial ?? rule.Min;

            var next = rule.Next(current, slot.ElapsedTotalMs, slot.AppliedCount, slot.Random);
            _simulator.SetDeviceWords(rule.Type, rule.Address, rule.Encode(next));

            slot.LastValue = next;
            slot.LastAppliedAt = DateTime.UtcNow;
            slot.AppliedCount++;
            slot.ElapsedTotalMs += rule.IntervalMs;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ダイナミクスルール {Id} の適用に失敗しました", slot.Id);
        }
    }

    /// <summary>
    /// エンジンを破棄し、ループを停止する。
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Stop();
        GC.SuppressFinalize(this);
    }

    private sealed class Slot
    {
        public Slot(DynamicValueRule rule)
        {
            Rule = rule;
            Id = rule.ResolvedId;
        }

        public string Id { get; }

        public DynamicValueRule Rule { get; }

        public double ElapsedMs { get; set; }

        /// <summary>ルール起動からの累計経過時間。sine の位相に使う。</summary>
        public double ElapsedTotalMs { get; set; }

        public double? LastValue { get; set; }

        public DateTime? LastAppliedAt { get; set; }

        public long AppliedCount { get; set; }

        public Random Random { get; } = new();

        public DynamicValueRuntime ToRuntime() => new(Rule, LastValue, LastAppliedAt, AppliedCount);
    }
}
