namespace UnifiedDeviceSimulator.Core;

/// <summary>
/// PLC から返されるエラーコードと日本語メッセージの対応表を提供します (#22)。
/// MC プロトコルの主要エラーコードを網羅し、既知外のコードは 16 進表記で返します。
/// </summary>
public static class DeviceErrorCode
{
    /// <summary>正常（エラーなし）を示すコード</summary>
    public const ushort NoError = 0x0000;

    private static readonly Dictionary<ushort, string> Messages = new()
    {
        [0x0000] = "正常",
        [0xC050] = "フレーム異常",
        [0xC058] = "指定デバイスなし",
        [0xC059] = "データ長異常",
        [0xC05C] = "コマンド異常",
        [0xC070] = "その他エラー",
    };

    /// <summary>
    /// エラーコードに対応する日本語メッセージを取得します。既知でないコードは 16 進表記で返します。
    /// </summary>
    /// <param name="errorCode">PLC から返されたエラーコード</param>
    /// <returns>エラーの説明</returns>
    public static string GetMessage(ushort errorCode) =>
        Messages.TryGetValue(errorCode, out var message) ? message : $"エラーコード 0x{errorCode:X4}";
}

/// <summary>
/// PLC 読み取りの結果。成功可否・読み取ったデータ・PLC から返されたエラーコードを保持します (#22)。
/// </summary>
public sealed class DeviceReadResult
{
    /// <summary>読み取りが成功した場合 true</summary>
    public bool Success { get; init; }

    /// <summary>読み取ったデータ（成功時のみ設定）</summary>
    public byte[]? Data { get; init; }

    /// <summary>PLC から返されたエラーコード（0 は正常。通信失敗時は 0 で ErrorMessage に理由を記載）</summary>
    public ushort ErrorCode { get; init; }

    /// <summary>エラーの説明（PLC エラーコードのメッセージ、または通信失敗の理由）</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>成功結果を生成します。</summary>
    public static DeviceReadResult Ok(byte[] data) => new() { Success = true, Data = data, ErrorCode = DeviceErrorCode.NoError };

    /// <summary>PLC からエラーコードが返された結果を生成します。</summary>
    public static DeviceReadResult Error(ushort errorCode) => new()
    {
        Success = false,
        ErrorCode = errorCode,
        ErrorMessage = DeviceErrorCode.GetMessage(errorCode),
    };

    /// <summary>通信失敗（未接続・タイムアウト・不正フレーム等）の結果を生成します。</summary>
    public static DeviceReadResult CommunicationFailure(string message) => new()
    {
        Success = false,
        ErrorCode = DeviceErrorCode.NoError,
        ErrorMessage = message,
    };
}

/// <summary>
/// PLC 書き込みの結果。成功可否・PLC から返されたエラーコードを保持します (#22)。
/// </summary>
public sealed class DeviceWriteResult
{
    /// <summary>書き込みが成功した場合 true</summary>
    public bool Success { get; init; }

    /// <summary>PLC から返されたエラーコード（0 は正常。通信失敗時は 0 で ErrorMessage に理由を記載）</summary>
    public ushort ErrorCode { get; init; }

    /// <summary>エラーの説明（PLC エラーコードのメッセージ、または通信失敗の理由）</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>成功結果を生成します。</summary>
    public static DeviceWriteResult Ok() => new() { Success = true, ErrorCode = DeviceErrorCode.NoError };

    /// <summary>PLC からエラーコードが返された結果を生成します。</summary>
    public static DeviceWriteResult Error(ushort errorCode) => new()
    {
        Success = false,
        ErrorCode = errorCode,
        ErrorMessage = DeviceErrorCode.GetMessage(errorCode),
    };

    /// <summary>通信失敗（未接続・タイムアウト・不正フレーム等）の結果を生成します。</summary>
    public static DeviceWriteResult CommunicationFailure(string message) => new()
    {
        Success = false,
        ErrorCode = DeviceErrorCode.NoError,
        ErrorMessage = message,
    };
}
