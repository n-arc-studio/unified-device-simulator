using System.Globalization;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.OpcUa;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// 起動中のシミュレータを OPC UA アドレス空間へ公開し続けるブリッジ (#47)。
/// <see cref="SimulatorManager"/> の起動・停止イベントを購読して
/// <see cref="OpcUaGateway"/> の公開集合へ写すため、GUI や REST API で起動した値が
/// そのまま OPC UA クライアントから見える。
/// OPC UA 自体の起動失敗はホスト全体を落とさず、<see cref="Status"/> の
/// <c>Error</c> に理由を残して続行する（ポート競合などで GUI だけ使いたい運用があるため）。
/// </summary>
public sealed class OpcUaPublishingService : IAsyncDisposable
{
    private readonly SimulatorManager _manager;
    private readonly OpcUaGateway _gateway;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private OpcUaSettings _settings;
    private string? _activeSignature;
    private string? _lastError;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="manager">公開対象となるシミュレータマネージャ</param>
    /// <param name="loggerFactory">ロガーファクトリ</param>
    /// <param name="settings">公開設定（省略時は既定: 有効 / 4840 / 100 点 / localhost バインド / 読み取り専用）</param>
    public OpcUaPublishingService(
        SimulatorManager manager,
        ILoggerFactory loggerFactory,
        OpcUaSettings? settings = null)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _logger = loggerFactory.CreateLogger<OpcUaPublishingService>();
        _gateway = new OpcUaGateway(loggerFactory.CreateLogger<OpcUaGateway>());
        _settings = (settings ?? new OpcUaSettings()).Clone();

