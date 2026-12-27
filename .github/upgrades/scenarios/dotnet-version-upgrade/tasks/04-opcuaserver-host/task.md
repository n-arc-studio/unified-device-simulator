# 04-opcuaserver-host: Validate the out-of-solution OPC UA server host and close its build-coverage gap

Scope is `src\UnifiedDeviceSimulator.OpcUaServer` (referencing `OpcUa`, `Simulators`, `Protocols.Mitsubishi`) **and** the build/CI wiring that compiles it.

This is the one project the upgrade cannot be assumed to have covered. It exists on disk and was retargeted to `net10.0`, but `UnifiedDeviceSimulator.sln` references only 11 of the 12 projects, so every CI job that runs against the solution — `test`, `lint`, `docs`, `nuget` — never compiles it. The only place it is built is the `docker` job, which runs **only on `v*` tags**. A `net10.0` break here would therefore first surface at release time. The gap is pre-existing and not caused by the upgrade, but the upgrade is what makes closing it worthwhile.

How to close it is a user decision: (a) add the project to `UnifiedDeviceSimulator.sln` so restore, build, test and CI all cover it — lowest cost, since it is already SDK-style and `IsPackable=false` keeps it out of `dotnet pack`; or (b) add an explicit `dotnet build src/UnifiedDeviceSimulator.OpcUaServer/UnifiedDeviceSimulator.OpcUaServer.csproj` leg to the CI `test` job. (a) is the recommendation unless the project is deliberately kept out of the solution. Research starting point: the OPC UA stack is reflection-dependent (the project sets `PublishTrimmed=false`), so confirm the server actually starts and accepts a session on `net10.0` — compiling is not sufficient evidence.

**Done when**: the project builds Release on `net10.0`; it is compiled by the solution build or by a dedicated CI leg per the confirmed choice; `docker build -f Dockerfile .` succeeds locally; and the container starts and accepts an OPC UA session on port 4840.

## Carried in from task 02 (`tasks/02-console-host/progress-details.md`)

### 13 deferred `CS0618` sites — now owned by this task

Task 02 touched only the test project (3 `CA2022` fixes + 1 `CS8602`) and, under the "fix all warnings
in projects you modified" rule, judged these 13 obsolete-API warnings **out of its own scope** rather
than suppressing them. The deferral was confirmed non-silencing by review (zero `#pragma warning`,
`NoWarn`, `TreatWarningsAsErrors` or `SuppressMessage` anywhere in `src`+`tests`; no `.editorconfig`
diff), but it was only recorded in task 02's prose — this is the durable hand-off.

| File | Lines | Obsolete API → suggested replacement (from the compiler message) |
|---|---|---|
| `tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs` | 70, 321 | `CoreClientUtils.SelectEndpoint(ApplicationConfiguration, string, bool, int)` → `SelectEndpointAsync` |
| ″ | 73 | `Session.Create(ApplicationConfiguration, ConfiguredEndpoint, bool, string, uint, IUserIdentity, IList<string>, CancellationToken)` → `ISessionFactory.CreateAsync` |
| ″ | 90 | `SessionClient.Read(RequestHeader, double, TimestampsToReturn, ReadValueIdCollection, out DataValueCollection, out DiagnosticInfoCollection)` → `ReadAsync` |
| ″ | 101 | `SessionClient.Write(RequestHeader, WriteValueCollection, out StatusCodeCollection, out DiagnosticInfoCollection)` → `WriteAsync` |
| ″ | 118 | `SessionClient.Browse(RequestHeader, ViewDescription, uint, BrowseDescriptionCollection, out BrowseResultCollection, out DiagnosticInfoCollection)` → `BrowseAsync` |
| ″ | 188, 234, 272, 304 | `SessionObsolete.Close(IClientBase)` → `CloseAsync` |
| ″ | 222 | `NodeCacheObsolete.Find(INodeCache, ExpandedNodeId)` → `FindAsync` |
| `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` | 43 | `ApplicationInstance.ApplicationInstance(ApplicationConfiguration)` → `ApplicationInstance(ApplicationConfiguration, ITelemetryContext)` |
| ″ | 135 | `ApplicationConfiguration.TraceConfiguration` → `ITelemetryContext` / `ILogger`-based diagnostics |

Attribution: **pre-existing, not upgrade-caused.** Task 01's `net8.0` control build emits the identical
13 sites; they track `OPCFoundation.NetStandard.Opc.Ua` **1.5.378.210**, which the retarget did not
change. They are listed here because they are OPC UA surface, and this task — not task 02 — is where
that stack is validated at runtime.

Note on ordering: once the project is added to `UnifiedDeviceSimulator.sln` (option (a)), these 13
warnings become visible to the solution build and to task 05's gates. Fixing them here, or recording an
explicit user decision to leave them, should happen **before** task 05 runs its format/warning gate.

### Lock-file trap that also affects this task's publish/docker legs

`dotnet publish … -r <rid>` performs an implicit restore **with** a RID, and because
`Directory.Build.props` sets `RestorePackagesWithLockFile=true` repo-wide, that restore rewrites every
`packages.lock.json` in the restored closure (appending `"net10.0/<rid>": {}`). With those rewritten
files present, `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` — the exact command CI's `test`
job gates on — **fails with `NU1004` on every affected project**. Both halves are measured, with logs:
`%TEMP%\uds-02-publish-dirty.log` + `uds-02-restore-locked-dirty.log` (9 × `NU1004`, exit 1) and
`uds-02-publish-clean.log` (9 × `NU1005`).

Escape hatches, both tested and rejected: `-p:RestorePackagesWithLockFile=false` → `NU1005` (cannot
disable generation while the files exist); `--no-restore` → `NETSDK1047` (a RID-less
`project.assets.json` cannot serve a self-contained RID publish; log
`%TEMP%\uds-02-publish-norestore.log`).

**If this task runs any RID publish or `docker build` that restores with a RID, revert
`**/packages.lock.json` immediately afterwards** (`git checkout -- ":(glob)**/packages.lock.json"`) or
work in a throwaway copy, otherwise the next `--locked-mode` restore in the same working tree is red.
