using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using FluentAssertions;
using Opc.Ua;
using Opc.Ua.Client;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.OpcUa;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// OPC UA サーバ (#47) の統合テスト。シミュレータを OPC UA ノードとして公開し、
/// OPC UA クライアント経由での読み書きがシミュレータのデバイスメモリと双方向で同期することを検証する。
/// </summary>
public class OpcUaRoundTripTests
{
    /// <summary>OPC UA クライアントの診断用テレメトリ。ログプロバイダを登録しないため出力は静音。</summary>
    private static readonly ITelemetryContext Telemetry = DefaultTelemetry.Create(static _ => { });

    /// <summary>セッション生成ファクトリ。廃止された <c>Session.Create</c> 静的メソッドの代替。</summary>
    private static readonly ISessionFactory SessionFactory = new DefaultSessionFactory(Telemetry);

    private static SimulatorDeviceSource CreateSource(IDeviceSimulator simulator) =>
        new(
            "Mitsubishi",
            simulator,
            new[] { new DeviceDescriptor("D", true), new DeviceDescriptor("M", false) },
            Range: 5);

    /// <summary>
    /// テスト用の起動オプション (#86)。
    /// 同一プロセス内接続なので <c>None</c> ポリシーを許し、既定で書き込みも有効にする
    /// （本番既定は <c>Basic256Sha256</c> のみ・読み取り専用）。ポート 0 で自動払い出し。
    /// </summary>
    private static OpcUaHostOptions TestOptions(bool writeAccess = true, bool allowInsecure = true) => new()
    {
        WriteAccess = writeAccess,
        AllowInsecure = allowInsecure,
    };

