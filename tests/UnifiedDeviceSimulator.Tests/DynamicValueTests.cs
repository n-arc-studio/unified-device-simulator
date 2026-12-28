using System.Text.Json;
using FluentAssertions;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Simulators;
using Xunit;

namespace UnifiedDeviceSimulator.Tests;

/// <summary>
/// シナリオへ組み込む「値の自動変化」(#50) のテスト。
/// ルールの次値計算（Core）と、シミュレータメモリを実际に書き換えるエンジン（Simulators）を扱う。
/// </summary>
public class DynamicValueTests
{
    private static readonly Random SeededRandom = new(12345);

    private static DynamicValueRule Rule(
        string mode,
        double min = 0,
        double max = 100,
        double step = 1,
        bool wrap = true,
        string? format = null,
        double[]? values = null) => new DynamicValueRule
        {
            Type = "D",
            Address = 100,
            Mode = mode,
            Min = min,
            Max = max,
            Step = step,
            Wrap = wrap,
            Format = format,
            Values = values is null ? new List<double>() : values.ToList(),
        }.Normalize();

    #region モード別の次値計算

    [Theory]
    [InlineData("increment", 10, 11)]
    [InlineData("decrement", 10, 9)]
    [InlineData("increment", 99, 0, true)]
    [InlineData("decrement", 0, 99, true)]
    public void Next_AdditiveModes_StepAndWrap(string mode, double current, double expected, bool wrap = true)
    {
        var rule = Rule(mode, 0, 99, 1, wrap);
        rule.Next(current, 0, 0, SeededRandom).Should().Be(expected);
    }

    [Fact]
    public void Next_Increment_ClampsWhenWrapDisabled()
    {
        var rule = Rule("increment", 0, 10, 5, wrap: false);

        rule.Next(8, 0, 0, SeededRandom).Should().Be(10, "折り返し無効なら上限で保持");
        rule.Next(10, 0, 0, SeededRandom).Should().Be(10);
    }

    [Fact]
    public void Next_Random_StaysWithinRange()
    {
        var rule = Rule("random", 20, 30);
        var random = new Random(7);

        var samples = Enumerable.Range(0, 200).Select(_ => rule.Next(0, 0, 0, random)).ToList();

        samples.Should().OnlyContain(v => v >= 20 && v <= 30);
        samples.Distinct().Should().HaveCountGreaterThan(1, "乱数なので値は変動する");
    }

    [Fact]
    public void Next_Sine_OscillatesWithinRange()
    {
        var rule = Rule("sine", 0, 100);
        rule.PeriodMs = 1000;

        var samples = Enumerable.Range(0, 10)
            .Select(i => rule.Next(0, i * 100d, i, SeededRandom))
            .ToList();

        samples.Should().OnlyContain(v => v >= 0 && v <= 100);
        samples.Should().Contain(v => v > 90, "1 周期で山に到達する");
        samples.Should().Contain(v => v < 10, "1 周期で谷に到達する");
    }

    [Fact]
    public void Next_Toggle_AlternatesBetweenBounds()
    {
        var rule = Rule("toggle", 0, 1);

        rule.Next(0, 0, 0, SeededRandom).Should().Be(0);
        rule.Next(0, 0, 1, SeededRandom).Should().Be(1);
        rule.Next(1, 0, 2, SeededRandom).Should().Be(0);
    }

    [Fact]
    public void Next_Toggle_UsesExplicitValuesWhenGiven()
    {
        var rule = Rule("toggle", 0, 1, values: [12, 34]);

        rule.Next(0, 0, 0, SeededRandom).Should().Be(12);
        rule.Next(0, 0, 1, SeededRandom).Should().Be(34);
        rule.Next(0, 0, 2, SeededRandom).Should().Be(12);
    }

    [Fact]
    public void Next_Sequence_CyclesThroughValues()
    {
        var rule = Rule("sequence", values: [10, 20, 30]);

        rule.Next(0, 0, 0, SeededRandom).Should().Be(10);
        rule.Next(0, 0, 1, SeededRandom).Should().Be(20);
        rule.Next(0, 0, 2, SeededRandom).Should().Be(30);
        rule.Next(0, 0, 3, SeededRandom).Should().Be(10, "末尾から周回");
    }

    [Fact]
    public void Next_Sequence_WithoutValues_FallsBackToIncrement()
    {
        var rule = Rule("sequence", 0, 99, 7);

        rule.Next(1, 0, 0, SeededRandom).Should().Be(8);
    }

    #endregion

