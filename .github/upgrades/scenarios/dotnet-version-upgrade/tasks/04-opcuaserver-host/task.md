# 04-opcuaserver-host: Validate the out-of-solution OPC UA server host and close its build-coverage gap

Scope is `src\UnifiedDeviceSimulator.OpcUaServer` (referencing `OpcUa`, `Simulators`, `Protocols.Mitsubishi`) **and** the build/CI wiring that compiles it.

This is the one project the upgrade cannot be assumed to have covered. It exists on disk and was retargeted to `net10.0`, but `UnifiedDeviceSimulator.sln` references only 11 of the 12 projects, so every CI job that runs against the solution — `test`, `lint`, `docs`, `nuget` — never compiles it. The only place it is built is the `docker` job, which runs **only on `v*` tags**. A `net10.0` break here would therefore first surface at release time. The gap is pre-existing and not caused by the upgrade, but the upgrade is what makes closing it worthwhile.

How to close it is a user decision: (a) add the project to `UnifiedDeviceSimulator.sln` so restore, build, test and CI all cover it — lowest cost, since it is already SDK-style and `IsPackable=false` keeps it out of `dotnet pack`; or (b) add an explicit `dotnet build src/UnifiedDeviceSimulator.OpcUaServer/UnifiedDeviceSimulator.OpcUaServer.csproj` leg to the CI `test` job. (a) is the recommendation unless the project is deliberately kept out of the solution. Research starting point: the OPC UA stack is reflection-dependent (the project sets `PublishTrimmed=false`), so confirm the server actually starts and accepts a session on `net10.0` — compiling is not sufficient evidence.

**Done when**: the project builds Release on `net10.0`; it is compiled by the solution build or by a dedicated CI leg per the confirmed choice; `docker build -f Dockerfile .` succeeds locally; and the container starts and accepts an OPC UA session on port 4840.
