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
/// <remarks>
/// <see cref="SyncSources"/> により、サーバ起動後も公開シミュレータの追加・除去を
/// アドレス空間へ差分反映できる。デバイス変数の NodeId は <c>&lt;source&gt;/D0</c> のように
/// リソース名で修飾する。修飾を省くと、複数シミュレータが同じデバイス記号
/// （三菱の W とオムロンの W など）を持った瞬間に NodeId が衝突するため必須である。
/// BrowseName は <c>D0</c> のまま。
/// </remarks>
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

    /// <summary>アドレス空間構築前に指定された公開対象。構築時に一度だけ取り込む。</summary>
    private readonly List<SimulatorDeviceSource> _pendingSources;

    /// <summary>公開中のリソース。キーは <see cref="SimulatorDeviceSource.Name"/>。</summary>
    private readonly Dictionary<string, PublishedResource> _published = new(StringComparer.Ordinal);

    /// <summary>書き込みを許可するか (#86)。false のときノードは読み取り専用になる。</summary>
    private readonly bool _writeAccess;

    private BaseObjectState? _resourcesFolder;
    private BaseObjectTypeState? _ctrlConfigurationType;
    private BaseObjectTypeState? _ctrlResourceType;
    private BaseObjectTypeState? _configurableObjectType;
    private BaseObjectTypeState? _functionalGroupType;
    private ushort _ns;
    private ushort _plcopenNs;

    public DeviceNodeManager(
        IServerInternal server,
        ApplicationConfiguration configuration,
        IReadOnlyList<SimulatorDeviceSource> sources,
        bool writeAccess = false)
        : base(server, configuration, useSamplingGroups: true, NamespaceUri, PlcOpenNamespaceUri)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _pendingSources = new List<SimulatorDeviceSource>(sources);
        _writeAccess = writeAccess;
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
            // 型ノードは一度だけ定義し、以降のライブ追加で使い回す。
            _ctrlConfigurationType = AddObjectType(CtrlConfigurationTypeName, ObjectTypeIds.BaseObjectType);
            _ctrlResourceType = AddObjectType(CtrlResourceTypeName, ObjectTypeIds.BaseObjectType);
            _configurableObjectType = AddObjectType(ConfigurableObjectTypeName, ObjectTypes.FolderType);
            _functionalGroupType = AddObjectType(FunctionalGroupTypeName, ObjectTypes.FolderType);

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
                _ctrlConfigurationType.NodeId,
                ReferenceTypes.Organizes);

            _resourcesFolder = AddObject(
                configuration,
                $"{ConfigurationName}/{ResourcesName}",
                ResourcesName,
                _plcopenNs,
                _configurableObjectType.NodeId,
                ReferenceTypes.HasComponent);

            var initial = _pendingSources.ToArray();
            _pendingSources.Clear();
            foreach (var source in initial)
            {
                AddResourceLocked(source);
            }
        }
    }

    /// <summary>
    /// 公開するシミュレータ集合を現在のアドレス空間に同期する (#47)。
    /// <see cref="CreateAddressSpace"/> 実行前に呼ばれた場合は、構築時の初期値として保持する。
    /// </summary>
    /// <param name="sources">同期後の公開対象。同名が複数あれば最後のものを採用する。</param>
    public void SyncSources(IReadOnlyList<SimulatorDeviceSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        lock (Lock)
        {
            if (_resourcesFolder is null)
            {
                _pendingSources.Clear();
                _pendingSources.AddRange(sources);
                return;
            }

            var next = new Dictionary<string, SimulatorDeviceSource>(StringComparer.Ordinal);
            foreach (var source in sources)
            {
                next[source.Name] = source;
            }

            foreach (var name in _published.Keys.Where(k => !next.ContainsKey(k)).ToArray())
            {
                RemoveResourceLocked(name);
            }

            foreach (var (name, source) in next)
            {
                if (_published.TryGetValue(name, out var existing))
                {
                    // 同一内容なら再構築しない（購読中のクライアントを無駄に途切れさせない）。
                    if (existing.Source.Equals(source))
                    {
                        continue;
                    }

                    RemoveResourceLocked(name);
                }

                AddResourceLocked(source);
            }
        }
    }

    /// <summary>公開中のリソース名を一覧する。</summary>
    public IReadOnlyList<string> PublishedNames
    {
        get
        {
            lock (Lock)
            {
                return _published.Keys.OrderBy(static k => k, StringComparer.Ordinal).ToList();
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

    /// <summary>シミュレータ 1 台分のリソースサブツリーをアドレス空間へ追加する。</summary>
    private void AddResourceLocked(SimulatorDeviceSource source)
    {
        var resources = _resourcesFolder
            ?? throw new InvalidOperationException("アドレス空間が構築されていません。");
        var resourcePath = $"{ConfigurationName}/{ResourcesName}/{source.Name}";

        var resource = AddObject(
            resources,
            resourcePath,
            source.Name,
            _ns,
            _ctrlResourceType!.NodeId,
            ReferenceTypes.Organizes);

        AddObject(
            resource,
            $"{resourcePath}/{TasksName}",
            TasksName,
            _plcopenNs,
            _configurableObjectType!.NodeId,
            ReferenceTypes.HasComponent);

        AddObject(
            resource,
            $"{resourcePath}/{ProgramsName}",
            ProgramsName,
            _plcopenNs,
            _configurableObjectType.NodeId,
            ReferenceTypes.HasComponent);

        var globalVars = AddObject(
            resource,
            $"{resourcePath}/{GlobalVarsName}",
            GlobalVarsName,
            _plcopenNs,
            _functionalGroupType!.NodeId,
            ReferenceTypes.HasComponent);

        foreach (var device in source.Devices)
        {
            for (var i = 0; i < source.Range; i++)
            {
                AddDeviceVariable(globalVars, source, device, i);
            }
        }

        _published[source.Name] = new PublishedResource(source, resource);
    }

    /// <summary>リソースサブツリーを、親側の forward reference も含めてアドレス空間から除去する。</summary>
    private void RemoveResourceLocked(string name)
    {
        if (!_published.Remove(name, out var resource))
        {
            return;
        }

        // 親側に除去したノードへの参照が残ると、閲覧時に解決不能な参照としてエラーになる。
        _resourcesFolder?.RemoveReference(ReferenceTypes.Organizes, false, resource.Resource.NodeId);
        DeleteNode(SystemContext, resource.Resource.NodeId);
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
            NodeId = new NodeId($"{source.Name}/{nodeName}", _ns),
            BrowseName = new QualifiedName(nodeName, _ns),
            DisplayName = new LocalizedText(nodeName),
            DataType = device.IsWord ? DataTypeIds.UInt16 : DataTypeIds.Boolean,
            ValueRank = -1,
            // 書き込みを閉じた公開では CurrentRead のみを広告し、クライアント側でも書き込み不能に見えるようにする (#86)。
            AccessLevel = _writeAccess ? AccessLevels.CurrentReadOrWrite : AccessLevels.CurrentRead,
            UserAccessLevel = _writeAccess ? AccessLevels.CurrentReadOrWrite : AccessLevels.CurrentRead,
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
            // AccessLevel を CurrentRead にしても SDK は委譲を呼ぶため、実体側でも断る (#86)。
            if (!_writeAccess)
            {
                return new ServiceResult(StatusCodes.BadNotWritable);
            }

            // 正典に到達できない書き込みは Good を返さない (#154)。
            // null Variant は Convert.ToUInt16(null) == 0 として黙って 0 を書き、
            // 型違い (Double 等) も丸めて通してしまうため、期待型そのものを要求する。
            if (device.IsWord)
            {
                if (value is not ushort word)
                {
                    return new ServiceResult(StatusCodes.BadTypeMismatch);
                }

                source.Simulator.SetDeviceValue(plcAddress, BitConverter.GetBytes(word));
            }
            else
            {
                if (value is not bool bit)
                {
                    return new ServiceResult(StatusCodes.BadTypeMismatch);
                }

                source.Simulator.SetDeviceValue(plcAddress, new byte[] { (byte)(bit ? 1 : 0), 0x00 });
            }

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

    /// <summary>公開中のリソース 1 件。除去時に親参照の整理へ使う。</summary>
    private sealed record PublishedResource(SimulatorDeviceSource Source, BaseObjectState Resource);
}