        _manager.SimulatorsChanged += OnSimulatorsChanged;
    }

    /// <summary>現在の公開状態。</summary>
    public OpcUaStatusDto Status => new(
        _settings.Enabled,
        _gateway.IsRunning,
        _gateway.EndpointUrl,
        _gateway.Port,
        _settings.Range,
        _gateway.IsRunning ? _gateway.BindAddress : string.Empty,
        _settings.WriteAccess,
        _settings.AllowInsecure,
        _gateway.IsRunning ? _gateway.PublishedNames : Array.Empty<string>(),
        _lastError);

    /// <summary>
    /// 設定に従いゲートウェイを起動し、既に起動済みのシミュレータを公開する。
    /// </summary>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public async Task StartAsync(CancellationToken cancellationToken = default) =>
        await ApplyAsync(_settings, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 設定を適用する。必要に応じてゲートウェイを起動・停止・再起動し、公開集合を積み直す。
    /// </summary>
    /// <param name="settings">新しい設定</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <returns>適用後の状態</returns>
    /// <exception cref="ArgumentOutOfRangeException">ポートまたはアドレス数が不正な場合</exception>
    public async Task<OpcUaStatusDto> UpdateAsync(OpcUaSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await ApplyAsync(settings.Clone(), cancellationToken).ConfigureAwait(false);
        return Status;
    }

    private async Task ApplyAsync(OpcUaSettings settings, CancellationToken cancellationToken)
    {
        Validate(settings);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var signature = HostSignature(settings);

            // バインド・書き込み権限・セキュリティポリシーは起動時にしか決まらないため、
            // どれが変わっても再起動が必要。未起動時に空シグネチャと比較して誤再起動しないよう、
            // ゲートウェイの実状態ではなく「起動に使用した設定」を覚えている。
            if (_gateway.IsRunning && !string.Equals(signature, _activeSignature, StringComparison.Ordinal))
            {
                await _gateway.StopAsync().ConfigureAwait(false);
                _activeSignature = null;
            }

            if (settings.Enabled && !_gateway.IsRunning)
            {
                try
                {
                    await _gateway.StartAsync(BuildHostOptions(settings), cancellationToken)
                        .ConfigureAwait(false);
                    _activeSignature = signature;
                    _lastError = null;
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    _logger.LogWarning(
                        ex,
                        "OPC UA ゲートウェイを起動できませんでした（ポート {Port}）。GUI と REST API は通常どおり利用できます。",
                        settings.Port);
                }
            }
            else if (!settings.Enabled && _gateway.IsRunning)
            {
                await _gateway.StopAsync().ConfigureAwait(false);
                _activeSignature = null;
                _lastError = null;
            }

            _settings = settings;

            if (_gateway.IsRunning)
            {
                PublishAll();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void Validate(OpcUaSettings settings)
    {
        if (settings.Port is < 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "OPC UA ポートは 0〜65535 を指定してください");
        }

        if (settings.Range < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "公開するアドレス数は 1 以上を指定してください");
        }

        if (string.IsNullOrWhiteSpace(settings.BindAddress))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "OPC UA のバインドアドレスを指定してください");
        }
    }

    /// <summary>設定から <see cref="OpcUaHostOptions"/> を組み立てる (#86)。</summary>
    private static OpcUaHostOptions BuildHostOptions(OpcUaSettings settings) => new()
    {
        Port = settings.Port,
        PkiRoot = settings.PkiRoot,
        BindHost = settings.BindAddress,
        WriteAccess = settings.WriteAccess,
        AllowInsecure = settings.AllowInsecure,
    };

    /// <summary>
    /// ゲートウェイの再起動が必要かどうかを判定するためのキー。
    /// 起動時にしか反映できない項目だけを数える（公開アドレス数はライブ同期できるため除外）。
    /// </summary>
    private static string HostSignature(OpcUaSettings settings) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{settings.Port}|{settings.BindAddress}|{settings.PkiRoot}|{settings.WriteAccess}|{settings.AllowInsecure}");

    /// <summary>マネージャの起動中シミュレータすべてを公開集合へ同期する。</summary>
    private void PublishAll() =>
        _gateway.ReplaceAll(_manager.List().Select(info => BuildSource(info, _manager.GetRunning(info.Id))));

    private void OnSimulatorsChanged(object? sender, SimulatorChangedEventArgs e)
    {
        if (e.Kind == SimulatorChangeKind.Started)
        {
            _gateway.Publish(BuildSource(e.Simulator, _manager.GetRunning(e.Simulator.Id)));
        }
        else
        {
            _gateway.Unpublish(e.Simulator.Id);
        }
    }

    /// <summary>
    /// シミュレータ 1 台分の公開定義を作る。公開名は GUI 一覧と同じシミュレータ ID を使い、
    /// デバイス種別は <see cref="DeviceCatalog"/> を根拠にする（起動時と同じシリーズ解決を適用する）。
    /// </summary>
    private SimulatorDeviceSource BuildSource(RunningSimulatorInfo info, IDeviceSimulator? simulator)
    {
        var devices = DeviceCatalog
            .Devices(info.Protocol, SimulatorFactory.ResolveSeries(info.Protocol, info.Series))
            .Select(static d => new DeviceDescriptor(d.Type, d.IsWord))
            .ToList();

        // 停止直後など実体を取り出せない場合は、読み書きだけ失敗する定義として残す。
        simulator ??= new DetachedSimulator(info.Id, _logger);

        return new SimulatorDeviceSource(info.Id, simulator, devices, _settings.Range);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _manager.SimulatorsChanged -= OnSimulatorsChanged;
        await _gateway.DisposeAsync().ConfigureAwait(false);
        _gate.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// 実体を失ったシミュレータの代替。ノードは閲覧できるが読み書きは既定値を返す。
    /// 通常は発生しない（停止時は公開解除されるため）。
    /// </summary>
    private sealed class DetachedSimulator : IDeviceSimulator
    {
        private readonly string _id;
        private readonly ILogger _logger;

        public DetachedSimulator(string id, ILogger logger)
        {
            _id = id;
            _logger = logger;
        }

        public IDeviceProtocol Protocol => throw new NotSupportedException();

        public ILogger Logger => _logger;

        public bool IsRunning => false;

        public Task StartAsync(int port, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StartUdpAsync(int port, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StartBothAsync(int tcpPort, int udpPort, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopAsync() => Task.CompletedTask;

        public void SetDeviceValue(DeviceAddress address, byte[] value) =>
            _logger.LogWarning("シミュレータ {Id} は公開から外れているため {Address} へ書き込めません", _id, address);

        public byte[]? GetDeviceValue(DeviceAddress address) => null;
    }
}
