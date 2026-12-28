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
/// ダイナミクスルールが扱う値の書式名 (#50, #75)。
/// JSON には小文字の文字列として保存し、列挙体の変換設定に依存しない。
/// </summary>
public static class DynamicValueFormats
{
    /// <summary>16bit 符号付き整数。</summary>
    public const string Short = "short";

    /// <summary>16bit 符号なし整数。</summary>
    public const string UShort = "ushort";

    /// <summary>32bit 符号付き整数。</summary>
    public const string Int = "int";

    /// <summary>32bit 単精度浮動小数。</summary>
    public const string Float = "float";

    /// <summary>1 ワードの真偽値。</summary>
    public const string Bool = "bool";

    /// <summary>UI の選択肢にも使う全書式一覧。</summary>
    public static IReadOnlyList<string> All { get; } = [Short, UShort, Int, Float, Bool];

    /// <summary>その書式が自然に収まるワード数 (#75)。32bit 値は 2 ワード。</summary>
    public static int NaturalWordCount(string? format) => Normalize(format) switch
    {
        Int or Float => 2,
        _ => 1,
    };

    /// <summary>大文字小文字を無視して正規化した書式名を返す。空値は <see cref="UShort"/>、未知の値は <see cref="ArgumentException"/>。</summary>
    public static string Normalize(string? format)
    {
        var name = (format ?? UShort).Trim().ToLowerInvariant();
        return All.Contains(name)
            ? name
            : throw new ArgumentException($"未対応のダイナミクス書式です: {format}（{string.Join(" / ", All)}）", nameof(format));
    }
}

/// <summary>
/// 32bit 値を複数ワードへ展開するときの語順 (#75)。
/// JSON には短い文字列として保存し、<see cref="Core.ByteOrder"/> と対応付ける。
/// </summary>
public static class DynamicValueByteOrders
{
    /// <summary>リトルエンディアン（既定・三菱 MC 等）。</summary>
    public const string LittleEndian = "little";

    /// <summary>ビッグエンディアン（Modbus ワイヤ等）。</summary>
    public const string BigEndian = "big";

    /// <summary>語内バイト交換付きリトルエンディアン。</summary>
    public const string LittleEndianWordSwap = "littleWordSwap";

    /// <summary>語順を入れ替えたビッグエンディアン。</summary>
    public const string BigEndianWordSwap = "bigWordSwap";

    /// <summary>UI の選択肢にも使う全語順一覧。</summary>
    public static IReadOnlyList<string> All { get; } = [LittleEndian, BigEndian, LittleEndianWordSwap, BigEndianWordSwap];

    /// <summary>ルール・DTO 双方で使う既定語順 (#75)。</summary>
    public const ByteOrder Default = ByteOrder.LittleEndian;

    /// <summary>文字列を <see cref="Core.ByteOrder"/> へ変換する。空値は既定、未知の値は <see cref="ArgumentException"/>。</summary>
    public static ByteOrder ToEnum(string? name)
    {
        var value = (name ?? LittleEndian).Trim().ToLowerInvariant();
        return value switch
        {
            "little" or "littleendian" => ByteOrder.LittleEndian,
            "big" or "bigendian" => ByteOrder.BigEndian,
            "littlewordswap" or "littleendianwordswap" => ByteOrder.LittleEndianWordSwap,
            "bigwordswap" or "bigendianwordswap" => ByteOrder.BigEndianWordSwap,
            _ => throw new ArgumentException($"未対応のダイナミクス語順です: {name}（{string.Join(" / ", All)}）", nameof(name)),
        };
    }

    /// <summary><see cref="Core.ByteOrder"/> を JSON で使う短い文字列へ変換する。</summary>
    public static string FromEnum(ByteOrder order) => order switch
    {
        ByteOrder.BigEndian => BigEndian,
        ByteOrder.LittleEndianWordSwap => LittleEndianWordSwap,
        ByteOrder.BigEndianWordSwap => BigEndianWordSwap,
        _ => LittleEndian,
    };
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
    /// 省略時は <c>step</c> / <c>min</c> / <c>max</c> / <c>initial</c> / <c>values</c> に小数があれば <c>float</c>、
    /// それ以外では <c>min</c> が負なら <c>short</c>、それ以外は <c>ushort</c> (#75)。
    /// </summary>
    [JsonPropertyName("format")]
    public string? Format { get; set; }

