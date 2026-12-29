# src\UnifiedDeviceSimulator.Protocols.Mitsubishi\UnifiedDeviceSimulator.Protocols.Mitsubishi.csproj

[← Back to the assessment index](../../assessment.md)

## Project Info

- **Current Target Framework:** net10.0✅
- **SDK-style**: True
- **Project Kind:** ClassLibrary
- **Dependencies**: 1
- **Dependants**: 5
- **Number of Files**: 3
- **Lines of Code**: 1291
- **Estimated LOC to modify**: 0+ (at least 0.0% of the project)

## Related Projects

**Depends on (1)** — projects this one references:

- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Core\UnifiedDeviceSimulator.Core.csproj](../projects/UnifiedDeviceSimulator.Core.md)

**Depended on by (5)** — projects that reference this one:

- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj](../projects/UnifiedDeviceSimulator.Console.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Hosting\UnifiedDeviceSimulator.Hosting.csproj](../projects/UnifiedDeviceSimulator.Hosting.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Simulators\UnifiedDeviceSimulator.Simulators.csproj](../projects/UnifiedDeviceSimulator.Simulators.md)
- [D:\source\repos\unified-device-simulator\src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj](../projects/UnifiedDeviceSimulator.Web.md)
- [D:\source\repos\unified-device-simulator\tests\UnifiedDeviceSimulator.Tests\UnifiedDeviceSimulator.Tests.csproj](../projects/UnifiedDeviceSimulator.Tests.md)

## Dependency Graph

Legend:
📦 SDK-style project
⚙️ Classic project

```mermaid
flowchart TB
    subgraph upstream["Dependants (5)"]
        P4["<b>📦&nbsp;UnifiedDeviceSimulator.Simulators.csproj</b><br/><small>net10.0</small>"]
        P5["<b>📦&nbsp;UnifiedDeviceSimulator.Console.csproj</b><br/><small>net10.0</small>"]
        P6["<b>📦&nbsp;UnifiedDeviceSimulator.Tests.csproj</b><br/><small>net10.0</small>"]
        P10["<b>📦&nbsp;UnifiedDeviceSimulator.Hosting.csproj</b><br/><small>net10.0</small>"]
        P11["<b>📦&nbsp;UnifiedDeviceSimulator.Web.csproj</b><br/><small>net10.0</small>"]
        click P4 "../projects/UnifiedDeviceSimulator.Simulators.md"
        click P5 "../projects/UnifiedDeviceSimulator.Console.md"
        click P6 "../projects/UnifiedDeviceSimulator.Tests.md"
        click P10 "../projects/UnifiedDeviceSimulator.Hosting.md"
        click P11 "../projects/UnifiedDeviceSimulator.Web.md"
    end
    subgraph current["UnifiedDeviceSimulator.Protocols.Mitsubishi.csproj"]
        MAIN["<b>📦&nbsp;UnifiedDeviceSimulator.Protocols.Mitsubishi.csproj</b><br/><small>net10.0</small>"]
        click MAIN "../projects/UnifiedDeviceSimulator.Protocols.Mitsubishi.md"
    end
    subgraph downstream["Dependencies (1)"]
        P1["<b>📦&nbsp;UnifiedDeviceSimulator.Core.csproj</b><br/><small>net10.0</small>"]
        click P1 "../projects/UnifiedDeviceSimulator.Core.md"
    end
    P4 --> MAIN
    P5 --> MAIN
    P6 --> MAIN
    P10 --> MAIN
    P11 --> MAIN
    MAIN --> P1

```

## API Compatibility

| Category | Count | Impact |
| :--- | :---: | :--- |
| 🔴 Binary Incompatible | 0 | High - Require code changes |
| 🟡 Source Incompatible | 0 | Medium - Needs re-compilation and potential conflicting API error fixing |
| 🔵 Behavioral change | 0 | Low - Behavioral changes that may require testing at runtime |
| ✅ Compatible | 0 |  |
| ***Total APIs Analyzed*** | ***0*** |  |

