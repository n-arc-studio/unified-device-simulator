# UnifiedDeviceSimulator

[![NuGet](https://img.shields.io/nuget/v/UnifiedDeviceSimulator.svg)](https://www.nuget.org/packages/UnifiedDeviceSimulator/)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

[日本語](./README.md) / **English**

An industrial device simulator and protocol client library for Mitsubishi MC, Omron FINS,
Keyence SLMP and Modbus TCP.

```bash
dotnet add package UnifiedDeviceSimulator
```

## What is inside

| Assembly | Contents |
| --- | --- |
| `UnifiedDeviceSimulator.Core` | Shared abstractions (`IDeviceSimulator`, `DeviceAddress`, ...) |
| `UnifiedDeviceSimulator.Simulators` | Device simulators |
| `UnifiedDeviceSimulator.Protocols.Mitsubishi` | MC Protocol client |
| `UnifiedDeviceSimulator.Protocols.Omron` | FINS client |
| `UnifiedDeviceSimulator.Protocols.Keyence` | SLMP client |
| `UnifiedDeviceSimulator.Protocols.Modbus` | Modbus TCP client |

The Web GUI, REST API, persistence and OPC UA exposure layer are the server-side parts and are
not shipped in the package.

## Usage

```csharp
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;

// Start a simulator and preload D0
var simulator = new MitsubishiMCSimulator();
simulator.SetDeviceValue(new DeviceAddress("D", 0, 1), BitConverter.GetBytes((short)1234));
await simulator.StartAsync(5000);

// Read it from a client
var client = new MitsubishiMCProtocol();
await client.ConnectAsync("127.0.0.1", 5000);

var data = await client.ReadAsync(new DeviceAddress("D", 0, 1));
Console.WriteLine($"D0 = {data.GetValue<short>()}");  // 1234

await client.WriteAsync(new DeviceAddress("D", 1, 1), BitConverter.GetBytes((short)5678));
await client.DisconnectAsync();
```

Simulator and client can run in separate processes, so the simulator works as a stand-in for
real hardware.

## License

[MIT](../LICENSE) © n-arc-studio
