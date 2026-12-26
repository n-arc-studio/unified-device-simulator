namespace UnifiedDeviceSimulator.Core;

using Microsoft.Extensions.Logging;

/// <summary>
/// PLC通信のインターフェース
/// </summary>
public interface IDeviceProtocol
{
    /// <summary>
    /// プロトコル名
    /// </summary>
    string ProtocolName { get; }

    /// <summary>
    /// デフォルトポート番号
    /// </summary>
    int DefaultPort { get; }

    /// <summary>
    /// ロガー
    /// </summary>
    ILogger Logger { get; }

    /// <summary>
    /// TCP接続を開始します
    /// </summary>
    Task<bool> ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default);

    /// <summary>
    /// UDP接続を開始します
    /// </summary>
    Task<bool> ConnectUdpAsync(string ipAddress, int port, CancellationToken cancellationToken = default);

    /// <summary>
    /// 接続を切断します
    /// </summary>
    Task DisconnectAsync();

    /// <summary>
    /// PLCからデータを読み取ります
    /// </summary>
    Task<DeviceData?> ReadAsync(DeviceAddress address, CancellationToken cancellationToken = default);

    /// <summary>
    /// PLCにデータを書き込みます
    /// </summary>
    Task<bool> WriteAsync(DeviceAddress address, byte[] data, CancellationToken cancellationToken = default);

    /// <summary>    /// PLC からデータを読み取り、成功可否・データ・PLC から返されたエラーコードを含む結果を返します (#22)。
    /// </summary>
    Task<DeviceReadResult> ReadWithResultAsync(DeviceAddress address, CancellationToken cancellationToken = default);

    /// <summary>
    /// PLC にデータを書き込み、成功可否・PLC から返されたエラーコードを含む結果を返します (#22)。
    /// </summary>
    Task<DeviceWriteResult> WriteWithResultAsync(DeviceAddress address, byte[] data, CancellationToken cancellationToken = default);

    /// <summary>    /// 複数のデバイスからデータを読み取ります
    /// </summary>
    Task<IEnumerable<DeviceData>> ReadMultipleAsync(IEnumerable<DeviceAddress> addresses, CancellationToken cancellationToken = default);

    /// <summary>
    /// 複数のデバイスにデータを書き込みます
    /// </summary>
    Task<bool> WriteMultipleAsync(IEnumerable<(DeviceAddress Address, byte[] Data)> data, CancellationToken cancellationToken = default);

    /// <summary>
    /// アドレス文字列をこのプロトコルの <see cref="DeviceAddress"/> に変換します (#45)。
    /// パース責任は各プロトコル実装に持たせます（例: "D100" / "40001" / "DB1.DBD0"）。
    /// </summary>
    /// <param name="addressString">アドレス文字列</param>
    /// <returns>解析されたアドレス</returns>
    /// <exception cref="ArgumentException">アドレス文字列が不正な場合</exception>
    DeviceAddress ParseAddress(string addressString);

    /// <summary>
    /// 接続状態を取得します
    /// </summary>
    bool IsConnected { get; }
}

/// <summary>
/// PLCシミュレータのインターフェース
/// </summary>
public interface IDeviceSimulator
{
    /// <summary>
    /// サポートしているプロトコル
    /// </summary>
    IDeviceProtocol Protocol { get; }

    /// <summary>
    /// ロガー
    /// </summary>
    ILogger Logger { get; }

    /// <summary>
    /// TCP接続でシミュレータを開始します
    /// </summary>
    Task StartAsync(int port, CancellationToken cancellationToken = default);

    /// <summary>
    /// UDP接続でシミュレータを開始します
    /// </summary>
    Task StartUdpAsync(int port, CancellationToken cancellationToken = default);

    /// <summary>
    /// TCP/UDP両方でシミュレータを開始します
    /// </summary>
    Task StartBothAsync(int tcpPort, int udpPort, CancellationToken cancellationToken = default);

    /// <summary>
    /// シミュレータを停止します
    /// </summary>
    Task StopAsync();

    /// <summary>
    /// デバイス値を設定します（シミュレーション用）
    /// </summary>
    void SetDeviceValue(DeviceAddress address, byte[] value);

    /// <summary>
    /// デバイス値を取得します（シミュレーション用）
    /// </summary>
    byte[]? GetDeviceValue(DeviceAddress address);

    /// <summary>
    /// シミュレータの実行状態
    /// </summary>
    bool IsRunning { get; }
}
