using System.Globalization;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Core;

namespace UnifiedDeviceSimulator.Protocols.Keyence;

/// <summary>
/// Keyence KV シリーズ クライアント (#48、#157 で本家 SLMP へ刷新)。
/// KV の一次インターフェースである SLMP（MC プロトコル拡張）のバイナリ通常フレーム
/// （3E1: サブヘッダ <c>50 00</c> / 応答 <c>D0 00</c>、4E1: <c>54 00</c> / <c>D4 00</c>）を
/// 用いる。クライアントは 3E1 を正典として送受する。
/// </summary>
/// <remarks>
/// 対応デバイス: 内部リレー <c>R</c>（ビット）, 物理 I/O <c>X</c>/<c>Y</c>（ビット）,
/// データメモリ <c>DM</c>（ワード）, タイマ現在値 <c>TM</c>（ワード）, カウンタ現在値 <c>CM</c>（ワード）。
/// <c>TM#1</c> のように <c>#</c> を含む表記も <see cref="ParseAddress"/> で受け付ける。
/// PLC が返すエラーコード (end code) は #22 と同じ <see cref="DeviceReadResult"/> / <see cref="DeviceWriteResult"/> の
/// ErrorCode として呼び出し側に返す。
/// #155 の MC 実装が話す Ethernet 3E (サブヘッダ <c>D0 00</c>、タイマ無し) とはフレームが
/// 異なるため独立実装。ビットアクセスは SLMP のビット単位意味論
/// （デバイス番号 = ビット番号、点数 = ビット数、wire 上は nibble 形式 = 1 バイト 2 点・
/// 先頭点=上位ニブル、公開 API は LSB 先頭 packed bit）を用いる。
/// </remarks>
public class KeyenceSLMPProtocol : DeviceProtocolBase
{
    /// <summary>Keyence KV 組込み Ethernet（SLMP）の既定ポート番号</summary>
    public const int KeyenceDefaultPort = 4999;

    // SLMP 3E1 バイナリフレーム（本家 SLMP / MC プロトコル拡張）の固定長。
    // 3E1: sub(2) net(1) sta(1) io(2) multi(1) len(2) = 9、timer/len のオフセットは 7/9。
    private const int Request3EHeaderSize = 9;
    private const int DataLengthOffset3E = 7;
    private const ushort SubHeaderRequest3E = 0x0050;   // 50 00
    private const ushort SubHeaderResponse3E = 0x00D0;  // D0 00

    // 監視タイマ（250ms 単位。plc-comm-slmp 既定 16 と同じ 4 秒）
    private const ushort MonitoringTimer = 16;

    private const ushort CommandRead = 0x0401;
    private const ushort CommandWrite = 0x1401;
    private const ushort SubCommandWord = 0x0000;
    private const ushort SubCommandBit = 0x0001;

    // 経路パラメータ（ネットワーク0 / PC番号FF / I/O番号03FF / 局番0）
    private const byte NetworkNumber = 0x00;
    private const byte StationNumber = 0xFF;
    private const ushort ModuleIoNumber = 0x03FF;
    private const byte MultiDropStationNumber = 0x00;

    // QL 互換フォーマットのデバイス番号は 3 バイト (#157)
    private const int MaxDeviceNumber = 0xFFFFFF;

    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private UdpClient? _udpClient;
    private readonly object _lockObject = new();

    public override string ProtocolName => "Keyence SLMP (KV series)";
    public override int DefaultPort => KeyenceDefaultPort;

    public KeyenceSLMPProtocol(ILogger? logger = null)
        : base(logger ?? NullLogger<KeyenceSLMPProtocol>.Instance)
    {
    }

    #region デバイス定義 (#48/#157)

    /// <summary>
    /// Keyence KV のデバイス定義（SLMP デバイスコードとワード/ビットの別）。
    /// コードは KV の SLMP 公開値 (#157):
    /// リレー 0x90 / X 0x9C / Y 0x9D / DM 0xA8 / TM 0xC2 / CM 0xC5。
    /// </summary>
    private static readonly Dictionary<string, (byte Code, bool IsWordDevice)> Devices = new()
    {
        ["R"] = (0x90, false),   // 内部リレー（ビット）
        ["X"] = (0x9C, false),   // 物理入力（ビット）
        ["Y"] = (0x9D, false),   // 物理出力（ビット）
        ["DM"] = (0xA8, true),   // データメモリ（ワード）
        ["TM"] = (0xC2, true),   // タイマ現在値（ワード）
        ["CM"] = (0xC5, true),   // カウンタ現在値（ワード）
    };

