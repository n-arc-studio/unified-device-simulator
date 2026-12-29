using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Protocols.Omron;
using UnifiedDeviceSimulator.Simulators;
using Xunit;

namespace UnifiedDeviceSimulator.Tests;

/// <summary>
/// ログ機能のテスト
/// </summary>
public class LoggingTests : TestBase
{
    [Fact]
    public void MitsubishiMCProtocol_Should_Log_Connection_Events()
    {
        // Arrange
        var loggerMock = new Mock<ILogger<MitsubishiMCProtocol>>();
        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1, loggerMock.Object);

        // Act - ログが記録されることを確認するために、接続操作を行う
        var connectTask = protocol.ConnectUdpAsync("127.0.0.1", 7000);

        // Assert
        connectTask.Should().NotBeNull();
        // 実際のログ記録は非同期で行われるため、ここではタスクが正常に作成されることを確認
    }

    [Fact]
    public void MitsubishiMCSimulator_Should_Log_Start_Stop_Events()
    {
        // Arrange
        var loggerMock = new Mock<ILogger<MitsubishiMCSimulator>>();
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, loggerMock.Object);

        // Act & Assert - ログが記録されることを確認するために、開始操作を行う
        var startTask = simulator.StartUdpAsync(7001);
        startTask.Should().NotBeNull();

        simulator.IsRunning.Should().BeTrue();
    }

    [Fact]
    public void OmronFINSSimulator_Should_Log_Start_Stop_Events()
    {
        // Arrange
        var loggerMock = new Mock<ILogger<OmronFINSSimulator>>();
        using var simulator = new OmronFINSSimulator(loggerMock.Object);

        // Act & Assert - ログが記録されることを確認するために、開始操作を行う
        var startTask = simulator.StartUdpAsync(7002);
        startTask.Should().NotBeNull();

        simulator.IsRunning.Should().BeTrue();
    }

    [Fact]
    public void MitsubishiMCSimulator_Should_Log_Device_Operations()
    {
        // Arrange
        var loggerMock = new Mock<ILogger<MitsubishiMCSimulator>>();
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, loggerMock.Object);
        var address = new DeviceAddress("D", 1000, 1);
        var testValue = BitConverter.GetBytes((short)1234);

        // Act
        simulator.SetDeviceValue(address, testValue);
        var retrievedValue = simulator.GetDeviceValue(address);

        // Assert
        retrievedValue.Should().BeEquivalentTo(testValue);
        // ログ記録は内部で行われるため、ここでは操作が正常に完了することを確認
    }

    [Fact]
    public void Simulator_Should_Handle_Null_Logger_Gracefully()
    {
        // Arrange & Act
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, null);

        // Assert
        simulator.Should().NotBeNull();
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void Protocol_Should_Handle_Null_Logger_Gracefully()
    {
        // Arrange & Act
        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1, null);

        // Assert
        protocol.Should().NotBeNull();
        protocol.IsConnected.Should().BeFalse();
    }

    /// <summary>
    /// 書き込み 1 回ごとの追跡は Debug (#99)。既定レベル (Information) のログ画面が
    /// デバイス書き込みで埋まるのを防ぐ基準そのものを検証する。
    /// </summary>
    [Fact]
    public void SetDeviceValue_LogsAtDebug_NotInformation()
    {
        var (logger, entries) = CaptureLog<MitsubishiMCSimulator>();
        using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, logger);

        simulator.SetDeviceValue(new DeviceAddress("D", 1000, 1), BitConverter.GetBytes((short)1234));

        LevelsContaining(entries, "設定しました").Should().BeEquivalentTo([LogLevel.Debug],
            "書き込み単位の出力は Debug へ降格 (#99)");
    }

    /// <summary>
    /// TCP クライアントの接続・切断も Debug (#99)。常時 Information だと
    /// クライアントを繋ぎっぱなしにするだけでログが流れ続ける。
    /// </summary>
    [Fact]
    public async Task TcpClientConnectAndDisconnect_LogsAtDebug_NotInformation()
    {
        var port = GetFreeTcpPort();
        var (logger, entries) = CaptureLog<MitsubishiMCSimulator>();
        await using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, logger);
        await simulator.StartAsync(port);

        using (var client = new TcpClient())
        {
            await client.ConnectAsync("127.0.0.1", port);
            (await WaitForAsync(() => entries.Any(e => e.Message.Contains("接続されました"))))
                .Should().BeTrue("接続ログ自体は出ていなければならない");
        }

        (await WaitForAsync(() => entries.Any(e => e.Message.Contains("切断されました"))))
            .Should().BeTrue("切断ログ自体は出ていなければならない");

        LevelsContaining(entries, "接続されました").Should().BeEquivalentTo([LogLevel.Debug]);
        LevelsContaining(entries, "切断されました").Should().BeEquivalentTo([LogLevel.Debug]);
    }

    /// <summary>
    /// キャンセルは異常ではない (#99)。Information でも Error でもない。
    /// </summary>
    [Fact]
    public async Task ProtocolCancellation_LogsAtDebug_NotInformation()
    {
        var port = GetFreeUdpPort();
        await using var simulator = new MitsubishiMCSimulator(
            MitsubishiPLCSeries.QJ71E71_Binary_Station1, NullLogger<MitsubishiMCSimulator>.Instance);
        await simulator.StartUdpAsync(port);

        var (logger, entries) = CaptureLog<MitsubishiMCProtocol>();
        var protocol = new MitsubishiMCProtocol(MitsubishiPLCSeries.QJ71E71_Binary_Station1, logger);
        await protocol.ConnectUdpAsync("127.0.0.1", port);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var result = await protocol.ReadWithResultAsync(new DeviceAddress("D", 100, 1), cts.Token);

        result.Success.Should().BeFalse();
        LevelsContaining(entries, "キャンセルされました").Should().BeEquivalentTo([LogLevel.Debug]);
    }

    /// <summary>
    /// 降格しすぎてはならない箇所 (#99)。シミュレータの起動・停止はライフサイクルなので Information のまま。
    /// </summary>
    [Fact]
    public async Task SimulatorStartAndStop_RemainAtInformation()
    {
        var port = GetFreeTcpPort();
        var (logger, entries) = CaptureLog<MitsubishiMCSimulator>();
        var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, logger);

        await simulator.StartAsync(port);
        await simulator.StopAsync();

        LevelsContaining(entries, "開始されました").Should().Contain(LogLevel.Information);
        LevelsContaining(entries, "停止されました").Should().Contain(LogLevel.Information);
    }

    /// <summary>
    /// バイト列のダンプは Trace (#99)。Debug でも出ると、要求ごとにフレームが並び追跡が読めなくなる。
    /// </summary>
    [Fact]
    public async Task UdpFrameDump_LogsAtTrace_NotDebug()
    {
        var port = GetFreeUdpPort();
        var (logger, entries) = CaptureLog<MitsubishiMCSimulator>();
        await using var simulator = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1, logger);
        await simulator.StartUdpAsync(port);

        using var client = new UdpClient();
        var frame = new byte[30];
        await client.SendAsync(frame, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, port));

        // 「UDPパケット受信の待機を開始します」（Debug）と区別するためコロンまで含めて照合する。
        (await WaitForAsync(() => entries.Any(e => e.Message.Contains("UDPパケット受信:", StringComparison.Ordinal))))
            .Should().BeTrue("フレームダンプ自体は出ていなければならない");

        LevelsContaining(entries, "UDPパケット受信:").Should().BeEquivalentTo([LogLevel.Trace]);
    }

    /// <summary>ログレベルと整形済みメッセージを拾う <see cref="ILogger{T}"/> のスタブ。</summary>
    private static (ILogger<T> Logger, List<(LogLevel Level, string Message)> Entries) CaptureLog<T>()
    {
        var entries = new List<(LogLevel Level, string Message)>();
        var mock = new Mock<ILogger<T>>();

        // LogInformation 等の拡張メソッドは IsEnabled を先に呼ぶため、true を返しておかないと
        // Log が呼ばれず空になる。
        mock.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        mock.Setup(l => l.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
            .Callback(new InvocationAction(invocation =>
            {
                var level = (LogLevel)invocation.Arguments[0]!;
                var state = invocation.Arguments[2]!;
                var formatter = (Delegate?)invocation.Arguments[4];
                var message = formatter?.DynamicInvoke(state, null) as string ?? state.ToString() ?? string.Empty;
                lock (entries)
                {
                    entries.Add((level, message));
                }
            }));

        return (mock.Object, entries);
    }

    private static LogLevel[] LevelsContaining(List<(LogLevel Level, string Message)> entries, string fragment)
    {
        lock (entries)
        {
            return [.. entries.Where(e => e.Message.Contains(fragment)).Select(e => e.Level)];
        }
    }

    private static async Task<bool> WaitForAsync(Func<bool> condition, int timeoutMs = 3_000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(20);
        }

        return false;
    }

    private static int GetFreeTcpPort()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static int GetFreeUdpPort()
    {
        using var udp = new UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        return ((System.Net.IPEndPoint)udp.Client.LocalEndPoint!).Port;
    }
}
