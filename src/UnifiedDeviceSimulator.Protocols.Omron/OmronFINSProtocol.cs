using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Core;

namespace UnifiedDeviceSimulator.Protocols.Omron;

/// <summary>
/// オムロンFINSプロトコルの実装
/// </summary>
/// <remarks>
/// FINS のワイヤは 16bit 語単位ビッグエンディアンだが、呼び出し側の <see cref="DeviceData"/> は
/// 既定リトルエンディアン（<see cref="ByteOrder.LittleEndian"/>）で扱うため、
/// 送信時に little→big、受信時に big→little へ「語内バイト交換」を行う。
/// これにより <c>BitConverter.GetBytes</c> で書いた値がそのまま読み戻せる (#85)。
/// Modbus TCP と同じ方針で、語の並び順は据え置く（32bit 値の語順は呼び出し側の責務）。
/// </remarks>
public class OmronFINSProtocol : DeviceProtocolBase
{
    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private UdpClient? _udpClient;
    private readonly object _lockObject = new();
    private byte _sourceNodeAddress = 0x01;
    private byte _destinationNodeAddress = 0x00;

    public override string ProtocolName => "OMRON FINS";
    public override int DefaultPort => 9600;

    public OmronFINSProtocol(ILogger? logger = null) : base(logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<OmronFINSProtocol>.Instance)
    {
    }

    private static readonly Regex DeviceAddressRegex = new(@"^([A-Za-z]+)(\d+)$", RegexOptions.Compiled);

    /// <summary>
    /// アドレス文字列（例: "DM100", "W0", "CIO100"）を <see cref="DeviceAddress"/> に変換します (#45)。
    /// </summary>
    /// <param name="addressString">デバイスタイプ + 番号（例: DM100）</param>
    /// <returns>解析されたアドレス</returns>
    /// <exception cref="ArgumentException">アドレス形式が不正な場合</exception>
    public override DeviceAddress ParseAddress(string addressString)
    {
        ArgumentNullException.ThrowIfNull(addressString);
        var match = DeviceAddressRegex.Match(addressString.Trim());
        if (!match.Success || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            throw new ArgumentException($"オムロンFINSアドレス形式が不正です: '{addressString}'（例: DM100, W0, CIO100）", nameof(addressString));
        }

        return new DeviceAddress(match.Groups[1].Value.ToUpperInvariant(), number, 1);
    }

    public override async Task<bool> ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _tcpClient = new TcpClient();
            // 接続にもタイムアウトを適用し、OS 依存の長時間ブロックを防ぐ (#23)
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            await _tcpClient.ConnectAsync(ipAddress, port, timeoutCts.Token);
            _stream = _tcpClient.GetStream();

            // FINS接続確立
            if (await EstablishFINSConnection())
            {
                _isConnected = true;
                return true;
            }

