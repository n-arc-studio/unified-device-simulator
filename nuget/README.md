# UnifiedDeviceSimulator

[![NuGet](https://img.shields.io/nuget/v/UnifiedDeviceSimulator.svg)](https://www.nuget.org/packages/UnifiedDeviceSimulator/)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

**日本語** / [English](./README.en.md)

三菱 MC / オムロン FINS / キーエンス SLMP / Modbus TCP に対応した
産業デバイスシミュレータ＆接続クライアントのライブラリです。

```bash
dotnet add package UnifiedDeviceSimulator
```

## 同梱アセンブリ

| アセンブリ | 内容 |
| --- | --- |
| `UnifiedDeviceSimulator.Core` | 共通抽象（`IDeviceSimulator` / `DeviceAddress` など） |
| `UnifiedDeviceSimulator.Simulators` | デバイスシミュレータ |
| `UnifiedDeviceSimulator.Protocols.Mitsubishi` | MC Protocol クライアント |
| `UnifiedDeviceSimulator.Protocols.Omron` | FINS クライアント |
| `UnifiedDeviceSimulator.Protocols.Keyence` | SLMP クライアント |
| `UnifiedDeviceSimulator.Protocols.Modbus` | Modbus TCP クライアント |

Web GUI・REST API・永続化・OPC UA 公開レイヤはサーバー運用部分であり、パッケージには含まれません。

## 使い方

```csharp
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;

// シミュレータを起動して D0 に値を仕込む
var simulator = new MitsubishiMCSimulator();
simulator.SetDeviceValue(new DeviceAddress("D", 0, 1), BitConverter.GetBytes((short)1234));
await simulator.StartAsync(5000);

// 同じマシン上のクライアントから読む
var client = new MitsubishiMCProtocol();
await client.ConnectAsync("127.0.0.1", 5000);

var data = await client.ReadAsync(new DeviceAddress("D", 0, 1));
Console.WriteLine($"D0 = {data.GetValue<short>()}");  // 1234

await client.WriteAsync(new DeviceAddress("D", 1, 1), BitConverter.GetBytes((short)5678));
await client.DisconnectAsync();
```

シミュレータとクライアントは別プロセスでも動くため、実機の代わりに使えます。

## ライセンス

[MIT](../LICENSE) © n-arc-studio
