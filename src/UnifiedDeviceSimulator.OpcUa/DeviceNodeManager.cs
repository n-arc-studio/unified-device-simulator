using Opc.Ua;
using Opc.Ua.Server;

namespace UnifiedDeviceSimulator.OpcUa;

/// <summary>
/// シミュレータデバイスを OPC 30000（OPC UA for Programmable Logic Controllers based on
/// IEC 61131-3）の情報モデルに沿った階層で公開するノードマネージャ (#47)。
/// <code>
/// Objects
///  └─ DeviceSet                  （OPC UA for DI のデバイス格納フォルダ）
///      └─ SimulatorConfiguration （CtrlConfigurationType）
///          └─ Resources          （ConfigurableObjectType）
///              └─ &lt;source&gt;       （CtrlResourceType）
///                  ├─ Tasks      （ConfigurableObjectType）
///                  ├─ Programs   （ConfigurableObjectType）
///                  └─ GlobalVars （FunctionalGroupType / VAR_GLOBAL 相当のデバイス値）
///                      └─ D0 … M99（BaseDataVariableType）
/// </code>
/// 公式ノードセット（OPC 30000 / OPC UA for DI）は同梱しないため、型ノードの NodeId は
/// 本サーバの名前空間で採番し、仕様由来の BrowseName だけを PLCopen 名前空間で修飾する。
/// したがって本実装は「OPC 30000 に準拠した形（based on）」であり、認証済みの準拠を意味しない。
/// 読み書きは <see cref="BaseVariableState.OnReadValue"/> / <see cref="BaseVariableState.OnWriteValue"/>
/// 経由でコアの <see cref="Core.IDeviceSimulator"/> に橋渡しする。
/// </summary>
public sealed class DeviceNodeManager : CustomNodeManager2
{
    /// <summary>インスタンスノードが属する名前空間 URI。</summary>
    public const string NamespaceUri = "urn:unified-device-simulator:devices";

    /// <summary>OPC 30000 の名前空間 URI。仕様由来の BrowseName を修飾する。</summary>
    public const string PlcOpenNamespaceUri = "http://PLCopen.org/OpcUa/IEC61131-3/";

    /// <summary>OPC 30000 が定義するコントローラ設定の型名。</summary>
    public const string CtrlConfigurationTypeName = "CtrlConfigurationType";

    /// <summary>OPC 30000 が定義するリソースの型名。</summary>
    public const string CtrlResourceTypeName = "CtrlResourceType";

    /// <summary>OPC 30000 が定義する設定オブジェクト格納用の型名（Resources / Tasks / Programs）。</summary>
    public const string ConfigurableObjectTypeName = "ConfigurableObjectType";

    /// <summary>OPC 30000 が GlobalVars に使う機能グループの型名。</summary>
    public const string FunctionalGroupTypeName = "FunctionalGroupType";

    /// <summary>OPC UA for DI がデバイス格納フォルダと決めている BrowseName。</summary>
    public const string DeviceSetName = "DeviceSet";

    /// <summary>本サーバが公開するコントローラ設定ノードの BrowseName。</summary>
    public const string ConfigurationName = "SimulatorConfiguration";

    /// <summary>リソースを格納するノードの BrowseName。</summary>
    public const string ResourcesName = "Resources";

    /// <summary>タスクを格納するノードの BrowseName。</summary>
    public const string TasksName = "Tasks";

    /// <summary>プログラムを格納するノードの BrowseName。</summary>
    public const string ProgramsName = "Programs";

    /// <summary>VAR_GLOBAL 相当のデバイスを格納するノードの BrowseName。</summary>
    public const string GlobalVarsName = "GlobalVars";

    private readonly IReadOnlyList<SimulatorDeviceSource> _sources;
    private ushort _ns;
    private ushort _plcopenNs;