            await DisconnectAsync();
            return false;
        }
        catch
        {
            await DisconnectAsync();
            return false;
        }
    }

    public override async Task<bool> ConnectUdpAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _udpClient = new UdpClient();
            _udpClient.Connect(ipAddress, port);
            _isConnected = true;
            await Task.CompletedTask;
            return true;
        }
        catch
        {
            await DisconnectAsync();
            return false;
        }
    }

    public override async Task DisconnectAsync()
    {
        lock (_lockObject)
        {
            _stream?.Close();
            _stream?.Dispose();
            _tcpClient?.Close();
            _tcpClient?.Dispose();
            _udpClient?.Close();
            _udpClient?.Dispose();
            _stream = null;
            _tcpClient = null;
            _udpClient = null;
            _isConnected = false;
        }
        await Task.CompletedTask;
    }

    public override async Task<DeviceData?> ReadAsync(DeviceAddress address, CancellationToken cancellationToken = default)
    {
        var result = await ReadWithResultAsync(address, cancellationToken);
        return result.Success ? new DeviceData(address, result.Data!) : null;
    }

    public override async Task<DeviceReadResult> ReadWithResultAsync(DeviceAddress address, CancellationToken cancellationToken = default)
    {
        if (!_isConnected)
            return DeviceReadResult.CommunicationFailure("接続されていません");

        try
        {
            var request = _udpClient == null ? CreateReadRequest(address) : CreateUdpReadRequest(address);

            byte[] response;
            int bytesRead;

            // 要求タイムアウトとユーザーの CancellationToken を統合し、応答が無い場合の無限ブロックを防ぐ (#23)
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var token = timeoutCts.Token;

            if (_stream != null)
            {
                await _stream.WriteAsync(request, token);
                var frame = await ReadFinsTcpFrameAsync(_stream, token);
                if (frame == null) return DeviceReadResult.CommunicationFailure("応答を受信できませんでした");
                response = frame;
                bytesRead = frame.Length;
            }
            else if (_udpClient != null)
            {
                await _udpClient.SendAsync(request, token);
                // ReceiveAsync() はオーバーロード選択によりトークンを無視するため、明示的にトークンを渡す (#23)
                var udpResult = await _udpClient.ReceiveAsync(token);
                response = udpResult.Buffer;
                bytesRead = response.Length;
            }
            else
            {
                return DeviceReadResult.CommunicationFailure("通信チャネルが初期化されていません");
            }

            var isUdp = _udpClient != null;
            // PLC から返されたエラーコード（MRC/SRC）を取得 (#22)
            var errorCode = GetFinsErrorCode(response, bytesRead, isUdp);
            if (errorCode == 0)
            {
                var data = isUdp
                    ? ExtractDataFromUdpResponse(response, bytesRead, address.Size * 2)
                    : ExtractDataFromResponse(response, bytesRead, address.Size * 2);
                return DeviceReadResult.Ok(data);
            }

            if (errorCode != 0xFFFF)
            {
                _logger.LogWarning("デバイス読み取りで PLC エラーが返されました: {DeviceType}{Address} - 0x{ErrorCode:X4} ({Message})", address.DeviceType, address.Address, errorCode, DeviceErrorCode.GetMessage(errorCode));
                return DeviceReadResult.Error(errorCode);
            }

            _logger.LogWarning("デバイス読み取りに失敗しました: 無効なレスポンスを受信しました - {DeviceType}{Address} (生データ {BytesRead} バイト: {RawData})", address.DeviceType, address.Address, bytesRead, BitConverter.ToString(response, 0, Math.Min(bytesRead, response.Length)));
            return DeviceReadResult.CommunicationFailure("無効なレスポンスを受信しました");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // タイムアウト（ユーザーキャンセルではなく RequestTimeout による打ち切り）
            _logger.LogWarning("デバイス読み取りがタイムアウトしました ({Timeout}): {DeviceType}{Address}", RequestTimeout, address.DeviceType, address.Address);
            return DeviceReadResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            // ユーザーによるキャンセル
            // キャンセルは異常ではない (#99)。Error でも Information でもない。
            _logger.LogDebug("デバイス読み取りがキャンセルされました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return DeviceReadResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            return DeviceReadResult.CommunicationFailure($"読み取り中にエラーが発生しました: {ex.Message}");
        }
    }

    public override async Task<bool> WriteAsync(DeviceAddress address, byte[] data, CancellationToken cancellationToken = default)
    {
        var result = await WriteWithResultAsync(address, data, cancellationToken);
        return result.Success;
    }

    public override async Task<DeviceWriteResult> WriteWithResultAsync(DeviceAddress address, byte[] data, CancellationToken cancellationToken = default)
    {
        if (!_isConnected)
            return DeviceWriteResult.CommunicationFailure("接続されていません");

        try
        {
            var request = _udpClient == null ? CreateWriteRequest(address, data) : CreateUdpWriteRequest(address, data);

            // 要求タイムアウトとユーザーの CancellationToken を統合し、応答が無い場合の無限ブロックを防ぐ (#23)
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var token = timeoutCts.Token;

            if (_stream != null)
            {
                await _stream.WriteAsync(request, token);
                var frame = await ReadFinsTcpFrameAsync(_stream, token);
                if (frame == null) return DeviceWriteResult.CommunicationFailure("応答を受信できませんでした");
                var tcpErrorCode = GetFinsErrorCode(frame, frame.Length, isUdp: false);
                if (tcpErrorCode == 0) return DeviceWriteResult.Ok();
                if (tcpErrorCode != 0xFFFF)
                {
                    _logger.LogWarning("デバイス書き込みで PLC エラーが返されました: {DeviceType}{Address} - 0x{ErrorCode:X4} ({Message})", address.DeviceType, address.Address, tcpErrorCode, DeviceErrorCode.GetMessage(tcpErrorCode));
                    return DeviceWriteResult.Error(tcpErrorCode);
                }
                return DeviceWriteResult.CommunicationFailure("無効なレスポンスを受信しました");
            }
            else if (_udpClient != null)
            {
                await _udpClient.SendAsync(request, token);
                // ReceiveAsync() はオーバーロード選択によりトークンを無視するため、明示的にトークンを渡す (#23)
                var udpResult = await _udpClient.ReceiveAsync(token);
                var response = udpResult.Buffer;
                var errorCode = GetFinsErrorCode(response, response.Length, isUdp: true);
                if (errorCode == 0) return DeviceWriteResult.Ok();
                if (errorCode != 0xFFFF)
                {
                    _logger.LogWarning("デバイス書き込みで PLC エラーが返されました: {DeviceType}{Address} - 0x{ErrorCode:X4} ({Message})", address.DeviceType, address.Address, errorCode, DeviceErrorCode.GetMessage(errorCode));
                    return DeviceWriteResult.Error(errorCode);
                }
                _logger.LogWarning("デバイス書き込みに失敗しました: 無効なレスポンスを受信しました - {DeviceType}{Address} (生データ {BytesRead} バイト: {RawData})", address.DeviceType, address.Address, response.Length, BitConverter.ToString(response, 0, Math.Min(response.Length, response.Length)));
                return DeviceWriteResult.CommunicationFailure("無効なレスポンスを受信しました");
            }
            else
            {
                return DeviceWriteResult.CommunicationFailure("通信チャネルが初期化されていません");
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // タイムアウト（ユーザーキャンセルではなく RequestTimeout による打ち切り）
            _logger.LogWarning("デバイス書き込みがタイムアウトしました ({Timeout}): {DeviceType}{Address}", RequestTimeout, address.DeviceType, address.Address);
            return DeviceWriteResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            // ユーザーによるキャンセル
            // キャンセルは異常ではない (#99)。Error でも Information でもない。
            _logger.LogDebug("デバイス書き込みがキャンセルされました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return DeviceWriteResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            return DeviceWriteResult.CommunicationFailure($"書き込み中にエラーが発生しました: {ex.Message}");
        }
    }

    private async Task<bool> EstablishFINSConnection()
    {
        if (_stream == null) return false;

        try
        {
            // FINS/TCP 接続要求フレーム (Command = 0x00000001)
            // FINS(4) + Length(4) + Command(4) + Error(4) + ClientNode(1) + Reserved(3)
            var connectionFrame = new byte[]
            {
                0x46, 0x49, 0x4E, 0x53, // "FINS"
                0x00, 0x00, 0x00, 0x0C, // Length = Command(4)+Error(4)+Data(4)
                0x00, 0x00, 0x00, 0x01, // Command = 0x00000001 (TCP connection)
                0x00, 0x00, 0x00, 0x00, // Error code
                _sourceNodeAddress, 0x00, 0x00, 0x00 // Client node address + reserved
            };

            // 接続確立の送受信にもタイムアウトを適用し、応答が無い場合の無限ブロックを防ぐ (#23)
            using var timeoutCts = CreateTimeoutTokenSource(CancellationToken.None);
            await _stream.WriteAsync(connectionFrame, timeoutCts.Token);

            // 応答はヘッダの Length フィールドから総長を計算して完全に読み取る (24 バイト)
            var response = await ReadFinsTcpFrameAsync(_stream, timeoutCts.Token);

            // 応答: FINS(4)+Length(4)+Command(4)+Error(4)+ClientNode(1)+ServerNode(1)+Reserved(2)+MaxFrame(4)
            if (response != null && response.Length >= 24 &&
                response[12] == 0x00 && response[13] == 0x00 &&
                response[14] == 0x00 && response[15] == 0x00) // Error code = success
            {
                _destinationNodeAddress = response[17]; // サーバーノードアドレス (byte 17)
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// FINS/TCP フレームを Length フィールドに基づいて完全に読み取る。
    /// TCP の分割受信に備え、必要なバイト数だけループ読み取りする。
    /// </summary>
    private static async Task<byte[]?> ReadFinsTcpFrameAsync(NetworkStream stream, CancellationToken cancellationToken = default)
    {
        // プレフィックス: FINS(4) + Length(4)
        var prefix = await ReadExactlyAsync(stream, 8, cancellationToken);
        if (prefix == null || prefix.Length < 8) return null;

        // "FINS" マジック確認
        if (prefix[0] != 0x46 || prefix[1] != 0x49 || prefix[2] != 0x4E || prefix[3] != 0x53)
            return null;

        var length = (prefix[4] << 24) | (prefix[5] << 16) | (prefix[6] << 8) | prefix[7];
        if (length <= 0 || length > 65535) return null;

        var rest = await ReadExactlyAsync(stream, length, cancellationToken);
        if (rest == null || rest.Length < length) return null;

        var frame = new byte[8 + length];
        Array.Copy(prefix, 0, frame, 0, 8);
        Array.Copy(rest, 0, frame, 8, length);
        return frame;
    }

    /// <summary>
    /// NetworkStream から指定バイト数を完全に読み取る（分割受信対応）。
    /// 接続クローズで不足した場合は null を返す。
    /// </summary>
    private static async Task<byte[]?> ReadExactlyAsync(NetworkStream stream, int count, CancellationToken cancellationToken = default)
    {
        var buffer = new byte[count];
        var total = 0;
        while (total < count)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(total, count - total), cancellationToken);
            if (n <= 0) break; // 接続クローズ
            total += n;
        }
        return total == count ? buffer : null;
    }

    private byte[] CreateReadRequest(DeviceAddress address)
    {
        var memoryArea = GetMemoryAreaCode(address.DeviceType);
        // FINS のアドレス部も語単位ビッグエンディアン (#85)
        var addressBytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(addressBytes, (ushort)address.Address);

        var finsHeader = new byte[]
        {
            0x46, 0x49, 0x4E, 0x53, // "FINS"
            0x00, 0x00, 0x00, 0x1A, // Length
            0x00, 0x00, 0x00, 0x02, // Command
            0x00, 0x00, 0x00, 0x00  // Error code
        };

        var finsCommand = new byte[]
        {
            0x80, // ICF
            0x00, // RSV
            0x02, // GCT
            _destinationNodeAddress, // DNA
            0x00, // DA1
            0x00, // DA2
            _sourceNodeAddress, // SNA
            0x00, // SA1
            0x00, // SA2
            0x00, // SID
            0x01, 0x01, // Memory area read command
            memoryArea.Code, // Memory area code
            addressBytes[0], addressBytes[1], // Starting address
            0x00, // Bit position
            0x00, (byte)address.Size // Number of items to read
        };

        var frame = new byte[finsHeader.Length + finsCommand.Length];
        Array.Copy(finsHeader, 0, frame, 0, finsHeader.Length);
        Array.Copy(finsCommand, 0, frame, finsHeader.Length, finsCommand.Length);

        return frame;
    }

    private byte[] CreateWriteRequest(DeviceAddress address, byte[] data)
    {
        var memoryArea = GetMemoryAreaCode(address.DeviceType);
        // FINS のアドレス部も語単位ビッグエンディアン (#85)
        var addressBytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(addressBytes, (ushort)address.Address);

        var finsHeader = new byte[]
        {
            0x46, 0x49, 0x4E, 0x53, // "FINS"
            0x00, 0x00, 0x00, (byte)(0x1A + data.Length), // Length
            0x00, 0x00, 0x00, 0x02, // Command
            0x00, 0x00, 0x00, 0x00  // Error code
        };

        var finsCommand = new byte[]
        {
            0x80, // ICF
            0x00, // RSV
            0x02, // GCT
            _destinationNodeAddress, // DNA
            0x00, // DA1
            0x00, // DA2
            _sourceNodeAddress, // SNA
            0x00, // SA1
            0x00, // SA2
            0x00, // SID
            0x01, 0x02, // Memory area write command
            memoryArea.Code, // Memory area code
            addressBytes[0], addressBytes[1], // Starting address
            0x00, // Bit position
            0x00, (byte)address.Size // Number of items to write
        };

        // 呼び出し側 little-endian の語列を、ワイヤ用の big-endian 語列へ変換する (#85)
        var wireData = SwapWords(data);

        var frame = new byte[finsHeader.Length + finsCommand.Length + wireData.Length];
        Array.Copy(finsHeader, 0, frame, 0, finsHeader.Length);
        Array.Copy(finsCommand, 0, frame, finsHeader.Length, finsCommand.Length);
        Array.Copy(wireData, 0, frame, finsHeader.Length + finsCommand.Length, wireData.Length);

        return frame;
    }

    /// <summary>
    /// FINS 応答から PLC が返したエラーコード（MRC/SRC を結合）を取得します（0 は正常）(#22)。
    /// フレームが短すぎる場合は不明エラーとして 0xFFFF を返します。
    /// </summary>
    /// <param name="response">応答データ</param>
    /// <param name="length">応答の有効長</param>
    /// <param name="isUdp">UDP 応答（TCP ヘッダなし）の場合は true</param>
    private static ushort GetFinsErrorCode(byte[] response, int length, bool isUdp)
    {
        if (isUdp)
        {
            // UDP FINS 応答: ICF(0)..SID(9), MRC(10), SRC(11)
            if (length < 12) return 0xFFFF;
            return (ushort)((response[10] << 8) | response[11]);
        }

        // FINS/TCP 応答: TCPヘッダ(16) + FINS応答ヘッダ → MRC(26), SRC(27)
        if (length < 28) return 0xFFFF;
        return (ushort)((response[26] << 8) | response[27]);
    }

    private byte[] ExtractDataFromResponse(byte[] response, int length, int dataSize)
    {
        // データ部分は28バイト目から開始 (TCPヘッダ16 + FINS応答ヘッダ12)
        const int dataOffset = 28;
        var data = new byte[dataSize];
        Array.Copy(response, dataOffset, data, 0, Math.Min(dataSize, length - dataOffset));
        // ワイヤ上の big-endian 語列を、呼び出し側既定の little-endian 語列へ戻す (#85)
        ByteOrderConverter.Apply(data, ByteOrder.LittleEndianWordSwap);
        return data;
    }

    // UDP FINS: データは12バイト目以降
    private byte[] ExtractDataFromUdpResponse(byte[] response, int length, int dataSize)
    {
        var data = new byte[dataSize];
        Array.Copy(response, 12, data, 0, Math.Min(dataSize, length - 12));
        ByteOrderConverter.Apply(data, ByteOrder.LittleEndianWordSwap);
        return data;
    }

    private (byte Code, string Name) GetMemoryAreaCode(string deviceType)
    {
        return OmronDeviceCatalog.TryGet(deviceType, out var area)
            ? (area.Code, area.Name)
            : ((byte)0x82, "不明");
    }

    // --- UDP 専用フレーム組み立て ---
    private byte[] CreateUdpReadRequest(DeviceAddress address)
    {
        var memoryArea = GetMemoryAreaCode(address.DeviceType);
        // FINS のアドレス部も語単位ビッグエンディアン (#85)
        var addressBytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(addressBytes, (ushort)address.Address);

        // UDP FINSフレーム（TCPヘッダなし）
        var frame = new List<byte>
        {
            0x80, // ICF
            0x00, // RSV
            0x02, // GCT
            0x00, // DNA (未使用: ブロードキャスト/直接指定しない)
            0x00, // DA1
            0x00, // DA2
            _sourceNodeAddress, // SNA
            0x00, // SA1
            0x00, // SA2
            0x00, // SID
            0x01, 0x01, // メモリアクセス 読み出し
            memoryArea.Code,
            addressBytes[0], addressBytes[1],
            0x00, // ビット位置
            0x00, (byte)address.Size
        };

        return frame.ToArray();
    }

    private byte[] CreateUdpWriteRequest(DeviceAddress address, byte[] data)
    {
        var memoryArea = GetMemoryAreaCode(address.DeviceType);
        // FINS のアドレス部も語単位ビッグエンディアン (#85)
        var addressBytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(addressBytes, (ushort)address.Address);

        var frame = new List<byte>
        {
            0x80, // ICF
            0x00, // RSV
            0x02, // GCT
            0x00, // DNA
            0x00, // DA1
            0x00, // DA2
            _sourceNodeAddress, // SNA
            0x00, // SA1
            0x00, // SA2
            0x00, // SID
            0x01, 0x02, // メモリアクセス 書き込み
            memoryArea.Code,
            addressBytes[0], addressBytes[1],
            0x00, // ビット位置
            0x00, (byte)address.Size
        };

        frame.AddRange(SwapWords(data));
        return frame.ToArray();
    }

    /// <summary>
    /// 16bit 語内のバイト順を little-endian ⇄ big-endian に交換する（自己逆写像）(#85)。
    /// 語の並び順は変えないため、32bit 値の語順は呼び出し側の <see cref="ByteOrder"/> 設定に委ねる。
    /// </summary>
    private static byte[] SwapWords(byte[] bytes)
        => ByteOrderConverter.ApplyToNewArray(bytes, ByteOrder.LittleEndianWordSwap);
}
