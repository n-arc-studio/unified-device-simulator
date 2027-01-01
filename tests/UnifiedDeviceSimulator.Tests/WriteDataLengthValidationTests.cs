using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;
using Xunit;

namespace UnifiedDeviceSimulator.Tests;

/// <summary>
/// シミュレータ書き込み要求のデータ長検証 (#173)。
/// 宣言点数 > 実データ語数の壊れた要求に対し、一切書き込まず
/// データ長異常エンドコードを返すことを 3 プロトコルで検証する。
/// UDP はフレーム境界が保存されるため、壊れたフレームを 1 発で投入できる。
/// </summary>
public class WriteDataLengthValidationTests : TestBase
{
    private const int ReceiveTimeoutMs = 3000;

    private static async Task<byte[]> ReceiveAsync(UdpClient udp, int port)
    {
        using var cts = new CancellationTokenSource(ReceiveTimeoutMs);
        var result = await udp.ReceiveAsync(cts.Token);
        result.RemoteEndPoint.Port.Should().Be(port);
        return result.Buffer;
    }

    #region Keyence SLMP (3E1)

    [Fact]
    public async Task Slmp_WordWrite_DataShorterThanDeclared_Should_Return_DataLengthError_And_Not_Write()
    {
        using var sim = new KeyenceSLMPSimulator();
        await sim.StartUdpAsync(0);

        // 事前値: DM100=0x1111 / DM101=0x0000 (不正要求で書き換わらないことを確認)
        var dm100 = new DeviceAddress("DM", 100, 1);
        var dm101 = new DeviceAddress("DM", 101, 1);
        sim.SetDeviceValue(dm100, new byte[] { 0x11, 0x11 });
        sim.SetDeviceValue(dm101, new byte[] { 0x00, 0x00 });

        // 3E1 通常要求: 点数 2 語を宣言するがデータは 1 語のみ
        var frame = new List<byte>
        {
            0x50, 0x00,                         // サブヘッダ (3E1 要求)
            0x00, 0xFF, 0xFF, 0x03, 0x00,       // net / sta / io(2) / multi
            0x0E, 0x00,                         // 要求データ長 = 6 + 6 + 2
            0x0A,                               // モニタタイマ
            0x14, 0x01,                         // コマンド 0x1401 (バッチ書き込み)
            0x00, 0x00,                         // サブコマンド 0x0000 (ワード)
            0x64, 0x00, 0x00,                   // 先頭デバイス番号 100 (3B LE)
            0xA8,                               // デバイスコード DM
            0x02, 0x00,                         // 点数 2 語 (宣言)
            0x22, 0x22                          // 実データ 1 語のみ
        };

        using var udp = new UdpClient();
        await udp.SendAsync(frame.ToArray(), new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, sim.UdpPort));
        var response = await ReceiveAsync(udp, sim.UdpPort);

        // 3E1 応答: サブヘッダ(2)+経路(5)+長(2) の後ろに終了コード
        response.Should().HaveCount(11);
        BitConverter.ToUInt16(response, 0).Should().Be(0x00D0);
        BitConverter.ToUInt16(response, 9).Should().Be((ushort)0xC059, "データ長異常エンドコード");

