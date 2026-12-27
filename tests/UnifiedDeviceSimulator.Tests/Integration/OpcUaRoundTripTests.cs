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

    private static async Task WriteValueAsync(ISession session, NodeId nodeId, object value)
    {
        var nodesToWrite = new WriteValueCollection
        {
            new WriteValue { NodeId = nodeId, AttributeId = Attributes.Value, Value = new DataValue { Value = value } },
        };
        var response = await session.WriteAsync(null, nodesToWrite, CancellationToken.None);
        response.Results[0].Code.Should().Be((uint)StatusCodes.Good);
    }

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
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) });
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
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) });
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
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) });
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);

            var nsIndex = session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            nsIndex.Should().BeGreaterThan(0, "デバイス名前空間が登録されているべき");
            var d0 = new NodeId("D0", (ushort)nsIndex);

            // 初期値は 0。
            (await ReadValueAsync(session, d0)).Should().Be((ushort)0);

            // OPC UA 経由の書き込み -> シミュレータのデバイスメモリへ反映。
            await WriteValueAsync(session, d0, (ushort)1234);
            var raw = simulator.GetDeviceValue(new DeviceAddress("D", 0, 1));
            raw.Should().NotBeNull();
            BitConverter.ToUInt16(raw!, 0).Should().Be(1234);

            // シミュレータへの書き込み -> OPC UA 読み取りへ反映。
            simulator.SetDeviceValue(new DeviceAddress("D", 1, 1), BitConverter.GetBytes((ushort)9999));
            (await ReadValueAsync(session, new NodeId("D1", (ushort)nsIndex))).Should().Be((ushort)9999);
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
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) });
        var configuration = await CreateClientConfigurationAsync();
        ISession? session = null;
        try
        {
            await host.StartAsync();
            session = await ConnectAsync(configuration, host.EndpointUrl);

            var nsIndex = session.NamespaceUris.GetIndex(DeviceNodeManager.NamespaceUri);
            var m0 = new NodeId("M0", (ushort)nsIndex);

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
        var host = new OpcUaServerHost(new[] { CreateSource(simulator) });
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
}
