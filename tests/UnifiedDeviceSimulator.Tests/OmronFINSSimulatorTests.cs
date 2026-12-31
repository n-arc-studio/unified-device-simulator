using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Protocols.Omron;
using UnifiedDeviceSimulator.Simulators;
using Xunit;

namespace UnifiedDeviceSimulator.Tests;

public class OmronFINSSimulatorTests : TestBase
{
    [Fact]
    public void OmronFINSSimulator_Should_Initialize_Correctly()
    {
        // Arrange & Act
        using var simulator = new OmronFINSSimulator();

        // Assert
        simulator.Protocol.Should().NotBeNull();
        simulator.Protocol.ProtocolName.Should().Be("OMRON FINS");
        simulator.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void OmronFINSSimulator_Should_Store_And_Retrieve_Device_Values()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        var address = new DeviceAddress("D", 100, 1);
        var expectedValue = BitConverter.GetBytes((short)5678);

        // Act
        simulator.SetDeviceValue(address, expectedValue);
        var actualValue = simulator.GetDeviceValue(address);

        // Assert
        actualValue.Should().BeEquivalentTo(expectedValue);
    }

    [Theory]
    [InlineData("IO", 0xb0)]
    [InlineData("WR", 0xb1)]
    [InlineData("HR", 0xb2)]
    [InlineData("AR", 0xb3)]
    [InlineData("TS", 0x09)]
    [InlineData("CS", 0x09)]
    [InlineData("TN", 0x89)]
    [InlineData("CN", 0x89)]
    [InlineData("DM", 0x82)]
    [InlineData("EM", 0x98)]
    [InlineData("EB", 0xa0)]
    [InlineData("TKB", 0x06)]
    [InlineData("TKS", 0x46)]
    [InlineData("IR", 0xdc)]
    [InlineData("DR", 0xbc)]
    public void OmronFINSSimulator_Should_Support_Extended_Device_Types(string deviceType, byte expectedCode)
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();
        var address = new DeviceAddress(deviceType, 100, 1);
        var testValue = BitConverter.GetBytes((short)1234);

        // Act
        simulator.SetDeviceValue(address, testValue);
        var retrievedValue = simulator.GetDeviceValue(address);
        var supportedDevices = simulator.GetSupportedDevices();

        // Assert
        retrievedValue.Should().BeEquivalentTo(testValue);
        simulator.GetDeviceValue(address).Should().NotBeNull();
        supportedDevices.Should().ContainKey(deviceType);
        supportedDevices[deviceType].Should().Be(expectedCode);
    }

    [Fact]
    public async Task Tcp_Node_Handshake_Should_Return_FourByte_BigEndian_Node_Addresses()
    {
        // #156: ハンドシェイク応答はクライアント/サーバノードを 4 バイト big-endian で返す
        // (PyPI fins 1.0.5 の TCPFinsConnection.node_address_data_send がこの形状を要求する)。
        using var simulator = new OmronFINSSimulator();
        await simulator.StartAsync(9085);

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync("127.0.0.1", 9085);
            var stream = client.GetStream();

            // 接続要求 20 バイト: FINS + 領域長=12 + コマンド=0 + エラー=0 + クライアントノード(4, BE)
            await stream.WriteAsync(new byte[]
            {
                0x46, 0x49, 0x4E, 0x53,
                0x00, 0x00, 0x00, 0x0C,
                0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x07
            });

            var response = new byte[24];
            var total = 0;
            while (total < 24)
            {
                var read = await stream.ReadAsync(response.AsMemory(total, 24 - total));
                read.Should().BePositive("ハンドシェイク応答は 24 バイト続くはず");
                total += read;
            }

            response[0..4].Should().Equal(0x46, 0x49, 0x4E, 0x53); // "FINS"
            response[4..8].Should().Equal(0x00, 0x00, 0x00, 0x10); // 領域長 = Command(4)+Error(4)+Data(8)
            response[8..12].Should().Equal(0x00, 0x00, 0x00, 0x01); // Command = 接続応答
            response[12..16].Should().Equal(0x00, 0x00, 0x00, 0x00); // エラー = 正常
            response[16..20].Should().Equal(0x00, 0x00, 0x00, 0x07); // クライアントノードを 4 バイト BE で返す
            response[20..24].Should().Equal(0x00, 0x00, 0x00, 0x01); // サーバノード
        }
        finally
        {
            await simulator.StopAsync();
        }
    }

    [Fact]
    public void OmronFINSSimulator_Should_Get_Supported_Device_List()
    {
        // Arrange
        using var simulator = new OmronFINSSimulator();

        // Act
        var supportedDevices = simulator.GetSupportedDevices();

        // Assert
        supportedDevices.Should().NotBeEmpty();
        supportedDevices.Should().ContainKeys("IO", "WR", "HR", "AR", "TS", "CS", "TN", "CN",
                                             "DM", "EM", "EB", "TKB", "TKS", "IR", "DR");
    }
}
