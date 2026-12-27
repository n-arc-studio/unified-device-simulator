using UnifiedDeviceSimulator.OpcUa;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;

// シミュレータ群を OPC UA で公開する起動ホスト (#47)。
// Docker / サービスとして常駐し、全プロトコルのデバイスを単一のアドレス空間に提供する。
// 公開は Web ホストと同じ OpcUaGateway を使う（OPC UA はシミュレータではなく公開レイヤ）。

var port = ReadIntEnv("OPCUA_PORT", 4840);
var range = ReadIntEnv("OPCUA_RANGE", 100);
var pkiRoot = Environment.GetEnvironmentVariable("OPCUA_PKI_ROOT");

var sources = new[]
{
    new SimulatorDeviceSource(
        "Mitsubishi",
        new MitsubishiMCSimulator(MitsubishiPLCSeries.QJ71E71_Binary_Station1),
        new[]
        {
            new DeviceDescriptor("D", true),
            new DeviceDescriptor("W", true),
            new DeviceDescriptor("M", false),
            new DeviceDescriptor("X", false),
            new DeviceDescriptor("Y", false),
        },
        range),
    new SimulatorDeviceSource(
        "Omron",
        new OmronFINSSimulator(),
        new[]
        {
            new DeviceDescriptor("DM", true),
            new DeviceDescriptor("W", true),
            new DeviceDescriptor("HR", true),
        },
        range),
    new SimulatorDeviceSource(
        "Modbus",
        new ModbusSimulator(),
        new[]
        {
            new DeviceDescriptor("4X", true),
            new DeviceDescriptor("3X", true),
            new DeviceDescriptor("0X", false),
            new DeviceDescriptor("1X", false),
        },
        range),
    new SimulatorDeviceSource(
        "Keyence",
        new KeyenceSLMPSimulator(),
        new[]
        {
            new DeviceDescriptor("R", true),
            new DeviceDescriptor("DM", true),
            new DeviceDescriptor("X", false),
            new DeviceDescriptor("Y", false),
        },
        range),
};

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => cts.Cancel();

var gateway = new OpcUaGateway();
foreach (var source in sources)
{
    gateway.Publish(source);
}

await gateway.StartAsync(port, pkiRoot, cts.Token);
Console.WriteLine($"OPC UA server started. Endpoint: {gateway.EndpointUrl}");

try
{
    // シグナルまで待機する。
    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
    // 終了シグナル。
}
finally
{
    Console.WriteLine("Shutting down OPC UA server...");
    await gateway.DisposeAsync();
}

return;

static int ReadIntEnv(string name, int fallback)
{
    var raw = Environment.GetEnvironmentVariable(name);
    return int.TryParse(raw, out var value) && value > 0 ? value : fallback;
}
