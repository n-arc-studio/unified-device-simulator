using System.Text.Json.Serialization;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Simulators;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// 起動中のシミュレータの内部保持 (#29)。
/// </summary>
internal sealed class RunningSimulator
{
    public RunningSimulator(string id, SimulatorConfig config, IDeviceSimulator simulator)
    {
        Id = id;
        Config = config;
        Simulator = simulator;
        StartedAt = DateTime.UtcNow;
    }

    public string Id { get; }

    public SimulatorConfig Config { get; }

    public IDeviceSimulator Simulator { get; }

    /// <summary>
    /// 起動元となったダッシュボード構成の ID (#76)。
    /// 実行中のダイナミクス変更を永続ルールへ書き戻すためのキーで、解決できなかった場合は null。
    /// </summary>
    public string? ProfileId { get; set; }

    /// <summary>起動時刻 (UTC)。アップタイム算出に使用する (#33)。</summary>
    public DateTime StartedAt { get; }

    public RunningSimulatorInfo ToInfo()
    {
        // 接続数・操作カウントは DeviceSimulatorBase 側で保持している (#33)。
        var stats = Simulator as UnifiedDeviceSimulator.Simulators.DeviceSimulatorBase;
        var uptime = Simulator.IsRunning
            ? (long)(DateTime.UtcNow - StartedAt).TotalSeconds
            : 0L;

        return new RunningSimulatorInfo(
            Id,
            Config.Protocol,
            Config.Series,
            Config.Tcp,
            Config.Udp,
            Simulator.IsRunning,
            uptime,
            stats?.ActiveConnections ?? 0,
            stats?.ReadOperations ?? 0L,
            stats?.WriteOperations ?? 0L);
    }
}

/// <summary>起動中シミュレータの一覧用 DTO (#29)。統計項目は #33 で追加。</summary>
public sealed record RunningSimulatorInfo(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("protocol")] string Protocol,
    [property: JsonPropertyName("series")] string? Series,
    [property: JsonPropertyName("tcp")] int? Tcp,
    [property: JsonPropertyName("udp")] int? Udp,
    [property: JsonPropertyName("running")] bool Running,
    [property: JsonPropertyName("uptimeSec")] long UptimeSec = 0,
    [property: JsonPropertyName("connections")] int Connections = 0,
    [property: JsonPropertyName("readOperations")] long ReadOperations = 0,
    [property: JsonPropertyName("writeOperations")] long WriteOperations = 0);

/// <summary>システム全体の稼働統計 DTO (#33)。</summary>
/// <param name="ThroughputPerSec">直近のサンプリング間隔あたりの平均デバイス操作数/秒。</param>
public sealed record RuntimeStatsDto(
    [property: JsonPropertyName("systemOnline")] bool SystemOnline,
    [property: JsonPropertyName("runningCount")] int RunningCount,
    [property: JsonPropertyName("totalCount")] int TotalCount,
    [property: JsonPropertyName("connections")] int Connections,
    [property: JsonPropertyName("readOperations")] long ReadOperations,
    [property: JsonPropertyName("writeOperations")] long WriteOperations,
    [property: JsonPropertyName("throughputPerSec")] double ThroughputPerSec,
    [property: JsonPropertyName("sampledAt")] DateTime SampledAt);

/// <summary>適用中シナリオの一覧用 DTO (#29)。</summary>
public sealed record ScenarioInfo(
    [property: JsonPropertyName("simulatorId")] string SimulatorId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("protocol")] string Protocol,
    [property: JsonPropertyName("deviceCount")] int DeviceCount,
    [property: JsonPropertyName("dynamicCount")] int DynamicCount = 0);