    /// <summary>サポートされているデバイスタイプの一覧 (#48)。</summary>
    public static IReadOnlyDictionary<string, (byte Code, bool IsWordDevice)> SupportedDevices => Devices;

    /// <summary>指定デバイスタイプがサポートされているか (#48)。</summary>
    public static bool IsDeviceSupported(string deviceType)
        => Devices.ContainsKey(NormalizeDeviceType(deviceType));

    /// <summary>指定デバイスタイプがワードデバイスかどうか (#48)。</summary>
    public static bool IsWordDevice(string deviceType)
        => Devices.TryGetValue(NormalizeDeviceType(deviceType), out var d) && d.IsWordDevice;

    private static string NormalizeDeviceType(string deviceType) => deviceType.ToUpperInvariant();

    #endregion

    #region アドレス解析 (#45/#48)

    // "R100" / "DM100" / "TM#1" / "CM#1" / "X0" / "Y0" を許容（# は任意）
    private static readonly Regex DeviceAddressRegex = new(@"^([A-Za-z]+)#?(\d+)$", RegexOptions.Compiled);

    /// <summary>
    /// Keyence アドレス文字列（例: "R100", "DM100", "TM#1", "X0"）を <see cref="DeviceAddress"/> に変換します (#48)。
    /// <c>TM#1</c> のように <c>#</c> を含む表記も許容し、<c>#</c> は除去してデバイス番号として解釈する。
    /// </summary>
    /// <param name="addressString">デバイスタイプ + 番号（例: DM100, TM#1）</param>
    /// <returns>解析されたアドレス</returns>
    /// <exception cref="ArgumentException">アドレス形式が不正な場合</exception>
    public override DeviceAddress ParseAddress(string addressString)
    {
        ArgumentNullException.ThrowIfNull(addressString);
        var match = DeviceAddressRegex.Match(addressString.Trim());
        if (!match.Success || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            throw new ArgumentException($"Keyence アドレス形式が不正です: '{addressString}'（例: R100, DM100, TM#1, X0）", nameof(addressString));
        }

        return new DeviceAddress(match.Groups[1].Value.ToUpperInvariant(), number, 1);
    }

    #endregion

    #region 接続

