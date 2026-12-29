using FluentAssertions;
using UnifiedDeviceSimulator.OpcUa;
using Xunit;

namespace UnifiedDeviceSimulator.Tests;

/// <summary>
/// OPC UA 証明書ストアの既定パスが起動ごとに安定していることを検証する (#103)。
/// 従来は GUID 付きの一時ディレクトリだったため、自己署名証明書を毎回作り直し、
/// OPC UA クライアント側で再起動のたびに再信頼が必要になっていた。
/// </summary>
public class OpcUaPkiRootTests
{
    [Fact]
    public void DefaultPkiRoot_Should_Be_Stable_And_Outside_Temp()
    {
        var defaultRoot = OpcUaServerHost.DefaultPkiRoot;

        defaultRoot.Should().NotBeNullOrWhiteSpace();
        defaultRoot.Should().EndWith(Path.Combine(".unified-device-simulator", "opcua-pki"));
        defaultRoot.Should().NotStartWith(Path.GetTempPath(), "一時ディレクトリだとクリーンアップで証明書が消えるため");

        // GUID を含まない = プロセス起動ごとに変わらない
        // （ハイフン本数ではなく GUID 形式そのものを否定する。ユーザー名にハイフンがあっても壊れないようにするため）
        Guid.TryParse(Path.GetFileName(defaultRoot), out _).Should().BeFalse();
        defaultRoot.Should().NotMatchRegex(
            "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}",
            "GUID を含むパスは起動ごとに作り直される");
    }

    [Fact]
    public async Task PkiRoot_Should_Fall_Back_To_Default_When_Null_Or_Empty()
    {
        await using var nullHost = new OpcUaServerHost(Array.Empty<SimulatorDeviceSource>());
        await using var emptyHost = new OpcUaServerHost(
            Array.Empty<SimulatorDeviceSource>(), new OpcUaHostOptions { PkiRoot = string.Empty });
        await using var blankHost = new OpcUaServerHost(
            Array.Empty<SimulatorDeviceSource>(), new OpcUaHostOptions { PkiRoot = "   " });

        nullHost.PkiRoot.Should().Be(OpcUaServerHost.DefaultPkiRoot);
        emptyHost.PkiRoot.Should().Be(OpcUaServerHost.DefaultPkiRoot);
        blankHost.PkiRoot.Should().Be(OpcUaServerHost.DefaultPkiRoot);

        // 2 インスタンスが同じ既定パスを共有すること＝自己署名証明書を再利用すること
        emptyHost.PkiRoot.Should().Be(nullHost.PkiRoot);
    }

    [Fact]
    public async Task PkiRoot_Should_Honor_Explicit_Value()
    {
        var explicitRoot = Path.Combine(Path.GetTempPath(), "uds-103-pki");
        await using var host = new OpcUaServerHost(
            Array.Empty<SimulatorDeviceSource>(), new OpcUaHostOptions { PkiRoot = explicitRoot });

        host.PkiRoot.Should().Be(explicitRoot);
    }
}
