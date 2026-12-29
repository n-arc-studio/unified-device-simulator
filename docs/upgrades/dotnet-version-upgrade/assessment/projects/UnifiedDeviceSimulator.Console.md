# src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj

[← Back to the assessment index](../../assessment.md)

## Project Info

- **Current Target Framework:** net10.0✅
- **SDK-style**: True
- **Project Kind:** DotNetCoreApp
- **Dependencies**: 8
- **Dependants**: 2
- **Number of Files**: 4
- **Lines of Code**: 1207
- **Estimated LOC to modify**: 0+ (at least 0.0% of the project)

## Related Projects

**Depends on (8)** — projects this one references:

- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Core\UnifiedDeviceSimulator.Core.csproj](../projects/UnifiedDeviceSimulator.Core.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Hosting\UnifiedDeviceSimulator.Hosting.csproj](../projects/UnifiedDeviceSimulator.Hosting.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.OpcUa\UnifiedDeviceSimulator.OpcUa.csproj](../projects/UnifiedDeviceSimulator.OpcUa.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Protocols.Keyence\UnifiedDeviceSimulator.Protocols.Keyence.csproj](../projects/UnifiedDeviceSimulator.Protocols.Keyence.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Protocols.Mitsubishi\UnifiedDeviceSimulator.Protocols.Mitsubishi.csproj](../projects/UnifiedDeviceSimulator.Protocols.Mitsubishi.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Protocols.Modbus\UnifiedDeviceSimulator.Protocols.Modbus.csproj](../projects/UnifiedDeviceSimulator.Protocols.Modbus.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Protocols.Omron\UnifiedDeviceSimulator.Protocols.Omron.csproj](../projects/UnifiedDeviceSimulator.Protocols.Omron.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Simulators\UnifiedDeviceSimulator.Simulators.csproj](../projects/UnifiedDeviceSimulator.Simulators.md)

**Depended on by (2)** — projects that reference this one:

- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj](../projects/UnifiedDeviceSimulator.Web.md)
- [D:\source\repos\unified-device-simulator\tests\UnifiedDeviceSimulator.Tests\UnifiedDeviceSimulator.Tests.csproj](../projects/UnifiedDeviceSimulator.Tests.md)

## Dependency Graph

Legend:
📦 SDK-style project
⚙️ Classic project

```mermaid
flowchart TB
    subgraph upstream["Dependants (2)"]
        P6["<b>📦&nbsp;UnifiedDeviceSimulator.Tests.csproj</b><br/><small>net10.0</small>"]
        P11["<b>📦&nbsp;UnifiedDeviceSimulator.Web.csproj</b><br/><small>net10.0</small>"]
        click P6 "../projects/UnifiedDeviceSimulator.Tests.md"
        click P11 "../projects/UnifiedDeviceSimulator.Web.md"
    end
    subgraph current["UnifiedDeviceSimulator.Console.csproj"]
        MAIN["<b>📦&nbsp;UnifiedDeviceSimulator.Console.csproj</b><br/><small>net10.0</small>"]
        click MAIN "../projects/UnifiedDeviceSimulator.Console.md"
    end
    subgraph downstream["Dependencies (8)"]
        P1["<b>📦&nbsp;UnifiedDeviceSimulator.Core.csproj</b><br/><small>net10.0</small>"]
        P2["<b>📦&nbsp;UnifiedDeviceSimulator.Protocols.Mitsubishi.csproj</b><br/><small>net10.0</small>"]
        P3["<b>📦&nbsp;UnifiedDeviceSimulator.Protocols.Omron.csproj</b><br/><small>net10.0</small>"]
        P4["<b>📦&nbsp;UnifiedDeviceSimulator.Simulators.csproj</b><br/><small>net10.0</small>"]
        P10["<b>📦&nbsp;UnifiedDeviceSimulator.Hosting.csproj</b><br/><small>net10.0</small>"]
        P9["<b>📦&nbsp;UnifiedDeviceSimulator.OpcUa.csproj</b><br/><small>net10.0</small>"]
        P8["<b>📦&nbsp;UnifiedDeviceSimulator.Protocols.Keyence.csproj</b><br/><small>net10.0</small>"]
        P7["<b>📦&nbsp;UnifiedDeviceSimulator.Protocols.Modbus.csproj</b><br/><small>net10.0</small>"]
        click P1 "../projects/UnifiedDeviceSimulator.Core.md"
        click P2 "../projects/UnifiedDeviceSimulator.Protocols.Mitsubishi.md"
        click P3 "../projects/UnifiedDeviceSimulator.Protocols.Omron.md"
        click P4 "../projects/UnifiedDeviceSimulator.Simulators.md"
        click P10 "../projects/UnifiedDeviceSimulator.Hosting.md"
        click P9 "../projects/UnifiedDeviceSimulator.OpcUa.md"
        click P8 "../projects/UnifiedDeviceSimulator.Protocols.Keyence.md"
        click P7 "../projects/UnifiedDeviceSimulator.Protocols.Modbus.md"
    end
    P6 --> MAIN
    P11 --> MAIN
    MAIN --> P1
    MAIN --> P2
    MAIN --> P3
    MAIN --> P4
    MAIN --> P10
    MAIN --> P9
    MAIN --> P8
    MAIN --> P7

```

## API Compatibility

| Category | Count | Impact |
| :--- | :---: | :--- |
| 🔴 Binary Incompatible | 0 | High - Require code changes |
| 🟡 Source Incompatible | 0 | Medium - Needs re-compilation and potential conflicting API error fixing |
| 🔵 Behavioral change | 0 | Low - Behavioral changes that may require testing at runtime |
| ✅ Compatible | 0 |  |
| ***Total APIs Analyzed*** | ***0*** |  |

