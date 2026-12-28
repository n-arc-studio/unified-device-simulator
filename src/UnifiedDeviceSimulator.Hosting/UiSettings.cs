using System.Text.Json.Serialization;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// GUI から編集するアプリケーション設定 (#33)。
/// 永続化は <c>UnifiedDeviceSimulator.Data</c> の SQLite / EF Core 実装が担う (#70)。
/// ここでは DTO と、<see cref="IAppSettingsStore"/> による抽象だけを置く。
/// </summary>
public sealed class UiSettings
{
    /// <summary>デバイスモニタの自動更新を有効にするか。</summary>
    [JsonPropertyName("autoRefresh")]
    public bool AutoRefresh { get; set; } = true;

    /// <summary>自動更新の間隔（ミリ秒）。</summary>
    [JsonPropertyName("refreshIntervalMs")]
    public int RefreshIntervalMs { get; set; } = 2000;

    /// <summary>ログリングバッファの保持件数上限。</summary>
    [JsonPropertyName("logBufferLimit")]
    public int LogBufferLimit { get; set; } = 5000;

    /// <summary>起動時に前回のシミュレータ構成を復元するか。</summary>
    [JsonPropertyName("restoreOnStartup")]
    public bool RestoreOnStartup { get; set; } = true;

    /// <summary>REST API のベース URL。SPA と同一オリジンで配信する場合は相対パスで十分。</summary>
    [JsonPropertyName("restApiBaseUrl")]
    public string RestApiBaseUrl { get; set; } = "/api";

    /// <summary>SignalR ハブの URL。</summary>
    [JsonPropertyName("hubUrl")]
    public string HubUrl { get; set; } = "/hubs/live";

    /// <summary>最低ログレベル（Trace / Debug / Information / Warning / Error / Critical / None）。</summary>
    [JsonPropertyName("logLevel")]
    public string LogLevel { get; set; } = "Information";

    /// <summary>有効なプロトコルモジュールの ID 一覧。</summary>
    [JsonPropertyName("enabledProtocols")]
    public List<string> EnabledProtocols { get; set; } = new() { "mitsubishi", "omron" };

    /// <summary>OPC UA 公開の設定 (#47)。シミュレータではなく公開レイヤとして扱う。</summary>
    [JsonPropertyName("opcua")]
    public OpcUaSettings OpcUa { get; set; } = new();

    /// <summary>
    /// 最終保存時の同時実行トークン (#70)。
    /// GET で返し、PUT でそのまま返してもらうことで、他ブラウザの更新に気づかない上書きを 409 にする。
    /// 未指定（null / 空）の場合は前提条件なし＝常に上書きとして扱う。
    /// </summary>
    [JsonPropertyName("revision")]
    public string? Revision { get; set; }

    /// <summary>現在の設定のディープコピーを返す。</summary>
    public UiSettings Clone() => new()
    {
        AutoRefresh = AutoRefresh,
        RefreshIntervalMs = RefreshIntervalMs,
        LogBufferLimit = LogBufferLimit,
        RestoreOnStartup = RestoreOnStartup,
        RestApiBaseUrl = RestApiBaseUrl,
        HubUrl = HubUrl,
        LogLevel = LogLevel,
        EnabledProtocols = new List<string>(EnabledProtocols),
        OpcUa = OpcUa.Clone(),
        Revision = Revision,
    };
}
