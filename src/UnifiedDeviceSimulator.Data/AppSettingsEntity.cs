namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// アプリ設定を保持する 1 行ドキュメント (#70)。
/// <see cref="UiSettings"/> の平坦なフィールドはクエリ可能にするためカラム化し、
/// ネストされた OPC UA 設定だけが 1 カラムの JSON として入る。
/// </summary>
public sealed class AppSettingsEntity : IRowVersioned
{
    /// <summary>行は常に 1 件。主キーに固定値を使う。</summary>
    public const int SingletonId = 1;

    /// <summary>主キー。常に <see cref="SingletonId"/>。</summary>
    public int Id { get; set; } = SingletonId;

    /// <summary>デバイスモニタの自動更新を有効にするか。</summary>
    public bool AutoRefresh { get; set; } = true;

    /// <summary>自動更新の間隔（ミリ秒）。</summary>
    public int RefreshIntervalMs { get; set; } = 2000;

    /// <summary>ログリングバッファの保持件数上限。</summary>
    public int LogBufferLimit { get; set; } = 5000;

    /// <summary>起動時に前回のシミュレータ構成を復元するか。</summary>
    public bool RestoreOnStartup { get; set; } = true;

    /// <summary>REST API のベース URL。</summary>
    public string RestApiBaseUrl { get; set; } = "/api";

    /// <summary>SignalR ハブの URL。</summary>
    public string HubUrl { get; set; } = "/hubs/live";

    /// <summary>最低ログレベル名。</summary>
    public string LogLevel { get; set; } = "Information";

    /// <summary>有効なプロトコルモジュールの ID（カンマ区切り）。</summary>
    public string EnabledProtocols { get; set; } = "mitsubishi,omron";

    /// <summary>OPC UA 公開設定の JSON。</summary>
    public string OpcUaJson { get; set; } = "{}";

    /// <inheritdoc />
    public Guid RowVersion { get; set; }
}