    /// <summary>
    /// ルールが確保するワード数 (#75)。
    /// 省略時は書式から自動決定 (<c>int</c> / <c>float</c> は 2、それ以外は 1)。
    /// 書式が要求するワード数より小さくはならない。
    /// </summary>
    [JsonPropertyName("size")]
    public int? Size { get; set; }

    /// <summary>
    /// 32bit 値を複数ワードへ展開する際の語順 (#75)。
    /// 既定は <c>little</c> で従来動作を維持する。Modbus 等へ合わせる場合は <c>big</c> を指定する。
    /// </summary>
    [JsonPropertyName("byteOrder")]
    public string? ByteOrder { get; set; }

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

    /// <summary>実効的な解釈書式 (#75)。</summary>
    [JsonIgnore]
    public string ResolvedFormat => DynamicValueFormats.Normalize(Format ?? InferFormat());

    /// <summary>整数として扱う書式かどうか。</summary>
    [JsonIgnore]
    public bool IsIntegerFormat => ResolvedFormat is "short" or "ushort" or "int" or "bool";

    /// <summary>実効的なワード数 (#75)。書式が要求するワード数未満にはならない。</summary>
    [JsonIgnore]
    public int ResolvedSize => Math.Max(Size ?? 1, DynamicValueFormats.NaturalWordCount(ResolvedFormat));

    /// <summary>実効的な語順 (#75)。</summary>
    [JsonIgnore]
    public ByteOrder ResolvedByteOrder => DynamicValueByteOrders.ToEnum(ByteOrder);

    /// <summary>
    /// 書式未指定のときに、範囲設定から推定した書式を返す (#75)。
    /// <c>step</c> / <c>min</c> / <c>max</c> / <c>initial</c> / <c>values</c> のいずれかに小数があれば <c>float</c>。
    /// </summary>
    private string? InferFormat()
    {
        var hasFraction = HasFraction(Step) || HasFraction(Min) || HasFraction(Max) || HasFraction(Initial)
            || Values.Any(static v => HasFraction(v));
        if (hasFraction)
        {
            return DynamicValueFormats.Float;
        }

        return Min < 0 ? DynamicValueFormats.Short : DynamicValueFormats.UShort;
    }

    private static bool HasFraction(double? value) => value.HasValue && value.Value != Math.Truncate(value.Value);

    /// <summary>
    /// 設定内容を検証し、不整合（下限 &gt; 上限、間隔 0 以下など）を修正して使いやすく正規化する。
    /// </summary>
    /// <exception cref="ArgumentException">デバイスタイプが空、モード・書式・語順が未知の場合</exception>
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

        // 未知の書式・語順はこの時点で例外にする（既定値の推定とは区別する）。
        if (!string.IsNullOrWhiteSpace(Format))
        {
            Format = DynamicValueFormats.Normalize(Format);
        }

        ByteOrder = DynamicValueByteOrders.FromEnum(DynamicValueByteOrders.ToEnum(ByteOrder));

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

