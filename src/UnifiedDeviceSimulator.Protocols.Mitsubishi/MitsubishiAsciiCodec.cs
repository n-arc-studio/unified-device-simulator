using System.Globalization;
using System.Text;

namespace UnifiedDeviceSimulator.Protocols.Mitsubishi;

/// <summary>
/// MC プロトコル Ethernet 3E フレーム ASCII 型のエンコード/デコードを提供します (#20, #155)。
/// クライアント要求生成とシミュレータ解析/応答生成で同一のフォーマットを共有します。
///
/// Ethernet 3E ASCII 型は Ethernet 3E バイナリフレームを 16 進 ASCII 化したもの
/// (シリアル 3E 方言の "5000"/"D000 + 英字デバイスコード" とはレイアウトが異なる)。
///
/// 要求レイアウト (すべて大文字 16 進 ASCII 文字。数値はリトルエンディアンバイト順の 16 進表現):
///   "D000"(4) + net(2) + station(2) + moduleIO(4) + cpu(2) + dataLen(4) + command
///   command = cmd(4) + subCmd(4) + seriesNo(4) + count(4) + deviceCode(2) + deviceNumber(6) + [data(16進ASCII)]
///
/// 応答レイアウト:
///   "D001"(4) + net(2) + station(2) + moduleIO(4) + cpu(2) + dataLen(4) + errCode(4) + [data(16進ASCII)]
/// </summary>
public static class MitsubishiAsciiCodec
{
    public const string RequestSubHeader = "D000";
    public const string ResponseSubHeader = "D001";

    /// <summary>pymcprotocol 等が話すシリアル 3E ASCII 型の要求サブヘッダ (受理対象、#155)。</summary>
    public const string PmcRequestSubHeader = "5000";

    /// <summary>ASCII デバイスコード 2 文字 ("D*" / "SM" 形式) → バイナリデバイスコード変換表 (#155)。</summary>
    private static readonly Dictionary<string, byte> AsciiDeviceCodeMap = new(StringComparer.Ordinal)
    {
        { "X*", 0x9C }, { "Y*", 0x9D }, { "M*", 0x90 }, { "SM", 0x91 }, { "L*", 0x92 },
        { "F*", 0x93 }, { "V*", 0x94 }, { "C*", 0x96 }, { "S*", 0x98 }, { "B*", 0xA0 },
        { "SB", 0xA1 }, { "SS", 0x99 }, { "SC", 0x9A }, { "SN", 0x9B }, { "TS", 0xC1 },
        { "TC", 0xC0 }, { "TN", 0xC2 }, { "CS", 0xC4 }, { "CC", 0xC3 }, { "CN", 0xC5 },
        { "D*", 0xA8 }, { "SD", 0xA9 }, { "W*", 0xB4 }, { "SW", 0xB5 }, { "Z*", 0xCC },
        { "R*", 0xAF }, { "ZR", 0xB0 },
    };

    // 固定ヘッダの構成 (文字数)。16 進 ASCII なのでバイナリ 9 バイト = 18 文字。
    private const int SubHeaderLength = 4;
    private const int NetOffset = 4;
    private const int StationOffset = 6;
    private const int ModuleIOOffset = 8;
    private const int CpuOffset = 12;

    // 応答・要求共通: データ長フィールドのオフセット (net(2)+station(2)+moduleIO(4)+cpu(2) の後)
    private const int DataLenOffset = 14;

    // 要求コマンド領域のオフセット (= 固定ヘッダ長)
    private const int ReqCommandOffset = 18;

    // 応答のオフセット (文字数)
    private const int RespErrCodeOffset = 18; // 固定ヘッダ 18 の直後が終了コード
    private const int RespErrCodeLength = 4;
    private const int RespMinLength = RespErrCodeOffset + RespErrCodeLength; // 22

    /// <summary>応答の固定ヘッダ長（ペイロード前の文字数）。TCP フレーム境界判定に使用 (#26)。</summary>
    public const int ResponseHeaderLength = ReqCommandOffset; // 18

    /// <summary>応答の最小長（文字数、終了コードまで）。応答フレーム妥当性判定に使用 (#155)。</summary>
    public const int RespMinLengthPublic = RespMinLength; // 22

    /// <summary>Ethernet 3E 要求ヘッダのルーチン情報 (ネットワーク番号 / 局番号 / ユニットI/O番号 / CPU番号)。</summary>
    public readonly record struct RequestHeader(byte Network, byte Station, ushort ModuleIO, byte Cpu);