    private static async Task<ApplicationConfiguration> CreateClientConfigurationAsync()
    {
        var pkiRoot = Path.Combine(Path.GetTempPath(), "unified-device-simulator-opcua-test-pki", Guid.NewGuid().ToString("N"));
        var configuration = new ApplicationConfiguration
        {
            ApplicationName = "UnifiedDeviceSimulatorTestClient",
            ApplicationUri = "urn:unified-device-simulator:test-client",
            ProductUri = "https://github.com/n-arc-studio/unified-device-simulator",
            ApplicationType = ApplicationType.Client,
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "own"),
                    SubjectName = "CN=UnifiedDeviceSimulatorTestClient, O=Unified Device Simulator, C=JP",
                },
                TrustedIssuerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "issuer"),
                },
                TrustedPeerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "trusted"),
                },
                RejectedCertificateStore = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "rejected"),
                },
                AutoAcceptUntrustedCertificates = true,
                RejectSHA1SignedCertificates = true,
                MinimumCertificateKeySize = 2048,
            },
            TransportQuotas = new TransportQuotas { OperationTimeout = 15000 },
            ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = 60000 },
        };
        await configuration.ValidateAsync(ApplicationType.Client);
        return configuration;
    }

    private static async Task<ISession> ConnectAsync(ApplicationConfiguration configuration, string endpointUrl)
    {
        var endpoint = await CoreClientUtils.SelectEndpointAsync(configuration, endpointUrl, false, 15000, Telemetry, CancellationToken.None);
        // SelectEndpointAsync is nullable-annotated (unlike the obsolete sync SelectEndpoint): fail with a
        // readable message instead of an opaque NullReferenceException deep inside the stack.
        endpoint.Should().NotBeNull($"the server must advertise an endpoint at {endpointUrl}");
        var configuredEndpoint = new ConfiguredEndpoint(null, endpoint!, EndpointConfiguration.Create(configuration));
        var identity = new UserIdentity(new AnonymousIdentityToken());
        return await SessionFactory.CreateAsync(
            configuration,
            configuredEndpoint,
            updateBeforeConnect: false,
            sessionName: "unified-device-simulator-test",
            sessionTimeout: 60000,
            identity: identity,
            preferredLocales: null,
            ct: CancellationToken.None);
    }

    private static async Task<object?> ReadValueAsync(ISession session, NodeId nodeId)
    {
        var nodesToRead = new ReadValueIdCollection
        {
            new ReadValueId { NodeId = nodeId, AttributeId = Attributes.Value },
        };
        var response = await session.ReadAsync(null, 0, TimestampsToReturn.Both, nodesToRead, CancellationToken.None);
        response.Results[0].StatusCode.Code.Should().Be((uint)StatusCodes.Good);
        return response.Results[0].Value;
    }

    private static async Task WriteValueAsync(ISession session, NodeId nodeId, object value) =>
        (await WriteStatusCodeAsync(session, nodeId, value)).Should().Be((uint)StatusCodes.Good);

    /// <summary>書き込みを実行し、結果ステータスコードを返す (#86)。</summary>
    private static async Task<uint> WriteStatusCodeAsync(ISession session, NodeId nodeId, object value)
    {
        var nodesToWrite = new WriteValueCollection
        {
            new WriteValue { NodeId = nodeId, AttributeId = Attributes.Value, Value = new DataValue { Value = value } },
        };
        var response = await session.WriteAsync(null, nodesToWrite, CancellationToken.None);
        return response.Results[0].Code;
    }

    /// <summary>ノードの AccessLevel 属性を読む (#86)。</summary>
    private static async Task<uint> ReadAccessLevelAsync(ISession session, NodeId nodeId)
    {
        var nodesToRead = new ReadValueIdCollection
        {
            new ReadValueId { NodeId = nodeId, AttributeId = Attributes.AccessLevel },
        };
        var response = await session.ReadAsync(null, 0, TimestampsToReturn.Neither, nodesToRead, CancellationToken.None);
        response.Results[0].StatusCode.Code.Should().Be((uint)StatusCodes.Good);
        return (uint)Convert.ToUInt16(response.Results[0].Value);
    }

    /// <summary>指定ポートを待ち受けているローカルアドレスの一覧 (#86)。</summary>
    private static string[] ListeningAddresses(int port) =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
            .Where(e => e.Port == port)
            .Select(e => e.Address.ToString())
            .ToArray();

    /// <summary>階層参照をたどって子ノードを一覧する。</summary>
    private static async Task<ReferenceDescriptionCollection> BrowseChildrenAsync(ISession session, NodeId nodeId)
    {
        var description = new BrowseDescription
        {
            NodeId = nodeId,
            BrowseDirection = BrowseDirection.Forward,
            ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
            IncludeSubtypes = true,
            NodeClassMask = (uint)(NodeClass.Object | NodeClass.Variable | NodeClass.ObjectType),
            ResultMask = (uint)BrowseResultMask.All,
        };

        var response = await session.BrowseAsync(
            null,
            null,
            0,
            new BrowseDescriptionCollection { description },
            CancellationToken.None);

        response.Results.Should().HaveCount(1);
        response.Results[0].StatusCode.Code.Should().Be((uint)StatusCodes.Good);
        var references = response.Results[0].References;
        references.Should().NotBeEmpty($"{nodeId} の子を閲覧できるべき");
        return references;
    }

    /// <summary>親ノード配下から BrowseName が一致する子を 1 つ探す。見つからなければ null。</summary>
    private static async Task<NodeId?> TryBrowseAsync(ISession session, NodeId parentId, string browseName)
    {
        var description = new BrowseDescription
        {
            NodeId = parentId,
            BrowseDirection = BrowseDirection.Forward,
            ReferenceTypeId = ReferenceTypeIds.HierarchicalReferences,
            IncludeSubtypes = true,
            NodeClassMask = (uint)(NodeClass.Object | NodeClass.Variable | NodeClass.ObjectType),
            ResultMask = (uint)BrowseResultMask.All,
        };

        var response = await session.BrowseAsync(
            null,
            null,
            0,
            new BrowseDescriptionCollection { description },
            CancellationToken.None);

        response.Results.Should().HaveCount(1);
        response.Results[0].StatusCode.Code.Should().Be((uint)StatusCodes.Good);

        var match = response.Results[0].References.FirstOrDefault(r => r.BrowseName.Name == browseName);
        return match is null ? null : ExpandedNodeId.ToNodeId(match.NodeId, session.NamespaceUris);
    }

    /// <summary>親ノード配下から BrowseName が一致する子を 1 つだけ取り出す（重複があれば失敗）。</summary>
    private static async Task<NodeId> BrowseSingleAsync(ISession session, NodeId parentId, string browseName)
    {
        var matches = (await BrowseChildrenAsync(session, parentId))
            .Where(r => r.BrowseName.Name == browseName)
            .ToList();

        matches.Should().HaveCount(1, $"{parentId} 配下に {browseName} がちょうど 1 つ存在するべき");
        var nodeId = ExpandedNodeId.ToNodeId(matches[0].NodeId, session.NamespaceUris);
        nodeId.Should().NotBeNull();
        return nodeId!;
    }

    [Fact]
    public async Task Server_ExposesPlcOpenHierarchyUnderDeviceSet()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions());
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);

            var nsIndex = (ushort)session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var deviceSet = new NodeId(DeviceNodeManager.DeviceSetName, nsIndex);

            // DeviceSet -> CtrlConfigurationType -> Resources -> CtrlResourceType -> GlobalVars
            var configurationId = await BrowseSingleAsync(session, deviceSet, DeviceNodeManager.ConfigurationName);
            var resourcesId = await BrowseSingleAsync(session, configurationId, DeviceNodeManager.ResourcesName);
            var resourceId = await BrowseSingleAsync(session, resourcesId, "Mitsubishi");

            await BrowseSingleAsync(session, resourceId, DeviceNodeManager.TasksName);
            await BrowseSingleAsync(session, resourceId, DeviceNodeManager.ProgramsName);

            var globalVarsRef = (await BrowseChildrenAsync(session, resourceId))
                .Single(r => r.BrowseName.Name == DeviceNodeManager.GlobalVarsName);
            var globalVarsId = ExpandedNodeId.ToNodeId(globalVarsRef.NodeId, session.NamespaceUris)!;

            // GlobalVars の BrowseName は PLCopen 名前空間で修飾されている（OPC 30000 §12.5）。
            var plcopenIndex = session.NamespaceUris.GetIndex(DeviceNodeManager.PlcOpenNamespaceUri);
            plcopenIndex.Should().BeGreaterThan(0, "OPC 30000 の名前空間が登録されているべき");
            globalVarsRef.BrowseName.NamespaceIndex.Should().Be((ushort)plcopenIndex);

            // デバイス値は GlobalVars 配下に公開される。
            var d0 = await BrowseSingleAsync(session, globalVarsId, "D0");
            (await ReadValueAsync(session, d0)).Should().Be((ushort)0);

            await WriteValueAsync(session, d0, (ushort)4321);
            (await ReadValueAsync(session, d0)).Should().Be((ushort)4321);
        }
        finally
        {
            if (session != null)
            {
                await session.CloseAsync(CancellationToken.None);
            }

            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_ExposesPlcOpenObjectTypes()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions());
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);

            var nsIndex = (ushort)session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var plcopenIndex = (ushort)session.NamespaceUris.GetIndex(DeviceNodeManager.PlcOpenNamespaceUri);

            // 型ノードは BrowseName を PLCopen 名前空間で持ち、定義した親型のサブタイプとして閲覧できる。
            var expected = new[]
            {
                (DeviceNodeManager.CtrlConfigurationTypeName, (NodeId)ObjectTypeIds.BaseObjectType),
                (DeviceNodeManager.CtrlResourceTypeName, ObjectTypeIds.BaseObjectType),
                (DeviceNodeManager.ConfigurableObjectTypeName, ObjectTypes.FolderType),
                (DeviceNodeManager.FunctionalGroupTypeName, ObjectTypes.FolderType),
            };

            foreach (var (typeName, superType) in expected)
            {
                var typeNode = new NodeId($"Types/{typeName}", nsIndex);
                var node = await session.NodeCache.FindAsync(typeNode, CancellationToken.None);
                node.Should().NotBeNull($"{typeName} がアドレス空間に存在するべき");
                node!.BrowseName.NamespaceIndex.Should().Be(plcopenIndex);

                var subtypes = (await BrowseChildrenAsync(session, superType))
                    .Where(r => r.BrowseName.Name == typeName)
                    .ToList();
                subtypes.Should().HaveCount(1, $"{typeName} が {superType} のサブタイプとして閲覧できるべき");
            }
        }
        finally
        {
            if (session != null)
            {
                await session.CloseAsync(CancellationToken.None);
            }

            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_ExposesWordDevice_AndSynchronizesBidirectionally()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions());
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);

            var nsIndex = session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            nsIndex.Should().BeGreaterThan(0, "デバイス名前空間が登録されているべき");

            // NodeId はリソース名で修飾される（複数シミュレータの同名デバイス記号衝突を防ぐため）。
            var d0 = new NodeId("Mitsubishi/D0", (ushort)nsIndex);

            // 初期値は 0。
            (await ReadValueAsync(session, d0)).Should().Be((ushort)0);

            // OPC UA 経由の書き込み -> シミュレータのデバイスメモリへ反映。
            await WriteValueAsync(session, d0, (ushort)1234);
            var raw = simulator.GetDeviceValue(new DeviceAddress("D", 0, 1));
            raw.Should().NotBeNull();
            BitConverter.ToUInt16(raw!, 0).Should().Be(1234);

            // シミュレータへの書き込み -> OPC UA 読み取りへ反映。
            simulator.SetDeviceValue(new DeviceAddress("D", 1, 1), BitConverter.GetBytes((ushort)9999));
            (await ReadValueAsync(session, new NodeId("Mitsubishi/D1", (ushort)nsIndex))).Should().Be((ushort)9999);
        }
        finally
        {
            if (session != null)
            {
                await session.CloseAsync(CancellationToken.None);
            }

            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_ExposesBitDevice_AsBoolean()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions());
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);

            var nsIndex = session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var m0 = new NodeId("Mitsubishi/M0", (ushort)nsIndex);

            (await ReadValueAsync(session, m0)).Should().Be(false);

            // OPC UA 経由で true を書き込む -> シミュレータのビットが立つ。
            await WriteValueAsync(session, m0, true);
            var raw = simulator.GetDeviceValue(new DeviceAddress("M", 0, 1));
            raw.Should().NotBeNull();
            raw![0].Should().NotBe(0);
        }
        finally
        {
            if (session != null)
            {
                await session.CloseAsync(CancellationToken.None);
            }

            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_AdvertisesBasic256Sha256Endpoint()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions());
        var configuration = await CreateClientConfigurationAsync();
        try
        {
            await host.StartAsync();
            // セキュアエンドポイントの選択を要求し、Basic256Sha256 が提供されていることを確認する。
            var secured = await CoreClientUtils.SelectEndpointAsync(configuration, host.EndpointUrl, true, 15000, Telemetry, CancellationToken.None);
            secured.Should().NotBeNull("セキュリティで保護されたエンドポイントが提供されているべき");
            secured!.SecurityPolicyUri.Should().Be(SecurityPolicies.Basic256Sha256);
        }
        finally
        {
            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Gateway_AddsAndRemovesSimulatorWhileRunning()
    {
        var mitsubishi = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        var omron = new OmronFINSSimulator();
        var gateway = new OpcUaGateway();
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            gateway.Publish(new SimulatorDeviceSource(
                "Mitsubishi", mitsubishi, new[] { new DeviceDescriptor("D", true) }, Range: 3));
            // 既定ポート (4840) を使わないよう自動払い出しを指定する。実機や docker スタックが
            // 4840 を使用中だと、別サーバへ接続して誤った結果になる。
            await gateway.StartAsync(TestOptions());
            session = await ConnectAsync(configuration, gateway.EndpointUrl);

            var nsIndex = (ushort)session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var deviceSet = new NodeId(DeviceNodeManager.DeviceSetName, nsIndex);
            var configurationId = await BrowseSingleAsync(session, deviceSet, DeviceNodeManager.ConfigurationName);
            var resourcesId = await BrowseSingleAsync(session, configurationId, DeviceNodeManager.ResourcesName);

            (await TryBrowseAsync(session, resourcesId, "Omron"))
                .Should().BeNull("起動時に公開していなかったシミュレータは存在しない");

            // 起動後に公開したシミュレータが、サーバを再起動せずに閲覧・読み書きできる。
            gateway.Publish(new SimulatorDeviceSource(
                "Omron", omron, new[] { new DeviceDescriptor("DM", true) }, Range: 3));

            var omronResource = await TryBrowseAsync(session, resourcesId, "Omron");
            omronResource.Should().NotBeNull("起動後に公開したシミュレータが閲覧できるべき");

            var omronVars = await BrowseSingleAsync(session, omronResource!, DeviceNodeManager.GlobalVarsName);
            var dm0 = await BrowseSingleAsync(session, omronVars, "DM0");
            (await ReadValueAsync(session, dm0)).Should().Be((ushort)0);

            await WriteValueAsync(session, dm0, (ushort)777);
            var raw = omron.GetDeviceValue(new DeviceAddress("DM", 0, 1));
            raw.Should().NotBeNull();
            BitConverter.ToUInt16(raw!, 0).Should().Be(777);

            // 公開解除ではリソースサブツリーごと消え、他の公開対象は残る。
            gateway.Unpublish("Omron");
            (await TryBrowseAsync(session, resourcesId, "Omron"))
                .Should().BeNull("公開解除したシミュレータは閲覧できないべき");

            (await TryBrowseAsync(session, resourcesId, "Mitsubishi")).Should().NotBeNull();
            (await ReadValueAsync(session, new NodeId("Mitsubishi/D0", nsIndex))).Should().Be((ushort)0);
        }
        finally
        {
            if (session != null)
            {
                await session.CloseAsync(CancellationToken.None);
            }

            await gateway.DisposeAsync();
            await mitsubishi.StopAsync();
            await omron.StopAsync();
        }
    }

    [Fact]
    public async Task Gateway_PublishesSourcesRegisteredBeforeStart()
    {
        var modbus = new ModbusSimulator();
        var gateway = new OpcUaGateway();
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            // 起動前に登録した分は、アドレス空間構築時にまとめて取り込まれる。
            gateway.Publish(new SimulatorDeviceSource(
                "Modbus", modbus, new[] { new DeviceDescriptor("4X", true) }, Range: 2));
            gateway.Publish(new SimulatorDeviceSource(
                "Keyence", new KeyenceSLMPSimulator(), new[] { new DeviceDescriptor("R", true) }, Range: 2));

            await gateway.StartAsync(TestOptions());
            gateway.IsRunning.Should().BeTrue();
            gateway.Port.Should().BeGreaterThan(0);
            gateway.PublishedNames.Should().BeEquivalentTo("Keyence", "Modbus");

            session = await ConnectAsync(configuration, gateway.EndpointUrl);
            var nsIndex = (ushort)session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var deviceSet = new NodeId(DeviceNodeManager.DeviceSetName, nsIndex);
            var configurationId = await BrowseSingleAsync(session, deviceSet, DeviceNodeManager.ConfigurationName);
            var resourcesId = await BrowseSingleAsync(session, configurationId, DeviceNodeManager.ResourcesName);

            (await TryBrowseAsync(session, resourcesId, "Modbus")).Should().NotBeNull();
            (await TryBrowseAsync(session, resourcesId, "Keyence")).Should().NotBeNull();

            // リソース名で修飾された NodeId 経由で、同じデバイス記号でも別々の値を持つ。
            modbus.SetDeviceValue(new DeviceAddress("4X", 0, 1), BitConverter.GetBytes((ushort)4242));
            (await ReadValueAsync(session, new NodeId("Modbus/4X0", nsIndex))).Should().Be((ushort)4242);
        }
        finally
        {
            if (session != null)
            {
                await session.CloseAsync(CancellationToken.None);
            }

            await gateway.DisposeAsync();
            await modbus.StopAsync();
        }
    }

    // --- #86: バインド・書き込み権限・セキュリティポリシーの既定値 -------------------

    [Fact]
    public async Task Server_BindsToLoopbackOnly_ByDefault()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        // 既定（BindHost 未指定）で待ち受けアドレスがループバックに限定されること。
        // 旧実装は "localhost" をそのまま URL にしていたため、全インターフェースへ露出していた。
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions());
        try
        {
            await host.StartAsync();

            host.BindAddress.Should().Be("127.0.0.1");
            host.EndpointUrl.Should().StartWith("opc.tcp://127.0.0.1:");

            var port = new Uri(host.EndpointUrl).Port;
            var addresses = ListeningAddresses(port);
            addresses.Should().NotBeEmpty("サーバは起動している");
            addresses
                .Where(address => !IPAddress.TryParse(address, out var ip) || !IPAddress.IsLoopback(ip))
                .Should().BeEmpty("既定の公開はループバック限定 (#86)");
        }
        finally
        {
            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Theory]
    [InlineData("localhost", "127.0.0.1")]
    [InlineData("loopback", "127.0.0.1")]
    [InlineData("127.0.0.1", "127.0.0.1")]
    [InlineData("0.0.0.0", "0.0.0.0")]
    [InlineData("*", "0.0.0.0")]
    [InlineData("::", "[::]")]
    [InlineData("192.168.1.20", "192.168.1.20")]
    public void Server_NormalizesBindHost_AndMirrorsItInTheEndpointUrl(string bindHost, string expected)
    {
        // 起動せず正規化だけ見る（ワイルドカードを実バインドしないため）。
        var host = new OpcUaServerHost(Array.Empty<SimulatorDeviceSource>(), new OpcUaHostOptions
        {
            BindHost = bindHost,
            Port = 55_999,
        });

        host.BindAddress.Should().Be(expected);
        host.EndpointUrl.Should().Be($"opc.tcp://{expected}:55999/unified-device-simulator");
    }

    [Fact]
    public void Server_KeepsLoopbackSilent_ButWarnsOnExternalBind()
    {
        new OpcUaServerHost(Array.Empty<SimulatorDeviceSource>(), new OpcUaHostOptions { Port = 55_998 })
            .SecurityWarnings.Should().BeEmpty();

        var external = new OpcUaServerHost(
            Array.Empty<SimulatorDeviceSource>(),
            new OpcUaHostOptions { BindHost = "0.0.0.0", Port = 55_997 });

        external.SecurityWarnings.Should().HaveCount(1);
        external.SecurityWarnings[0].Should().Contain("0.0.0.0");

        // 対外公開 + 書き込み許可 + None 許可なら、それぞれの危険について警告する。
        var exposed = new OpcUaServerHost(
            Array.Empty<SimulatorDeviceSource>(),
            new OpcUaHostOptions { BindHost = "0.0.0.0", Port = 55_996, WriteAccess = true, AllowInsecure = true });

        exposed.SecurityWarnings.Should().HaveCount(3);
        exposed.SecurityWarnings.Should().ContainSingle(w => w.Contains("書き込み"));
        exposed.SecurityWarnings.Should().ContainSingle(w => w.Contains("MessageSecurityMode.None"));
    }

    [Fact]
    public async Task Server_RejectsWrite_WhenWriteAccessDisabled()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions(writeAccess: false));
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);
            var nsIndex = (ushort)session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var d0 = new NodeId("Mitsubishi/D0", nsIndex);

            // AccessLevel を見ればクライアント側でも書き込み不能だと分かる。
            (await ReadAccessLevelAsync(session, d0)).Should().Be((uint)AccessLevels.CurrentRead);

            (await WriteStatusCodeAsync(session, d0, (ushort)1234)).Should().Be((uint)StatusCodes.BadNotWritable);
            simulator.GetDeviceValue(new DeviceAddress("D", 0, 1)).Should().BeNull("書き込みはメモリへ到達しない");
        }
        finally
        {
            if (session != null)
            {
                await session.CloseAsync(CancellationToken.None);
            }

            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_RejectsWrites_ThatCannotReachCanonical()
    {
        // #154: 正典に到達できない書き込みは Good を返してはならない。
        // 旧実装は Convert.ToUInt16(value) のため null Variant が 0 化けて Good を
        // 返し、Double 等の型違いも丸めて通過していた。
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions());
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);
            var nsIndex = (ushort)session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var d0 = new NodeId("Mitsubishi/D0", nsIndex);
            var m0 = new NodeId("Mitsubishi/M0", nsIndex);

            // 前提: 正常な書き込みは届く。
            await WriteValueAsync(session, d0, (ushort)0x0100);

            (await WriteStatusCodeAsync(session, d0, null!)).Should().NotBe(
                (uint)StatusCodes.Good, "null Variant は 0 に化けずエラーでなければならない");
            (await WriteStatusCodeAsync(session, d0, 1.5)).Should().NotBe(
                (uint)StatusCodes.Good, "Double を UInt16 ノードへ書いても通してはならない");
            (await WriteStatusCodeAsync(session, m0, (ushort)1)).Should().NotBe(
                (uint)StatusCodes.Good, "ushort を Boolean ノードへ書いても通してはならない");

            var raw = simulator.GetDeviceValue(new DeviceAddress("D", 0, 1));
            BitConverter.ToUInt16(raw!, 0).Should().Be((ushort)0x0100, "拒否された書き込みは正典を変えない");
            simulator.GetDeviceValue(new DeviceAddress("M", 0, 1)).Should().BeNull("拒否されたビット書き込みは正典を変えない");
        }
        finally
        {
            if (session != null)
            {
                await session.CloseAsync(CancellationToken.None);
            }

            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_AdvertisesWriteableAccessLevel_WhenWriteAccessEnabled()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions(writeAccess: true));
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);
            var nsIndex = (ushort)session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var d0 = new NodeId("Mitsubishi/D0", nsIndex);

            (await ReadAccessLevelAsync(session, d0)).Should().Be((uint)AccessLevels.CurrentReadOrWrite);
            await WriteValueAsync(session, d0, (ushort)4321);
            (await ReadValueAsync(session, d0)).Should().Be((ushort)4321);
        }
        finally
        {
            if (session != null)
            {
                await session.CloseAsync(CancellationToken.None);
            }

            await host.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_HidesInsecureEndpoint_UntilOptedIn()
    {
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1);
        await simulator.StartAsync(0);
        var configuration = await CreateClientConfigurationAsync();

        // 既定: セキュリティなしを要求しても None には辿り着けない。
        var secureOnly = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions(allowInsecure: false));
        try
        {
            await secureOnly.StartAsync();
            var selected = await CoreClientUtils.SelectEndpointAsync(
                configuration, secureOnly.EndpointUrl, useSecurity: false, 15000, Telemetry, CancellationToken.None);
            selected.Should().NotBeNull();
            selected!.SecurityMode.Should().NotBe(MessageSecurityMode.None, "None は既定で広告しない (#86)");
        }
        finally
        {
            await secureOnly.DisposeAsync();
        }

        // オプトイン: 明示的に立てたときだけ None が選べる。
        var optedIn = new OpcUaServerHost(new[] { CreateSource(simulator) }, TestOptions(allowInsecure: true));
        try
        {
            await optedIn.StartAsync();
            var selected = await CoreClientUtils.SelectEndpointAsync(
                configuration, optedIn.EndpointUrl, useSecurity: false, 15000, Telemetry, CancellationToken.None);
            selected.Should().NotBeNull();
            selected!.SecurityMode.Should().Be(MessageSecurityMode.None);
        }
        finally
        {
            await optedIn.DisposeAsync();
            await simulator.StopAsync();
        }
    }

    [Fact]
    public async Task Server_RegeneratesCertificate_WhenBindAddressChanges()
    {
        // バインドを変えると既存の自己署名証明書の SAN が現在のエンドポイントと合わなくなる。
        // SDK は再生成せず BadConfigurationError を投げるため、自動で作り直すことを確認する (#86)。
        var pkiRoot = Path.Combine(Path.GetTempPath(), "unified-device-simulator-opcua-test-pki", Guid.NewGuid().ToString("N"));
        var first = new OpcUaServerHost(
            Array.Empty<SimulatorDeviceSource>(),
            new OpcUaHostOptions { Port = 55_995, PkiRoot = pkiRoot });
        try
        {
            await first.StartAsync();
            first.SecurityWarnings.Should().NotContain(w => w.Contains("証明書"));
        }
        finally
        {
            await first.DisposeAsync();
        }

        var second = new OpcUaServerHost(
            Array.Empty<SimulatorDeviceSource>(),
            new OpcUaHostOptions { Port = 55_994, BindHost = "127.0.0.2", PkiRoot = pkiRoot });
        try
        {
            await second.StartAsync();
            second.BindAddress.Should().Be("127.0.0.2");
            second.SecurityWarnings.Should().Contain(w => w.Contains("証明書"), "バインド変更の再生成を警告として残す");
        }
        finally
        {
            await second.DisposeAsync();
            Directory.Delete(pkiRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Gateway_ExposesBindAddressAndWarnings_OnlyWhileRunning()
    {
        var gateway = new OpcUaGateway();

        // 未起動時は空。Status 組み立て側が null を扱わなくて済む契約。
        gateway.BindAddress.Should().BeEmpty();
        gateway.SecurityWarnings.Should().BeEmpty();

        try
        {
            await gateway.StartAsync(TestOptions());
            gateway.BindAddress.Should().Be("127.0.0.1");
            gateway.SecurityWarnings.Should().BeEmpty("ループバック限定なので警告なし");
        }
        finally
        {
            await gateway.DisposeAsync();
        }

        gateway.BindAddress.Should().BeEmpty("停止後も同じ契約");
        gateway.SecurityWarnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Gateway_PortConflict_ReportsTheBindAddressItTried()
    {
        // ループバック限定の公開なのに、全アドレス (0.0.0.0) 用の空き確認をすると
        // 「空いている」と判定できないまま起動し、繋がらないサーバが生まれる (#86)。
        var port = GetFreeLoopbackPort();
        using var blocker = new TcpListener(IPAddress.Loopback, port);
        blocker.Start();

        var gateway = new OpcUaGateway();
        var act = async () => await gateway.StartAsync(
            new OpcUaHostOptions { Port = port, BindHost = "localhost", WriteAccess = true, AllowInsecure = true });

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain(port.ToString())
            .And.Contain("127.0.0.1", "どのアドレスで待ち受けられなかったかが分からないと調査できない");

        gateway.IsRunning.Should().BeFalse();
        gateway.BindAddress.Should().BeEmpty("起動に失敗したゲートウェイは状態を残さない");
    }

    /// <summary>まだ誰も待機していないループバックポートを 1 個あける。</summary>
    private static int GetFreeLoopbackPort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}