    public DeviceNodeManager(
        IServerInternal server,
        ApplicationConfiguration configuration,
        IReadOnlyList<SimulatorDeviceSource> sources)
        : base(server, configuration, NamespaceUri, PlcOpenNamespaceUri)
    {
        _sources = sources;
    }

    /// <inheritdoc/>
    public override void CreateAddressSpace(IDictionary<NodeId, IList<IReference>> externalReferences)
    {
        lock (Lock)
        {
            _ns = (ushort)NamespaceIndex;

            // 名前空間が解決できない場合は自前名前空間へ退避する（BrowseName の修飾だけ失われる）。
            var resolved = SystemContext.NamespaceUris.GetIndex(PlcOpenNamespaceUri);
            _plcopenNs = resolved > 0 ? (ushort)resolved : _ns;

            if (!externalReferences.TryGetValue(ObjectIds.ObjectsFolder, out var references))
            {
                externalReferences[ObjectIds.ObjectsFolder] = references = new List<IReference>();
            }

            // 公式ノードセットは同梱しないため、仕様由来の型は本サーバで定義する。
            var ctrlConfigurationType = AddObjectType(CtrlConfigurationTypeName, ObjectTypeIds.BaseObjectType);
            var ctrlResourceType = AddObjectType(CtrlResourceTypeName, ObjectTypeIds.BaseObjectType);
            var configurableObjectType = AddObjectType(ConfigurableObjectTypeName, ObjectTypes.FolderType);
            var functionalGroupType = AddObjectType(FunctionalGroupTypeName, ObjectTypes.FolderType);

            var deviceSet = new FolderState(null)
            {
                SymbolicName = DeviceSetName,
                NodeId = new NodeId(DeviceSetName, _ns),
                BrowseName = new QualifiedName(DeviceSetName, _ns),
                DisplayName = new LocalizedText(DeviceSetName),
            };
            references.Add(new NodeStateReference(ReferenceTypes.Organizes, false, deviceSet.NodeId));
            AddPredefinedNode(SystemContext, deviceSet);

            var configuration = AddObject(
                deviceSet,
                ConfigurationName,
                ConfigurationName,
                _plcopenNs,
                ctrlConfigurationType.NodeId,
                ReferenceTypes.Organizes);

            var resources = AddObject(
                configuration,
                $"{ConfigurationName}/{ResourcesName}",
                ResourcesName,
                _plcopenNs,
                configurableObjectType.NodeId,
                ReferenceTypes.HasComponent);

            foreach (var source in _sources)
            {
                var resourcePath = $"{ConfigurationName}/{ResourcesName}/{source.Name}";

                var resource = AddObject(
                    resources,
                    resourcePath,
                    source.Name,
                    _ns,
                    ctrlResourceType.NodeId,
                    ReferenceTypes.Organizes);

                AddObject(
                    resource,
                    $"{resourcePath}/{TasksName}",
                    TasksName,
                    _plcopenNs,
                    configurableObjectType.NodeId,
                    ReferenceTypes.HasComponent);

                AddObject(
                    resource,
                    $"{resourcePath}/{ProgramsName}",
                    ProgramsName,
                    _plcopenNs,
                    configurableObjectType.NodeId,
                    ReferenceTypes.HasComponent);

                var globalVars = AddObject(
                    resource,
                    $"{resourcePath}/{GlobalVarsName}",
                    GlobalVarsName,
                    _plcopenNs,
                    functionalGroupType.NodeId,
                    ReferenceTypes.HasComponent);

                foreach (var device in source.Devices)
                {
                    for (var i = 0; i < source.Range; i++)
                    {
                        AddDeviceVariable(globalVars, source, device, i);
                    }
                }
            }
        }
    }

