using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Hosting;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;
using Xunit;

namespace UnifiedDeviceSimulator.Tests;

/// <summary>
/// ワード読み出しの長さ正規化と点数上限 (#177)。
/// 1 バイト / 3 バイト等の異常な長さで保存された値でも、応答は語ごとに
/// 必ず 2 バイトで返り、応答長フィールドが ushort に収まらない点数は拒否される。
/// </summary>
public class WordReadNormalizationTests : TestBase
{
    private const int ReceiveTimeoutMs = 3000;

    private static async Task<byte[]> ReceiveAsync(UdpClient udp, int port)
    {
        using var cts = new CancellationTokenSource(ReceiveTimeoutMs);
        var result = await udp.ReceiveAsync(cts.Token);
        result.RemoteEndPoint.Port.Should().Be(port);
        return result.Buffer;
    }

    [Fact]
    public async Task Slmp_WordRead_NormalizesStoredLengths_Should_ReturnTwoBytesPerWord()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartUdpAsync(0);
        sim.SetDeviceValue(new DeviceAddress("DM", 100, 1), new byte[] { 0x11 });                 // 1 バイト
        sim.SetDeviceValue(new DeviceAddress("DM", 101, 1), new byte[] { 0x22, 0x33, 0x44 });     // 3 バイト

        // 3E1 読み取り: DM100 から 2 語
        var frame = new List<byte>
        {
            0x50, 0x00,
            0x00, 0xFF, 0xFF, 0x03, 0x00,
            0x0C, 0x00,                         // 要求データ長 = 6 + 6
            0x0A, 0x00,                         // モニタタイマ (2 バイト)
            0x01, 0x04,                         // コマンド 0x0401 (読み取り)
            0x00, 0x00,
            0x64, 0x00, 0x00,                   // 100
            0xA8,                               // DM
            0x02, 0x00,                         // 点数 2
        };

