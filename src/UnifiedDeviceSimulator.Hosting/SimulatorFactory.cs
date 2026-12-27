using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// <see cref="SimulatorConfig"/> のプロトコル識別子から対応する <see cref="IDeviceSimulator"/> を生成する (#29)。
/// </summary>
public static class SimulatorFactory
{
    /// <summary>サポートされているプロトコル識別子（正規形）。</summary>
    public static readonly string[] SupportedProtocols = { "mitsubishi", "omron", "modbus", "keyence" };

    /// <summary>シリーズ未指定時に採用される三菱の既定シリーズ名 (#29)。公開側のアドレス空間構築でも参照する。</summary>
    public const string DefaultMitsubishiSeries = nameof(MitsubishiPLCSeries.QJ71E71_Binary_Station1);

    /// <summary>
    /// 設定に基づきシミュレータを生成する。
    /// </summary>
    /// <param name="config">シミュレータ設定</param>
    /// <param name="loggerFactory">ロガーファクトリ（省略可）</param>
    /// <returns>生成されたシミュレータ</returns>
    /// <exception cref="ArgumentException">不明なプロトコル、または無効なシリーズ名の場合</exception>
    public static IDeviceSimulator Create(SimulatorConfig config, ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(config);

        var logger = loggerFactory?.CreateLogger($"Simulator.{config.Protocol}");

        return Normalize(config.Protocol) switch
        {
            "mitsubishi" => CreateMitsubishi(config, logger),
            "omron" => new OmronFINSSimulator(logger),
            "modbus" => new ModbusSimulator(logger),
            "keyence" => new KeyenceSLMPSimulator(logger),
            _ => throw new ArgumentException(
                $"不明なプロトコルです: {config.Protocol}（サポート: {string.Join(", ", SupportedProtocols)}）",
                nameof(config)),
        };
    }

    /// <summary>
    /// プロトコル識別子を正規化する（大文字小文字・別名を吸収）。
    /// </summary>
    public static string Normalize(string protocol)
    {
        return protocol.Trim().ToLowerInvariant() switch
        {
            "mitsubishi" or "mc" or "melsec" => "mitsubishi",
            "omron" or "fins" => "omron",
            "modbus" or "modbus-tcp" or "modbustcp" => "modbus",
            "keyence" or "kv" or "slmp" => "keyence",
            var other => other,
        };
    }

    /// <summary>
    /// シリーズ未指定時に実際に採用されるシリーズ名を解決する (#47)。
    /// OPC UA のように「起動時と同じデバイス集合」を外部へ公開する側が参照する。
    /// 三菱以外は単一シリーズのため空文字を返し、呼び出し側は全デバイス（= 実質そのシリーズ）を使う。
    /// </summary>
    /// <param name="protocol">プロトコル識別子</param>
    /// <param name="series">指定されたシリーズ名（省略可）</param>
    public static string ResolveSeries(string protocol, string? series)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protocol);

        if (!string.IsNullOrWhiteSpace(series))
        {
            return series.Trim();
        }

        return Normalize(protocol) == "mitsubishi" ? DefaultMitsubishiSeries : string.Empty;
    }

    private static MitsubishiMCSimulator CreateMitsubishi(SimulatorConfig config, ILogger? logger)
    {
        var series = string.IsNullOrWhiteSpace(config.Series)
            ? Enum.Parse<MitsubishiPLCSeries>(DefaultMitsubishiSeries)
            : ParseSeries(config.Series!);

        return MitsubishiPLCSimulatorFactory.CreateSimulator(series, logger);
    }

    private static MitsubishiPLCSeries ParseSeries(string seriesName)
    {
        if (Enum.TryParse<MitsubishiPLCSeries>(seriesName, ignoreCase: true, out var series))
        {
            return series;
        }

        throw new ArgumentException(
            $"無効な三菱シリーズ名です: {seriesName}",
            nameof(SimulatorConfig.Series));
    }
}