    /// <summary>
    /// OPC 30000 由来のオブジェクト型を定義する。
    /// BrowseName は PLCopen 名前空間、NodeId は本サーバの名前空間に採番する。
    /// </summary>
    private BaseObjectTypeState AddObjectType(string name, NodeId superType)
    {
        var type = new BaseObjectTypeState
        {
            SymbolicName = name,
            NodeId = new NodeId($"Types/{name}", _ns),
            BrowseName = new QualifiedName(name, _plcopenNs),
            DisplayName = new LocalizedText(name),
            SuperTypeId = superType,
        };

        AddPredefinedNode(SystemContext, type);
        return type;
    }

    /// <summary>親ノードへ参照を張ったうえで子オブジェクトを追加する。</summary>
    private BaseObjectState AddObject(
        NodeState parent,
        string nodeIdPath,
        string browseName,
        ushort browseNamespace,
        NodeId typeDefinition,
        NodeId referenceType)
    {
        var state = new BaseObjectState(parent)
        {
            SymbolicName = browseName,
            NodeId = new NodeId(nodeIdPath, _ns),
            BrowseName = new QualifiedName(browseName, browseNamespace),
            DisplayName = new LocalizedText(browseName),
            TypeDefinitionId = typeDefinition,
            ReferenceTypeId = referenceType,
        };

        parent.AddReference(referenceType, false, state.NodeId);
        AddPredefinedNode(SystemContext, state);
        return state;
    }

    private void AddDeviceVariable(
        NodeState parent,
        SimulatorDeviceSource source,
        DeviceDescriptor device,
        int address)
    {
        var nodeName = $"{device.DeviceType}{address}";
        var variable = new BaseDataVariableState(parent)
        {
            SymbolicName = nodeName,
            NodeId = new NodeId(nodeName, _ns),
            BrowseName = new QualifiedName(nodeName, _ns),
            DisplayName = new LocalizedText(nodeName),
            DataType = device.IsWord ? DataTypeIds.UInt16 : DataTypeIds.Boolean,
            ValueRank = -1,
            AccessLevel = AccessLevels.CurrentReadOrWrite,
            UserAccessLevel = AccessLevels.CurrentReadOrWrite,
            Value = device.IsWord ? (object)(ushort)0 : false,
        };

        var plcAddress = new Core.DeviceAddress(device.DeviceType, address, 1);
        variable.OnReadValue = (
            ISystemContext ctx,
            NodeState node,
            NumericRange indexRange,
            QualifiedName dataEncoding,
            ref object value,
            ref StatusCode statusCode,
            ref DateTime timestamp) =>
        {
            value = ReadDeviceValue(source.Simulator, plcAddress, device.IsWord);
            return ServiceResult.Good;
        };
        variable.OnWriteValue = (
            ISystemContext ctx,
            NodeState node,
            NumericRange indexRange,
            QualifiedName dataEncoding,
            ref object value,
            ref StatusCode statusCode,
            ref DateTime timestamp) =>
        {
            WriteDeviceValue(source.Simulator, plcAddress, device.IsWord, value);
            return ServiceResult.Good;
        };

        parent.AddReference(ReferenceTypes.HasComponent, false, variable.NodeId);
        AddPredefinedNode(SystemContext, variable);
    }

    private static object ReadDeviceValue(Core.IDeviceSimulator simulator, Core.DeviceAddress address, bool isWord)
    {
        var bytes = simulator.GetDeviceValue(address);
        if (isWord)
        {
            if (bytes == null || bytes.Length < 2)
            {
                return (ushort)0;
            }

            return BitConverter.ToUInt16(bytes, 0);
        }

        return bytes != null && bytes.Length > 0 && bytes[0] != 0;
    }

    private static void WriteDeviceValue(Core.IDeviceSimulator simulator, Core.DeviceAddress address, bool isWord, object value)
    {
        if (isWord)
        {
            var word = Convert.ToUInt16(value);
            simulator.SetDeviceValue(address, BitConverter.GetBytes(word));
        }
        else
        {
            var bit = value is bool b && b;
            simulator.SetDeviceValue(address, new byte[] { (byte)(bit ? 1 : 0), 0x00 });
        }
    }
}
