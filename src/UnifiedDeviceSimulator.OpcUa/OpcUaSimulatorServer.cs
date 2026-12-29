using Opc.Ua;
using Opc.Ua.Server;

namespace UnifiedDeviceSimulator.OpcUa;

/// <summary>
/// シミュレータデバイスを公開する OPC UA サーバ (#47)。
/// <see cref="OpcUaServerHost"/> によって起動・停止される。
/// </summary>
public sealed class OpcUaSimulatorServer : StandardServer
{
    private readonly IReadOnlyList<SimulatorDeviceSource> _sources;
    private readonly bool _writeAccess;

    public OpcUaSimulatorServer(IReadOnlyList<SimulatorDeviceSource> sources, bool writeAccess = false)
    {
        _sources = sources;
        _writeAccess = writeAccess;
    }

    /// <summary>
    /// 生成されたデバイスノードマネージャ。サーバ起動前は null。
    /// 起動後の公開シミュレータ増減をアドレス空間へ反映するため <see cref="OpcUaGateway"/> が使う。
    /// </summary>
    public DeviceNodeManager? DeviceNodes { get; private set; }

    /// <inheritdoc/>
    protected override MasterNodeManager CreateMasterNodeManager(
        IServerInternal server,
        ApplicationConfiguration configuration)
    {
        var nodeManager = new DeviceNodeManager(server, configuration, _sources, _writeAccess);
        DeviceNodes = nodeManager;
        return new MasterNodeManager(server, configuration, null, nodeManager);
    }
}
