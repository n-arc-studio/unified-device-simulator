using System.Net;
using System.Net.Sockets;
using Opc.Ua;
using Opc.Ua.Configuration;

namespace UnifiedDeviceSimulator.OpcUa;

/// <summary>
/// <see cref="OpcUaSimulatorServer"/> のライフサイクル管理（起動・停止）と
/// アプリケーション設定（セキュリティポリシー・自己署名証明書）の構築を行うホスト (#47)。
/// </summary>
public sealed class OpcUaServerHost : IAsyncDisposable
{
    private readonly IReadOnlyList<SimulatorDeviceSource> _sources;
    private readonly string _pkiRoot;
    private ApplicationInstance? _application;
    private OpcUaSimulatorServer? _server;

    /// <summary>
    /// OPC UA スタックの診断用テレメトリ。ログプロバイダを登録しないため、
    /// 従来 <c>TraceConfiguration.TraceMasks = 0</c> で得られていたのと同じく出力は静音。
    /// </summary>
    private static readonly ITelemetryContext Telemetry = DefaultTelemetry.Create(static _ => { });

    /// <summary>サーバがリッスンしている OPC UA エンドポイント URL。</summary>
    public string EndpointUrl { get; private set; } = string.Empty;

    /// <summary>実際に使用する証明書ストアのルート (#103)。未指定時は <see cref="DefaultPkiRoot"/>。</summary>
    public string PkiRoot => _pkiRoot;

    /// <summary>
    /// デバイス公開を担うノードマネージャ。起動前は null。
    /// </summary>
    public DeviceNodeManager? DeviceNodes => _server?.DeviceNodes;

    /// <summary>
    /// <param name="sources">公開するシミュレータの一覧。</param>
    /// <param name="pkiRoot">証明書ストアのルート。未指定時は <see cref="DefaultPkiRoot"/>。</param>
    /// <param name="port">リッスンポート。0 の場合は空きポートを自動選択。</param>
    /// </summary>
    public OpcUaServerHost(
        IReadOnlyList<SimulatorDeviceSource> sources,
        string? pkiRoot = null,
        int port = 0)
    {
        _sources = sources;
        _pkiRoot = string.IsNullOrWhiteSpace(pkiRoot) ? DefaultPkiRoot : pkiRoot;
        var selectedPort = port != 0 ? port : FindFreePort();
        EndpointUrl = $"opc.tcp://localhost:{selectedPort}/unified-device-simulator";
    }

    /// <summary>
    /// <see cref="pkiRoot"/> 未指定時の既定の証明書ストアの保存先 (#103)。
    /// 従来は一時ディレクトリ配下に GUID 付きのパスを作っていたため、プロセス起動ごとに
    /// 自己署名証明書を作り直し、OPC UA クライアント側で再信頼が必要になっていた。
    /// DB と同じ <c>~/.unified-device-simulator</c> 配下に置き、削除しない限り同じ証明書を再利用する。
    /// </summary>
    public static string DefaultPkiRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".unified-device-simulator",
        "opcua-pki");

    /// <summary>サーバを起動する。</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        // 証明書ストアは SDK が作成しない場合があるため、先に確保しておく（コンテナのボリューム指定用）。
        Directory.CreateDirectory(_pkiRoot);

        var configuration = BuildConfiguration();
        await configuration.ValidateAsync(ApplicationType.Server, cancellationToken).ConfigureAwait(false);

        _application = new ApplicationInstance(configuration, Telemetry)
        {
            ApplicationType = ApplicationType.Server,
        };

        // 自己署名証明書を自動生成する（Basic256Sha256 等の SignAndEncrypt に必要）。
        await _application.CheckApplicationInstanceCertificatesAsync(true)
            .ConfigureAwait(false);

        var server = new OpcUaSimulatorServer(_sources);
        _server = server;
        try
        {
            await _application.StartAsync(server).ConfigureAwait(false);
        }
        catch
        {
            _server = null;
            throw;
        }
    }

    /// <summary>サーバを停止する。</summary>
    public async Task StopAsync()
    {
        if (_application != null)
        {
            await _application.StopAsync().ConfigureAwait(false);
            _application = null;
        }

        _server = null;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    private ApplicationConfiguration BuildConfiguration()
    {
        return new ApplicationConfiguration
        {
            ApplicationName = "Unified Device Simulator OPC UA",
            ApplicationUri = "urn:unified-device-simulator:opcua",
            ProductUri = "https://github.com/n-arc-studio/unified-device-simulator",
            ApplicationType = ApplicationType.Server,
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(_pkiRoot, "own"),
                    SubjectName = "CN=UnifiedDeviceSimulator, O=Unified Device Simulator, C=JP",
                },
                TrustedIssuerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(_pkiRoot, "issuer"),
                },
                TrustedPeerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(_pkiRoot, "trusted"),
                },
                RejectedCertificateStore = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(_pkiRoot, "rejected"),
                },
                AutoAcceptUntrustedCertificates = true,
                RejectSHA1SignedCertificates = true,
                MinimumCertificateKeySize = 2048,
            },
            ServerConfiguration = new ServerConfiguration
            {
                BaseAddresses = new StringCollection { EndpointUrl },
                SecurityPolicies = new ServerSecurityPolicyCollection
                {
                    new ServerSecurityPolicy
                    {
                        SecurityMode = MessageSecurityMode.None,
                        SecurityPolicyUri = SecurityPolicies.None,
                    },
                    new ServerSecurityPolicy
                    {
                        SecurityMode = MessageSecurityMode.SignAndEncrypt,
                        SecurityPolicyUri = SecurityPolicies.Basic256Sha256,
                    },
                },
            },
            TransportQuotas = new TransportQuotas
            {
                OperationTimeout = 15000,
                MaxStringLength = 1048576,
                MaxByteStringLength = 1048576,
            },
            ClientConfiguration = new ClientConfiguration
            {
                DefaultSessionTimeout = 60000,
            },
            DisableHiResClock = true,
        };
    }

    /// <summary>一時的にバインドして空きポートを確保する。</summary>
    private static int FindFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
