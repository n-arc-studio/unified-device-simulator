using System.Net;
using System.Net.Sockets;
using Opc.Ua;
using Opc.Ua.Configuration;

namespace UnifiedDeviceSimulator.OpcUa;

/// <summary>
/// <see cref="OpcUaSimulatorServer"/> のライフサイクル管理（起動・停止）と
/// アプリケーション設定（バインド・セキュリティポリシー・自己署名証明書）の構築を行うホスト (#47)。
/// </summary>
/// <remarks>
/// バインドは <see cref="OpcUaHostOptions.BindHost"/> が唯一の指定口 (#86)。
/// OPC UA スタックは <c>BaseAddresses</c> のホスト部を解決したアドレスへソケットを張るため、
/// ここに与える値がそのまま待ち受けアドレスになる。
/// </remarks>
public sealed class OpcUaServerHost : IAsyncDisposable
{
    private readonly IReadOnlyList<SimulatorDeviceSource> _sources;
    private readonly OpcUaHostOptions _options;
    private readonly string _pkiRoot;
    private ApplicationInstance? _application;
    private OpcUaSimulatorServer? _server;
    private bool _started;

    /// <summary>
    /// OPC UA スタックの診断用テレメトリ。ログプロバイダを登録しないため、
    /// 従来 <c>TraceConfiguration.TraceMasks = 0</c> で得られていたのと同じく出力は静音。
    /// </summary>
    private static readonly ITelemetryContext Telemetry = DefaultTelemetry.Create(static _ => { });

    /// <summary>サーバがリッスンしている OPC UA エンドポイント URL。</summary>
    public string EndpointUrl { get; private set; } = string.Empty;

    /// <summary>実際に使用する証明書ストアのルート (#103)。未指定時は <see cref="DefaultPkiRoot"/>。</summary>
    public string PkiRoot => _pkiRoot;

    /// <summary>実際にバインドするアドレス（正規化済み） (#86)。</summary>
    public string BindAddress { get; private set; } = OpcUaHostOptions.DefaultBindHost;

    /// <summary>ノードへの書き込みを許可しているか (#86)。</summary>
    public bool WriteAccess => _options.WriteAccess;

    /// <summary>
    /// 起動設定が抱えるセキュリティ上の注意 (#86)。
    /// 起動成功後に <see cref="OpcUaGateway"/> が警告としてログへ残す。
    /// </summary>
    public IReadOnlyList<string> SecurityWarnings => _warnings;

    private readonly List<string> _warnings = [];

    /// <summary>
    /// デバイス公開を担うノードマネージャ。起動前は null。
    /// </summary>
    public DeviceNodeManager? DeviceNodes => _server?.DeviceNodes;

    /// <summary>
    /// <param name="sources">公開するシミュレータの一覧。</param>
    /// <param name="options">起動オプション。未指定時はループバック限定・読み取り専用・安全ポリシーのみ。</param>
    /// </summary>
    public OpcUaServerHost(
        IReadOnlyList<SimulatorDeviceSource> sources,
        OpcUaHostOptions? options = null)
    {
        _sources = sources;
        _options = options ?? new OpcUaHostOptions();
        _pkiRoot = string.IsNullOrWhiteSpace(_options.PkiRoot) ? DefaultPkiRoot : _options.PkiRoot!;

        BindAddress = NormalizeBindHost(_options.BindHost);
        var selectedPort = _options.Port != 0 ? _options.Port : FindFreePort();
        EndpointUrl = $"opc.tcp://{BindAddress}:{selectedPort}/unified-device-simulator";
        _warnings.AddRange(BuildSecurityWarnings(BindAddress, _options));
    }

    /// <summary>
    /// バインド指定を、URL に埋め込める（＝スタックが意図どおりのアドレスへバインドする）形へ直す (#86)。
    /// <c>localhost</c> は名前解決の結果が環境ごとに変わるため、ループバックの IP へ固定する。
    /// </summary>
    private static string NormalizeBindHost(string? bindHost)
    {
        if (string.IsNullOrWhiteSpace(bindHost))
        {
            return "127.0.0.1";
        }

        var value = bindHost.Trim();
        return value.ToLowerInvariant() switch
        {
            "localhost" or "loopback" => "127.0.0.1",
            "*" => "0.0.0.0",
            "::" => "[::]",
            _ => value,
        };
    }

    /// <summary>バインドアドレスがループバックかどうか (#86)。</summary>
    private static bool IsLoopbackAddress(string bindAddress) =>
        IPAddress.TryParse(bindAddress.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);

