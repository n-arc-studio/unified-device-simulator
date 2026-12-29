# Projects Relationship Graph

[← Back to the assessment index](../assessment.md)

Legend:
📦 SDK-style project
⚙️ Classic project

```mermaid
flowchart LR
    P1["<b>📦&nbsp;UnifiedDeviceSimulator.Core.csproj</b><br/><small>net10.0</small>"]
    P2["<b>📦&nbsp;UnifiedDeviceSimulator.Protocols.Mitsubishi.csproj</b><br/><small>net10.0</small>"]
    P3["<b>📦&nbsp;UnifiedDeviceSimulator.Protocols.Omron.csproj</b><br/><small>net10.0</small>"]
    P4["<b>📦&nbsp;UnifiedDeviceSimulator.Simulators.csproj</b><br/><small>net10.0</small>"]
    P5["<b>📦&nbsp;UnifiedDeviceSimulator.Console.csproj</b><br/><small>net10.0</small>"]
    P6["<b>📦&nbsp;UnifiedDeviceSimulator.Tests.csproj</b><br/><small>net10.0</small>"]
    P7["<b>📦&nbsp;UnifiedDeviceSimulator.Protocols.Modbus.csproj</b><br/><small>net10.0</small>"]
    P8["<b>📦&nbsp;UnifiedDeviceSimulator.Protocols.Keyence.csproj</b><br/><small>net10.0</small>"]
    P9["<b>📦&nbsp;UnifiedDeviceSimulator.OpcUa.csproj</b><br/><small>net10.0</small>"]
    P10["<b>📦&nbsp;UnifiedDeviceSimulator.Hosting.csproj</b><br/><small>net10.0</small>"]
    P11["<b>📦&nbsp;UnifiedDeviceSimulator.Web.csproj</b><br/><small>net10.0</small>"]
    P2 --> P1
    P3 --> P1
    P4 --> P1
    P4 --> P2
    P4 --> P3
    P4 --> P7
    P4 --> P8
    P5 --> P1
    P5 --> P2
    P5 --> P3
    P5 --> P4
    P5 --> P10
    P5 --> P9
    P5 --> P8
    P5 --> P7
    P6 --> P1
    P6 --> P2
    P6 --> P3
    P6 --> P7
    P6 --> P8
    P6 --> P4
    P6 --> P9
    P6 --> P5
    P6 --> P10
    P7 --> P1
    P8 --> P1
    P9 --> P1
    P10 --> P1
    P10 --> P2
    P10 --> P3
    P10 --> P8
    P10 --> P4
    P10 --> P9
    P10 --> P7
    P11 --> P1
    P11 --> P10
    P11 --> P5
    P11 --> P9
    P11 --> P8
    P11 --> P2
    P11 --> P7
    P11 --> P3
    P11 --> P4
    click P1 "projects/UnifiedDeviceSimulator.Core.md"
    click P2 "projects/UnifiedDeviceSimulator.Protocols.Mitsubishi.md"
    click P3 "projects/UnifiedDeviceSimulator.Protocols.Omron.md"
    click P4 "projects/UnifiedDeviceSimulator.Simulators.md"
    click P5 "projects/UnifiedDeviceSimulator.Console.md"
    click P6 "projects/UnifiedDeviceSimulator.Tests.md"
    click P7 "projects/UnifiedDeviceSimulator.Protocols.Modbus.md"
    click P8 "projects/UnifiedDeviceSimulator.Protocols.Keyence.md"
    click P9 "projects/UnifiedDeviceSimulator.OpcUa.md"
    click P10 "projects/UnifiedDeviceSimulator.Hosting.md"
    click P11 "projects/UnifiedDeviceSimulator.Web.md"

```