        using var udp = new UdpClient();
        await udp.SendAsync(frame.ToArray(), new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, sim.UdpPort));
        var response = await ReceiveAsync(udp, sim.UdpPort);

        response.Should().HaveCount(15); // ヘッダ9 + 終了コード2 + データ4
        BitConverter.ToUInt16(response, 9).Should().Be((ushort)0x0000);
        response.Skip(11).Should().Equal(0x11, 0x00, 0x22, 0x33);
    }

    [Fact]
    public async Task Slmp_WordRead_CountExceedingUshortResponseLength_Should_ReturnDataLengthError()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartUdpAsync(0);

        var frame = new List<byte>
        {
            0x50, 0x00,
            0x00, 0xFF, 0xFF, 0x03, 0x00,
            0x0C, 0x00,
            0x0A,
            0x01, 0x04,
            0x00, 0x00,
            0x64, 0x00, 0x00,
            0xA8,
            0xFF, 0x7F,                         // 点数 32767 (上限 32766 を超過)
        };

        using var udp = new UdpClient();
        await udp.SendAsync(frame.ToArray(), new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, sim.UdpPort));
        var response = await ReceiveAsync(udp, sim.UdpPort);

        response.Should().HaveCount(11);
        BitConverter.ToUInt16(response, 9).Should().Be((ushort)0xC059);
    }

    [Fact]
    public async Task Fins_WordRead_NormalizesStoredLengths_Should_ReturnTwoBytesPerWord()
    {
        using var sim = new OmronFINSSimulator();
        await sim.StartUdpAsync(0);
        sim.SetDeviceValue(new DeviceAddress("DM", 100, 1), new byte[] { 0x11 });
        sim.SetDeviceValue(new DeviceAddress("DM", 101, 1), new byte[] { 0x22, 0x33, 0x44 });

        var frame = new List<byte>
        {
            0x80, 0x00, 0x02,
            0x00, 0x00, 0x00,
            0x00, 0x00, 0x00,
            0x00,
            0x01, 0x01,                         // コマンド 0x0101 (読み取り)
            0x82,                               // DM
            0x00, 0x64,                         // 100
            0x00,                               // 先頭要素
            0x00, 0x02,                         // 語数 2
        };

        using var udp = new UdpClient();
        await udp.SendAsync(frame.ToArray(), new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, sim.UdpPort));
        var response = await ReceiveAsync(udp, sim.UdpPort);

        response.Should().HaveCount(16); // 12 + データ4
        response[10].Should().Be(0x00);
        response[11].Should().Be(0x00);
        // ワイヤは語単位ビッグエンディアン: [0x11,0x00] -> 00 11、[0x22,0x33] -> 33 22
        response.Skip(12).Should().Equal(0x00, 0x11, 0x33, 0x22);
    }

    [Fact]
    public async Task McBinary_WordRead_NormalizesStoredLengths_Should_ReturnTwoBytesPerWord()
    {
        using var sim = new MitsubishiMCSimulator();
        await sim.StartUdpAsync(0);
        sim.SetDeviceValue(new DeviceAddress("D", 100, 1), new byte[] { 0x11 });
        sim.SetDeviceValue(new DeviceAddress("D", 101, 1), new byte[] { 0x22, 0x33, 0x44 });

        var frame = new List<byte>
        {
            0xD0, 0x00,
            0x00, 0xFF, 0xFF, 0x03, 0x00,
            0x0C, 0x00,                         // 要求データ長 = 12
            0x01, 0x04,                         // コマンド 0x0401
            0x00, 0x00,
            0x00, 0x00,                         // series
            0x02, 0x00,                         // 点数 2
            0xA8,                               // D
            0x64, 0x00, 0x00,                   // 100
        };

        using var udp = new UdpClient();
        await udp.SendAsync(frame.ToArray(), new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, sim.UdpPort));
        var response = await ReceiveAsync(udp, sim.UdpPort);

        response.Should().HaveCount(15); // ヘッダ7 + データ長2 + 終了コード2 + データ4
        BitConverter.ToUInt16(response, 9).Should().Be((ushort)0x0000);
        response.Skip(11).Should().Equal(0x11, 0x00, 0x22, 0x33);
    }

    [Fact]
    public async Task McAscii_WordRead_NormalizesStoredLengths_Should_ReturnTwoBytesPerWord()
    {
        using var sim = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        await sim.StartUdpAsync(0);
        sim.SetDeviceValue(new DeviceAddress("D", 100, 1), new byte[] { 0x11 });
        sim.SetDeviceValue(new DeviceAddress("D", 101, 1), new byte[] { 0x22, 0x33, 0x44 });

        var info = MitsubishiPLCSeriesInfo.GetSeriesInfo(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        var request = MitsubishiAsciiCodec.BuildReadRequest(info, 0x0000, 100, 0xA8, 2);

        using var udp = new UdpClient();
        await udp.SendAsync(request, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, sim.UdpPort));
        var response = await ReceiveAsync(udp, sim.UdpPort);

        MitsubishiAsciiCodec.ParseResponseErrorCode(response, response.Length).Should().Be((ushort)0x0000);
        // ペイロード = エラーコード(0000) + データの16進
        Encoding.ASCII.GetString(response).Should().Contain("000011002233");
    }

    [Theory]
    [InlineData(new[] { 256 })]
    [InlineData(new[] { -1 })]
    [InlineData(new[] { 1, 300 })]
    public void DeviceWriteRequest_ToBytes_BytesOutOfRange_Should_ReturnNull(int[] bytes)
    {
        new DeviceWriteRequest { Bytes = bytes }.ToBytes().Should().BeNull();
    }

    [Theory]
    [InlineData(65536)]
    [InlineData(-1)]
    public void DeviceWriteRequest_ToBytes_WordOutOfRange_Should_ReturnNull(int word)
    {
        new DeviceWriteRequest { Word = word }.ToBytes().Should().BeNull();
    }

    [Fact]
    public void DeviceWriteRequest_ToBytes_BoundaryValues_Should_BeAccepted()
    {
        new DeviceWriteRequest { Bytes = new[] { 0, 255 } }.ToBytes().Should().Equal(new byte[] { 0x00, 0xFF });
        new DeviceWriteRequest { Word = 65535 }.ToBytes().Should().Equal(new byte[] { 0xFF, 0xFF });
        new DeviceWriteRequest { Word = 0 }.ToBytes().Should().Equal(new byte[] { 0x00, 0x00 });
    }
}