    /// <summary>
    /// 設定から警告メッセージを組み立てる (#86)。
    /// 非 loopback で待ち受けるとは「LAN 上の誰でもアクセスできる」状態であり、
    /// 証明書を検証せず受け付ける設定と組み合わさると中間者を許容してしまう。
    /// </summary>
    private static IReadOnlyList<string> BuildSecurityWarnings(string bindAddress, OpcUaHostOptions options)
    {
        var warnings = new List<string>();

        if (IsLoopbackAddress(bindAddress))
        {
            return warnings;
        }

        warnings.Add(
            $"OPC UA を {bindAddress} で待ち受けています。同一ネットワーク上のクライアントから接続可能な状態です。" +
            "自己署名証明書を自動受け付けしているため、証明書を検証しないクライアントは中間者攻撃の影響を受けます。");

        if (options.WriteAccess)
        {
            warnings.Add(
                "対外公開した OPC UA で書き込みを許可しています。認証は行わないため、" +
                "同一ネットワーク上のクライアントがデバイス値を変更できます。不要なら書き込みをオフにしてください。");
        }

        if (options.AllowInsecure)
        {
            warnings.Add(
                "MessageSecurityMode.None を対外公開しています。暗号化されないため、信頼できるネットワークに限定してください。");
        }

        return warnings;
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
        await EnsureApplicationCertificateAsync(_application, cancellationToken).ConfigureAwait(false);

        var server = new OpcUaSimulatorServer(_sources, _options.WriteAccess);
        _server = server;
        try
        {
            await _application.StartAsync(server).ConfigureAwait(false);
            _started = true;
        }
        catch
        {
            _server = null;
            throw;
        }
    }

    /// <summary>
    /// 自己署名証明書の生成（既存があれば検証のみ）を行う (#86)。
    /// バインドアドレスを変えると既存証明書の SAN が現在のエンドポイントと一致せず、
    /// SDK は再生成せずに <c>BadConfigurationError</c> を投げるため、
    /// 本アプリが自動生成した証明書だけを捨てて一度やり直す。
    /// </summary>
    private async Task EnsureApplicationCertificateAsync(ApplicationInstance application, CancellationToken cancellationToken)
    {
        try
        {
            await application.CheckApplicationInstanceCertificatesAsync(true, null, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (ServiceResultException ex) when (ex.StatusCode == StatusCodes.BadConfigurationError)
        {
            ResetOwnCertificateStore();
            _warnings.Add(
                $"バインドアドレス {BindAddress} に対して自己署名証明書が無効なため、{Path.Combine(_pkiRoot, "own")} を再生成しました。" +
                "OPC クライアント側は証明書の再信頼が必要です。");
            await application.CheckApplicationInstanceCertificatesAsync(true, null, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>本アプリが生成した自己署名証明書と秘密鍵を削除する (#86)。</summary>
    private void ResetOwnCertificateStore()
    {
        var own = Path.Combine(_pkiRoot, "own");
        foreach (var dir in new[] { Path.Combine(own, "certs"), Path.Combine(own, "private") })
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(dir))
            {
                File.Delete(file);
            }
        }
    }

    /// <summary>サーバを停止する。</summary>
    public async Task StopAsync()
    {
        // 起動途中で失敗したインスタンスを Stop すると SDK 内部で NullReferenceException になる。
        // 呼び出し側の catch が本来の例外を隠すため、起動に成功した場合だけ停止する。
        if (_application != null && _started)
        {
            await _application.StopAsync().ConfigureAwait(false);
        }

        _application = null;
        _server = null;
        _started = false;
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
                // BaseAddresses のホスト部がそのままバインド先になる (#86)。
                BaseAddresses = new StringCollection { EndpointUrl },
                SecurityPolicies = BuildSecurityPolicies(),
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

    /// <summary>
    /// 広告するセキュリティポリシー (#86)。既定は <c>Basic256Sha256</c> のみで、
    /// <c>None</c> は <see cref="OpcUaHostOptions.AllowInsecure"/> を立てたときだけ追加する。
    /// </summary>
    private ServerSecurityPolicyCollection BuildSecurityPolicies()
    {
        var policies = new ServerSecurityPolicyCollection
        {
            new ServerSecurityPolicy
            {
                SecurityMode = MessageSecurityMode.SignAndEncrypt,
                SecurityPolicyUri = SecurityPolicies.Basic256Sha256,
            },
        };

        if (_options.AllowInsecure)
        {
            policies.Add(new ServerSecurityPolicy
            {
                SecurityMode = MessageSecurityMode.None,
                SecurityPolicyUri = SecurityPolicies.None,
            });
        }

        return policies;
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
