using System.Buffers.Binary;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Omron;

namespace UnifiedDeviceSimulator.Simulators;

/// <summary>
/// オムロンFINSプロトコルシミュレータ
/// </summary>
/// <remarks>
/// FINS/TCP は標準レイアウト (#156): 「FINS(4) + 領域長(4, BE) + コマンド(4, BE) + エラー(4, BE)」の
/// TCP ヘッダ 16 バイトの後ろに、FINS/UDP と同一の FINS フレーム (ヘッダ 10 + コマンド) が続く。
/// ハンドシェイク (コマンド 0) の応答はクライアントノード / サーバノードをそれぞれ 4 バイト big-endian
/// で返す (PyPI `fins` 1.0.5 の <c>TCPFinsConnection.node_address_data_send</c> がこの形状を要求する)。
/// FINS フレーム自体は TCP/UDP でバイト一致のため、解析・応答生成は <see cref="ProcessFinsFrame"/> に一本化し、
/// 二重レイアウトを持たない。
/// </remarks>
public class OmronFINSSimulator : DeviceSimulatorBase
{
    /// <summary>FINS/TCP ヘッダ長: "FINS"(4) + 領域長(4) + コマンド(4) + エラー(4)。</summary>
    private const int TcpHeaderLength = 16;

    private readonly OmronFINSProtocol _protocol = new();
    // クライアントノードの登録表 (切断時の片付け用、応答生成では未参照)。
    // サーバノードは全 TCP クライアント共通で 0x01 を返す (複数ノード払い出しは意図的に未実装、#173 補記)。
    private readonly Dictionary<NetworkStream, byte> _clientNodes = new();
    private byte _nextNodeAddress = 0x01;

    public override IDeviceProtocol Protocol => _protocol;

    public OmronFINSSimulator(ILogger? logger = null) : base(logger)
    {
    }

