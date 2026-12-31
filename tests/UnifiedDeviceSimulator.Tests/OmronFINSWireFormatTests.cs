using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Omron;
using Xunit;

namespace UnifiedDeviceSimulator.Tests;

/// <summary>
/// FINS ワイヤフォーマットの固定比較テスト (#85)。
/// 実機準拠のバイト列をフィクスチャとして、データ部の語内バイト交換を検証する。
/// 16bit 値 1 語だけの往復では症状が出ないため、必ず 2 語以上のケースを含める。
/// </summary>
public class OmronFINSWireFormatTests : TestBase
{
    private const int TcpWriteDataOffset = 34;
    private const int UdpWriteDataOffset = 18;

    [Fact]
    public async Task Tcp_Write_Request_Should_Put_Multiword_Data_In_PerWord_BigEndian()
    {
        using var server = new FakeFinsTcpServer(BuildTcpSuccessResponse());

        var protocol = new OmronFINSProtocol();
        (await protocol.ConnectAsync("127.0.0.1", server.Port)).Should().BeTrue();
        try
        {
            // BitConverter 既定（little-endian）の語列: 語0=0x5678, 語1=0x1234
            var data = BitConverter.GetBytes(0x12345678);

            (await protocol.WriteAsync(new DeviceAddress("DM", 100, 2), data)).Should().BeTrue();

            var frame = await server.FirstRequest;
            frame.Should().HaveCount(TcpWriteDataOffset + 4);
            frame[26].Should().Be(0x01);
            frame[27].Should().Be(0x02);
            frame[28].Should().Be(0x82, "DM 領域のメモリエリアコード");
            frame[29].Should().Be(0x00);
            frame[30].Should().Be(100, "開始アドレスは語単位ビッグエンディアン");
            frame[32].Should().Be(0x00);
            frame[33].Should().Be(0x02, "読出語数");

            // 語の並び順は保ったまま、語内バイトのみ交換してワイヤへ出す
            frame[TcpWriteDataOffset..].Should().Equal(0x56, 0x78, 0x12, 0x34);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task Tcp_Write_Request_Should_Keep_Single_Word_Behavior()
    {
        using var server = new FakeFinsTcpServer(BuildTcpSuccessResponse());

        var protocol = new OmronFINSProtocol();
        (await protocol.ConnectAsync("127.0.0.1", server.Port)).Should().BeTrue();
        try
        {
            // 12345 = 0x3039 → little-endian では [39 30]
            var data = BitConverter.GetBytes((short)12345);

            (await protocol.WriteAsync(new DeviceAddress("DM", 200, 1), data)).Should().BeTrue();

            var frame = await server.FirstRequest;
            frame[TcpWriteDataOffset..].Should().Equal(0x30, 0x39);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task Tcp_Read_Response_Should_Convert_PerWord_BigEndian_To_LittleEndian()
    {
        // ワイヤ上: DM100=0x1234, DM101=0x5678
        var wire = new byte[] { 0x12, 0x34, 0x56, 0x78 };
        using var server = new FakeFinsTcpServer(BuildTcpSuccessResponse(wire));

        var protocol = new OmronFINSProtocol();
        (await protocol.ConnectAsync("127.0.0.1", server.Port)).Should().BeTrue();
        try
        {
            var read = await protocol.ReadAsync(new DeviceAddress("DM", 100, 2));

            read.Should().NotBeNull();
            read!.Data.Should().Equal(0x34, 0x12, 0x78, 0x56);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task Udp_Write_Request_Should_Put_Multiword_Data_In_PerWord_BigEndian()
    {
        using var server = new FakeFinsUdpServer(BuildUdpSuccessResponse());

        var protocol = new OmronFINSProtocol();
        (await protocol.ConnectUdpAsync("127.0.0.1", server.Port)).Should().BeTrue();
        try
        {
            var data = BitConverter.GetBytes(0x12345678);

            (await protocol.WriteAsync(new DeviceAddress("DM", 100, 2), data)).Should().BeTrue();

            var frame = await server.FirstRequest;
            frame.Should().HaveCount(UdpWriteDataOffset + 4);
            frame[10].Should().Be(0x01);
            frame[11].Should().Be(0x02);
            frame[12].Should().Be(0x82);
            frame[13].Should().Be(0x00);
            frame[14].Should().Be(100);
            frame[UdpWriteDataOffset..].Should().Equal(0x56, 0x78, 0x12, 0x34);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    [Fact]
    public async Task Udp_Read_Response_Should_Convert_PerWord_BigEndian_To_LittleEndian()
    {
        var wire = new byte[] { 0x12, 0x34, 0x56, 0x78 };
        using var server = new FakeFinsUdpServer(BuildUdpSuccessResponse(wire));

        var protocol = new OmronFINSProtocol();
        (await protocol.ConnectUdpAsync("127.0.0.1", server.Port)).Should().BeTrue();
        try
        {
            var read = await protocol.ReadAsync(new DeviceAddress("DM", 100, 2));

            read.Should().NotBeNull();
            read!.Data.Should().Equal(0x34, 0x12, 0x78, 0x56);
        }
        finally
        {
            await protocol.DisconnectAsync();
        }
    }

    /// <summary>FINS/TCP の成功応答（TCP ヘッダ 16 + FINS 応答ヘッダ 12 + データ）を組み立てる。</summary>
    private static byte[] BuildTcpSuccessResponse(byte[]? wireData = null)
    {
        wireData ??= Array.Empty<byte>();
        var frame = new List<byte>
        {
            0x46, 0x49, 0x4E, 0x53, // "FINS"
            0x00, 0x00, 0x00, (byte)(20 + wireData.Length), // Length
            0x00, 0x00, 0x00, 0x02, // Command
            0x00, 0x00, 0x00, 0x00, // Error
            0xC0, 0x00, 0x02,       // ICF, RSV, GCT
            0x00, 0x00, 0x00,       // DNA, DA1, DA2
            0x01, 0x00, 0x00,       // SNA, SA1, SA2
            0x00,                   // SID
            0x00, 0x00              // MRC, SRC (正常終了)
        };
        frame.AddRange(wireData);
        return frame.ToArray();
    }

    /// <summary>FINS/UDP の成功応答（FINS 応答ヘッダ 12 + データ）を組み立てる。</summary>
    private static byte[] BuildUdpSuccessResponse(byte[]? wireData = null)
    {
        wireData ??= Array.Empty<byte>();
        var frame = new List<byte>
        {
            0xC0, 0x00, 0x02,       // ICF, RSV, GCT
            0x00, 0x00, 0x00,       // DNA, DA1, DA2
            0x01, 0x00, 0x00,       // SNA, SA1, SA2
            0x00,                   // SID
            0x00, 0x00              // MRC, SRC
        };
        frame.AddRange(wireData);
        return frame.ToArray();
    }

    /// <summary>
    /// FINS/TCP の接続ハンドシェイクを応答し、最初の 1 フレームを捕捉して固定応答を返す偽サーバ。
    /// </summary>
    private sealed class FakeFinsTcpServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cts = new();
        private readonly TaskCompletionSource<byte[]> _firstRequest = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public FakeFinsTcpServer(byte[]? response = null)
        {
            Response = response ?? Array.Empty<byte>();
            _listener.Start();
            _ = ServeAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public Task<byte[]> FirstRequest => _firstRequest.Task.WaitAsync(TimeSpan.FromSeconds(5));

        private byte[] Response { get; }

        private async Task ServeAsync()
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                using var stream = client.GetStream();

                var handshake = await ReadExactlyAsync(stream, 20, _cts.Token);
                if (handshake is null)
                {
                    _firstRequest.TrySetException(new IOException("接続ハンドシェイクを受信できませんでした"));
                    return;
                }

                await stream.WriteAsync(BuildConnectionResponse(handshake[16]), _cts.Token);

                var frame = await ReadFinsTcpFrameAsync(stream, _cts.Token);
                if (frame is null)
                {
                    _firstRequest.TrySetException(new IOException("FINS フレームを受信できませんでした"));
                    return;
                }

                _firstRequest.TrySetResult(frame);

                if (Response.Length > 0)
                {
                    await stream.WriteAsync(Response, _cts.Token);
                }

                // クライアントが応答を読み終えるまで接続を維持する
                await Task.Delay(TimeSpan.FromSeconds(5), _cts.Token);
            }
            catch (OperationCanceledException)
            {
                _firstRequest.TrySetException(new IOException("サーバが応答する前に破棄されました"));
            }
            catch (Exception ex)
            {
                _firstRequest.TrySetException(ex);
            }
        }

        private static byte[] BuildConnectionResponse(byte clientNode) =>
        [
            0x46, 0x49, 0x4E, 0x53, // "FINS"
            0x00, 0x00, 0x00, 0x10, // Length
            0x00, 0x00, 0x00, 0x01, // Command = 接続応答
            0x00, 0x00, 0x00, 0x00, // Error
            0x00, 0x00, 0x00, clientNode, // クライアントノード (4 バイト BE) (#156)
            0x00, 0x00, 0x00, 0x0A  // サーバノード (4 バイト BE) (#156)
        ];

        private static async Task<byte[]?> ReadFinsTcpFrameAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            var prefix = await ReadExactlyAsync(stream, 8, cancellationToken);
            if (prefix is null) return null;

            var length = (prefix[4] << 24) | (prefix[5] << 16) | (prefix[6] << 8) | prefix[7];
            if (length <= 0 || length > 65535) return null;

            var rest = await ReadExactlyAsync(stream, length, cancellationToken);
            if (rest is null) return null;

            var frame = new byte[8 + length];
            Array.Copy(prefix, 0, frame, 0, 8);
            Array.Copy(rest, 0, frame, 8, length);
            return frame;
        }

        private static async Task<byte[]?> ReadExactlyAsync(NetworkStream stream, int count, CancellationToken cancellationToken)
        {
            var buffer = new byte[count];
            var total = 0;
            while (total < count)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(total, count - total), cancellationToken);
                if (read <= 0) return null;
                total += read;
            }

            return buffer;
        }

        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
            _cts.Dispose();
        }
    }

    /// <summary>FINS/UDP の要求を 1 件捕捉して固定応答を返す偽サーバ。</summary>
    private sealed class FakeFinsUdpServer : IDisposable
    {
        private readonly UdpClient _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly TaskCompletionSource<byte[]> _firstRequest = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public FakeFinsUdpServer(byte[]? response = null)
        {
            Response = response ?? Array.Empty<byte>();
            _listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            Port = ((IPEndPoint)_listener.Client.LocalEndPoint!).Port;
            _ = ServeAsync();
        }

        public int Port { get; }

        public Task<byte[]> FirstRequest => _firstRequest.Task.WaitAsync(TimeSpan.FromSeconds(5));

        private byte[] Response { get; }

        private async Task ServeAsync()
        {
            try
            {
                var received = await _listener.ReceiveAsync(_cts.Token);
                _firstRequest.TrySetResult(received.Buffer);

                if (Response.Length > 0)
                {
                    await _listener.SendAsync(Response, received.RemoteEndPoint, _cts.Token);
                }
            }
            catch (Exception ex)
            {
                _firstRequest.TrySetException(ex);
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _listener.Dispose();
            _cts.Dispose();
        }
    }
}
