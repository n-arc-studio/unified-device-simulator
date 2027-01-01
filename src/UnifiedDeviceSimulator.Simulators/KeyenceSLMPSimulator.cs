using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Keyence;

namespace UnifiedDeviceSimulator.Simulators;

/// <summary>
/// Keyence KV シリーズ（本家 SLMP / MC プロトコル拡張）シミュレータ (#48、#157 で刷新)。
/// <see cref="KeyenceSLMPProtocol"/> および本家 SLMP クライアント (plc-comm-slmp 等) が生成する
/// バイナリ通常フレーム（3E1: <c>50 00</c>/<c>D0 00</c>、4E1: <c>54 00</c>/<c>D4 00</c>）を処理し、
/// 要求と同じフレーム形で応答する。
/// 旧 MC 互換モード（サブヘッダ ASCII <c>"5000"</c> / 応答 <c>"D000"</c>）は廃止 (#157)。
/// </summary>
public class KeyenceSLMPSimulator : DeviceSimulatorBase
{
    private readonly KeyenceSLMPProtocol _protocol;

    // SLMP 3E1 固定部: sub(2) net(1) sta(1) io(2) multi(1) len(2) = 9、len@7
    private const int Header3E = 9;
    private const int DataLengthOffset3E = 7;

    // SLMP 4E1 固定部: sub(2) serial(2) reserved(2) net(1) sta(1) io(2) multi(1) len(2) = 13、len@11
    private const int Header4E = 13;
    private const int DataLengthOffset4E = 11;

    private const ushort SubHeaderRequest3E = 0x0050;   // 50 00
    private const ushort SubHeaderResponse3E = 0x00D0;  // D0 00
    private const ushort SubHeaderRequest4E = 0x0054;   // 54 00
    private const ushort SubHeaderResponse4E = 0x00D4;  // D4 00

    private const ushort CommandRead = 0x0401;
    private const ushort CommandWrite = 0x1401;
    private const ushort SubCommandBit = 0x0001;

    // SLMP エンドコード (#22 と同じ体系で ErrorCode として返す)
    private const ushort ErrFrameAbnormal = 0xC050;
    private const ushort ErrNoDevice = 0xC058;
    private const ushort ErrDataLength = 0xC059;
    private const ushort ErrCommand = 0xC05C;
    private const ushort ErrOther = 0xC070;

    public override IDeviceProtocol Protocol => _protocol;

    public KeyenceSLMPSimulator(ILogger? logger = null)
        : base(logger)
    {
        _protocol = new KeyenceSLMPProtocol(logger);
    }