    protected override async Task HandleUdpPacketAsync(byte[] data, System.Net.IPEndPoint remoteEndPoint, CancellationToken cancellationToken)
    {
        try
        {
            // UDP接続では接続確立フェーズをスキップし、FINS フレーム (オフセット 0) を直接処理する
            var response = ProcessFinsFrame(data, 0, data.Length);

            if (response.Length > 0 && _udpListener != null)
            {
                await _udpListener.SendAsync(response, remoteEndPoint);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FINS UDP パケット処理中にエラーが発生しました");
        }
    }

    protected override async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var stream = client.GetStream();

        try
        {
            // FINS接続確立
            if (!await HandleFINSConnection(stream, cancellationToken))
            {
                _logger.LogWarning("FINS接続確立に失敗しました");
                return;
            }

            while (!cancellationToken.IsCancellationRequested && client.Connected)
            {
                // 領域長フィールドに基づき 1 フレームを完全に読み取る（分割受信対応）
                var frame = await ReadFinsTcpFrameAsync(stream, cancellationToken);
                if (frame == null) break;

                var response = ProcessFinsTcpFrame(frame);
                if (response.Length > 0)
                {
                    await stream.WriteAsync(response, cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FINSクライアント処理中にエラーが発生しました");
        }
        finally
        {
            lock (_clientNodes)
            {
                _clientNodes.Remove(stream);
            }
        }
    }

    private async Task<bool> HandleFINSConnection(NetworkStream stream, CancellationToken cancellationToken)
    {
        try
        {
            // 接続要求は 20 バイト固定 (#156):
            // FINS(4) + 領域長=12(4, BE) + コマンド=0(4, BE) + エラー=0(4, BE) + クライアントノード(4, BE)
            // 分割受信に備え完全に読み取る。
            var buffer = await ReadExactlyAsync(stream, 20, cancellationToken);

            if (buffer != null &&
                buffer[0] == 0x46 && buffer[1] == 0x49 &&
                buffer[2] == 0x4E && buffer[3] == 0x53) // "FINS"
            {
                // クライアントノードアドレスは 4 バイト big-endian（実体は下位 1 バイト）(#156)
                var clientNodeAddress = buffer[19];

                lock (_clientNodes)
                {
                    _clientNodes[stream] = clientNodeAddress;
                }

                // FINS/TCP 接続応答 (24 バイト) (#156)
                // FINS(4) + 領域長=16(4) + コマンド=1(4) + エラー=0(4) + クライアントノード(4, BE) + サーバノード(4, BE)
                var serverNodeAddress = _nextNodeAddress;
                var response = new byte[]
                {
                    0x46, 0x49, 0x4E, 0x53, // "FINS"
                    0x00, 0x00, 0x00, 0x10, // 領域長 = Command(4)+Error(4)+Data(8)
                    0x00, 0x00, 0x00, 0x01, // Command = 0x00000001 (connection response)
                    0x00, 0x00, 0x00, 0x00, // Error code (success)
                    0x00, 0x00, 0x00, clientNodeAddress, // クライアントノード (4 バイト BE)
                    0x00, 0x00, 0x00, serverNodeAddress  // サーバノード (4 バイト BE)
                };

                await stream.WriteAsync(response, cancellationToken);
                // 1 接続ごとの追跡なので Debug (#99)。
                _logger.LogDebug("FINSクライアント（ノード: {NodeAddress:X2}）が接続されました", clientNodeAddress);
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FINS接続処理中にエラーが発生しました");
            return false;
        }
    }

    /// <summary>
    /// FINS/TCP フレームを領域長フィールドに基づいて完全に読み取る（分割受信対応）。
    /// </summary>
    private static async Task<byte[]?> ReadFinsTcpFrameAsync(NetworkStream stream, CancellationToken cancellationToken = default)
    {
        var prefix = await ReadExactlyAsync(stream, 8, cancellationToken);
        if (prefix == null || prefix.Length < 8) return null;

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
    /// </summary>
    private static async Task<byte[]?> ReadExactlyAsync(NetworkStream stream, int count, CancellationToken cancellationToken = default)
    {
        var buffer = new byte[count];
        var total = 0;
        while (total < count)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(total, count - total), cancellationToken);
            if (n <= 0) break;
            total += n;
        }
        return total == count ? buffer : null;
    }

    /// <summary>
    /// TCP フレーム (TCP ヘッダ 16 + FINS フレーム) を処理し、TCP 応答フレームを返す (#156)。
    /// FINS フレームの解析・応答生成は UDP と共通 (<see cref="ProcessFinsFrame"/>)。
    /// </summary>
    private byte[] ProcessFinsTcpFrame(byte[] request)
    {
        try
        {
            if (request.Length < TcpHeaderLength + 12)
                return WrapFinsTcpFrame(CreateFinsErrorResponseFrame(0x01, 0x01)); // フレーム長異常

            // TCP ヘッダの "FINS" マジック確認
            if (request[0] != 0x46 || request[1] != 0x49 ||
                request[2] != 0x4E || request[3] != 0x53)
            {
                return WrapFinsTcpFrame(CreateFinsErrorResponseFrame(0x01, 0x02)); // フレーム異常
            }

            var finsResponse = ProcessFinsFrame(request, TcpHeaderLength, request.Length - TcpHeaderLength);
            return WrapFinsTcpFrame(finsResponse);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FINS要求処理中にエラーが発生しました");
            return WrapFinsTcpFrame(CreateFinsErrorResponseFrame(0x01, 0x03));
        }
    }

    /// <summary>
    /// FINS フレーム (ヘッダ 10 + コマンド + データ) を処理し、FINS 応答フレーム (12 + データ) を返す。
    /// TCP (offset 16) / UDP (offset 0) 共通の単一パーサ (#156)。
    /// </summary>
    private byte[] ProcessFinsFrame(byte[] frame, int offset, int length)
    {
        try
        {
            if (length < 12) return CreateFinsErrorResponseFrame(0x01, 0x01);

            var commandCode1 = frame[offset + 10];
            var commandCode2 = frame[offset + 11];

            return (commandCode1, commandCode2) switch
            {
                (0x01, 0x01) => ProcessFinsReadRequest(frame, offset, length),
                (0x01, 0x02) => ProcessFinsWriteRequest(frame, offset, length),
                _ => CreateFinsErrorResponseFrame(0x01, 0x01) // 未サポートコマンド
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FINS フレーム処理中にエラーが発生しました");
            return CreateFinsErrorResponseFrame(0x01, 0x03);
        }
    }

    private byte[] ProcessFinsReadRequest(byte[] frame, int offset, int length)
    {
        if (length < 18) return CreateFinsErrorResponseFrame(0x01, 0x01);

        try
        {
            var memoryAreaCode = frame[offset + 12];
            var address = (ushort)((frame[offset + 13] << 8) | frame[offset + 14]);
            var itemCount = (ushort)((frame[offset + 16] << 8) | frame[offset + 17]);

            var deviceType = GetDeviceTypeFromMemoryArea(memoryAreaCode);

            // 他プロトコルと同じく応答が ushort 応答長相当 (65535 バイト) に収まる
            // 点数までとし、超える要求は丸めず長異常で拒否する (#177)
            if (itemCount > MaxUshortWordCount)
            {
                _logger.LogWarning("FINS読み出し点数超過: 宣言 {ItemCount} 語 (上限 {Max})", itemCount, MaxUshortWordCount);
                return CreateFinsErrorResponseFrame(0x01, 0x01);
            }

            var responseData = new List<byte>();

            // 指定されたメモリ領域からデータを読み取り
            for (int i = 0; i < itemCount; i++)
            {
                var plcAddress = new DeviceAddress(deviceType, address + i, 1);
                // 保存値を 2 バイトへ正規化してから、メモリ側 little-endian を
                // ワイヤ用 big-endian 語列へ (#85 / #177)
                responseData.AddRange(SwapWords(NormalizeToWord(GetDeviceValue(plcAddress))));
            }

            return CreateFinsSuccessResponseFrame(frame, offset, responseData.ToArray());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FINS読み取り処理中にエラーが発生しました");
            return CreateFinsErrorResponseFrame(0x01, 0x03);
        }
    }

    private byte[] ProcessFinsWriteRequest(byte[] frame, int offset, int length)
    {
        if (length < 18) return CreateFinsErrorResponseFrame(0x01, 0x01);

        try
        {
            var memoryAreaCode = frame[offset + 12];
            var address = (ushort)((frame[offset + 13] << 8) | frame[offset + 14]);
            var itemCount = (ushort)((frame[offset + 16] << 8) | frame[offset + 17]);

            var deviceType = GetDeviceTypeFromMemoryArea(memoryAreaCode);
            var dataOffset = offset + 18;

            // #173: 宣言語数分のデータがフレームに揃っていない場合は
            // 一切書き込まずデータ長異常 (MRC/SRC 長異常) を返す
            if (itemCount * 2 > length - 18)
            {
                _logger.LogWarning("FINS書き込みデータ語数不足: 宣言 {ItemCount} 語, データ {Available} 語", itemCount, Math.Max(0, (length - 18) / 2));
                return CreateFinsErrorResponseFrame(0x01, 0x01);
            }

            // 指定されたメモリ領域にデータを書き込み
            for (int i = 0; i < itemCount; i++)
            {
                var plcAddress = new DeviceAddress(deviceType, address + i, 1);
                // ワイヤ上の big-endian 語列をメモリ側 little-endian へ (#85)
                var data = SwapWords(new byte[] { frame[dataOffset], frame[dataOffset + 1] });
                SetDeviceValue(plcAddress, data);
                dataOffset += 2;
            }

            return CreateFinsSuccessResponseFrame(frame, offset, Array.Empty<byte>());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FINS書き込み処理中にエラーが発生しました");
            return CreateFinsErrorResponseFrame(0x01, 0x03);
        }
    }

    private string GetDeviceTypeFromMemoryArea(byte memoryAreaCode)
    {
        return memoryAreaCode switch
        {
            0xb0 => "IO",   // 入出力リレー(チャネルI/O)
            0xb1 => "WR",   // 内部補助リレー
            0xb2 => "HR",   // 保持リレー
            0xb3 => "AR",   // 補助記憶リレー
            0x09 => "TS",   // タイマアップフラグ/カウンタアップフラグ
            0x89 => "TN",   // タイマ現在値/カウンタ現在値
            0x82 => "DM",   // データメモリ
            0x98 => "EM",   // 拡張メモリ(カレント)
            0xa0 => "EB",   // 拡張メモリ(バンク指定)
            0x06 => "TKB",  // タスクフラグ(ビット)
            0x46 => "TKS",  // タスクフラグ(ステータス)
            0xdc => "IR",   // インデックスレジスタ
            0xbc => "DR",   // データレジスタ
            // 後方互換性のため
            0x31 => "W",    // WR領域
            0x32 => "H",    // HR領域
            0x33 => "A",    // AR領域
            _ => "DM"        // デフォルト
        };
    }

    /// <summary>
    /// 要求 FINS フレームのルーティングアドレスを交換してエコーした成功応答フレーム (12 + データ) を組み立てる。
    /// </summary>
    private static byte[] CreateFinsSuccessResponseFrame(byte[] originalRequest, int offset, byte[] data)
    {
        var response = new List<byte>(12 + data.Length);
        BuildFinsResponseHeader(response, originalRequest, offset);
        response.AddRange(data);
        return response.ToArray();
    }

    /// <summary>FINS 応答フレーム (12 バイト、MRC/SRC 指定) を組み立てる。</summary>
    private static byte[] CreateFinsErrorResponseFrame(byte mainResponseCode, byte subResponseCode)
    {
        var response = new List<byte>(12);
        response.Add(0xC0); // ICF (応答)
        response.Add(0x00); // RSV
        response.Add(0x02); // GCT
        response.AddRange(new byte[] { 0x00, 0x00, 0x00 });       // DNA, DA1, DA2
        response.AddRange(new byte[] { 0x01, 0x00, 0x00 });       // SNA, SA1, SA2
        response.Add(0x00);                                       // SID
        response.Add(mainResponseCode);                           // MRC
        response.Add(subResponseCode);                            // SRC
        return response.ToArray();
    }

    /// <summary>
    /// FINS 応答フレームヘッダ (12 バイト) を要求からエコーして組み立てる。
    /// 要求の SNA/SA1/SA2 を DNA/DA1/DA2 に、DNA/DA1/DA2 を SNA/SA1/SA2 に交換し、SID を返す。
    /// </summary>
    private static void BuildFinsResponseHeader(List<byte> response, byte[] originalRequest, int offset)
    {
        response.Add(0xC0); // ICF (応答)
        response.Add(0x00); // RSV
        response.Add(0x02); // GCT
        response.Add(originalRequest[offset + 6]); // DNA (元の送信元)
        response.Add(originalRequest[offset + 7]); // DA1
        response.Add(originalRequest[offset + 8]); // DA2
        response.Add(originalRequest[offset + 3]); // SNA (元の宛先)
        response.Add(originalRequest[offset + 4]); // SA1
        response.Add(originalRequest[offset + 5]); // SA2
        response.Add(originalRequest[offset + 9]); // SID
        response.Add(0x00); // MRC (正常終了)
        response.Add(0x00); // SRC (正常終了)
    }

    /// <summary>
    /// FINS フレームを標準 FINS/TCP ヘッダでくるむ (#156):
    /// "FINS"(4) + 領域長(4, BE) + コマンド=2(4, BE) + エラー=0(4, BE) + FINS フレーム。
    /// </summary>
    private static byte[] WrapFinsTcpFrame(byte[] finsFrame)
    {
        var response = new byte[TcpHeaderLength + finsFrame.Length];
        response[0] = 0x46; response[1] = 0x49; response[2] = 0x4E; response[3] = 0x53; // "FINS"
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(4, 4), (uint)(8 + finsFrame.Length)); // 領域長 = Command(4)+Error(4)+FINS フレーム
        BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(8, 4), 2); // Command = FINS フレーム送受信
        // response[12..16] はエラーコード 0（正常）
        finsFrame.CopyTo(response, TcpHeaderLength);
        return response;
    }

    /// <summary>
    /// 16bit 語内のバイト順を little-endian ⇄ big-endian に交換する（自己逆写像）(#85)。
    /// FINS のワイヤは語単位ビッグエンディアン、メモリ側は既定リトルエンディアン。
    /// </summary>
    private static byte[] SwapWords(byte[] bytes)
        => ByteOrderConverter.ApplyToNewArray(bytes, ByteOrder.LittleEndianWordSwap);

    /// <summary>
    /// サポートされているデバイスの一覧を取得
    /// </summary>
    public IReadOnlyDictionary<string, byte> GetSupportedDevices()
    {
        return new Dictionary<string, byte>
        {
            ["IO"] = 0xb0,   // 入出力リレー(チャネルI/O)
            ["WR"] = 0xb1,   // 内部補助リレー
            ["HR"] = 0xb2,   // 保持リレー
            ["AR"] = 0xb3,   // 補助記憶リレー
            ["TS"] = 0x09,   // タイマアップフラグ/カウンタアップフラグ
            ["CS"] = 0x09,   // タイマアップフラグ/カウンタアップフラグ (TSと同じ)
            ["TN"] = 0x89,   // タイマ現在値/カウンタ現在値
            ["CN"] = 0x89,   // タイマ現在値/カウンタ現在値 (TNと同じ)
            ["DM"] = 0x82,   // データメモリ
            ["EM"] = 0x98,   // 拡張メモリ(カレント)
            ["EB"] = 0xa0,   // 拡張メモリ(バンク指定)
            ["TKB"] = 0x06,  // タスクフラグ(ビット)
            ["TKS"] = 0x46,  // タスクフラグ(ステータス)
            ["IR"] = 0xdc,   // インデックスレジスタ
            ["DR"] = 0xbc,   // データレジスタ
            ["W"] = 0x31,    // WR領域 (標準デバイス)
            ["H"] = 0x32,    // HR領域 (標準デバイス)
            ["A"] = 0x33,    // AR領域 (標準デバイス)
            ["C"] = 0x09     // カウンタ (TS/CSと同じ、標準デバイス)
        };
    }
}
