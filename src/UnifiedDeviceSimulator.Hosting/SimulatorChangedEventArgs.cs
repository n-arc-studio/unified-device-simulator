namespace UnifiedDeviceSimulator.Hosting;

/// <summary>シミュレータの公開集合に変化が起きた契機 (#47)。</summary>
public enum SimulatorChangeKind
{
    /// <summary>シミュレータが起動した。</summary>
    Started,

    /// <summary>シミュレータが停止した。</summary>
    Stopped,
}

/// <summary>
/// <see cref="SimulatorManager.SimulatorsChanged"/> のイベント引数 (#47)。
/// OPC UA ゲートウェイのように「起動中のシミュレータ全体」を外部へ公開する側が購読する。
/// </summary>
/// <param name="Simulator">変化したシミュレータの情報。</param>
/// <param name="Kind">起動か停止か。</param>
public sealed record SimulatorChangedEventArgs(RunningSimulatorInfo Simulator, SimulatorChangeKind Kind);