        // メモリ不変
        sim.GetDeviceValue(dm100).Should().Equal(new byte[] { 0x11, 0x11 });
        sim.GetDeviceValue(dm101).Should().Equal(new byte[] { 0x00, 0x00 });
    }

    #endregion

    #region オムロン FINS

    [Fact]
    public async Task Fins_WordWrite_DataShorterThanDeclared_Should_Return_LengthError_And_Not_Write()
    {
        using var sim = new OmronFINSSimulator();
        await sim.StartUdpAsync(0);

        var dm100 = new DeviceAddress("DM", 100, 1);
        sim.SetDeviceValue(dm100, new byte[] { 0x11, 0x11 });

        // FINS コマンド 0x0102 (メモリ領域書き込み): 語数 2 を宣言するがデータは 1 語のみ
        var frame = new List<byte>
        {
            0x80, 0x00, 0x02,                   // ICF / RSV / GCT
            0x00, 0x00, 0x00,                   // DNA / DA1 / DA2
            0x00, 0x00, 0x00,                   // SNA / SA1 / SA2
            0x00,                               // SID
            0x01, 0x02,                         // コマンド 0x0102 (書き込み)
            0x82,                               // メモリエリアコード DM
            0x00, 0x64,                         // アドレス 100 (BE)
            0x00,                               // 先頭要素
            0x00, 0x02,                         // 語数 2 (宣言)
            0x22, 0x22                          // 実データ 1 語のみ
        };

        using var udp = new UdpClient();
        await udp.SendAsync(frame.ToArray(), new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, sim.UdpPort));
        var response = await ReceiveAsync(udp, sim.UdpPort);

        // エラー応答フレーム (12 バイト): MRC(10) / SRC(11) = 0x01, 0x01 (長異常系)
        response.Should().HaveCount(12);
        response[10].Should().Be(0x01, "メイン応答コード");
        response[11].Should().Be(0x01, "サブ応答コード");

        // メモリ不変
        sim.GetDeviceValue(dm100).Should().Equal(new byte[] { 0x11, 0x11 });
    }

    #endregion

    #region Mitsubishi MC (Ethernet 3E バイナリ / ASCII)

    [Fact]
    public async Task McBinary_WordWrite_DataShorterThanDeclared_Should_Return_DataLengthError_And_Not_Write()
    {
        using var sim = new MitsubishiMCSimulator();
        await sim.StartUdpAsync(0);

        var d100 = new DeviceAddress("D", 100, 1);
        sim.SetDeviceValue(d100, new byte[] { 0x11, 0x11 });

        // Ethernet 3E: 点数 2 ワードを宣言するがデータは 1 ワードのみ
        var frame = new List<byte>
        {
            0xD0, 0x00,                         // サブヘッダ
            0x00, 0xFF, 0xFF, 0x03, 0x00,       // net / sta / io(2) / cpu
            0x0E, 0x00,                         // 要求データ長 = 12 + 2
            0x01, 0x14,                         // コマンド 0x1401
            0x00, 0x00,                         // サブコマンド 0x0000 (ワード)
            0x00, 0x00,                         // series
            0x02, 0x00,                         // 点数 2 (宣言)
            0xA8,                               // デバイスコード D
            0x64, 0x00, 0x00,                   // 先頭デバイス番号 100 (3B LE)
            0x22, 0x22                          // 実データ 1 ワードのみ
        };

        using var udp = new UdpClient();
        await udp.SendAsync(frame.ToArray(), new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, sim.UdpPort));
        var response = await ReceiveAsync(udp, sim.UdpPort);

        // Ethernet 3E 応答: ヘッダ(9) + 終了コード(2)
        response.Should().HaveCount(11);
        response[0].Should().Be(0xD0);
        response[1].Should().Be(0x01);
        BitConverter.ToUInt16(response, 9).Should().Be((ushort)0xC059, "データ長異常エンドコード");

        // メモリ不変
        sim.GetDeviceValue(d100).Should().Equal(new byte[] { 0x11, 0x11 });
    }

    [Fact]
    public async Task McAscii_WordWrite_DataShorterThanDeclared_Should_Return_DataLengthError_And_Not_Write()
    {
        using var sim = new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        await sim.StartUdpAsync(0);

        var d100 = new DeviceAddress("D", 100, 1);
        sim.SetDeviceValue(d100, new byte[] { 0x11, 0x11 });

        // ASCII 3E: 点数 2 を宣言しデータは 1 ワードのみ (count と data を独立生成できるため
        // codec の BuildWriteRequest で壊れたフレームを作る)
        var info = MitsubishiPLCSeriesInfo.GetSeriesInfo(MitsubishiPLCSeries.QJ71E71_ASCII_Station1);
        info.IsBinaryProtocol.Should().BeFalse();
        var request = MitsubishiAsciiCodec.BuildWriteRequest(info, 0x0000, 100, 0xA8, 2, new byte[] { 0x22, 0x22 });

        using var udp = new UdpClient();
        await udp.SendAsync(request, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, sim.UdpPort));
        var response = await ReceiveAsync(udp, sim.UdpPort);

        var errorCode = MitsubishiAsciiCodec.ParseResponseErrorCode(response, response.Length);
        errorCode.Should().Be((ushort)0xC059, "データ長異常エンドコード");

        // メモリ不変
        sim.GetDeviceValue(d100).Should().Equal(new byte[] { 0x11, 0x11 });
    }

    #endregion
}