    protected override async Task HandleUdpPacketAsync(byte[] data, System.Net.IPEndPoint remoteEndPoint, CancellationToken cancellationToken)
    {
        try
        {
            var response = ProcessSlmpRequest(data, data.Length);
            if (response.Length > 0 && _udpListener != null)
            {
                await _udpListener.SendAsync(response, remoteEndPoint);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP UDPパケット処理中にエラー: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    protected override async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var stream = client.GetStream();
        var remoteEndPoint = client.Client.RemoteEndPoint;

        try
        {
            while (!cancellationToken.IsCancellationRequested && client.Connected)
            {
                // TCP はストリームであり要求が分割・結合されるため、サブヘッダでフレーム形を決め、
                // 要求データ長から 1 フレーム分揃えて読む (#157)
                var frame = await ReadSlmpTcpFrameAsync(stream, cancellationToken);
                if (frame == null)
                {
                    _logger.LogDebug("Keyence SLMP TCPクライアントから切断を検知: {RemoteEndPoint}", remoteEndPoint);
                    break;
                }

                var response = ProcessSlmpRequest(frame, frame.Length);
                if (response.Length > 0)
                {
                    await stream.WriteAsync(response, cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP TCPクライアント処理中にエラー: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    private byte[] ProcessSlmpRequest(byte[] request, int length)
    {
        try
        {
            if (length < Header3E)
            {
                _logger.LogWarning("Keyence SLMP要求データ長が不足: 期待 {Header} bytes以上, 実際 {Length} bytes", Header3E, length);
                return BuildErrorResponse(ErrDataLength, fourE: false, request, requestFixedSize: 0);
            }

            var subHeader = BitConverter.ToUInt16(request, 0);
            bool fourE;
            int fixedSize;
            switch (subHeader)
            {
                case SubHeaderRequest3E:
                    fourE = false;
                    fixedSize = Header3E;
                    break;
                case SubHeaderRequest4E:
                    fourE = true;
                    fixedSize = Header4E;
                    break;
                default:
                    // 旧 MC 互換モード (ASCII "5000") 等の未知サブヘッダはフレーム異常で拒否 (#157)
                    _logger.LogWarning("Keyence SLMP要求フレーム異常: サブヘッダ 0x{SubHeader:X4} (期待: 0x0050 / 0x0054)", subHeader);
                    return BuildErrorResponse(ErrFrameAbnormal, fourE: false, request, requestFixedSize: 0);
            }

            if (length < fixedSize)
            {
                _logger.LogWarning("Keyence SLMP要求データ長が不足: 期待 {Header} bytes以上, 実際 {Length} bytes", fixedSize, length);
                return BuildErrorResponse(ErrDataLength, fourE, request, fixedSize);
            }

            var dataLengthOffset = fourE ? DataLengthOffset4E : DataLengthOffset3E;
            var dataLength = BitConverter.ToUInt16(request, dataLengthOffset);
            // 要求データ長 = timer(2)+command(2)+subcommand(2)+ペイロード
            if (length < fixedSize + dataLength || dataLength < 6)
            {
                _logger.LogWarning("Keyence SLMP要求データ長不一致: 宣言 {DataLength}, 実際 {Length}", dataLength, length);
                return BuildErrorResponse(ErrDataLength, fourE, request, fixedSize);
            }

            var command = BitConverter.ToUInt16(request, fixedSize + 2);
            var subCommand = BitConverter.ToUInt16(request, fixedSize + 4);
            var payloadOffset = fixedSize + 6;

            return command switch
            {
                CommandRead => ProcessReadRequest(request, length, payloadOffset, subCommand, fourE),
                CommandWrite => ProcessWriteRequest(request, length, payloadOffset, subCommand, fourE),
                _ => BuildErrorResponse(ErrCommand, fourE, request, fixedSize),
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP要求処理中にエラー");
            return BuildErrorResponse(ErrOther, fourE: false, request, requestFixedSize: 0);
        }
    }

    private byte[] ProcessReadRequest(byte[] request, int length, int payloadOffset, ushort subCommand, bool fourE)
    {
        try
        {
            if (payloadOffset + 6 > length)
            {
                return BuildErrorResponse(ErrDataLength, fourE, request, fourE ? Header4E : Header3E);
            }

            var deviceAddress = BitConverter.ToInt32(request, payloadOffset) & 0xFFFFFF; // 3バイト
            var deviceCode = request[payloadOffset + 3];
            var pointCount = BitConverter.ToUInt16(request, payloadOffset + 4);

            var deviceType = GetDeviceTypeFromCode(deviceCode);
            if (deviceType == null)
            {
                _logger.LogWarning("未サポートデバイスコード: 0x{DeviceCode:X2}", deviceCode);
                return BuildErrorResponse(ErrNoDevice, fourE, request, fourE ? Header4E : Header3E);
            }

            var responseData = new List<byte>();
            if (subCommand == SubCommandBit)
            {
                // ビット単位アクセス (#157): デバイス番号はビット番号、点数はビット数。
                // 応答は SLMP の nibble 形式 — 1 バイトに 2 点 (先頭点=上位ニブル、
                // 第2点=下位ニブル、値 0/1)。plc-comm-slmp unpack_bit_values 実測準拠。
                var byteCount = (pointCount + 1) / 2;
                var bits = new byte[byteCount];
                for (int i = 0; i < pointCount; i++)
                {
                    var bitData = GetDeviceValue(new DeviceAddress(deviceType, deviceAddress + i, 1));
                    if (bitData != null && bitData.Length > 0 && bitData[0] != 0)
                    {
                        bits[i / 2] |= (byte)((i % 2 == 0) ? 0x10 : 0x01);
                    }
                }

                responseData.AddRange(bits);
            }
            else
            {
                // ワード単位アクセス: 点数は語数 (#177: 応答長が ushort に収まる点数まで、
                // 超える要求は丸めずデータ長異常で拒否する)
                if (pointCount > MaxUshortWordCount)
                {
                    _logger.LogWarning("Keyence SLMP読み出し点数超過: 宣言 {PointCount} 語 (上限 {Max})", pointCount, MaxUshortWordCount);
                    return BuildErrorResponse(ErrDataLength, fourE, request, fourE ? Header4E : Header3E);
                }

                for (int i = 0; i < pointCount; i++)
                {
                    var address = new DeviceAddress(deviceType, deviceAddress + i, 1);
                    // 保存値の長さを 2 バイトへ正規化してから連結する (#177)
                    responseData.AddRange(NormalizeToWord(GetDeviceValue(address)));
                }
            }

            return BuildSuccessResponse(responseData.ToArray(), fourE, request, fourE ? Header4E : Header3E);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP読み取り要求処理中にエラー");
            return BuildErrorResponse(ErrOther, fourE, request, fourE ? Header4E : Header3E);
        }
    }

    private byte[] ProcessWriteRequest(byte[] request, int length, int payloadOffset, ushort subCommand, bool fourE)
    {
        try
        {
            if (payloadOffset + 6 > length)
            {
                return BuildErrorResponse(ErrDataLength, fourE, request, fourE ? Header4E : Header3E);
            }

            var deviceAddress = BitConverter.ToInt32(request, payloadOffset) & 0xFFFFFF;
            var deviceCode = request[payloadOffset + 3];
            var pointCount = BitConverter.ToUInt16(request, payloadOffset + 4);
            var dataOffset = payloadOffset + 6;

            var deviceType = GetDeviceTypeFromCode(deviceCode);
            if (deviceType == null)
            {
                _logger.LogWarning("未サポートデバイスコード: 0x{DeviceCode:X2}", deviceCode);
                return BuildErrorResponse(ErrNoDevice, fourE, request, fourE ? Header4E : Header3E);
            }

            if (subCommand == SubCommandBit)
            {
                // ビット単位アクセス (#157): SLMP nibble 形式 (1 バイト 2 点、先頭=上位ニブル) の
                // 指定ビットのみ書き込む（他ビット不変）。
                var byteCount = (pointCount + 1) / 2;
                if (dataOffset + byteCount > length)
                {
                    return BuildErrorResponse(ErrDataLength, fourE, request, fourE ? Header4E : Header3E);
                }

                for (int i = 0; i < pointCount; i++)
                {
                    var nibble = (i % 2 == 0) ? (request[dataOffset + i / 2] >> 4) & 0x0F : request[dataOffset + i / 2] & 0x0F;
                    SetDeviceValue(new DeviceAddress(deviceType, deviceAddress + i, 1), nibble != 0 ? new byte[] { 0x01, 0x00 } : new byte[] { 0x00, 0x00 });
                }
            }
            else
            {
                // ワード単位アクセス: 点数は語数 (#173: 宣言点数分のデータがフレームに
                // 揃っていない場合は一切書き込まずデータ長異常を返す)
                if (dataOffset + pointCount * 2 > length)
                {
                    _logger.LogWarning("Keyence SLMP書き込みデータ語数不足: 宣言 {PointCount} 語, データ {Available} 語", pointCount, Math.Max(0, (length - dataOffset) / 2));
                    return BuildErrorResponse(ErrDataLength, fourE, request, fourE ? Header4E : Header3E);
                }

                for (int i = 0; i < pointCount; i++)
                {
                    var address = new DeviceAddress(deviceType, deviceAddress + i, 1);
                    var data = new byte[] { request[dataOffset], request[dataOffset + 1] };
                    SetDeviceValue(address, data);
                    dataOffset += 2;
                }
            }

            return BuildSuccessResponse(Array.Empty<byte>(), fourE, request, fourE ? Header4E : Header3E);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP書き込み要求処理中にエラー");
            return BuildErrorResponse(ErrOther, fourE, request, fourE ? Header4E : Header3E);
        }
    }

    private static string? GetDeviceTypeFromCode(byte deviceCode)
    {
        foreach (var device in KeyenceSLMPProtocol.SupportedDevices)
        {
            if (device.Value.Code == deviceCode)
            {
                return device.Key;
            }
        }

        return null;
    }

    /// <summary>
    /// 応答ヘッダの経路部（net/sta/io/multi）を要求からエコーし、要求と同じフレーム形で
    /// 正常応答を生成する (#157)。
    /// </summary>
    private static byte[] BuildSuccessResponse(byte[] data, bool fourE, byte[] request, int requestFixedSize)
    {
        // 応答データ = エンドコード(2, 正常=0x0000) + データ (#157)
        var payload = new byte[2 + data.Length];
        Array.Copy(data, 0, payload, 2, data.Length);
        return BuildResponse(SubHeaderResponse3E, SubHeaderResponse4E, payload.Length, payload, fourE, request, requestFixedSize);
    }

    private static byte[] BuildErrorResponse(ushort errorCode, bool fourE, byte[] request, int requestFixedSize)
        => BuildResponse(SubHeaderResponse3E, SubHeaderResponse4E, 2, errorCode.ToLittleEndianBytes(), fourE, request, requestFixedSize);

    private static byte[] BuildResponse(
        ushort responseSubHeader3E, ushort responseSubHeader4E, int responseDataLength, byte[] payload,
        bool fourE, byte[] request, int requestFixedSize)
    {
        var response = new List<byte>();
        if (fourE)
        {
            // 4E1 応答: D4 00 + serial エコー + 予約(0000) + 経路エコー + 長 + データ
            response.AddRange(BitConverter.GetBytes(responseSubHeader4E));
            response.AddRange(request.Skip(2).Take(2));                    // serial エコー
            response.AddRange(new byte[] { 0x00, 0x00 });                  // 予約
            response.AddRange(request.Skip(6).Take(5));                    // net/sta/io(2)/multi エコー
            response.AddRange(BitConverter.GetBytes((ushort)responseDataLength));
        }
        else
        {
            // 3E1 応答: D0 00 + 経路エコー + 長 + データ
            response.AddRange(BitConverter.GetBytes(responseSubHeader3E));
            if (request.Length >= Header3E)
            {
                response.AddRange(request.Skip(2).Take(5));                // net/sta/io(2)/multi エコー
            }
            else
            {
                response.AddRange(new byte[] { 0x00, 0xFF, 0xFF, 0x03, 0x00 });
            }

            response.AddRange(BitConverter.GetBytes((ushort)responseDataLength));
        }

        response.AddRange(payload);
        return response.ToArray();
    }

    /// <summary>
    /// SLMP 要求フレームをサブヘッダでフレーム形（3E1/4E1）を判定し、要求データ長から 1 フレーム分揃えて読む (#157)。
    /// </summary>
    private static async Task<byte[]?> ReadSlmpTcpFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = await ReadExactlyAsync(stream, Header3E, cancellationToken);
        if (header == null)
        {
            return null;
        }

        var fixedSize = Header3E;
        var dataLengthOffset = DataLengthOffset3E;
        if (BitConverter.ToUInt16(header, 0) == SubHeaderRequest4E)
        {
            // 4E1 は固定部が 13 バイト。残り 4 バイト (serial 後半+予約+経路+長) を先に揃える。
            var extra = await ReadExactlyAsync(stream, Header4E - Header3E, cancellationToken);
            if (extra == null)
            {
                return null;
            }

            var full = new byte[Header4E];
            Array.Copy(header, 0, full, 0, Header3E);
            Array.Copy(extra, 0, full, Header3E, Header4E - Header3E);
            header = full;
            fixedSize = Header4E;
            dataLengthOffset = DataLengthOffset4E;
        }

        var dataLength = BitConverter.ToUInt16(header, dataLengthOffset);
        var body = await ReadExactlyAsync(stream, dataLength, cancellationToken);
        if (body == null)
        {
            return null;
        }

        var frame = new byte[fixedSize + dataLength];
        Array.Copy(header, 0, frame, 0, fixedSize);
        Array.Copy(body, 0, frame, fixedSize, dataLength);
        return frame;
    }

    private static async Task<byte[]?> ReadExactlyAsync(Stream stream, int count, CancellationToken cancellationToken)
    {
        if (count == 0)
        {
            return Array.Empty<byte>();
        }

        var buffer = new byte[count];
        var offset = 0;
        while (offset < count)
        {
            var bytesRead = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), cancellationToken);
            if (bytesRead <= 0)
            {
                return null;
            }

            offset += bytesRead;
        }

        return buffer;
    }
}

file static class KeyenceByteArrayExtensions
{
    public static byte[] ToLittleEndianBytes(this ushort value)
        => new[] { (byte)(value & 0xFF), (byte)(value >> 8) };
}