    /// <summary>既定の応答ヘッダ (要求を解析できなかった場合のフォールバック)。</summary>
    public static readonly RequestHeader DefaultHeader = new(0x00, 0xFF, 0x03FF, 0x00);

    /// <summary>
    /// Ethernet 3E ASCII バッチ読み出し要求フレームを生成します。
    /// </summary>
    public static byte[] BuildReadRequest(MitsubishiPLCSeriesInfo info, ushort subCommand, int deviceNumber, byte deviceCode, int count)
    {
        var command = BuildCommandFrame(0x0401, subCommand, deviceNumber, deviceCode, count, null);
        return BuildRequestFrame(info, command);
    }

    /// <summary>
    /// Ethernet 3E ASCII バッチ書き込み要求フレームを生成します。
    /// </summary>
    public static byte[] BuildWriteRequest(MitsubishiPLCSeriesInfo info, ushort subCommand, int deviceNumber, byte deviceCode, int count, byte[] data)
    {
        var command = BuildCommandFrame(0x1401, subCommand, deviceNumber, deviceCode, count, Convert.ToHexString(data));
        return BuildRequestFrame(info, command);
    }

    private static string BuildCommandFrame(ushort command, ushort subCommand, int deviceNumber, byte deviceCode, int count, string? dataHex)
    {
        // バイナリ 3E と同じフィールド順: cmd / subCmd / series / count / code / headNo(3B LE)
        var numberLE = BitConverter.GetBytes(deviceNumber); // 3 バイト目のみ使用
        var sb = new StringBuilder();
        sb.Append(command.ToString("X4", CultureInfo.InvariantCulture));
        sb.Append(subCommand.ToString("X4", CultureInfo.InvariantCulture));
        sb.Append("0000"); // series No. (ブロック順 number; 3E では常に 0)
        sb.Append(count.ToString("X4", CultureInfo.InvariantCulture));
        sb.Append(deviceCode.ToString("X2", CultureInfo.InvariantCulture));
        sb.Append($"{numberLE[0]:X2}{numberLE[1]:X2}{numberLE[2]:X2}");
        sb.Append(dataHex);
        return sb.ToString();
    }

