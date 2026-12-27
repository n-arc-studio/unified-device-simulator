using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Simulators;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// 設定ファイル（<see cref="HostConfig"/>）から複数シミュレータを起動し、
/// 必要に応じて REST API を公開するヘッドレス運用ホスト (#29)。
/// GUI に依存せず全機能を成立させるための統合エントリポイント。
/// </summary>
public sealed class HeadlessHost : IAsyncDisposable
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private SimulatorApiHost? _api;
    private OpcUaPublishingService? _opcua;

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="loggerFactory">ロガーファクトリ</param>
    public HeadlessHost(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = loggerFactory.CreateLogger<HeadlessHost>();
        Manager = new SimulatorManager(loggerFactory);
    }

    /// <summary>管理されているシミュレータマネージャ。</summary>
    public SimulatorManager Manager { get; }

    /// <summary>REST API のベース URL（API 無効時は null）。</summary>
    public string? ApiBaseUrl => _api?.BaseUrl;

    /// <summary>OPC UA の公開状態（未起動時は null） (#47)。</summary>
    public OpcUaStatusDto? OpcUaStatus => _opcua?.Status;

    /// <summary>
    /// 設定に従い、全シミュレータと（有効なら）REST API / OPC UA 公開を起動する。
    /// </summary>
    /// <param name="config">ホスト設定</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public async Task StartAsync(HostConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        await StartSimulatorsAsync(config, cancellationToken);

        // シミュレータ起動後に開始すると、StartAsync 内の一括公開で全件が載る。
        _opcua = new OpcUaPublishingService(Manager, _loggerFactory, config.OpcUa);
        await _opcua.StartAsync(cancellationToken);

        var opcuaStatus = _opcua.Status;
        if (opcuaStatus.Running)
        {
            _logger.LogInformation("OPC UA を公開しました: {Endpoint}", opcuaStatus.EndpointUrl);
        }

        if (config.Api.Enabled)
        {
            _api = new SimulatorApiHost();
            await _api.StartAsync(Manager, config.Api.Port, config.Logging.Level, cancellationToken, _opcua);
            _logger.LogInformation("REST API を起動しました: {BaseUrl}", _api.BaseUrl);
        }
    }

    /// <summary>全シミュレータと API を停止する。</summary>
    public async ValueTask DisposeAsync()
    {
        if (_api is not null)
        {
            await _api.DisposeAsync();
            _api = null;
        }

        if (_opcua is not null)
        {
            await _opcua.DisposeAsync();
            _opcua = null;
        }

        await Manager.DisposeAsync();
    }

    private async Task StartSimulatorsAsync(HostConfig config, CancellationToken cancellationToken) =>
        await Manager.StartFromConfigAsync(config, cancellationToken).ConfigureAwait(false);
}
