using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;

namespace UnifiedDeviceSimulator.Simulators;

/// <summary>
/// 三菱MCプロトコルシミュレータ
/// </summary>
public class MitsubishiMCSimulator : DeviceSimulatorBase
{
    private readonly MitsubishiMCProtocol _protocol;
    private readonly MitsubishiPLCSeriesInfo _seriesInfo;

    public MitsubishiPLCSeries PLCSeries { get; }
    public override IDeviceProtocol Protocol => _protocol;

    public MitsubishiMCSimulator(MitsubishiPLCSeries series = MitsubishiPLCSeries.QJ71E71_Binary_Station1, ILogger? logger = null)
        : base(logger)
    {
        PLCSeries = series;
        _protocol = new MitsubishiMCProtocol(series, logger);
        _seriesInfo = MitsubishiPLCSeriesInfo.GetSeriesInfo(series);
    }

    protected override async Task HandleUdpPacketAsync(byte[] data, System.Net.IPEndPoint remoteEndPoint, CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogDebug("UDPパケット処理を開始します: {RemoteEndPoint}, データサイズ: {Size} bytes", remoteEndPoint, data.Length);
            // フレームそのもののダンプは Trace (#99)。Debug ではサイズのみを出す。
            _logger.LogTrace("UDPパケット受信: {Data}", BitConverter.ToString(data));
            var response = ProcessMCRequest(data, data.Length);
            _logger.LogTrace("UDPレスポンス生成: {Data}", BitConverter.ToString(response));
            if (response.Length > 0 && _udpListener != null)
            {
                await _udpListener.SendAsync(response, remoteEndPoint);
                _logger.LogDebug("UDPレスポンスを送信しました: {RemoteEndPoint}, レスポンスサイズ: {Size} bytes", remoteEndPoint, response.Length);
            }
            else
            {
                _logger.LogWarning("UDPレスポンスが空のため送信をスキップしました: {RemoteEndPoint}", remoteEndPoint);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC UDPパケット処理中にエラーが発生しました: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    protected override async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var stream = client.GetStream();
        var remoteEndPoint = client.Client.RemoteEndPoint;

        try
        {
            _logger.LogDebug("TCPクライアント処理を開始します: {RemoteEndPoint}", remoteEndPoint);
            while (!cancellationToken.IsCancellationRequested && client.Connected)
            {
                // TCP はストリームであり要求が分割・結合されるため、ヘッダのデータ長から 1 フレーム分揃えて読む (#24)。バイナリ/ASCII で長さフィールド位置が異なる (#26)
                var frame = await ReadMcTcpFrameAsync(stream, _seriesInfo.IsBinaryProtocol, cancellationToken);
                if (frame == null)
                {
                    _logger.LogDebug("TCPクライアントから切断を検知しました: {RemoteEndPoint}", remoteEndPoint);
                    break;
                }

                _logger.LogDebug("TCPデータを受信しました: {RemoteEndPoint}, サイズ: {Size} bytes", remoteEndPoint, frame.Length);
                var response = ProcessMCRequest(frame, frame.Length);
                if (response.Length > 0)
                {
                    await stream.WriteAsync(response, cancellationToken);
                    _logger.LogDebug("TCPレスポンスを送信しました: {RemoteEndPoint}, レスポンスサイズ: {Size} bytes", remoteEndPoint, response.Length);
                }
                else
                {
                    _logger.LogWarning("TCPレスポンスが空のため送信をスキップしました: {RemoteEndPoint}", remoteEndPoint);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC TCPクライアント処理中にエラーが発生しました: {RemoteEndPoint}", remoteEndPoint);
        }
    }

    private byte[] ProcessMCRequest(byte[] request, int length)
    {
        try
        {
            _logger.LogDebug("MC要求処理を開始します: データサイズ {Length} bytes", length);
            // フレームそのもののダンプは Trace (#99)。
            _logger.LogTrace("MC要求データ: {Data}", BitConverter.ToString(request, 0, Math.Min(length, request.Length)));

            // シリーズ設定に応じてバイナリ/ASCII を分岐 (#20)
            var response = _seriesInfo.IsBinaryProtocol
                ? ProcessBinaryRequest(request, length)
                : ProcessAsciiRequest(request, length);

            _logger.LogDebug("MC要求処理が完了しました: レスポンスサイズ {ResponseSize} bytes", response.Length);
            return response;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC要求処理中にエラーが発生しました");
            return CreateMCErrorResponse(0xC070); // その他エラー
        }
    }

    private byte[] ProcessBinaryRequest(byte[] request, int length)
    {
        // Ethernet 3E: 要求はヘッダ 9 + コマンド領域 12 = 21 バイト以上 (#155)
        if (length < 21)
        {
            _logger.LogWarning("MC要求データ長が不足しています: 期待 21 bytes以上, 実際 {Length} bytes", length);
            return CreateMCErrorResponse(0xC059); // データ長異常
        }

        // ヘッダー解析 (#155): Ethernet 3E (サブヘッダ D0 00, cmd@9) と
        // pymcprotocol 系シリアル 3E バイナリ (サブヘッダ 50 00, timer@9, cmd@11) の両方を受理。
        // 応答は常に Ethernet 3E 標準形 (D0 01) を返す ( pymcprotocol は応答サブヘッダを検査しない)。
        var ethernet3E = request[0] == 0xD0 && request[1] == 0x00;
        var pmcFraming = request[0] == 0x50 && request[1] == 0x00;
        if (!ethernet3E && !pmcFraming)
        {
            _logger.LogWarning("MC要求フレーム異常: サブヘッダー {SubHeader:X2} {SubHeader2:X2} (期待: D0 00 / 50 00)", request[0], request[1]);
            return CreateMCErrorResponse(request, 0xC050); // フレーム異常
        }

        var command = BitConverter.ToUInt16(request, ethernet3E ? 9 : 11);
        var subCommand = BitConverter.ToUInt16(request, ethernet3E ? 11 : 13);

        _logger.LogDebug("MCコマンドを解析しました: フレーミング {Framing}, コマンド 0x{Command:X4}, サブコマンド 0x{SubCommand:X4}",
            ethernet3E ? "Ethernet 3E" : "シリアル 3E (pymcprotocol)", command, subCommand);

        return command switch
        {
            0x0401 => ProcessReadRequest(request, length, pmcFraming),   // バッチ読み出し
            0x1401 => ProcessWriteRequest(request, length, pmcFraming),  // バッチ書き込み
            _ => CreateMCErrorResponse(request, 0xC05C) // コマンド異常
        };
    }

    private byte[] ProcessAsciiRequest(byte[] request, int length)
    {
        if (!MitsubishiAsciiCodec.TryParseRequest(request, length, out var command, out var subCommand, out var deviceNumber, out var deviceCodeByte, out var count, out var data, out var header))
        {
            _logger.LogWarning("MC ASCII 要求フレームの解析に失敗しました: {Length} bytes", length);
            return MitsubishiAsciiCodec.BuildErrorResponse(0xC050); // フレーム異常
        }

        var deviceCode = GetDeviceTypeFromCode(deviceCodeByte);

        _logger.LogDebug("MC ASCII 要求を解析しました: コマンド 0x{Command:X4}, サブコマンド 0x{SubCommand:X4}, デバイスコード 0x{DeviceCodeByte:X2}({DeviceCode}), アドレス {DeviceNumber}, カウント {Count}",
            command, subCommand, deviceCodeByte, deviceCode ?? "?", deviceNumber, count);

        // サポートされていないデバイスの場合はエラーを返す
        if (deviceCode == null)
        {
            _logger.LogWarning("未サポートデバイスコードです: 0x{DeviceCodeByte:X2} ({SeriesDescription})", deviceCodeByte, _seriesInfo.Description);
            return MitsubishiAsciiCodec.BuildErrorResponse(0xC058, header); // 指定デバイスなし
        }

        return command switch
        {
            0x0401 => ProcessAsciiReadRequest(subCommand, deviceCode, deviceNumber, count, header),
            0x1401 => ProcessAsciiWriteRequest(subCommand, deviceCode, deviceNumber, count, data, header),
            _ => MitsubishiAsciiCodec.BuildErrorResponse(0xC05C, header) // コマンド異常
        };
    }

    private byte[] ProcessAsciiReadRequest(ushort subCommand, string deviceType, int deviceNumber, int count, MitsubishiAsciiCodec.RequestHeader header)
    {
        // ASCII 応答のデータ長は 4 桁16進 (ushort 範囲) で、ペイロードは
        // エラーコード 4 文字 + データ 2 文字/バイト。ワード数で上限を守る (#177)
        const int maxWordCount = (ushort.MaxValue - 4) / 4; // 16382
        if (count > maxWordCount)
        {
            _logger.LogWarning("MC ASCII読み出し点数超過: 宣言 {Count} 語 (上限 {Max})", count, maxWordCount);
            return MitsubishiAsciiCodec.BuildErrorResponse(0xC059, header);
        }

        var responseData = new List<byte>();

        if (subCommand == 0x0001)
        {
            // ビットデバイス（16ビット単位アクセス）: deviceNumber はワードアドレス、count はワード数 (#20/#21)
            for (int w = 0; w < count; w++)
            {
                ushort word = 0;
                for (int b = 0; b < 16; b++)
                {
                    var bitAddress = (deviceNumber + w) * 16 + b;
                    var bitData = GetDeviceValue(new DeviceAddress(deviceType, bitAddress, 1));
                    if (bitData != null && bitData.Length > 0 && bitData[0] != 0)
                    {
                        word |= (ushort)(1 << b);
                    }
                }
                responseData.AddRange(BitConverter.GetBytes(word));
            }
        }
        else
        {
            // ワードデバイス（ワード単位アクセス）: 保存値を 2 バイトへ正規化してから連結する (#177)
            for (int i = 0; i < count; i++)
            {
                var address = new DeviceAddress(deviceType, deviceNumber + i, 1);
                responseData.AddRange(NormalizeToWord(GetDeviceValue(address)));
            }
        }

        return MitsubishiAsciiCodec.BuildSuccessResponse(responseData.ToArray(), header);
    }

    private byte[] ProcessAsciiWriteRequest(ushort subCommand, string deviceType, int deviceNumber, int count, byte[] data, MitsubishiAsciiCodec.RequestHeader header)
    {
        // #173: 宣言点数分のデータ (1 点 2 バイト) が要求フレームに揃っていない場合は
        // 一切書き込まずデータ長異常 (0xC059) を返す
        if (count * 2 > data.Length)
        {
            _logger.LogWarning("MC ASCII書き込み要求データが不足しています: 宣言 {Count} 点 (必要 {Required} bytes), データ {Actual} bytes", count, count * 2, data.Length);
            return MitsubishiAsciiCodec.BuildErrorResponse(0xC059, header);
        }

        var dataOffset = 0;

        if (subCommand == 0x0001)
        {
            // ビットデバイス（16ビット単位アクセス）: 各ワードを unpack しビットごとに保存 (#20/#21)
            for (int w = 0; w < count; w++)
            {
                var word = BitConverter.ToUInt16(data, dataOffset);
                for (int b = 0; b < 16; b++)
                {
                    var bitAddress = (deviceNumber + w) * 16 + b;
                    var bitVal = (word & (1 << b)) != 0;
                    SetDeviceValue(new DeviceAddress(deviceType, bitAddress, 1), bitVal ? new byte[] { 0x01, 0x00 } : new byte[] { 0x00, 0x00 });
                }
                dataOffset += 2;
            }
        }
        else
        {
            // ワードデバイス（ワード単位アクセス）
            for (int i = 0; i < count; i++)
            {
                var address = new DeviceAddress(deviceType, deviceNumber + i, 1);
                var value = new byte[] { data[dataOffset], data[dataOffset + 1] };
                SetDeviceValue(address, value);
                dataOffset += 2;
            }
        }

        return MitsubishiAsciiCodec.BuildSuccessResponse(Array.Empty<byte>(), header);
    }

    private byte[] ProcessReadRequest(byte[] request, int length, bool pmcFraming)
    {
        if (length < 21)
        {
            _logger.LogWarning("MC読み取り要求データ長が不足しています: 期待 21 bytes以上, 実際 {Length} bytes", length);
            return CreateMCErrorResponse(0xC059);
        }

        try
        {
            // デバイス情報を取得 (#155):
            //  Ethernet 3E: subCmd@11 / series@13 / count@15 / code@17 / headNo@18(3B LE)
            //  pymcprotocol 系: subCmd@13 / headNo@15(3B LE) / code@18 / count@19
            int subCommand, deviceCount, deviceCode, deviceAddress;
            if (pmcFraming)
            {
                subCommand = BitConverter.ToUInt16(request, 13);
                deviceAddress = request[15] | (request[16] << 8) | (request[17] << 16);
                deviceCode = request[18];
                deviceCount = BitConverter.ToUInt16(request, 19);
            }
            else
            {
                subCommand = BitConverter.ToUInt16(request, 11);
                deviceCount = BitConverter.ToUInt16(request, 15);
                deviceCode = request[17];
                deviceAddress = request[18] | (request[19] << 8) | (request[20] << 16);
            }

            var deviceType = GetDeviceTypeFromCode((byte)deviceCode);

            _logger.LogDebug("MC読み取り要求を解析しました: サブコマンド 0x{SubCommand:X4}, デバイスコード 0x{DeviceCode:X2}, アドレス {DeviceAddress}, カウント {DeviceCount}",
                subCommand, deviceCode, deviceAddress, deviceCount);

            // サポートされていないデバイスの場合はエラーを返す
            if (deviceType == null)
            {
                _logger.LogWarning("未サポートデバイスコードです: 0x{DeviceCode:X2} ({SeriesDescription})", deviceCode, _seriesInfo.Description);
                return CreateMCErrorResponse(request, 0xC058); // 指定デバイスなし
            }

            // ワード単位 (ワードデバイス / 16ビット単位ビットデバイス) の応答長は
            // ushort フィールドに入る範囲に制限する (#177)。PMC ビットパック (2ビット=1バイト)
            // は ushort 点数でも上限に届かないため対象外。
            if (!pmcFraming && deviceCount > MaxUshortWordCount)
            {
                _logger.LogWarning("MC読み出し点数超過: 宣言 {DeviceCount} 語 (上限 {Max})", deviceCount, MaxUshortWordCount);
                return CreateMCErrorResponse(request, 0xC059);
            }

            var responseData = new List<byte>();

            if (subCommand == 0x0001 && pmcFraming)
            {
                // ビット単位アクセス (pymcprotocol 系): headNo はビットアドレス、count はビット数。
                // 応答は 2ビット=1バイト にパック (要求の先頭ビットは上位ニブル) (#155)。
                for (int i = 0; i < deviceCount; i += 2)
                {
                    byte packed = 0;
                    for (int j = 0; j < 2 && i + j < deviceCount; j++)
                    {
                        var bitData = GetDeviceValue(new DeviceAddress(deviceType, deviceAddress + i + j, 1));
                        if (bitData != null && bitData.Length > 0 && bitData[0] != 0)
                        {
                            packed |= (byte)(j == 0 ? 0x10 : 0x01);
                        }
                    }
                    responseData.Add(packed);
                }
            }
            else if (subCommand == 0x0001)
            {
                // ビットデバイス（16ビット単位アクセス）: deviceAddress はワードアドレス、deviceCount はワード数 (#21)
                for (int w = 0; w < deviceCount; w++)
                {
                    ushort word = 0;
                    for (int b = 0; b < 16; b++)
                    {
                        var bitAddress = (deviceAddress + w) * 16 + b;
                        var bitData = GetDeviceValue(new DeviceAddress(deviceType, bitAddress, 1));
                        if (bitData != null && bitData.Length > 0 && bitData[0] != 0)
                        {
                            word |= (ushort)(1 << b);
                        }
                    }
                    responseData.AddRange(BitConverter.GetBytes(word));
                    _logger.LogDebug("ワード {WordAddress}（ビット {FirstBit}-{LastBit}）を読み取りました: 0x{Word:X4}",
                        deviceAddress + w, (deviceAddress + w) * 16, (deviceAddress + w) * 16 + 15, word);
                }
            }
            else
            {
                // ワードデバイス（ワード単位アクセス）: 保存値を 2 バイトへ正規化してから連結する (#177)
                for (int i = 0; i < deviceCount; i++)
                {
                    var address = new DeviceAddress(deviceType, deviceAddress + i, 1);
                    var data = NormalizeToWord(GetDeviceValue(address)); // 未設定はゼロ埋め
                    responseData.AddRange(data);
                    _logger.LogTrace("デバイス {DeviceType}{DeviceAddress} のデータを読み取りました: {Data}",
                        deviceType, deviceAddress + i, BitConverter.ToString(data));
                }
            }

            var response = CreateMCSuccessResponse(request, responseData.ToArray());
            _logger.LogDebug("MC読み取り要求を正常に処理しました: {DeviceCount} ワード, レスポンスサイズ {ResponseSize} bytes",
                deviceCount, response.Length);
            return response;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC読み取り要求処理中にエラーが発生しました");
            return CreateMCErrorResponse(request, 0xC070);
        }
    }

    private byte[] ProcessWriteRequest(byte[] request, int length, bool pmcFraming)
    {
        if (length < 21)
        {
            _logger.LogWarning("MC書き込み要求データ長が不足しています: 期待 21 bytes以上, 実際 {Length} bytes", length);
            return CreateMCErrorResponse(0xC059);
        }

        try
        {
            _logger.LogDebug("MC書き込み要求処理を開始します: データサイズ {Length} bytes", length);
            // デバイス情報を取得 (#155):
            //  Ethernet 3E: subCmd@11 / series@13 / count@15 / code@17 / headNo@18(3B LE)
            //  pymcprotocol 系: subCmd@13 / headNo@15(3B LE) / code@18 / count@19
            int subCommand, deviceCount, deviceCode, deviceAddress;
            if (pmcFraming)
            {
                subCommand = BitConverter.ToUInt16(request, 13);
                deviceAddress = request[15] | (request[16] << 8) | (request[17] << 16);
                deviceCode = request[18];
                deviceCount = BitConverter.ToUInt16(request, 19);
            }
            else
            {
                subCommand = BitConverter.ToUInt16(request, 11);
                deviceCount = BitConverter.ToUInt16(request, 15);
                deviceCode = request[17];
                deviceAddress = request[18] | (request[19] << 8) | (request[20] << 16);
            }

            var deviceType = GetDeviceTypeFromCode((byte)deviceCode);

            _logger.LogDebug("MC書き込み要求を解析しました: サブコマンド 0x{SubCommand:X4}, デバイスコード 0x{DeviceCode:X2}, アドレス {DeviceAddress}, カウント {DeviceCount}",
                subCommand, deviceCode, deviceAddress, deviceCount);

            // サポートされていないデバイスの場合はエラーを返す
            if (deviceType == null)
            {
                _logger.LogWarning("未サポートデバイスコードです: 0x{DeviceCode:X2} ({SeriesDescription})", deviceCode, _seriesInfo.Description);
                return CreateMCErrorResponse(request, 0xC058); // 指定デバイスなし
            }

            // データ部はコマンド領域 (12) の後ろ、ヘッダ 9 + 12 = 21 バイト目から (#155)
            var dataOffset = 21;

            // #173: 宣言点数分のデータがフレームに揃っていない場合は
            // 一切書き込まずデータ長異常 (0xC059) を返す
            var requiredBytes = (subCommand == 0x0001 && pmcFraming) ? (deviceCount + 1) / 2 : deviceCount * 2;
            if (dataOffset + requiredBytes > length)
            {
                _logger.LogWarning("MC書き込み要求データが不足しています: 必要 {RequiredBytes} bytes, 宣言 {DeviceCount} 点, 要求長 {Length} bytes", requiredBytes, deviceCount, length);
                return CreateMCErrorResponse(request, 0xC059); // データ長異常
            }

            if (subCommand == 0x0001 && pmcFraming)
            {
                // ビット単位アクセス (pymcprotocol 系): 要求データは 2ビット=1バイト packed (先頭ビットは上位ニブル) (#155)。
                for (int i = 0; i < deviceCount; i += 2)
                {
                    var packed = request[dataOffset];
                    for (int j = 0; j < 2 && i + j < deviceCount; j++)
                    {
                        var bitVal = (packed & (j == 0 ? 0x10 : 0x01)) != 0;
                        SetDeviceValue(new DeviceAddress(deviceType, deviceAddress + i + j, 1), bitVal ? new byte[] { 0x01, 0x00 } : new byte[] { 0x00, 0x00 });
                    }
                    dataOffset += 1;
                }
            }
            else if (subCommand == 0x0001)
            {
                // ビットデバイス（16ビット単位アクセス）: 各ワードを unpack しビットごとに保存 (#21)
                for (int w = 0; w < deviceCount; w++)
                {
                    var word = BitConverter.ToUInt16(request, dataOffset);
                    for (int b = 0; b < 16; b++)
                    {
                        var bitAddress = (deviceAddress + w) * 16 + b;
                        var bitVal = (word & (1 << b)) != 0;
                        SetDeviceValue(new DeviceAddress(deviceType, bitAddress, 1), bitVal ? new byte[] { 0x01, 0x00 } : new byte[] { 0x00, 0x00 });
                    }
                    _logger.LogDebug("ワード {WordAddress}（ビット {FirstBit}-{LastBit}）に 0x{Word:X4} を書き込みました",
                        deviceAddress + w, (deviceAddress + w) * 16, (deviceAddress + w) * 16 + 15, word);
                    dataOffset += 2;
                }
            }
            else
            {
                // ワードデバイス（ワード単位アクセス）
                for (int i = 0; i < deviceCount; i++)
                {
                    var address = new DeviceAddress(deviceType, deviceAddress + i, 1);
                    var data = new byte[] { request[dataOffset], request[dataOffset + 1] };
                    SetDeviceValue(address, data);
                    _logger.LogTrace("デバイス {DeviceType}{DeviceAddress} にデータを書き込みました: {Data}",
                        deviceType, deviceAddress + i, BitConverter.ToString(data));
                    dataOffset += 2;
                }
            }

            var response = CreateMCSuccessResponse(request, Array.Empty<byte>());
            _logger.LogDebug("MC書き込み要求を正常に処理しました: {DeviceCount} ワード", deviceCount);
            return response;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MC書き込み要求処理中にエラーが発生しました");
            return CreateMCErrorResponse(request, 0xC070);
        }
    }

    private string? GetDeviceTypeFromCode(byte deviceCode)
    {
        // シリーズ情報から対応するデバイスタイプを検索
        foreach (var device in _seriesInfo.SupportedDevices)
        {
            if (device.Value.Code == deviceCode)
            {
                return device.Key;
            }
        }

        // サポートされていないデバイスの場合はnullを返す
        return null;
    }

    /// <summary>
    /// 指定されたデバイスコードがサポートされているかチェック
    /// </summary>
    /// <param name="deviceCode">デバイスコード</param>
    /// <returns>サポートされている場合はtrue</returns>
    public bool IsDeviceCodeSupported(byte deviceCode)
    {
        return GetDeviceTypeFromCode(deviceCode) != null;
    }

    /// <summary>
    /// サポートされているデバイスコードの一覧を取得
    /// </summary>
    /// <returns>デバイスコードの配列</returns>
    public byte[] GetSupportedDeviceCodes()
    {
        return _seriesInfo.SupportedDevices.Values.Select(d => d.Code).ToArray();
    }

    /// <summary>
    /// サポートされているデバイスの一覧を取得
    /// </summary>
    public IReadOnlyDictionary<string, (byte Code, bool IsWordDevice)> GetSupportedDevices()
    {
        return _seriesInfo.SupportedDevices;
    }

    /// <summary>
    /// PLCシリーズの説明を取得
    /// </summary>
    public string GetSeriesDescription()
    {
        return _seriesInfo.Description;
    }

    /// <summary>
    /// Ethernet 3E 応答ヘッダ (9 バイト) を生成します。サブヘッダ <c>D0 01</c> に、
    /// 要求ヘッダのネットワーク / 局 / ユニットI/O / CPU 番号をエコーバックします (#155)。
    /// 要求が短すぎて読めない場合は既定値を使用します。
    /// </summary>
    private static IEnumerable<byte> BuildResponseHeader(byte[]? request)
    {
        yield return 0xD0; // サブヘッダ (応答)
        yield return 0x01;
        if (request != null && request.Length >= 7)
        {
            for (var i = 2; i < 7; i++)
            {
                yield return request[i];
            }
        }
        else
        {
            yield return 0x00; // 応答元ネットワーク番号
            yield return 0xFF; // 応答元局番号
            yield return 0xFF; // 応答元ユニットI/O番号 (LE)
            yield return 0x03;
            yield return 0x00; // 応答元CPU番号
        }
    }

    private byte[] CreateMCSuccessResponse(byte[] request, byte[] data)
    {
        var response = new List<byte>();

        // Ethernet 3E 応答ヘッダ (サブヘッダ D0 01 + 要求エコー)
        response.AddRange(BuildResponseHeader(request));
        response.AddRange(BitConverter.GetBytes((ushort)(2 + data.Length))); // 応答データ長
        response.AddRange(BitConverter.GetBytes((ushort)0x0000)); // 終了コード（正常）

        // データ
        response.AddRange(data);

        return response.ToArray();
    }

    private byte[] CreateMCErrorResponse(ushort errorCode)
    {
        return CreateMCErrorResponse(null, errorCode);
    }

    private byte[] CreateMCErrorResponse(byte[]? request, ushort errorCode)
    {
        var response = new List<byte>();

        // Ethernet 3E 応答ヘッダ (サブヘッダ D0 01 + 要求エコー)
        response.AddRange(BuildResponseHeader(request));
        response.AddRange(BitConverter.GetBytes((ushort)2)); // 応答データ長
        response.AddRange(BitConverter.GetBytes(errorCode)); // 終了コード

        return response.ToArray();
    }

    /// <summary>
    /// MC プロトコルの TCP フレームを、ヘッダのデータ長フィールドから総長を計算して 1 フレーム分揃えて読み取る。
    /// TCP のフレーム分割・結合（ストリーム性）に耐えるための処理 (#24)。バイナリと ASCII で長さフィールドの位置が異なる (#26)。
    /// </summary>
    /// <param name="stream">読み取り元のストリーム</param>
    /// <param name="isBinary">true ならバイナリ 3E、false なら ASCII 3E</param>
    /// <param name="cancellationToken">取り消しトークン</param>
    /// <returns>読み取った 1 フレーム。接続が切断された場合は null。</returns>
    private static async Task<byte[]?> ReadMcTcpFrameAsync(Stream stream, bool isBinary, CancellationToken cancellationToken)
    {
        // Ethernet 3E バイナリフレーム: サブヘッダ(2) + 固定長(5) + データ長(2, オフセット7) = 9 バイトのヘッダ。総長 = 9 + データ長 (#155)。
        // Ethernet 3E ASCII フレーム: 固定ヘッダ 18 文字（オフセット14 の 4 文字がデータ長）。総長 = 18 + データ長 (#26)。
        var headerSize = isBinary ? 9 : MitsubishiAsciiCodec.ResponseHeaderLength;

        var header = await ReadExactlyAsync(stream, headerSize, cancellationToken);
        if (header == null)
        {
            return null; // 接続クローズ
        }

        int dataLength;
        if (isBinary)
        {
            dataLength = BitConverter.ToUInt16(header, 7);
        }
        else if (!MitsubishiAsciiCodec.TryParseDataLength(header, header.Length, out dataLength))
        {
            return null; // ASCII ヘッダ解析不能
        }

        var body = await ReadExactlyAsync(stream, dataLength, cancellationToken);
        if (body == null)
        {
            return null; // 途中で切断
        }

        var frame = new byte[headerSize + dataLength];
        Array.Copy(header, 0, frame, 0, headerSize);
        Array.Copy(body, 0, frame, headerSize, dataLength);
        return frame;
    }

    /// <summary>
    /// ストリームから指定バイト数を揃えて読み取る。途中で切断された場合は null を返す (#24)。
    /// </summary>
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
                return null; // 接続クローズ
            }
            offset += bytesRead;
        }
        return buffer;
    }
}