    private static byte[] BuildRequestFrame(MitsubishiPLCSeriesInfo info, string command)
    {
        var sb = new StringBuilder();
        sb.Append(RequestSubHeader);
        sb.Append($"{info.NetworkNumber:X2}");
        sb.Append($"{info.StationNumber:X2}");
        AppendUInt16LE(sb, info.ModuleIONumber);
        sb.Append($"{info.MultiDropStationNumber:X2}");
        sb.Append(command.Length.ToString("X4", CultureInfo.InvariantCulture));
        sb.Append(command);
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Ethernet 3E ASCII 要求フレームを解析します。
    /// </summary>
    /// <param name="header">応答エコーバック用ヘッダ信息 (解析失敗時は <see cref="DefaultHeader"/>)。</param>
    public static bool TryParseRequest(byte[] frame, int length, out ushort command, out ushort subCommand, out int deviceNumber, out byte deviceCode, out int count, out byte[] data, out RequestHeader header)
    {
        command = 0;
        subCommand = 0;
        deviceNumber = 0;
        deviceCode = 0;
        count = 0;
        data = Array.Empty<byte>();
        header = DefaultHeader;

        if (length < ReqCommandOffset)
        {
            return false;
        }

        var text = Encoding.ASCII.GetString(frame, 0, length);

        if (!TryParseHex(text, NetOffset, 2, out var network) ||
            !TryParseHex(text, StationOffset, 2, out var station) ||
            !TryParseUInt16LE(text, ModuleIOOffset, out var moduleIO) ||
            !TryParseHex(text, CpuOffset, 2, out var cpu))
        {
            return false;
        }

        header = new RequestHeader(network, station, moduleIO, cpu);

        // pymcprotocol 等の話すシリアル 3E ASCII 型 (サブヘッダ "5000") の変種も受理 (#155)。
        // timer(4) + cmd(4) + subCmd(4) + code(2 文字, "D*" 形式) + number(6 10進) + count(4 16進) + [data]
        if (text.StartsWith(PmcRequestSubHeader, StringComparison.Ordinal))
        {
            return TryParsePmcVariant(text, out command, out subCommand, out deviceNumber, out deviceCode, out count, out data);
        }

        // 固定ヘッダ(18) + cmd(4) + subCmd(4) + series(4) + count(4) + code(2) + number(6) = 38 文字
        if (length < ReqCommandOffset + 24 ||
            !text.StartsWith(RequestSubHeader, StringComparison.Ordinal))
        {
            return false;
        }

        // コマンド (4桁 16進)
        if (!ushort.TryParse(text.Substring(ReqCommandOffset, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out command))
        {
            return false;
        }

        // サブコマンド (4桁 16進)
        if (!ushort.TryParse(text.Substring(ReqCommandOffset + 4, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out subCommand))
        {
            return false;
        }

        // series No. (4桁 16進) は検証のみで使用可
        if (!ushort.TryParse(text.Substring(ReqCommandOffset + 8, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
        {
            return false;
        }

        // 点数 (4桁 16進)
        if (!int.TryParse(text.Substring(ReqCommandOffset + 12, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out count))
        {
            return false;
        }

        // デバイスコード (2桁 16進)
        if (!byte.TryParse(text.Substring(ReqCommandOffset + 16, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out deviceCode))
        {
            return false;
        }

        // 先頭デバイス番号 (3バイト LE の 16 進 6 文字)
        if (!TryParseInt24LE(text, ReqCommandOffset + 18, out deviceNumber))
        {
            return false;
        }

        // 書き込みデータの残り (16進 ASCII)
        var dataPos = ReqCommandOffset + 24;
        if (dataPos < text.Length)
        {
            var dataHex = text.Substring(dataPos);
            if (dataHex.Length % 2 != 0)
            {
                return false;
            }

            try
            {
                data = Convert.FromHexString(dataHex);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 要求ヘッダを Ethernet 3E ASCII 応答ヘッダ (16 進 ASCII 8 文字) に変換します。
    /// </summary>
    private static string BuildHeaderAscii(RequestHeader header)
    {
        var sb = new StringBuilder();
        sb.Append($"{header.Network:X2}");
        sb.Append($"{header.Station:X2}");
        AppendUInt16LE(sb, header.ModuleIO);
        sb.Append($"{header.Cpu:X2}");
        return sb.ToString();
    }

    /// <summary>
    /// 正常応答フレームを生成します。応答ヘッダは要求からのエコーバック値を使用します (#155)。
    /// </summary>
    public static byte[] BuildSuccessResponse(byte[] data, RequestHeader header = default)
    {
        var payload = $"0000{Convert.ToHexString(data)}"; // errCode(0) + data
        return BuildResponseFrame(payload, header);
    }

    /// <summary>
    /// エラー応答フレームを生成します。応答ヘッダは要求からのエコーバック値を使用します (#155)。
    /// </summary>
    public static byte[] BuildErrorResponse(ushort errorCode, RequestHeader header = default)
    {
        return BuildResponseFrame($"{errorCode:X4}", header);
    }

    private static byte[] BuildResponseFrame(string payload, RequestHeader header)
    {
        if (header == default)
        {
            header = DefaultHeader;
        }

        var sb = new StringBuilder();
        sb.Append(ResponseSubHeader);
        sb.Append(BuildHeaderAscii(header));
        sb.Append(payload.Length.ToString("X4", CultureInfo.InvariantCulture)); // 応答データ長（文字数）
        sb.Append(payload);
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Ethernet 3E ASCII 応答からエラーコードを取得します (0 は正常、解析不能は 0xFFFF)。
    /// </summary>
    public static ushort ParseResponseErrorCode(byte[] frame, int length)
    {
        if (length < RespMinLength)
        {
            return 0xFFFF;
        }

        var text = Encoding.ASCII.GetString(frame, 0, length);
        if (!text.StartsWith(ResponseSubHeader, StringComparison.Ordinal))
        {
            return 0xFFFF;
        }

        if (!ushort.TryParse(text.Substring(RespErrCodeOffset, RespErrCodeLength), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var errorCode))
        {
            return 0xFFFF;
        }

        return errorCode;
    }

    /// <summary>
    /// Ethernet 3E ASCII 応答からデータ部 (16進 ASCII をデコード) を取得します。
    /// </summary>
    public static byte[] ParseResponseData(byte[] frame, int length)
    {
        if (length <= RespMinLength)
        {
            return Array.Empty<byte>();
        }

        var text = Encoding.ASCII.GetString(frame, 0, length);
        var dataHex = text.Substring(RespMinLength);
        if (dataHex.Length % 2 != 0)
        {
            return Array.Empty<byte>();
        }

        try
        {
            return Convert.FromHexString(dataHex);
        }
        catch (FormatException)
        {
            return Array.Empty<byte>();
        }
    }

    /// <summary>
    /// Ethernet 3E ASCII フレームヘッダからペイロード長 (文字数) を解析します。TCP ストリーム上のフレーム境界判定に使用します (#26)。
    /// 要求 (サブヘッダ "D000")・応答 (サブヘッダ "D001") のいずれでも、オフセット 14 の 4 文字 (16 進) がペイロード長です。
    /// ヘッダは <see cref="ResponseHeaderLength"/> 文字以上必要です。
    /// </summary>
    public static bool TryParseDataLength(byte[] header, int headerLength, out int dataLength)
    {
        dataLength = 0;
        if (headerLength < ResponseHeaderLength)
        {
            return false;
        }

        var text = Encoding.ASCII.GetString(header, 0, ResponseHeaderLength);
        if (!text.StartsWith(RequestSubHeader, StringComparison.Ordinal) &&
            !text.StartsWith(ResponseSubHeader, StringComparison.Ordinal) &&
            !text.StartsWith(PmcRequestSubHeader, StringComparison.Ordinal))
        {
            return false;
        }

        return int.TryParse(text.Substring(DataLenOffset, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out dataLength);
    }

    /// <summary>
    /// pymcprotocol 系シリアル 3E ASCII 要求 (サブヘッダ "5000") を解析します (#155)。
    /// コマンド領域: timer(4) + cmd(4) + subCmd(4) + code(2 文字) + number(6 10進) + count(4 16進) + [data(16進ASCII)]。
    /// 応答は Ethernet 3E ASCII ("D001") で返す (pymcprotocol は応答サブヘッダを検査しない)。
    /// </summary>
    private static bool TryParsePmcVariant(string text, out ushort command, out ushort subCommand, out int deviceNumber, out byte deviceCode, out int count, out byte[] data)
    {
        command = 0;
        subCommand = 0;
        deviceNumber = 0;
        deviceCode = 0;
        count = 0;
        data = Array.Empty<byte>();

        // 固定ヘッダ(18) + timer(4) + cmd(4) + subCmd(4) + code(2) + number(6) + count(4) = 42 文字
        if (text.Length < ReqCommandOffset + 24)
        {
            return false;
        }

        var pos = ReqCommandOffset + 4; // timer はスキップ
        if (!ushort.TryParse(text.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out command) ||
            !ushort.TryParse(text.Substring(pos + 4, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out subCommand))
        {
            return false;
        }

        var codeText = text.Substring(pos + 8, 2);
        if (!AsciiDeviceCodeMap.TryGetValue(codeText, out deviceCode))
        {
            return false;
        }

        // デバイス番号は 10 進 6 文字 (#155: pymcprotocol は 10 進で送信)
        if (!int.TryParse(text.Substring(pos + 10, 6), NumberStyles.Integer, CultureInfo.InvariantCulture, out deviceNumber))
        {
            return false;
        }

        if (!int.TryParse(text.Substring(pos + 16, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out count))
        {
            return false;
        }

        var dataPos = pos + 20;
        if (dataPos < text.Length)
        {
            var dataHex = text.Substring(dataPos);
            if (dataHex.Length % 2 != 0)
            {
                return false;
            }

            try
            {
                data = Convert.FromHexString(dataHex);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParseHex(string text, int offset, int len, out byte value)
        => byte.TryParse(text.Substring(offset, len), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);

    /// <summary>16 進 ASCII 4 文字 (リトルエンディアンバイト順) を ushort に変換します。</summary>
    private static bool TryParseUInt16LE(string text, int offset, out ushort value)
    {
        value = 0;
        if (!TryParseHex(text, offset, 2, out var lo) || !TryParseHex(text, offset + 2, 2, out var hi))
        {
            return false;
        }

        value = (ushort)(lo | (hi << 8));
        return true;
    }

    /// <summary>16 進 ASCII 6 文字 (リトルエンディアンバイト順) を int (24bit) に変換します。</summary>
    private static bool TryParseInt24LE(string text, int offset, out int value)
    {
        value = 0;
        if (!TryParseHex(text, offset, 2, out var b0) ||
            !TryParseHex(text, offset + 2, 2, out var b1) ||
            !TryParseHex(text, offset + 4, 2, out var b2))
        {
            return false;
        }

        value = b0 | (b1 << 8) | (b2 << 16);
        return true;
    }

    /// <summary>ushort をリトルエンディアンバイト順の 16 進 ASCII 4 文字として追加します。</summary>
    private static void AppendUInt16LE(StringBuilder sb, ushort value)
    {
        var bytes = BitConverter.GetBytes(value);
        sb.Append($"{bytes[0]:X2}{bytes[1]:X2}");
    }
}