/// <summary>
/// 読み込めるシナリオ ファイルの一覧用 DTO (#101)。
/// <c>files</c> は基準ディレクトリからの相対パス（区切りは常に <c>/</c>）で、
/// そのまま <c>POST /api/scenarios</c> の <c>path</c> に渡せる。
/// 基準ディレクトリの絶対パスはあえて返さない。この一覧は匿名で読めるため、
/// サーバーの配置を開示しない (<c>/api/health</c> と同じ方針、#87 の監査項目 6)。
/// </summary>
/// <param name="Listed">一覧が許可ディレクトリの制約下で取得できた場合は true。<c>--allow-any-path</c> 運用では走査対象が定まらないため false。</param>
/// <param name="Files">相対パスの一覧。大文字小文字を区別せず辞書順。</param>
/// <param name="Truncated">件数上限に達して打ち切った場合は true。</param>
public sealed record ScenarioFileInfo(
    [property: JsonPropertyName("listed")] bool Listed,
    [property: JsonPropertyName("files")] IReadOnlyList<string> Files,
    [property: JsonPropertyName("truncated")] bool Truncated);

/// <summary>
/// 値の自動変化ルールとその実行状態を表す DTO (#50)。
/// ルールの設定項目と実行時情報を 1 行に並べ、UI が追加取得なしで描画できるようにする。
/// </summary>
public sealed record DynamicValueDto(
    [property: JsonPropertyName("simulatorId")] string SimulatorId,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("address")] int Address,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("intervalMs")] int IntervalMs,
    [property: JsonPropertyName("step")] double Step,
    [property: JsonPropertyName("min")] double Min,
    [property: JsonPropertyName("max")] double Max,
    [property: JsonPropertyName("wrap")] bool Wrap,
    [property: JsonPropertyName("format")] string? Format,
    [property: JsonPropertyName("size")] int? Size,
    [property: JsonPropertyName("byteOrder")] string? ByteOrder,
    [property: JsonPropertyName("resolvedFormat")] string ResolvedFormat,
    [property: JsonPropertyName("resolvedSize")] int ResolvedSize,
    [property: JsonPropertyName("values")] double[] Values,
    [property: JsonPropertyName("periodMs")] int PeriodMs,
    [property: JsonPropertyName("initial")] double? Initial,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("lastValue")] double? LastValue,
    [property: JsonPropertyName("lastAppliedAt")] DateTime? LastAppliedAt,
    [property: JsonPropertyName("appliedCount")] long AppliedCount)
{
    /// <summary>エンジン側の状態から DTO を生成する。</summary>
    public static DynamicValueDto From(string simulatorId, DynamicValueRuntime runtime)
    {
        var rule = runtime.Rule;
        return new DynamicValueDto(
            simulatorId,
            rule.ResolvedId,
            rule.Type,
            rule.Address,
            rule.Mode,
            rule.IntervalMs,
            rule.Step,
            rule.Min,
            rule.Max,
            rule.Wrap,
            rule.Format,
            rule.Size,
            rule.ByteOrder,
            rule.ResolvedFormat,
            rule.ResolvedSize,
            rule.Values.ToArray(),
            rule.PeriodMs,
            rule.Initial,
            rule.Enabled,
            runtime.LastValue,
            runtime.LastAppliedAt,
            runtime.AppliedCount);
    }
}