    public override async Task<bool> ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Keyence SLMP TCP接続を開始します: {IPAddress}:{Port}", ipAddress, port);
            _tcpClient = new TcpClient();
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            await _tcpClient.ConnectAsync(ipAddress, port, timeoutCts.Token);
            _stream = _tcpClient.GetStream();
            _isConnected = true;
            _logger.LogInformation("Keyence SLMP TCP接続に成功しました: {IPAddress}:{Port}", ipAddress, port);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP TCP接続に失敗しました: {IPAddress}:{Port}", ipAddress, port);
            await DisconnectAsync();
            return false;
        }
    }

    public override async Task<bool> ConnectUdpAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Keyence SLMP UDP接続を設定します: {IPAddress}:{Port}", ipAddress, port);
            _udpClient = new UdpClient();
            _udpClient.Connect(ipAddress, port);
            _isConnected = true;
            await Task.CompletedTask;
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence SLMP UDP接続設定に失敗しました: {IPAddress}:{Port}", ipAddress, port);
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

    #endregion

    #region 読み取り

    public override async Task<DeviceData?> ReadAsync(DeviceAddress address, CancellationToken cancellationToken = default)
    {
        var result = await ReadWithResultAsync(address, cancellationToken);
        return result.Success ? new DeviceData(address, result.Data!) : null;
    }

    public override async Task<DeviceReadResult> ReadWithResultAsync(DeviceAddress address, CancellationToken cancellationToken = default)
    {
        if (!_isConnected)
        {
            _logger.LogWarning("読み取り要求が拒否されました: 接続されていません");
            return DeviceReadResult.CommunicationFailure("接続されていません");
        }

        try
        {
            ValidateDeviceAccess(address);
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var token = timeoutCts.Token;

            var request = CreateReadRequest(address);
            var response = await SendRequestAsync(request, token);
            var bytesRead = response.Length;

            if (IsResponseFrameValid(response, bytesRead))
            {
                var errorCode = GetResponseErrorCode(response);
                if (errorCode == 0)
                {
                    var plan = GetAccessPlan(address);
                    var raw = ExtractDataFromResponse(response, bytesRead, plan.DataByteCount);
                    // ビットデバイス: SLMP nibble 形式 (1 バイト 2 点、先頭=上位ニブル) を
                    // 1 バイト 1 ビットへ展開し、要求ビット数を超える残りをクリア (#157)
                    var data = IsWordDevice(address.DeviceType)
                        ? raw
                        : UnpackNibblesToBits(raw, address.Size);
                    _logger.LogDebug("Keyence 読み取り成功: {DeviceType}{Address}, {DataSize} bytes", address.DeviceType, address.Address, data.Length);
                    return DeviceReadResult.Ok(data);
                }

                _logger.LogWarning("Keyence 読み取りで PLC エラー: {DeviceType}{Address} - 0x{ErrorCode:X4} ({Message})", address.DeviceType, address.Address, errorCode, DeviceErrorCode.GetMessage(errorCode));
                return DeviceReadResult.Error(errorCode);
            }

            _logger.LogWarning("Keyence 読み取り失敗: 無効なレスポンス {DeviceType}{Address} ({BytesRead} bytes)", address.DeviceType, address.Address, bytesRead);
            return DeviceReadResult.CommunicationFailure("無効なレスポンスを受信しました");
        }
        catch (NotSupportedException)
        {
            _logger.LogError("未サポートデバイスへのアクセス: {DeviceType}", address.DeviceType);
            throw;
        }
        catch (ArgumentException)
        {
            _logger.LogError("無効なアドレス指定: {DeviceType}{Address}", address.DeviceType, address.Address);
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Keyence 読み取りがタイムアウトしました ({Timeout}): {DeviceType}{Address}", RequestTimeout, address.DeviceType, address.Address);
            return DeviceReadResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            // キャンセルは異常ではない (#99)。Error でも Information でもない。
            _logger.LogDebug("Keyence 読み取りがキャンセルされました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return DeviceReadResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence 読み取り中にエラー: {DeviceType}{Address}", address.DeviceType, address.Address);
            return DeviceReadResult.CommunicationFailure($"読み取り中にエラーが発生しました: {ex.Message}");
        }
    }

    #endregion

    #region 書き込み

    public override async Task<bool> WriteAsync(DeviceAddress address, byte[] data, CancellationToken cancellationToken = default)
    {
        var result = await WriteWithResultAsync(address, data, cancellationToken);
        return result.Success;
    }

    public override async Task<DeviceWriteResult> WriteWithResultAsync(DeviceAddress address, byte[] data, CancellationToken cancellationToken = default)
    {
        if (!_isConnected)
        {
            _logger.LogWarning("書き込み要求が拒否されました: 接続されていません");
            return DeviceWriteResult.CommunicationFailure("接続されていません");
        }

        try
        {
            ValidateDeviceAccess(address);
            using var timeoutCts = CreateTimeoutTokenSource(cancellationToken);
            var token = timeoutCts.Token;

            // SLMP のビット単位アクセスは指定ビットのみ書き込むため read-modify-write 不要 (#157)。
            // data はビット番号順の packed bit（bit0 = data[0] bit0）で受け取り、
            // CreateWriteRequest 内で wire の nibble 形式へ変換する。
            var request = CreateWriteRequest(address, data);
            var response = await SendRequestAsync(request, token);
            var bytesRead = response.Length;

            if (IsResponseFrameValid(response, bytesRead))
            {
                var errorCode = GetResponseErrorCode(response);
                if (errorCode == 0)
                {
                    _logger.LogDebug("Keyence 書き込み成功: {DeviceType}{Address}", address.DeviceType, address.Address);
                    return DeviceWriteResult.Ok();
                }

                _logger.LogWarning("Keyence 書き込みで PLC エラー: {DeviceType}{Address} - 0x{ErrorCode:X4} ({Message})", address.DeviceType, address.Address, errorCode, DeviceErrorCode.GetMessage(errorCode));
                return DeviceWriteResult.Error(errorCode);
            }

            _logger.LogWarning("Keyence 書き込み失敗: 無効なレスポンス {DeviceType}{Address} ({BytesRead} bytes)", address.DeviceType, address.Address, bytesRead);
            return DeviceWriteResult.CommunicationFailure("無効なレスポンスを受信しました");
        }
        catch (NotSupportedException)
        {
            _logger.LogError("未サポートデバイスへのアクセス: {DeviceType}", address.DeviceType);
            throw;
        }
        catch (ArgumentException)
        {
            _logger.LogError("無効なアドレス指定: {DeviceType}{Address}", address.DeviceType, address.Address);
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Keyence 書き込みがタイムアウトしました ({Timeout}): {DeviceType}{Address}", RequestTimeout, address.DeviceType, address.Address);
            return DeviceWriteResult.CommunicationFailure($"要求がタイムアウトしました ({RequestTimeout})");
        }
        catch (OperationCanceledException)
        {
            // キャンセルは異常ではない (#99)。Error でも Information でもない。
            _logger.LogDebug("Keyence 書き込みがキャンセルされました: {DeviceType}{Address}", address.DeviceType, address.Address);
            return DeviceWriteResult.CommunicationFailure("要求がキャンセルされました");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keyence 書き込み中にエラー: {DeviceType}{Address}", address.DeviceType, address.Address);
            return DeviceWriteResult.CommunicationFailure($"書き込み中にエラーが発生しました: {ex.Message}");
        }
    }

    #endregion

    #region フレーム生成・解析 (SLMP 3E1、#157)

    private byte[] CreateReadRequest(DeviceAddress address)
    {
        var plan = GetAccessPlan(address);
        var payload = BuildDeviceSpec(address, plan);
        return BuildRequest3E(CommandRead, plan.SubCommand, payload, dataLength: 0);
    }

    private byte[] CreateWriteRequest(DeviceAddress address, byte[] data)
    {
        var plan = GetAccessPlan(address);
        // ビットデバイス: 呼び出し側の packed bit (1 バイト 1 ビット) を
        // SLMP の nibble 形式 (1 バイト 2 点、先頭=上位ニブル) へ変換 (#157)
        var wireData = IsWordDevice(address.DeviceType)
            ? data
            : PackBitsToNibbles(data, address.Size);
        var payload = BuildDeviceSpec(address, plan);
        return BuildRequest3E(CommandWrite, plan.SubCommand, payload, dataLength: wireData.Length, writeData: wireData);
    }

    /// <summary>
    /// 3E1 通常要求フレームを生成する。
    /// 要求データ長 = timer(2)+command(2)+subcommand(2)+データ長。
    /// </summary>
    private static byte[] BuildRequest3E(ushort command, ushort subCommand, byte[] deviceSpec, int dataLength, byte[]? writeData = null)
    {
        var frame = new List<byte>(Request3EHeaderSize + 6 + deviceSpec.Length + dataLength);
        frame.AddRange(BitConverter.GetBytes(SubHeaderRequest3E)); // サブヘッダ 50 00
        frame.Add(NetworkNumber);
        frame.Add(StationNumber);
        frame.AddRange(BitConverter.GetBytes(ModuleIoNumber));
        frame.Add(MultiDropStationNumber);
        frame.AddRange(BitConverter.GetBytes((ushort)(6 + deviceSpec.Length + dataLength))); // 要求データ長
        frame.AddRange(BitConverter.GetBytes(MonitoringTimer));
        frame.AddRange(BitConverter.GetBytes(command));
        frame.AddRange(BitConverter.GetBytes(subCommand));
        frame.AddRange(deviceSpec);
        if (writeData != null)
        {
            frame.AddRange(writeData);
        }

        return frame.ToArray();
    }

    /// <summary>QL 互換デバイス指定: デバイス番号(3B LE) + デバイスコード(1B) + 点数(2B LE)。
    /// ワードアクセスは点数=語数、ビットアクセスは点数=ビット数 (#157)。</summary>
    private static byte[] BuildDeviceSpec(DeviceAddress address, AccessPlan plan)
    {
        var spec = new List<byte>(6);
        spec.AddRange(BitConverter.GetBytes(plan.DeviceNumber).Take(3).ToArray());
        spec.Add(Devices[NormalizeDeviceType(address.DeviceType)].Code);
        spec.AddRange(BitConverter.GetBytes((ushort)plan.PointCount));
        return spec.ToArray();
    }

    /// <summary>
    /// デバイスアクセスの転送計画（サブコマンド・デバイス番号・点数・応答バイト数）を計算する (#157)。
    /// SLMP のビット単位アクセスはデバイス番号がビット番号、点数がビット数（ワードアドレス変換しない）。
    /// </summary>
    private readonly record struct AccessPlan(ushort SubCommand, int DeviceNumber, int PointCount, int DataByteCount);

    private static AccessPlan GetAccessPlan(DeviceAddress address)
    {
        if (IsWordDevice(address.DeviceType))
        {
            return new AccessPlan(SubCommandWord, address.Address, address.Size, address.Size * 2);
        }

        return new AccessPlan(SubCommandBit, address.Address, address.Size, (address.Size + 1) / 2);
    }

    private async Task<byte[]> SendRequestAsync(byte[] request, CancellationToken cancellationToken)
    {
        if (_stream != null)
        {
            await _stream.WriteAsync(request, cancellationToken);
            return await ReadSlmpTcpFrameAsync(_stream, cancellationToken) ?? Array.Empty<byte>();
        }

        if (_udpClient != null)
        {
            await _udpClient.SendAsync(request, cancellationToken);
            var udpResult = await _udpClient.ReceiveAsync(cancellationToken);
            return udpResult.Buffer;
        }

        throw new InvalidOperationException("通信チャネルが初期化されていません");
    }

    /// <summary>
    /// SLMP 3E1 応答フレームをサブヘッダの応答データ長から 1 フレーム分揃えて読み取る (#157)。
    /// ヘッダ 9 バイト + 応答データ長分。
    /// </summary>
    private static async Task<byte[]?> ReadSlmpTcpFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = await ReadExactlyAsync(stream, Request3EHeaderSize, cancellationToken);
        if (header == null)
        {
            return null;
        }

        var dataLength = BitConverter.ToUInt16(header, DataLengthOffset3E);
        var body = await ReadExactlyAsync(stream, dataLength, cancellationToken);
        if (body == null)
        {
            return null;
        }

        var frame = new byte[Request3EHeaderSize + dataLength];
        Array.Copy(header, 0, frame, 0, Request3EHeaderSize);
        Array.Copy(body, 0, frame, Request3EHeaderSize, dataLength);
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

    /// <summary>応答フレームが 3E1 として解析可能な長さ・サブヘッダか（ヘッダ9 + エンドコード2 = 11）。</summary>
    private static bool IsResponseFrameValid(byte[] response, int length)
        => length >= 11 && BitConverter.ToUInt16(response, 0) == SubHeaderResponse3E;

    /// <summary>応答から PLC エンドコードを取得（0 は正常）。フレーム妥当性は呼び出し側で確認済み。</summary>
    private static ushort GetResponseErrorCode(byte[] response) => BitConverter.ToUInt16(response, 9);

    private static byte[] ExtractDataFromResponse(byte[] response, int length, int dataSize)
    {
        const int dataStart = 11;
        var data = new byte[dataSize];
        if (length > dataStart)
        {
            Array.Copy(response, dataStart, data, 0, Math.Min(dataSize, length - dataStart));
        }

        return data;
    }

    /// <summary>
    /// 公開ビットベクトル (1 バイトに LSB 先頭で packed bit) を
    /// SLMP nibble 形式 (1 バイト 2 点、先頭点=上位ニブル、第2点=下位ニブル、値 0/1) へ変換する (#157)。
    /// </summary>
    private static byte[] PackBitsToNibbles(byte[] bits, int bitCount)
    {
        var result = new byte[(bitCount + 1) / 2];
        for (int i = 0; i < bitCount; i++)
        {
            if (i / 8 < bits.Length && (bits[i / 8] & (1 << (i % 8))) != 0)
            {
                result[i / 2] |= (byte)((i % 2 == 0) ? 0x10 : 0x01);
            }
        }

        return result;
    }

    /// <summary>
    /// SLMP nibble 形式の応答データを公開ビットベクトル (LSB 先頭 packed bit、要求ビット数分) へ展開する (#157)。
    /// </summary>
    private static byte[] UnpackNibblesToBits(byte[] nibbles, int bitCount)
    {
        var result = new byte[(bitCount + 7) / 8];
        for (int i = 0; i < bitCount; i++)
        {
            if (i / 2 >= nibbles.Length)
            {
                break;
            }

            var nibble = (i % 2 == 0) ? (nibbles[i / 2] >> 4) & 0x0F : nibbles[i / 2] & 0x0F;
            if (nibble != 0)
            {
                result[i / 8] |= (byte)(1 << (i % 8));
            }
        }

        return result;
    }

    #endregion

    #region 検証

    private static void ValidateDeviceAccess(DeviceAddress address)
    {
        if (string.IsNullOrEmpty(address.DeviceType))
        {
            throw new ArgumentException("デバイスタイプが指定されていません", nameof(address));
        }

        if (!IsDeviceSupported(address.DeviceType))
        {
            throw new NotSupportedException(
                $"デバイス '{address.DeviceType}' は Keyence KV でサポートされていません。" +
                $"サポートされているデバイス: {string.Join(", ", Devices.Keys)}");
        }

        if (address.Address < 0)
        {
            throw new ArgumentException("デバイスアドレスは0以上である必要があります", nameof(address));
        }

        if (address.Address > MaxDeviceNumber)
        {
            throw new ArgumentException($"デバイスアドレスは 0x{MaxDeviceNumber:X6} 以下である必要があります（QL 互換 3 バイト番号）", nameof(address));
        }

        if (address.Size <= 0)
        {
            throw new ArgumentException("アクセスサイズは1以上である必要があります", nameof(address));
        }
    }

    #endregion
}
