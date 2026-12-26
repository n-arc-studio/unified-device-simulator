namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// 起動要求のポートが既に他のシミュレータ（または別プロセス）へ割り当てられている場合の例外。
/// REST API では <c>409 Conflict</c> へ変換される。
/// </summary>
public sealed class SimulatorEndpointInUseException : InvalidOperationException
{
    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="message">エラーメッセージ</param>
    public SimulatorEndpointInUseException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="message">エラーメッセージ</param>
    /// <param name="inner">原因となった例外</param>
    public SimulatorEndpointInUseException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