/// <summary>デバイス値の読み取り結果 DTO (#29)。</summary>
public sealed record DeviceSnapshot(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("address")] int Address,
    [property: JsonPropertyName("size")] int Size,
    [property: JsonPropertyName("bytes")] int[] Bytes,
    [property: JsonPropertyName("word")] int? Word,
    [property: JsonPropertyName("bit")] bool? Bit)
{
    /// <summary>
    /// シミュレータから取得したバイト列から DTO を生成する。
    /// ワード値（UInt16）とビット値（先頭バイト）を便宜上併記する。
    /// </summary>
    public static DeviceSnapshot From(string id, string type, int address, int size, byte[]? bytes)
    {
        bytes ??= Array.Empty<byte>();

        int? word = bytes.Length >= 2 ? BitConverter.ToUInt16(bytes, 0) : null;
        bool? bit = bytes.Length >= 1 ? bytes[0] != 0 : null;

        var byteValues = new int[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
        {
            byteValues[i] = bytes[i];
        }

        return new DeviceSnapshot(id, type, address, size, byteValues, word, bit);
    }
}

/// <summary>
/// バルク読みの要求項目 (#131)。`type` + `address` + `size`（ワード数）で 1 件の読み取り範囲を表す。
/// メモリマップビューのウィンドウ読み（#138 で予定している type + start + count）と同じ形なので、
/// 連続アドレスの大きな読み取りもそのまま表現できる。
/// </summary>
public sealed class DeviceReadRequest
{
    /// <summary>デバイスタイプ（例: "D"）。</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    /// <summary>先頭アドレス。</summary>
    [JsonPropertyName("address")]
    public int Address { get; set; }

    /// <summary>読み取るワード数。既定は 1。</summary>
    [JsonPropertyName("size")]
    public int Size { get; set; } = 1;
}

/// <summary>バルク読み要求 DTO (#131)。1 往復で複数の読み取り範囲をまとめて解決する。</summary>
public sealed class DeviceBulkReadRequest
{
    /// <summary>読み取り範囲の一覧。結果はこの順序で返る。</summary>
    [JsonPropertyName("items")]
    public List<DeviceReadRequest> Items { get; set; } = [];
}

/// <summary>バルク読み応答 DTO (#131)。<see cref="Items"/> は要求と同じ順序・同じ件数。</summary>
public sealed record DeviceBulkReadResponse(
    [property: JsonPropertyName("items")] IReadOnlyList<DeviceSnapshot> Items);

/// <summary>デバイス値の設定要求 DTO (#29)。word / bit / bytes のいずれか 1 つを指定する。</summary>
public sealed class DeviceWriteRequest
{
    /// <summary>ワード値（0〜65535）。</summary>
    [JsonPropertyName("word")]
    public int? Word { get; set; }

    /// <summary>ビット値。</summary>
    [JsonPropertyName("bit")]
    public bool? Bit { get; set; }

    /// <summary>生バイト列（0〜255 の配列）。</summary>
    [JsonPropertyName("bytes")]
    public int[]? Bytes { get; set; }

    /// <summary>
    /// 指定された値をバイト列へ変換する。いずれも未指定の場合、および
    /// <c>Bytes</c> 要素 (0〜255) / <c>Word</c> (0〜65535) が範囲外の場合は null を
    /// 返す (呼び出し側で 400 になる)。範囲外を無条件キャストすると符号付き値が
    /// 巻き戻り、1 ワードとして保存された長さのずれが読み出し応答を崩す (#177)。
    /// </summary>
    public byte[]? ToBytes()
    {
        if (Bytes is { Length: > 0 })
        {
            var bytes = new byte[Bytes.Length];
            for (var i = 0; i < Bytes.Length; i++)
            {
                if (Bytes[i] is < 0 or > 255)
                {
                    return null;
                }

                bytes[i] = (byte)Bytes[i];
            }

            return bytes;
        }

        if (Word.HasValue)
        {
            if (Word.Value is < 0 or > ushort.MaxValue)
            {
                return null;
            }

            return BitConverter.GetBytes((ushort)Word.Value);
        }

        if (Bit.HasValue)
        {
            return new byte[] { (byte)(Bit.Value ? 1 : 0), 0x00 };
        }

        return null;
    }
}

/// <summary>シナリオ適用要求 DTO (#29)。</summary>
public sealed class ScenarioApplyRequest
{
    /// <summary>対象のシミュレータ ID。</summary>
    [JsonPropertyName("simulatorId")]
    public string SimulatorId { get; set; } = string.Empty;

    /// <summary>適用するシナリオファイルのパス。</summary>
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;
}

/// <summary>スナップショット保存要求 DTO (#33)。</summary>
public sealed class SnapshotRequest
{
    /// <summary>
    /// 保存先パス。<c>{timestamp}</c> を含めると現在時刻（yyyyMMdd-HHmmss）へ展開される。
    /// 例: <c>out/snapshot-{timestamp}.json</c>
    /// </summary>
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;
}

/// <summary>ダイナミクスルールの有効 / 無効切り替え要求 DTO (#50)。</summary>
public sealed class DynamicEnabledRequest
{
    /// <summary>true で変化を再開、false で停止。</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;
}
