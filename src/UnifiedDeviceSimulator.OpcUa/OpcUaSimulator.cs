using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Core;

namespace UnifiedDeviceSimulator.OpcUa;

/// <summary>
/// OPC UA サーバを <see cref="IDeviceSimulator"/> として扱うアダプタ (#47)。
/// デバイス値は本クラスが保持し、OPC UA 側は <see cref="DeviceNodeManager"/> 経由で同じ値を読み書きするため、
/// GUI からのデバイス監視と OPC UA クライアントからの参照は常に同一の値を指す。
/// </summary>
public sealed class OpcUaSimulator : IDeviceSimulator, IAsyncDisposable
{
    /// <summary>既定で公開するデバイス種別（ワードデバイス / ビットデバイス）。</summary>
    public static readonly IReadOnlyList<DeviceDescriptor> DefaultDevices = new[]
    {
        new DeviceDescriptor("D", true),
        new DeviceDescriptor("W", true),
        new DeviceDescriptor("M", false),
    };

    /// <summary>デバイス種別ごとに公開するアドレス数（0 番地からのり範囲）。</summary>
    public const int DefaultRange = 100;

    private readonly ConcurrentDictionary<string, byte[]> _deviceMemory = new(StringComparer.Ordinal);
    private readonly ILogger _logger;
    private readonly IReadOnlyList<DeviceDescriptor> _devices;
    private readonly int _range;
    private OpcUaServerHost? _host;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="logger">ロガー（省略可）</param>
    /// <param name="devices">公開するデバイス種別。省略時は <see cref="DefaultDevices"/>。</param>
    /// <param name="range">デバイス種別ごとに公開するアドレス数。</param>
    public OpcUaSimulator(
        ILogger? logger = null,
        IReadOnlyList<DeviceDescriptor>? devices = null,
        int range = DefaultRange)
    {
        _logger = logger ?? NullLogger.Instance;
        _devices = devices ?? DefaultDevices;
        _range = range;
        Protocol = new OpcUaServerProtocol(_logger);
    }

    /// <inheritdoc/>
    public IDeviceProtocol Protocol { get; }

    /// <inheritdoc/>
    public ILogger Logger => _logger;

    /// <inheritdoc/>
    public bool IsRunning => _host is not null;

    /// <summary>起動中の OPC UA エンドポイント URL。未起動時は空文字。</summary>
    public string EndpointUrl => _host?.EndpointUrl ?? string.Empty;

    /// <summary>公開しているデバイス種別の一覧。</summary>
    public IReadOnlyList<DeviceDescriptor> Devices => _devices;

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">既に起動している場合</exception>
    public async Task StartAsync(int port, CancellationToken cancellationToken = default)
    {
        if (_host is not null)
        {
            throw new InvalidOperationException("OPC UA サーバは既に起動しています");
        }

        var source = new SimulatorDeviceSource("Simulator", this, _devices, _range);
        var host = new OpcUaServerHost(new[] { source }, port: port);

        try
        {
            await host.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await host.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        _host = host;
        _logger.LogInformation("OPC UA サーバを開始しました: {Endpoint}", host.EndpointUrl);
    }

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">OPC UA は opc.tcp のみのため常に</exception>
    public Task StartUdpAsync(int port, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("OPC UA は opc.tcp のみ対応です。TCP ポートを指定してください。");

    /// <inheritdoc/>
    /// <remarks>UDP トランスポートは提供しないため、TCP ポートのみを有効に扱う。</remarks>
    public Task StartBothAsync(int tcpPort, int udpPort, CancellationToken cancellationToken = default) =>
        StartAsync(tcpPort, cancellationToken);

    /// <inheritdoc/>
    public async Task StopAsync()
    {
        var host = Interlocked.Exchange(ref _host, null);
        if (host is null)
        {
            return;
        }

        await host.DisposeAsync().ConfigureAwait(false);
        _logger.LogInformation("OPC UA サーバを停止しました");
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">value が null の場合</exception>
    public void SetDeviceValue(DeviceAddress address, byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _deviceMemory[Key(address)] = (byte[])value.Clone();
    }

    /// <inheritdoc/>
    public byte[]? GetDeviceValue(DeviceAddress address)
    {
        return _deviceMemory.TryGetValue(Key(address), out var value) ? (byte[])value.Clone() : null;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    private static string Key(DeviceAddress address) => $"{address.DeviceType}{address.Address}";

    /// <summary>
    /// OPC UA サーバはクライアント側プロトコルを持たないため、<see cref="IDeviceProtocol"/> のうち
    /// プロトコル名とアドレス解決だけを提供し、接続・読み書きは <see cref="NotSupportedException"/> とする (#47)。
    /// </summary>
    private sealed class OpcUaServerProtocol : IDeviceProtocol
    {
        private const string NotSupportedMessage =
            "OPC UA サーバはクライアント接続を提供しません。OPC UA クライアントからアクセスしてください。";

        private readonly ILogger _logger;

        public OpcUaServerProtocol(ILogger logger) => _logger = logger;

        public string ProtocolName => "OPC UA";

        public int DefaultPort => 4840;

        public ILogger Logger => _logger;

        public bool IsConnected => false;

        public Task<bool> ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException(NotSupportedMessage);

        public Task<bool> ConnectUdpAsync(string ipAddress, int port, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException(NotSupportedMessage);

        public Task DisconnectAsync() => throw new NotSupportedException(NotSupportedMessage);

        public Task<DeviceData?> ReadAsync(DeviceAddress address, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException(NotSupportedMessage);

        public Task<bool> WriteAsync(DeviceAddress address, byte[] data, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException(NotSupportedMessage);

        public Task<DeviceReadResult> ReadWithResultAsync(DeviceAddress address, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException(NotSupportedMessage);

        public Task<DeviceWriteResult> WriteWithResultAsync(
            DeviceAddress address,
            byte[] data,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException(NotSupportedMessage);

        public Task<IEnumerable<DeviceData>> ReadMultipleAsync(
            IEnumerable<DeviceAddress> addresses,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException(NotSupportedMessage);

        public Task<bool> WriteMultipleAsync(
            IEnumerable<(DeviceAddress Address, byte[] Data)> data,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException(NotSupportedMessage);

        /// <summary>
        /// 「D100」「M20」のような接頭辞 + 番号のアドレスを解析する。
        /// OPC UA 側ではノードの BrowseName が同じ表記を使うため、GUI の入力欄と共通化できる。
        /// </summary>
        /// <exception cref="ArgumentException">アドレス書式が不正な場合</exception>
        public DeviceAddress ParseAddress(string addressString)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(addressString);

            var text = addressString.Trim().ToUpperInvariant();
            var split = 0;
            while (split < text.Length && !char.IsDigit(text[split]))
            {
                split++;
            }

            if (split == 0
                || split == text.Length
                || !int.TryParse(text.AsSpan(split), out var number)
                || number < 0)
            {
                throw new ArgumentException($"アドレスを解析できません: {addressString}", nameof(addressString));
            }

            return new DeviceAddress(text[..split], number, 1);
        }
    }
}