    #region 正規化とエンコード

    [Fact]
    public void Normalize_SwapsInvertedRangeAndUppercasesType()
    {
        var rule = new DynamicValueRule { Type = "d", Address = 5, Min = 50, Max = 10 }.Normalize();

        rule.Type.Should().Be("D");
        rule.Min.Should().Be(10);
        rule.Max.Should().Be(50);
    }

    [Fact]
    public void Normalize_RejectsUnknownMode()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Mode = "spiral" };
        var act = () => rule.Normalize();

        act.Should().Throw<ArgumentException>().WithMessage("*spiral*");
    }

    [Fact]
    public void Normalize_RejectsEmptyDeviceType()
    {
        var rule = new DynamicValueRule { Type = " ", Address = 1 };
        var act = () => rule.Normalize();

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Normalize_ExpandsRangeToCoverExplicitValues()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Min = 0, Max = 1, Values = { 12, -3 } }.Normalize();

        rule.Min.Should().Be(-3, "指定した値がクランプで消えないよう範囲を広げる");
        rule.Max.Should().Be(12);
    }

    [Fact]
    public void ResolvedId_FallsBackToTypeAndAddress()
    {
        new DynamicValueRule { Type = "D", Address = 12 }.ResolvedId.Should().Be("D12");
        new DynamicValueRule { Type = "D", Address = 12, Id = "temp" }.ResolvedId.Should().Be("temp");
    }

    [Theory]
    [InlineData("ushort", 1234)]
    [InlineData("short", -5)]
    [InlineData("int", 70000)]
    public void EncodeThenDecode_RoundTripsIntegerFormats(string format, double value)
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Format = format };

        rule.TryDecode(rule.Encode(value), out var decoded).Should().BeTrue();
        decoded.Should().Be(value);
    }

    [Fact]
    public void Encode_Float_IsFourBytesRoundTrip()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Format = "float" };

        var bytes = rule.Encode(1.5);
        bytes.Should().HaveCount(4);
        rule.TryDecode(bytes, out var decoded).Should().BeTrue();
        decoded.Should().BeApproximately(1.5, 0.0001);
    }

    [Fact]
    public void Encode_Bool_NormalizesNonZeroToOne()
    {
        var rule = new DynamicValueRule { Type = "M", Address = 1, Format = "bool" };

        BitConverter.ToUInt16(rule.Encode(65535)).Should().Be(1);
        rule.TryDecode(rule.Encode(0), out var decoded).Should().BeTrue();
        decoded.Should().Be(0);
    }

    [Fact]
    public void TryDecode_EmptyMemory_ReturnsFalse()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1 };

        rule.TryDecode(null, out _).Should().BeFalse();
        rule.TryDecode([], out _).Should().BeFalse();
    }

    [Fact]
    public void ResolvedFormat_IsShortWhenMinIsNegative()
    {
        new DynamicValueRule { Min = -10 }.ResolvedFormat.Should().Be("short");
        new DynamicValueRule { Min = 0 }.ResolvedFormat.Should().Be("ushort");
    }

    [Theory]
    [InlineData(0.5, 0, 100, null, "float")]
    [InlineData(1, 0, 100, 12.5, "float")]
    [InlineData(1, -0.25, 100, null, "float")]
    [InlineData(1, 0, 100, null, "ushort")]
    [InlineData(1, -10, 100, null, "short")]
    public void Normalize_InfersFloatFromFractionalSettings(double step, double min, double max, double? initial, string expected)
    {
        var rule = new DynamicValueRule
        {
            Type = "D",
            Address = 1,
            Step = step,
            Min = min,
            Max = max,
            Initial = initial,
        }.Normalize();

        rule.ResolvedFormat.Should().Be(expected);
    }

    [Fact]
    public void Normalize_InfersFloatFromFractionalValues()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Values = { 1.5, 2 } }.Normalize();

        rule.ResolvedFormat.Should().Be("float");
    }

    [Fact]
    public void ResolvedSize_IsTwoWordsFor32BitFormats()
    {
        new DynamicValueRule { Type = "D", Address = 1, Format = "float" }.ResolvedSize.Should().Be(2);
        new DynamicValueRule { Type = "D", Address = 1, Format = "int" }.ResolvedSize.Should().Be(2);
        new DynamicValueRule { Type = "D", Address = 1, Format = "ushort" }.ResolvedSize.Should().Be(1);
    }

    [Fact]
    public void Normalize_KeepsExplicitSizeButNeverBelowFormatMinimum()
    {
        new DynamicValueRule { Type = "D", Address = 1, Format = "float", Size = 3 }.Normalize().Size.Should().Be(3);
        new DynamicValueRule { Type = "D", Address = 1, Format = "float", Size = 1 }.Normalize().Size.Should().Be(2);
    }

    [Theory]
    [InlineData("little")]
    [InlineData("big")]
    [InlineData("littleWordSwap")]
    [InlineData("bigWordSwap")]
    public void EncodeThenDecode_RoundTripsEveryByteOrder(string order)
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Format = "int", ByteOrder = order }.Normalize();
        const int value = 0x1234_5678;

        var bytes = rule.Encode(value);

        bytes.Should().HaveCount(4);
        rule.TryDecode(bytes, out var decoded).Should().BeTrue();
        decoded.Should().Be(value);
    }

    [Fact]
    public void Encode_BigEndianPlacesMostSignificantWordFirst()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Format = "int", ByteOrder = "big" }.Normalize();

        rule.Encode(0x1234_5678).Should().Equal(0x12, 0x34, 0x56, 0x78);
    }

    [Fact]
    public void Encode_LittleEndianWordSwapKeepsWordOrderAndSwapsBytesWithinWord()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Format = "int", ByteOrder = "littleWordSwap" }.Normalize();

        rule.Encode(0x1234_5678).Should().Equal(0x56, 0x78, 0x12, 0x34);
    }

    [Fact]
    public void Encode_BigEndianWordSwapReversesWordsOnly()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Format = "int", ByteOrder = "bigWordSwap" }.Normalize();

        rule.Encode(0x1234_5678).Should().Equal(0x34, 0x12, 0x78, 0x56);
    }

    [Fact]
    public void Encode_SignExtendsWhenSizeExceedsFormatLength()
    {
        DynamicValueRule.Encode(-5, "short", 2, ByteOrder.LittleEndian)
            .Should().Equal(0xFB, 0xFF, 0xFF, 0xFF);
    }

    [Fact]
    public void TryDecode_RejectsBytesShorterThanRequiredWords()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, Format = "float" }.Normalize();

        rule.TryDecode([0x00, 0x00], out _).Should().BeFalse("1 ワードだけでは 32bit 値を解釈できない");
    }

    [Fact]
    public void Normalize_RejectsUnknownByteOrder()
    {
        var rule = new DynamicValueRule { Type = "D", Address = 1, ByteOrder = "middle" };

        var act = () => rule.Normalize();

        act.Should().Throw<ArgumentException>().WithMessage("*middle*");
    }

    [Fact]
    public void Next_FloatWrap_ReachesUpperBound()
    {
        var rule = new DynamicValueRule
        {
            Type = "D",
            Address = 1,
            Mode = "increment",
            Min = 0,
            Max = 100,
            Step = 0.5,
            Format = "float",
        }.Normalize();

        var current = 0d;
        var seen = new List<double>();
        for (var i = 0; i < 210; i++)
        {
            current = rule.Next(current, 0, 0, SeededRandom);
            seen.Add(current);
        }

        seen.Should().Contain(100d, "折り返し幅で上限が下限へ潰れて上限に到達しない不具合を修正 (#75)");
        seen.Should().OnlyContain(v => v >= 0d && v <= 100d);
    }

    [Fact]
    public void Rule_IsSerializableWithJsonNames()
    {
        var json = """
            {
              "id": "temp",
              "type": "D",
              "address": 200,
              "mode": "sine",
              "intervalMs": 250,
              "min": 10,
              "max": 90,
              "periodMs": 5000,
              "values": [1, 2],
              "enabled": false
            }
            """;

        var rule = JsonSerializer.Deserialize<DynamicValueRule>(json);

        rule.Should().NotBeNull();
        rule!.Id.Should().Be("temp");
        rule.Mode.Should().Be("sine");
        rule.IntervalMs.Should().Be(250);
        rule.PeriodMs.Should().Be(5000);
        rule.Values.Should().Equal(1, 2);
        rule.Enabled.Should().BeFalse();
        rule.Wrap.Should().BeTrue("既定は折り返し");
    }

    #endregion

    #region シミュレータメモリへの適用

    [Fact]
    public void Engine_Tick_IncrementsDeviceMemory()
    {
        using var simulator = new MitsubishiMCSimulator();
        simulator.SetDeviceValue(new DeviceAddress("D", 100), BitConverter.GetBytes((ushort)5));

        simulator.Dynamics.Upsert(Rule("increment", 0, 999, 3));

        simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(1000));
        ReadWord(simulator, "D", 100).Should().Be(8);

        simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(1000));
        ReadWord(simulator, "D", 100).Should().Be(11);
    }

    [Fact]
    public void Engine_Tick_WaitsForConfiguredInterval()
    {
        using var simulator = new MitsubishiMCSimulator();
        var rule = Rule("increment", 0, 999, 1);
        rule.IntervalMs = 500;
        simulator.Dynamics.Upsert(rule);

        simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(100));
        ReadWord(simulator, "D", 100).Should().Be(0, "間隔に達していなければ書き込まない");

        simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(400));
        ReadWord(simulator, "D", 100).Should().Be(1);
    }

    [Fact]
    public void Engine_DisabledRule_DoesNotWrite()
    {
        using var simulator = new MitsubishiMCSimulator();
        simulator.Dynamics.Upsert(Rule("increment", 0, 999, 1));

        simulator.Dynamics.SetEnabled("D100", enabled: false);
        simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(5000));

        ReadWord(simulator, "D", 100).Should().Be(0);
    }

    [Fact]
    public void Engine_Replace_DropsPreviousRules()
    {
        using var simulator = new MitsubishiMCSimulator();
        simulator.Dynamics.Upsert(Rule("increment", 0, 999, 1));
        simulator.Dynamics.Upsert(new DynamicValueRule { Type = "D", Address = 101, Mode = "increment" }.Normalize());
        simulator.Dynamics.Count.Should().Be(2);

        simulator.Dynamics.Replace([Rule("increment", 0, 999, 2)]);

        simulator.Dynamics.Count.Should().Be(1);
        simulator.Dynamics.Snapshot().Single().Rule.Address.Should().Be(100);
    }

    [Fact]
    public void Engine_RemoveAndClear_ReturnCounts()
    {
        using var simulator = new MitsubishiMCSimulator();
        simulator.Dynamics.Upsert(new DynamicValueRule { Type = "D", Address = 100 }.Normalize());
        simulator.Dynamics.Upsert(new DynamicValueRule { Type = "D", Address = 101 }.Normalize());

        simulator.Dynamics.Remove("D100").Should().BeTrue();
        simulator.Dynamics.Remove("D100").Should().BeFalse();
        simulator.Dynamics.Clear().Should().Be(1);
        simulator.Dynamics.Count.Should().Be(0);
    }

    [Fact]
    public void Engine_Snapshot_ExposesAppliedStatus()
    {
        using var simulator = new MitsubishiMCSimulator();
        simulator.Dynamics.Upsert(Rule("increment", 0, 999, 7));

        simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(1000));

        var status = simulator.Dynamics.Snapshot().Single();
        status.Rule.ResolvedId.Should().Be("D100");
        status.LastValue.Should().Be(7);
        status.AppliedCount.Should().Be(1);
        status.LastAppliedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task LoadScenarioAsync_AppliesDynamics()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dynamic-scenario-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {
              "name": "dynamic",
              "protocol": "Mitsubishi",
              "devices": [
                { "type": "D", "address": 300, "value": 40, "format": "short" }
              ],
              "dynamics": [
                { "type": "D", "address": 300, "mode": "increment", "intervalMs": 100, "step": 10, "min": 0, "max": 999 }
              ]
            }
            """);

        try
        {
            using var simulator = new MitsubishiMCSimulator();
            await simulator.LoadScenarioAsync(path);

            ReadWord(simulator, "D", 300).Should().Be(40, "初期値は即座に適用");
            simulator.ListDynamics().Should().HaveCount(1);

            simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(100));
            ReadWord(simulator, "D", 300).Should().Be(50);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ExampleDynamicScenario_IsLoadableWithDynamics()
    {
        var repoRoot = FindRepositoryRoot();
        var examplePath = Path.Combine(repoRoot!, "examples", "scenario-dynamic.json");

        File.Exists(examplePath).Should().BeTrue("サンプルシナリオがチェックアウトされているはず");

        var scenario = ScenarioIO.LoadScenario(examplePath);
        scenario.Protocol.Should().Be("Mitsubishi");
        scenario.Dynamics.Should().HaveCountGreaterThan(0);
        scenario.Dynamics.Should().OnlyContain(d => DynamicValueModes.All.Contains(d.Mode));
    }

    #endregion

    [Fact]
    public void Engine_FloatRule_WritesTwoConsecutiveWords()
    {
        using var simulator = new MitsubishiMCSimulator();
        var rule = new DynamicValueRule
        {
            Type = "D",
            Address = 100,
            Mode = "increment",
            Min = 0,
            Max = 100,
            Step = 0.5,
            Format = "float",
        }.Normalize();
        simulator.Dynamics.Upsert(rule);

        simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(1000));

        // 2 ワード読むと元の浮動小数値が復元できること (#75)。
        var bytes = simulator.GetDeviceWords("D", 100, 2);
        bytes.Should().HaveCount(4);
        ((double)BitConverter.ToSingle(bytes!, 0)).Should().BeApproximately(0.5, 0.0001);
        ReadWord(simulator, "D", 101).Should().NotBe((ushort)0, "上位語にも値が乗る");
    }

    [Fact]
    public void Engine_FloatRule_ContinuesFromMemoryAcrossTicks()
    {
        using var simulator = new MitsubishiMCSimulator();
        var rule = new DynamicValueRule
        {
            Type = "D",
            Address = 200,
            Mode = "increment",
            Min = 0,
            Max = 10,
            Step = 1.25,
            Format = "float",
        }.Normalize();
        simulator.Dynamics.Upsert(rule);

        for (var i = 0; i < 3; i++)
        {
            simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(1000));
        }

        var bytes = simulator.GetDeviceWords("D", 200, 2);
        ((double)BitConverter.ToSingle(bytes!, 0)).Should().BeApproximately(3.75, 0.0001, "メモリ上の 32bit 値を読み直して加算する");
    }

    [Fact]
    public void Engine_IntRule_WritesTwoConsecutiveWords()
    {
        using var simulator = new MitsubishiMCSimulator();
        var rule = new DynamicValueRule
        {
            Type = "D",
            Address = 300,
            Mode = "increment",
            Min = 0,
            Max = 100_000,
            Step = 70_000,
            Format = "int",
        }.Normalize();
        simulator.Dynamics.Upsert(rule);

        simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(1000));

        BitConverter.ToInt32(simulator.GetDeviceWords("D", 300, 2)!, 0).Should().Be(70_000);
    }

    [Fact]
    public void Engine_FloatRule_UpdatesTwoModbusRegisters()
    {
        using var simulator = new ModbusSimulator();
        var rule = new DynamicValueRule
        {
            Type = "4X",
            Address = 10,
            Mode = "increment",
            Min = 0,
            Max = 100,
            Step = 2.5,
            Format = "float",
        }.Normalize();
        simulator.Dynamics.Upsert(rule);

        simulator.Dynamics.Tick(TimeSpan.FromMilliseconds(1000));

        var high = simulator.GetDeviceValue(new DeviceAddress("4X", 11));
        high.Should().NotBeNull();
        BitConverter.ToUInt16(high!, 0).Should().NotBe((ushort)0, "2 語目が未更新だと float が復元できない (#75)");

        var bytes = simulator.GetDeviceWords("4X", 10, 2);
        ((double)BitConverter.ToSingle(bytes!, 0)).Should().BeApproximately(2.5, 0.0001);
    }

    [Fact]
    public void GetDeviceWords_ReturnsNullWhenAnyWordIsMissing()
    {
        using var simulator = new MitsubishiMCSimulator();
        simulator.SetDeviceValue(new DeviceAddress("D", 400), BitConverter.GetBytes((ushort)7));

        simulator.GetDeviceWords("D", 400, 2).Should().BeNull("上位語が未設定なら誤解釈しない");
        simulator.GetDeviceWords("D", 400, 1).Should().Equal(BitConverter.GetBytes((ushort)7));
    }

    [Fact]
    public void SetDeviceWords_SpreadsBytesAcrossAddresses()
    {
        using var simulator = new MitsubishiMCSimulator();

        simulator.SetDeviceWords("D", 500, [0x11, 0x22, 0x33, 0x44]);

        ReadWord(simulator, "D", 500).Should().Be(0x2211);
        ReadWord(simulator, "D", 501).Should().Be(0x4433);
    }

    private static ushort ReadWord(DeviceSimulatorBase simulator, string type, int address)
    {
        var bytes = simulator.GetDeviceValue(new DeviceAddress(type, address));
        return bytes is null || bytes.Length < 2 ? (ushort)0 : BitConverter.ToUInt16(bytes, 0);
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "UnifiedDeviceSimulator.sln")))
        {
            dir = dir.Parent;
        }

        dir.Should().NotBeNull("テスト実行ディレクトリからリポジトリルートを特定できるはず");
        return dir!.FullName;
    }
}
