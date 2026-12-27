namespace UnifiedDeviceSimulator.Core;

using System.Text.Json.Serialization;

/// <summary>
/// シナリオに組み込む「値の自動変化」モードの定義 (#50)。
/// JSON には小文字の文字列として保存し、列挙体の変換設定に依存しない。
/// </summary>
public static class DynamicValueModes
{
    /// <summary>一定増分で加算する。</summary>
    public const string Increment = "increment";

    /// <summary>一定増分で減算する。</summary>
    public const string Decrement = "decrement";

    /// <summary>下限〜上限の乱数。</summary>
    public const string Random = "random";

    /// <summary>下限〜上限を正弦波で往復する。</summary>
    public const string Sine = "sine";

    /// <summary>2 値を交互に切り替える（ビットデバイスの ON/OFF 揺らぎ用）。</summary>
    public const string Toggle = "toggle";

    /// <summary>指定した値列を周回する。</summary>
    public const string Sequence = "sequence";

    /// <summary>UI の選択肢にも使う全モード一覧。</summary>
    public static IReadOnlyList<string> All { get; } = [Increment, Decrement, Random, Sine, Toggle, Sequence];

    /// <summary>大文字小文字を無視して正規化したモード名を返す。未知の値は <see cref="ArgumentException"/>。</summary>
    public static string Normalize(string? mode)
    {
        var name = (mode ?? Increment).Trim().ToLowerInvariant();
        return All.Contains(name)
            ? name
            : throw new ArgumentException($"未対応のダイナミクスモードです: {mode}（{string.Join(" / ", All)}）", nameof(mode));
    }
}

/// <summary>
/// シナリオや <c>simulator.json</c> に記述する、デバイス値の自動変化ルールを表す (#50)。
/// 純粋なデータと次値計算のみを担い、実際の書き込みは
/// <c>UnifiedDeviceSimulator.Simulators.DynamicValueEngine</c> が行う。
/// </summary>
public sealed class DynamicValueRule
{
    /// <summary>
    /// ルール識別子。省略時は <c>{type}{address}</c> になる。
    /// 同一 ID のルールは互いに置き換えられるため、同じデバイスを複数ルールで動かす場合は明示的に指定する。
    /// </summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>デバイスタイプ（例: "D" / "M" / "DM" / "WR"）。</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    /// <summary>デバイスアドレス番号。</summary>
    [JsonPropertyName("address")]
    public int Address { get; set; }

    /// <summary>変化モード (<see cref="DynamicValueModes"/>)。既定は <c>increment</c>。</summary>
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = DynamicValueModes.Increment;

    /// <summary>値を更新する間隔（ミリ秒）。既定 1000。</summary>
    [JsonPropertyName("intervalMs")]
    public int IntervalMs { get; set; } = 1000;

    /// <summary>increment / decrement の増分。既定 1。符号は無視され、絶対値を用いる。</summary>
    [JsonPropertyName("step")]
    public double Step { get; set; } = 1d;

    /// <summary>値の下限。既定 0。</summary>
    [JsonPropertyName("min")]
    public double Min { get; set; }

    /// <summary>値の上限。既定 65535。</summary>
    [JsonPropertyName("max")]
    public double Max { get; set; } = 65535d;

    /// <summary>true なら上限を超えた値を下限側へ折り返す。false なら上限で保持（クランプ）。</summary>
    [JsonPropertyName("wrap")]
    public bool Wrap { get; set; } = true;

    /// <summary>
    /// 値の解釈書式 (short | ushort | int | float | bool)。
    /// 省略時は <c>min</c> が負なら <c>short</c>、それ以外は <c>ushort</c>。
    /// </summary>
    [JsonPropertyName("format")]
    public string? Format { get; set; }

    /// <summary>sequence / toggle で巡回する値列。</summary>
    [JsonPropertyName("values")]
    public List<double> Values { get; set; } = new();

    /// <summary>sine の 1 周期（ミリ秒）。既定 10000。</summary>
    [JsonPropertyName("periodMs")]
    public int PeriodMs { get; set; } = 10_000;

    /// <summary>メモリが未設定のときの開始値。省略時は <c>min</c>。</summary>
    [JsonPropertyName("initial")]
    public double? Initial { get; set; }

    /// <summary>有効 / 無効。無効のルールはティックを消費しない。</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>実効的なルール ID。</summary>
    [JsonIgnore]
    public string ResolvedId => string.IsNullOrWhiteSpace(Id) ? $"{Type}{Address}" : Id!;

    /// <summary>実効的な解釈書式。</summary>
    [JsonIgnore]
    public string ResolvedFormat => (Format ?? (Min < 0 ? "short" : "ushort")).Trim().ToLowerInvariant();

    /// <summary>整数として扱う書式かどうか。</summary>
    [JsonIgnore]
    public bool IsIntegerFormat => ResolvedFormat is "short" or "ushort" or "int" or "bool";

    /// <summary>
    /// 設定内容を検証し、不整合（下限 &gt; 上限、間隔 0 以下など）を修正して使いやすく正規化する。
    /// </summary>
    /// <exception cref="ArgumentException">デバイスタイプが空、またはモードが未知の場合</exception>
    public DynamicValueRule Normalize()
    {
        if (string.IsNullOrWhiteSpace(Type))
        {
            throw new ArgumentException("ダイナミクスルールにデバイスタイプ (type) が必要です。", nameof(Type));
        }

        if (Address < 0)
        {
            throw new ArgumentException($"ダイナミクスルールのアドレスは 0 以上である必要があります: {Address}", nameof(Address));
        }

        Mode = DynamicValueModes.Normalize(Mode);

        Type = Type.Trim().ToUpperInvariant();
        IntervalMs = Math.Max(1, IntervalMs);
        PeriodMs = Math.Max(IntervalMs, PeriodMs);
        Step = Math.Abs(Step);

        if (Max < Min)
        {
            (Min, Max) = (Max, Min);
        }

        // values を明示している場合、その値がクランプで消えないよう範囲を自動的に広げる。
        foreach (var v in Values)
        {
            Min = Math.Min(Min, v);
            Max = Math.Max(Max, v);
        }

        if (IsIntegerFormat)
        {
            Min = Math.Truncate(Min);
            Max = Math.Truncate(Max);
            Step = Math.Max(1d, Math.Truncate(Step));
        }

        return this;
    }

