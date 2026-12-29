using System.Text.Json.Serialization;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// OPC UA 公開の設定 (#47)。
/// OPC UA はシミュレータではなく「起動中のシミュレータ全体を公開するノースバウンドのレイヤ」
/// であるため、プロトコル一覧ではなくこの設定で有効化・ポート指定する。
/// </summary>
public sealed class OpcUaSettings
{
    /// <summary>OPC UA の標準ポート。</summary>
    public const int DefaultPort = 4840;

    /// <summary>デバイス種別ごとに公開するアドレス数（0 番地からのり範囲）。</summary>
    public const int DefaultRange = 100;

    /// <summary>既定のバインドアドレス。ループバックのみ (#86)。</summary>
    public const string DefaultBindAddress = "localhost";

    /// <summary>OPC UA サーバを起動するか。</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>リッスンポート。0 の場合は空きポートを自動選択。</summary>
    [JsonPropertyName("port")]
    public int Port { get; set; } = DefaultPort;

    /// <summary>デバイス種別ごとに公開するアドレス数。1 以上。</summary>
    [JsonPropertyName("range")]
    public int Range { get; set; } = DefaultRange;

    /// <summary>
    /// 待ち受けアドレス (#86)。既定は <c>localhost</c> で、実効値は <c>127.0.0.1</c>。
    /// <c>0.0.0.0</c> にすると同一ネットワーク上から接続可能になるため、意図的に選んだ場合だけ変更する。
    /// </summary>
    [JsonPropertyName("bindAddress")]
    public string BindAddress { get; set; } = DefaultBindAddress;

    /// <summary>
    /// OPC UA 経由の書き込みを許可するか (#86)。既定は false（読み取り専用の公開）。
    /// OPC UA はノースバウンドの公開レイヤであり、認証なしに設備値を改写させる既定動作を持たない。
    /// </summary>
    [JsonPropertyName("writeAccess")]
    public bool WriteAccess { get; set; }

    /// <summary>
    /// <c>MessageSecurityMode.None</c> を広告するか (#86)。既定は false で <c>Basic256Sha256</c> のみ。
    /// 証明書を用意できないクライアントや同一マシン内のテスト向けの明示的なオプトイン。
    /// </summary>
    [JsonPropertyName("allowInsecure")]
    public bool AllowInsecure { get; set; }

    /// <summary>自己署名証明書ストアのルート。未指定時は一時ディレクトリ。</summary>
    [JsonPropertyName("pkiRoot")]
    public string? PkiRoot { get; set; }

    /// <summary>現在の設定のディープコピーを返す。</summary>
    public OpcUaSettings Clone() => new()
    {
        Enabled = Enabled,
        Port = Port,
        Range = Range,
        BindAddress = BindAddress,
        WriteAccess = WriteAccess,
        AllowInsecure = AllowInsecure,
        PkiRoot = PkiRoot,
    };
}

/// <summary>OPC UA ゲートウェイの稼働状態 DTO (#47)。</summary>
/// <param name="Enabled">設定上の有効・無効。</param>
/// <param name="Running">実際にサーバが起動しているか。</param>
/// <param name="EndpointUrl">接続先 URL。未起動時は空文字。</param>
/// <param name="Port">実際にリッスンしているポート。未起動時は 0。</param>
/// <param name="Range">デバイス種別ごとに公開するアドレス数。</param>
/// <param name="BindAddress">実際にバインドしているアドレス (#86)。未起動時は空文字。</param>
/// <param name="WriteAccess">書き込みを許可しているか (#86)。</param>
/// <param name="AllowInsecure"><c>MessageSecurityMode.None</c> を広告しているか (#86)。</param>
/// <param name="Published">公開中のシミュレータ識別子。</param>
/// <param name="Error">起動に失敗した場合の理由。成功時は null。</param>
public sealed record OpcUaStatusDto(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("running")] bool Running,
    [property: JsonPropertyName("endpointUrl")] string EndpointUrl,
    [property: JsonPropertyName("port")] int Port,
    [property: JsonPropertyName("range")] int Range,
    [property: JsonPropertyName("bindAddress")] string BindAddress,
    [property: JsonPropertyName("writeAccess")] bool WriteAccess,
    [property: JsonPropertyName("allowInsecure")] bool AllowInsecure,
    [property: JsonPropertyName("published")] IReadOnlyList<string> Published,
    [property: JsonPropertyName("error")] string? Error);
