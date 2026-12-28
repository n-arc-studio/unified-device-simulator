using System.Text.Json.Serialization;
using UnifiedDeviceSimulator.Core;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// シミュレータ 1 つ分の起動設定 (#29)。
/// <c>simulator.json</c> の <c>simulators[]</c> 要素に対応する。
/// </summary>
public sealed class SimulatorConfig
{
    /// <summary>プロトコル識別子（mitsubishi / omron / modbus / keyence）。</summary>
    [JsonPropertyName("protocol")]
    public string Protocol { get; set; } = "mitsubishi";

    /// <summary>シリーズ名（三菱のみ。省略時は既定シリーズ）。</summary>
    [JsonPropertyName("series")]
    public string? Series { get; set; }

    /// <summary>TCP リッスンポート。省略時は OS 払い出し。</summary>
    [JsonPropertyName("tcp")]
    public int? Tcp { get; set; }

    /// <summary>UDP リッスンポート。指定時は TCP と併用してデュアルプロトコルで起動。</summary>
    [JsonPropertyName("udp")]
    public int? Udp { get; set; }

    /// <summary>起動時に適用するシナリオファイルのパス（省略可）。</summary>
    [JsonPropertyName("scenario")]
    public string? Scenario { get; set; }

    /// <summary>
    /// 起動時に登録する値の自動変化ルール (#50)。
    /// <see cref="Scenario"/> の <c>dynamics</c> より後に適用されるため、同一 ID はこちらが優先される。
    /// ダッシュボード構成に保存したルールがある場合、さらにその後に適用される（#76）。
    /// </summary>
    [JsonPropertyName("dynamics")]
    public List<DynamicValueRule> Dynamics { get; set; } = new();

    /// <summary>
    /// 起動元となるダッシュボード構成の ID (#76)。
    /// GUI からの起動時に設定する。指定すると、その構成に保存された値の自動変化ルールが
    /// ここ (<see cref="Dynamics"/>) より後に適用され、画面で編集した内容が最優先になる。
    /// 未指定でも、プロトコル・シリーズ・ポートが一致する構成が 1 件だけなら同じ構成として扱う。
    /// </summary>
    [JsonPropertyName("profileId")]
    public string? ProfileId { get; set; }
}

/// <summary>REST API の設定 (#29)。</summary>
public sealed class ApiConfig
{
    /// <summary>API を有効にするか。</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>API のリッスンポート。</summary>
    [JsonPropertyName("port")]
    public int Port { get; set; } = 8080;
}

/// <summary>ログ設定 (#29)。</summary>
public sealed class LoggingConfig
{
    /// <summary>最低ログレベル（Trace / Debug / Information / Warning / Error / Critical / None）。</summary>
    [JsonPropertyName("level")]
    public string Level { get; set; } = "Information";
}

/// <summary>
/// <c>simulator.json</c> 全体の設定モデル (#29)。
/// GUI 無しで複数シミュレータを同時起動し、REST API で制御するための設定を表す。
/// </summary>
public sealed class HostConfig
{
    /// <summary>起動するシミュレータの一覧。</summary>
    [JsonPropertyName("simulators")]
    public List<SimulatorConfig> Simulators { get; set; } = new();

    /// <summary>
    /// 全体共通のシナリオファイルのパス（省略可）。
    /// 各シミュレータが独自に <see cref="SimulatorConfig.Scenario"/> を持たない場合、
    /// プロトコルが一致する最初のシミュレータに適用される。
    /// </summary>
    [JsonPropertyName("scenario")]
    public string? Scenario { get; set; }

    /// <summary>REST API の設定。</summary>
    [JsonPropertyName("api")]
    public ApiConfig Api { get; set; } = new();

    /// <summary>ログ設定。</summary>
    [JsonPropertyName("logging")]
    public LoggingConfig Logging { get; set; } = new();

    /// <summary>
    /// OPC UA 公開の設定 (#47)。起動したシミュレータの値を OPC 30000 型のアドレス空間で公開する。
    /// シミュレータそのものではなく公開レイヤのため、<see cref="Simulators"/> とは別に扱う。
    /// </summary>
    [JsonPropertyName("opcua")]
    public OpcUaSettings OpcUa { get; set; } = new();
}
