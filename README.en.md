# Unified Device Simulator

[![CI](https://github.com/n-arc-studio/unified-device-simulator/workflows/CI/badge.svg)](https://github.com/n-arc-studio/unified-device-simulator/actions/workflows/ci.yml)
[![codecov](https://codecov.io/gh/n-arc-studio/unified-device-simulator/branch/master/graph/badge.svg)](https://codecov.io/gh/n-arc-studio/unified-device-simulator)
[![NuGet](https://img.shields.io/nuget/v/UnifiedDeviceSimulator.svg)](https://www.nuget.org/packages/UnifiedDeviceSimulator/)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

[日本語](./README.md) / **English**

A multi-protocol industrial device simulator. Run Mitsubishi MC, Omron FINS, Keyence SLMP and
Modbus TCP simulators side by side in a single process, and read or write them through the
Web GUI, the REST API or OPC UA.

## Features

- **Four protocols** — Mitsubishi MC Protocol / Omron FINS / Keyence KV SLMP / Modbus TCP
- **Concurrent simulators** — several devices at once, each listening on TCP and UDP
- **Web GUI** — React + Vite SPA served together with the REST API and SignalR on one port
- **Headless operation** — drive it from CI, Docker or scripts with a JSON config plus REST API
- **OPC UA exposure** — not a simulator but an exposure layer that mirrors every running device
- **Client mode** — connect to real PLCs or other simulators to read, write and watch values

## Quick start

### Installers (no SDK required)

Self-contained packages are available from the [latest release](https://github.com/n-arc-studio/unified-device-simulator/releases/latest). They bundle the .NET runtime, so no SDK installation is needed.

| OS | File | Extract / install |
| --- | --- | --- |
| Windows x64 | `unified-device-simulator-<tag>-win-x64.msi` | Run the MSI |
| Linux x64 | `unified-device-simulator-<tag>-linux-x64.tar.gz` | `tar -xzf <file>` → `./app/UnifiedDeviceSimulator.Web` |
| macOS (Apple Silicon) | `unified-device-simulator-<tag>-osx-arm64.tar.gz` | `tar -xzf <file>` → `./app/UnifiedDeviceSimulator.Web` |

```bash
tar -xzf unified-device-simulator-v1.1.0-osx-arm64.tar.gz
./app/UnifiedDeviceSimulator.Web --port 5080
# → http://localhost:5080/
```

> [!NOTE]
> macOS is published for Apple Silicon only. On Intel Macs use `dotnet run` or Docker.
> If Gatekeeper blocks the first launch, run `xattr -dr com.apple.quarantine app`.

### Prerequisites

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Node.js (only when building the Web GUI)

### Web GUI

```bash
git clone https://github.com/n-arc-studio/unified-device-simulator.git
cd unified-device-simulator

cd frontend && npm install && npm run build && cd ..   # bundles the SPA into the Web host
dotnet run --project src/UnifiedDeviceSimulator.Web
# → http://localhost:5080/
```

On first run an administrator account is created — supply `UDS_ADMIN_USER` /
`UDS_ADMIN_PASSWORD`, or enter it in the interactive console.

### Console app

```bash
dotnet run --project src/UnifiedDeviceSimulator.Console              # interactive
dotnet run --project src/UnifiedDeviceSimulator.Console -- mitsubishi --port 5000
dotnet run --project src/UnifiedDeviceSimulator.Console -- omron     # 9600
dotnet run --project src/UnifiedDeviceSimulator.Console -- modbus    # 502
dotnet run --project src/UnifiedDeviceSimulator.Console -- keyence   # 5001
```

### Headless (config file + REST API)

```bash
dotnet run --project src/UnifiedDeviceSimulator.Console -- --config examples/simulator.json

curl http://localhost:8080/api/simulators
curl -X PUT http://localhost:8080/api/devices/mitsubishi-0/D/0 \
  -H "Content-Type: application/json" -d '{"word": 1234}'
curl http://localhost:8080/api/devices/mitsubishi-0/D/0
```

### Docker

```bash
cp .env.example .env           # set UDS_ADMIN_PASSWORD
docker compose up --build -d
# Web    http://localhost:5080/
# OPC UA opc.tcp://localhost:4840/unified-device-simulator
```

## Using it as a library

```bash
dotnet add package UnifiedDeviceSimulator
```

The single package ships the simulator classes and the client for every protocol.

```csharp
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Simulators;

var simulator = new MitsubishiMCSimulator();
simulator.SetDeviceValue(new DeviceAddress("D", 0, 1), BitConverter.GetBytes((short)1234));
await simulator.StartAsync(5000);

var client = new MitsubishiMCProtocol();
await client.ConnectAsync("127.0.0.1", 5000);

var data = await client.ReadAsync(new DeviceAddress("D", 0, 1));
Console.WriteLine($"D0 = {data.GetValue<short>()}");  // 1234

await client.DisconnectAsync();
```

See [nuget/README.md](./nuget/README.md) for package details.

## REST API

The Web host publishes the endpoint list as an OpenAPI document.

```bash
curl http://localhost:5080/openapi/v1.json
```

## Supported protocols

| Protocol | Status |
| --- | --- |
| Mitsubishi MC Protocol (Q / iQ-R / iQ-F / QnA) | ✅ |
| Omron FINS (CP / CJ / CS) | ✅ |
| Keyence KV SLMP | ✅ |
| Modbus TCP | ✅ |

OPC UA is not a simulator but a northbound layer that exposes all running simulators
(enable it from the GUI or with `--opcua-*`).

## Project layout

```
.
├── src/                       # Core / Protocols.* / Simulators / Hosting / Web / OpcUa / Console
├── tests/                     # Unit and integration tests
├── frontend/                  # React frontend (Web GUI)
├── examples/                  # Sample configuration files
├── docs/                      # DocFX documentation
├── Dockerfile
└── docker-compose.yml
```

## Tests

```bash
dotnet test
dotnet test --collect:"XPlat Code Coverage"
```

## Documentation

- [API reference](https://n-arc-studio.github.io/unified-device-simulator/reference/)
- [Releases](https://github.com/n-arc-studio/unified-device-simulator/releases)
- [Security policy](SECURITY.md) — vulnerability reporting procedure and scope of support

## Exposure and HTTPS

A default launch listens on this machine only. Change these settings only when you intend to open it up.

| Option | Default | When exposing it |
| --- | --- | --- |
| `--bind <addr>` | `localhost` | `0.0.0.0` and the like make it reachable from the network. A warning is logged at startup |
| `--path-root <dir>` | **the current working directory** | Snapshots and scenarios are confined to this directory |
| `--allow-any-path` | not set | Removes the restriction, so any path on the host becomes writable. A warning is logged |
| `--no-cli-bridge` | not set (bridge enabled) | `POST /api/cli` runs commands on the host. Disable it before exposing the server |

A non-loopback `--bind` writes a warning to the console and to the log screen (`GET /api/logs`).
`GET /api/health` stays readable without authentication but returns only `status`, `pathRestriction`
(`restricted` / `unrestricted`) and `version` (the server version shown in the top-right of the Web GUI).
The absolute database path, migration history and failure reasons moved
to `GET /api/health/detail`, which requires a signed-in user.

### Terminate TLS in front of the server

The session cookie uses `SecurePolicy = SameAsRequest`, so plain HTTP sends it unencrypted.
The SPA is served from the same origin and needs no antiforgery token, but when you publish to a LAN
put a reverse proxy that terminates HTTPS in front of the app.

nginx:

```nginx
server {
    listen 443 ssl;
    server_name uds.example.com;

    ssl_certificate     /etc/letsencrypt/live/uds.example.com/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/uds.example.com/privkey.pem;

    location / {
        proxy_pass         http://127.0.0.1:5080;
        proxy_http_version 1.1;
        # required for SignalR WebSockets
        proxy_set_header   Upgrade    $http_upgrade;
        proxy_set_header   Connection "upgrade";
        proxy_set_header   Host       $host;
        proxy_set_header   X-Forwarded-For   $proxy_add_x_forwarded_for;
        proxy_set_header   X-Forwarded-Proto $scheme;
    }
}
```

Caddy (certificates are obtained automatically):

```caddyfile
uds.example.com {
    reverse_proxy 127.0.0.1:5080
}
```

For IIS, express the same rules in `web.config` with URL Rewrite + ARR.
In every case keep the app itself on `--bind localhost` and let only the proxy own the external port.

### Checklist before publishing

- [ ] You can explain why `--bind` was changed (leave it at `localhost` if not)
- [ ] `--no-cli-bridge` was passed
- [ ] `--path-root` was pinned explicitly (and `--allow-any-path` was not)
- [ ] HTTPS is terminated in front of the app and plain HTTP only reaches it through the proxy
- [ ] If OPC UA is published, you verified it is not reachable and writable by anyone on the same network (see `docs/anonymous-access-audit.md`)
- [ ] The administrator account has a strong password (there is no default one)
- [ ] `GET /api/health` reports `restricted`

## Security

The Web GUI, REST API and SignalR require an authenticated user. The OPC UA publishing layer is
separate from the REST API, and by default it listens on **loopback only, with writes and
`MessageSecurityMode.None` closed** — a read-only publication (#86). To publish it externally, point
`--opcua-bind` (or let it follow `--bind`) at the desired address and enable writes and None from the
Settings screen if required. See [SECURITY.md](SECURITY.md) for the reporting procedure, supported
versions, and the anonymous access defined by specification.

This repository is maintained by an individual; no contractual response time (SLA) is established.
Organisations requiring contractual support should make contact through their employer.

## License

[MIT](LICENSE) © n-arc-studio
