namespace UnifiedDeviceSimulator.OpcUa;

/// <summary>
/// <see cref="OpcUaServerHost"/> の起動オプション (#86)。
/// バインド・書き込み権限・セキュリティポリシーという「誰に何を許すか」を 1 箇所に集約する。
/// </summary>
/// <remarks>
/// <see cref="BindHost"/> はそのままエンドポイント URL のホスト部にもなる。
/// OPC UA スタックは URL のホスト部を解決してそのアドレスにバインドするため、
/// <c>localhost</c> のように複数のアドレスへ展開される値をそのまま使うと
/// 意図せず全インターフェースへ待ち受けることがある。既定は <c>localhost</c> だが、
/// <see cref="OpcUaServerHost"/> 側で <c>127.0.0.1</c> へ正規化してそれを防ぐ。
/// </remarks>
public sealed record OpcUaHostOptions
{
    /// <summary>既定のバインドホスト（ループバックのみ）。</summary>
    public const string DefaultBindHost = "localhost";

    /// <summary>
    /// 待ち受けアドレス。<c>localhost</c> / <c>loopback</c> は <c>127.0.0.1</c>、
    /// <c>*</c> は <c>0.0.0.0</c>、<c>::</c> は <c>[::]</c> として扱う。
    /// </summary>
    public string BindHost { get; init; } = DefaultBindHost;

    /// <summary>リッスンポート。0 の場合は空きポートを自動選択。</summary>
    public int Port { get; init; }

    /// <summary>証明書ストアのルート。未指定時は <see cref="OpcUaServerHost.DefaultPkiRoot"/> (#103)。</summary>
    public string? PkiRoot { get; init; }

    /// <summary>
    /// ノードへの書き込みを許可するか。既定は false で、公開は読み取り専用になる (#86)。
    /// OPC UA はノースバウンドの公開レイヤであり、未認証で設備値を改写できる状態を作らない。
    /// </summary>
    public bool WriteAccess { get; init; }

    /// <summary>
    /// <c>MessageSecurityMode.None</c> を広告するか。既定は false で <c>Basic256Sha256</c> のみ (#86)。
    /// 同一マシン内のテストや、証明書を用意できない古いクライアント向けの明示的なオプトイン。
    /// </summary>
    public bool AllowInsecure { get; init; }
}