    /// <summary>
    /// 現在値から 1 回進めた次の値を計算する。
    /// </summary>
    /// <param name="current">デバイスの現在値。未設定時は <see cref="Initial"/> または <see cref="Min"/>。</param>
    /// <param name="elapsedMs">ルール起動からの経過ミリ秒（sine の位相に使用）。</param>
    /// <param name="index">これまでに適用した回数（sequence / toggle の巡回に使用）。</param>
    /// <param name="random">乱数生成器。<see cref="DynamicValueModes.Random"/> のみ使用。</param>
    public double Next(double current, double elapsedMs, long index, Random random)
    {
        var next = Mode switch
        {
            DynamicValueModes.Decrement => Bound(current - Step),
            DynamicValueModes.Random => NextRandom(random),
            DynamicValueModes.Sine => NextSine(elapsedMs),
            DynamicValueModes.Toggle => NextToggle(index),
            DynamicValueModes.Sequence => NextSequence(index, current),
            _ => Bound(current + Step),
        };

        return RoundToFormat(next);
    }

    private double NextRandom(Random random)
    {
        if (IsIntegerFormat)
        {
            return random.NextInt64((long)Min, (long)Max + 1);
        }

        return random.NextDouble() * (Max - Min) + Min;
    }

    private double NextSine(double elapsedMs)
    {
        var mid = (Min + Max) / 2d;
        var amplitude = (Max - Min) / 2d;
        var phase = Math.Tau * ((elapsedMs % PeriodMs + PeriodMs) % PeriodMs) / PeriodMs;
        return mid + amplitude * Math.Sin(phase);
    }

    private double NextToggle(long index)
    {
        var low = Values.Count >= 1 ? Values[0] : Min;
        var high = Values.Count >= 2 ? Values[1] : Max;
        return index % 2 == 0 ? low : high;
    }

    private double NextSequence(long index, double current)
    {
        if (Values.Count == 0)
        {
            return Bound(current + Step);
        }

        return Values[(int)(index % Values.Count)];
    }

    /// <summary>下限〜上限へ折り返し（またはクランプ）で収める。</summary>
    private double Bound(double value)
    {
        if (!Wrap)
        {
            return Math.Clamp(value, Min, Max);
        }

        // 整数書式では Max を含んだ幅で折り返さないと最大値に到達しない。
        var span = IsIntegerFormat ? Max - Min + 1d : Max - Min;
        if (span <= 0d)
        {
            return Min;
        }

        var wrapped = (value - Min) % span;
        if (wrapped < 0d)
        {
            wrapped += span;
        }

        return Min + wrapped;
    }

    private double RoundToFormat(double value)
    {
        var clamped = Math.Clamp(value, Min, Max);
        return IsIntegerFormat ? Math.Round(clamped, MidpointRounding.AwayFromZero) : clamped;
    }

    /// <summary>
    /// メモリ上のバイト列をこのルールの書式で数値化する。未設定・解读不能の場合は false。
    /// </summary>
    public bool TryDecode(byte[]? bytes, out double value) => TryDecode(bytes, ResolvedFormat, out value);

    /// <summary>指定書式でバイト列を数値化する。未設定・解读不能の場合は false。</summary>
    public static bool TryDecode(byte[]? bytes, string format, out double value)
    {
        value = 0d;
        if (bytes is null || bytes.Length == 0)
        {
            return false;
        }

        switch (format.Trim().ToLowerInvariant())
        {
            case "float" when bytes.Length >= 4:
                value = BitConverter.ToSingle(bytes, 0);
                return true;
            case "int" when bytes.Length >= 4:
                value = BitConverter.ToInt32(bytes, 0);
                return true;
            case "short" when bytes.Length >= 2:
                value = BitConverter.ToInt16(bytes, 0);
                return true;
            case "bool" when bytes.Length >= 1:
                value = bytes[0] != 0 ? 1d : 0d;
                return true;
            case "ushort" when bytes.Length >= 2:
                value = BitConverter.ToUInt16(bytes, 0);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// 数値をこのルールの書式でデバイスメモリへ書き込むバイト列 (リトルエンディアン) に変換する。
    /// </summary>
    /// <exception cref="InvalidOperationException">未対応の書式の場合</exception>
    public byte[] Encode(double value) => Encode(value, ResolvedFormat);

    /// <summary>数値を指定書式のバイト列へ変換する。</summary>
    public static byte[] Encode(double value, string format)
    {
        return format.Trim().ToLowerInvariant() switch
        {
            "float" => BitConverter.GetBytes((float)value),
            "int" => BitConverter.GetBytes((int)value),
            "short" => BitConverter.GetBytes((short)value),
            "bool" => BitConverter.GetBytes((ushort)(value != 0d ? 1 : 0)),
            "ushort" => BitConverter.GetBytes((ushort)value),
            _ => throw new InvalidOperationException($"未対応のダイナミクス書式です: {format}"),
        };
    }
}