        // 小数を含む範囲設定は float とみなすため、整数化の前に書式を確定させる (#75)。
        var naturalSize = DynamicValueFormats.NaturalWordCount(ResolvedFormat);
        if (Size.HasValue)
        {
            Size = Math.Max(Size.Value, naturalSize);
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

    /// <summary>下限〜上限へ折り返し（またはクランプ）で収める (#75)。</summary>
    private double Bound(double value)
    {
        if (Max <= Min)
        {
            return Min;
        }

        if (!Wrap)
        {
            return Math.Clamp(value, Min, Max);
        }

        // 範囲内の値はそのまま通す。折り返し幅で即剰算すると上限ちょうどが下限へ潰れて
        // 到達しなくなるため (#75)。
        if (value >= Min && value <= Max)
        {
            return value;
        }

        // 整数書式では Max を含んだ幅で折り返さないと最大値に到達しない。
        var span = IsIntegerFormat ? Max - Min + 1d : Max - Min;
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
    /// メモリ上のバイト列をこのルールの書式・語順で数値化する。未設定・解读不能の場合は false。
    /// </summary>
    public bool TryDecode(byte[]? bytes, out double value) =>
        TryDecode(bytes, ResolvedFormat, ResolvedSize, ResolvedByteOrder, out value);

    /// <summary>指定書式でバイト列を数値化する（既定語順・書式が自然に収まるワード数）。未設定・解读不能の場合は false。</summary>
    public static bool TryDecode(byte[]? bytes, string format, out double value) =>
        TryDecode(bytes, format, DynamicValueFormats.NaturalWordCount(format), DynamicValueByteOrders.Default, out value);

    /// <summary>
    /// 指定書式・ワード数・語順でバイト列を数値化する。未設定・解读不能の場合は false。
    /// </summary>
    /// <param name="bytes">メモリから読み出したバイト列（語順は <paramref name="order"/> のまま）</param>
    /// <param name="format">解釈書式</param>
    /// <param name="size">確保されているワード数</param>
    /// <param name="order">語順</param>
    /// <param name="value">解釈結果</param>
    public static bool TryDecode(byte[]? bytes, string format, int size, ByteOrder order, out double value)
    {
        value = 0d;
        if (bytes is null || bytes.Length == 0)
        {
            return false;
        }

        var name = DynamicValueFormats.Normalize(format);
        var needed = Math.Max(Math.Max(size, 1), DynamicValueFormats.NaturalWordCount(name)) * 2;
        if (bytes.Length < needed)
        {
            // 語数が足りないデータは誤った解釈を避けて失敗扱いにする (#75)。
            return false;
        }

        var buffer = new byte[needed];
        Array.Copy(bytes, 0, buffer, 0, needed);
        ByteOrderConverter.Apply(buffer, order);

        switch (name)
        {
            case DynamicValueFormats.Float:
                value = BitConverter.ToSingle(buffer, 0);
                return true;
            case DynamicValueFormats.Int:
                value = BitConverter.ToInt32(buffer, 0);
                return true;
            case DynamicValueFormats.Short:
                value = BitConverter.ToInt16(buffer, 0);
                return true;
            case DynamicValueFormats.Bool:
                value = buffer[0] != 0 || buffer[1] != 0 ? 1d : 0d;
                return true;
            default:
                value = BitConverter.ToUInt16(buffer, 0);
                return true;
        }
    }

    /// <summary>
    /// 数値をこのルールの書式・語順でデバイスメモリへ書き込むバイト列へ変換する (#75)。
    /// </summary>
    /// <exception cref="InvalidOperationException">未対応の書式の場合</exception>
    public byte[] Encode(double value) => Encode(value, ResolvedFormat, ResolvedSize, ResolvedByteOrder);

    /// <summary>数値を指定書式のバイト列へ変換する（既定語順・書式が自然に収まるワード数）。</summary>
    public static byte[] Encode(double value, string format) =>
        Encode(value, format, DynamicValueFormats.NaturalWordCount(format), DynamicValueByteOrders.Default);

    /// <summary>
    /// 数値を指定書式・ワード数・語順のバイト列へ変換する。
    /// ワード数が書式の自然長より大きい場合は符号拡張（符号なしは 0 埋め）で詰める。
    /// </summary>
    /// <exception cref="InvalidOperationException">未対応の書式の場合</exception>
    public static byte[] Encode(double value, string format, int size, ByteOrder order)
    {
        var name = DynamicValueFormats.Normalize(format);
        var natural = DynamicValueFormats.NaturalWordCount(name);
        var words = Math.Max(Math.Max(size, 1), natural);
        var target = words * 2;

        var raw = name switch
        {
            DynamicValueFormats.Float => BitConverter.GetBytes((float)value),
            DynamicValueFormats.Int => BitConverter.GetBytes((int)value),
            DynamicValueFormats.Short => BitConverter.GetBytes((short)value),
            DynamicValueFormats.Bool => BitConverter.GetBytes((ushort)(value != 0d ? 1 : 0)),
            _ => BitConverter.GetBytes((ushort)value),
        };

        // 32bit 値を 3 ワード以上へ展開する場合は上位を符号拡張する (#75)。
        var fill = name is DynamicValueFormats.Short or DynamicValueFormats.Int && value < 0d ? (byte)0xFF : (byte)0x00;
        var buffer = new byte[target];
        for (var i = 0; i < target; i++)
        {
            buffer[i] = i < raw.Length ? raw[i] : fill;
        }

        ByteOrderConverter.Apply(buffer, order);
        return buffer;
    }
}
