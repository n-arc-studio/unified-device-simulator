# 04-opcuaserver-host: Validate the out-of-solution OPC UA server host and close its build-coverage gap

Scope is `src\UnifiedDeviceSimulator.OpcUaServer` (referencing `OpcUa`, `Simulators`, `Protocols.Mitsubishi`) **and** the build/CI wiring that compiles it.

This is the one project the upgrade cannot be assumed to have covered. It exists on disk and was retargeted to `net10.0`, but `UnifiedDeviceSimulator.sln` references only 11 of the 12 projects, so every CI job that runs against the solution — `test`, `lint`, `docs`, `nuget` — never compiles it. The only place it is built is the `docker` job, which runs **only on `v*` tags**. A `net10.0` break here would therefore first surface at release time. The gap is pre-existing and not caused by the upgrade, but the upgrade is what makes closing it worthwhile.

How to close it is a user decision: (a) add the project to `UnifiedDeviceSimulator.sln` so restore, build, test and CI all cover it — lowest cost, since it is already SDK-style and `IsPackable=false` keeps it out of `dotnet pack`; or (b) add an explicit `dotnet build src/UnifiedDeviceSimulator.OpcUaServer/UnifiedDeviceSimulator.OpcUaServer.csproj` leg to the CI `test` job. (a) is the recommendation unless the project is deliberately kept out of the solution. Research starting point: the OPC UA stack is reflection-dependent (the project sets `PublishTrimmed=false`), so confirm the server actually starts and accepts a session on `net10.0` — compiling is not sufficient evidence.

**Done when**: the project builds Release on `net10.0`; it is compiled by the solution build or by a dedicated CI leg per the confirmed choice; `docker build -f Dockerfile .` succeeds locally; and the container starts and accepts an OPC UA session on port 4840.

---

## Research findings (confirmed against the repo before any edit)

Environment: `D:\source\repos\unified-device-simulator`, branch `feature/upgrade-dotnet-10` @ `a9c9233`,
SDK `10.0.405`, no `global.json`. Working tree clean except this workflow's own artifacts
(`scenario.json`, `tasks.md`, `tasks/04-opcuaserver-host/task.md`).

### Scope confirmed

| Fact | Confirmed value |
|---|---|
| `src\UnifiedDeviceSimulator.OpcUaServer\UnifiedDeviceSimulator.OpcUaServer.csproj` | Exists. `Microsoft.NET.Sdk`, `OutputType=Exe`, `TargetFramework=net10.0` (single), `ImplicitUsings=enable`, `Nullable=enable`, **`IsPackable=false`**, `PublishTrimmed=false`. |
| Project references | `OpcUa`, `Simulators`, `Protocols.Mitsubishi` — exactly as the task states. |
| Source files in the project | **1** — `Program.cs` only (top-level statements). It builds 4 `SimulatorDeviceSource`s (Mitsubishi MC, Omron FINS, Modbus, Keyence SLP) from `Simulators`, reads `OPCUA_PORT` (4840) / `OPCUA_RANGE` (100) / `OPCUA_PKI_ROOT`, then `host.StartAsync()` and waits on `CancellationTokenSource`. **`Program.cs` itself contains no obsolete API.** |
| `packages.lock.json` | **Already present** for OpcUaServer (12 lock files on disk, 11 in solution). Content is `net10.0` with the same package versions as its library subtree ⇒ adding the project to the sln should **not** require lock regeneration. To be verified with `restore --locked-mode`. |
| `UnifiedDeviceSimulator.sln` | Contains **11** `Project(...)` entries; **zero** matches for `OpcUaServer` (re-confirmed by reading the file). Has solution folders `src` `{827E0CD3-B72D-47B6-A68D-7590B98EB39B}` and `tests` `{0AB3BF05-4346-4AA6-1389-037BE0695223}`. `Modbus`, `Keyence`, `OpcUa`, `Hosting`, `Web` are nested under `src`; `Core`, `Protocols.Mitsubishi`, `Protocols.Omron`, `Simulators`, `Console`, `Tests` are not. Configurations: `Debug`/`Release` × `Any CPU`/`x64`/`x86`, all mapped to `Any CPU`. |
| CI (`.github\workflows\ci.yml`) | `test` job: `restore --locked-mode` (l.50) → `build sln --no-restore -c Release` (l.53) → `test sln --no-build -c Release` (l.57). `lint` (l.89), `docs` (l.161-162), `nuget` (l.336 `dotnet pack sln`) all operate on the **solution**. `docker` job (l.261) is the only consumer of the csproj directly and is tag-only. ⇒ Adding the project to the sln closes the gap for `test`/`lint`/`docs`/`nuget` with no workflow edit. |
| Assessment coverage | `assessment/projects/` holds **11** project docs — **no `UnifiedDeviceSimulator.OpcUaServer.md`**. The assessor enumerates from the sln, so the out-of-solution project was never assessed either. Consistent with the coverage gap; recorded, not fixed (out of scope). |
| `assessment/projects/UnifiedDeviceSimulator.OpcUa.md` | net10.0, SDK-style, ClassLibrary, 5 files / 714 LOC, **0 binary-incompatible / 0 source-incompatible / 0 behavioral** API issues, 4 dependants (Console, Hosting, Web, Tests) — **OpcUaServer is not listed as a dependant**, again because it is outside the sln. |
| `// STUB:` markers | grep over `src` and `tests` → **no matches**. No stub-resolution decomposition. |

### The 13 `CS0618` — exact locations and the verified API mapping

Captured from a real `--no-incremental` Release build (not from the task description). Locations match
the plan exactly: 2 in `OpcUaServerHost.cs`, 11 in `OpcUaRoundTripTests.cs`.

Package: `OPCFoundation.NetStandard.Opc.Ua.*` **1.5.378.210** (pinned in `OpcUa.csproj` with an explicit
comment deferring 2.0.x). Assemblies resolved: `Opc.Ua.Core` / `Opc.Ua.Types` / `Opc.Ua.Security.Certificates`
/ `Opc.Ua.Configuration` / `Opc.Ua.Client` / `Opc.Ua.Server`, all `1.5.378.0`.

Every replacement below was **read out of the shipped assemblies by reflection** (throwaway probe projects
in `%TEMP%\uds-04-probe{,2..7}`, outside the repo, `RestorePackagesWithLockFile=false` so no lock file was
touched). Nothing here is recalled from memory.

**`src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs`**

| Line | Obsolete member | Verified non-obsolete replacement |
|---|---|---|
| 43,24 | `ApplicationInstance.ApplicationInstance(ApplicationConfiguration)` — *"Use ApplicationInstance(ApplicationConfiguration, ITelemetryContext) instead."* | `ApplicationInstance(ApplicationConfiguration, ITelemetryContext)` — public, non-obsolete. |
| 135,13 | `ApplicationConfiguration.TraceConfiguration` — *"Use ITelemetryContext and ILogger-based diagnostics instead."* | Remove the assignment; diagnostics come from the `ITelemetryContext` passed to `ApplicationInstance`. |

`ITelemetryContext` lives in **`Opc.Ua.Types`**, namespace `Opc.Ua` (not in `Opc.Ua.Configuration`, which is
why a naive `using` hunt fails). Concrete factory: `Opc.Ua.DefaultTelemetry.Create(Action<ILoggingBuilder>)`
(static, `Opc.Ua.Core`). Behaviour measured:
- `DefaultTelemetry.Create(null)` → **throws `NullReferenceException`**. Must pass a non-null action.
- `DefaultTelemetry.Create(static _ => { })` → works; `LoggerFactory` is
  `Microsoft.Extensions.Logging.LoggerFactory+DisposingLoggerFactory` with **no providers**:
  `IsEnabled` is `False` for Trace/Debug/Information/Warning/Error/Critical and a `LogInformation`/`LogWarning`
  call produced **zero console output**. `ActivitySource` = `Opc.Ua.Types, …` with `HasListeners=False`.
  ⇒ diagnostics stay silent, which is what the code asks for today.

Behaviour-preservation check for deleting the `TraceConfiguration` assignment (measured, not assumed):
`new ApplicationConfiguration().TraceConfiguration == null` is **True**, and
`new TraceConfiguration().TraceMasks == 0` — i.e. the removed assignment
(`new TraceConfiguration { TraceMasks = 0 }`) restated the default. The old path was already silent, and the
new telemetry path is silent too (above). Final confirmation is the live server run below: if `ValidateAsync`
required a non-null `TraceConfiguration`, the server would fail to start and that would be caught there.

**`tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs`**

| Line | Obsolete member | Verified non-obsolete replacement |
|---|---|---|
| 70,24 / 321,27 | `CoreClientUtils.SelectEndpoint(ApplicationConfiguration, string, bool, int)` — *"Use SelectEndpointAsync instead."* | `CoreClientUtils.SelectEndpointAsync(ApplicationConfiguration, string discoveryUrl, bool useSecurity, int discoverTimeout, ITelemetryContext, CancellationToken)` → `ValueTask<EndpointDescription>` (non-obsolete overload; the 5-arg one without `ITelemetryContext` is itself obsolete). |
| 73,22 | `Session.Create(ApplicationConfiguration, ConfiguredEndpoint, bool, string, uint, IUserIdentity, IList<string>, CancellationToken)` — *"Use ISessionFactory.CreateAsync"* | `Opc.Ua.Client.ISessionFactory.CreateAsync(ApplicationConfiguration, ConfiguredEndpoint, bool updateBeforeConnect, string sessionName, uint sessionTimeout, IUserIdentity, IList<string> preferredLocales, CancellationToken)` → `Task<ISession>`. Concrete impl: `Opc.Ua.Client.DefaultSessionFactory(ITelemetryContext)` (the parameterless ctor and the `DefaultSessionFactory.Instance` field are both obsolete). |
| 90,9 | `SessionClient.Read(RequestHeader, double, TimestampsToReturn, ReadValueIdCollection, out DataValueCollection, out DiagnosticInfoCollection)` — *"Sync methods are deprecated… Use ReadAsync instead."* | `ReadAsync(RequestHeader, double, TimestampsToReturn, ReadValueIdCollection, CancellationToken)` → `Task<ReadResponse>`; results via `ReadResponse.Results` (`DataValueCollection`), diagnostics via `.DiagnosticInfos`. |
| 101,9 | `SessionClient.Write(… out StatusCodeCollection, out DiagnosticInfoCollection)` | `WriteAsync(RequestHeader, WriteValueCollection, CancellationToken)` → `Task<WriteResponse>`; `WriteResponse.Results` is `StatusCodeCollection`. |
| 118,9 | `SessionClient.Browse(… out BrowseResultCollection, out DiagnosticInfoCollection)` | `BrowseAsync(RequestHeader, ViewDescription, uint, BrowseDescriptionCollection, CancellationToken)` → `Task<BrowseResponse>`; `BrowseResponse.Results` is `BrowseResultCollection`. |
| 188,21 / 234,21 / 272,21 / 304,21 | `SessionObsolete.Close(IClientBase)` — *"Use CloseAsync instead."* | `IClientBase.CloseAsync(CancellationToken)` → `Task` (also `ISession.CloseAsync(int, bool, CancellationToken)`). |
| 222,28 | `NodeCacheObsolete.Find(INodeCache, ExpandedNodeId)` — *"Use FindAsync instead"* | `Opc.Ua.IAsyncNodeTable.FindAsync(ExpandedNodeId, CancellationToken)` → `ValueTask<INode>`, reachable from `ISession.NodeCache` (`INodeCache` : `IAsyncNodeTable`). |

Consequences for the test file (mechanical, all inside this one file):
- `ConnectAsync` must return `Task<ISession>` instead of `Task<Session>`; the four helpers
  (`ReadValue`, `WriteValue`, `BrowseChildren`, `BrowseSingle`) take `ISession` and become `async`, so every
  call site gains `await`. `ISession` exposes everything the tests use: `ReadAsync`/`WriteAsync`/`BrowseAsync`
  (via `ISessionClientMethods`), `CloseAsync` (via `IClientBase`), `NodeCache` (`INodeCache`),
  `NamespaceUris` (`NamespaceTable`).
- `session?.Close()` in the four `finally` blocks becomes an awaited `CloseAsync` guarded by a null check
  (null-conditional `?.` cannot carry the `await`).
- `ExpandedNodeId.ToNodeId(ExpandedNodeId, NamespaceTable)` is **not** obsolete — unchanged.
- `EndpointConfiguration.Create(ApplicationConfiguration)` is **not** obsolete — unchanged.

### Build-coverage wiring (user decision (a))

Add the csproj to `UnifiedDeviceSimulator.sln` with `dotnet sln add … --in-folder src` (canonical tooling;
produces the `Project` entry, the 6 `ProjectConfigurationPlatforms` mappings and the `NestedProjects`
entry), then verify the diff is additive only. No CI workflow change.

`IsPackable=false` must keep it out of `dotnet pack`. Note `Directory.Build.props` gates
`GeneratePackageOnBuild=true` on `'$(IsPackable)' != 'false'`, so for this project the property is never set —
unlike `UnifiedDeviceSimulator.Web`, which is `Microsoft.NET.Sdk.Web` + `IsPackable=false` and is the single
source of the pre-existing `NuGet.Build.Tasks.Pack.targets(204,6)` notice. OpcUaServer is plain
`Microsoft.NET.Sdk` like `Console` (which emits no notice), so **no second notice is expected** — to be
measured, not assumed.

### Validation plan (mirrors the CI gate + the runtime evidence this task is really about)

1. `dotnet sln add` → inspect diff.
2. `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` — must stay exit 0 (12 projects now).
3. `dotnet build UnifiedDeviceSimulator.sln -c Release --no-incremental` — 0 errors; **0 compiler warnings**
   after the `CS0618` fixes, nothing suppressed.
4. `dotnet test UnifiedDeviceSimulator.sln -c Release --settings CodeCoverage.runsettings` — expect 423/423.
5. `dotnet pack UnifiedDeviceSimulator.sln -c Release -o <temp>` — assert **no** `UnifiedDeviceSimulator.OpcUaServer*.nupkg`.
6. **Runtime proof on net10.0** (compiling is not sufficient — the stack is reflection-dependent):
   framework-dependent `dotnet publish` of the host (no `-r`, so the lock-file trap is not triggered),
   start it on port 4840, then connect a **real OPC UA client session** (separate harness in `%TEMP%`,
   `Opc.Ua.Client` 1.5.378.210): find endpoints, `CreateSession`, browse `DeviceSet`, read + write a device
   value. Capture the server console transcript.
7. `docker build -f Dockerfile .` then run the container with `-p 4840:4840` and repeat the client session
   against the container. Docker **is** available here (Docker Desktop 4.103.0, engine 29.10.2,
   context `desktop-linux`), so this is expected to run; if it cannot, report NOT RUN with the reason.
8. Lock-file rule: after any RID publish, `git checkout -- ":(glob)**/packages.lock.json"` and verify clean.
   (No RID publish is planned; verify anyway.)

`dotnet format --verify-no-changes` is **out of scope** (user decision — pre-existing `ENDOFLINE`,
Windows-local). Do not reformat to chase it.

### Decomposition assessment

Loaded the scenario Execution stage (`execution.md`, all 7 sections) and the Breakdown Hints files for the
flavors in scope: `breakdown-hints/common.md` (always) and `breakdown-hints/test.md` (the task modifies
`OpcUaServerHost.cs`, which the test project references, and edits `OpcUaRoundTripTests.cs`).
`framework-migration.md` and `framework-web-migration.md` not loaded — no .NET Framework / System.Web project
exists in this repo (all 12 projects are SDK-style `net10.0`).

Hint evaluation:
- `multi-project-dependency-ordering` — 2+ projects in scope (`OpcUa`, `OpcUaServer`, `Tests`) **but** no TFM
  change and no package update; the edits are one shared-library file plus its consumer and one test file, and
  `dotnet build` on the solution compiles them in dependency order in a single pass. Not triggered (the hint's
  condition is "TFM change, multi-targeting, or significant package updates").
- `large-package-replacement-batch` — 0 packages replaced; the pinned 1.5.378.210 stays. Not triggered.
- `test-project-lifecycle` (MUST when code moves between projects / multiple test projects affected) — no code
  moves, one test project affected, and its update lands in the same task, so tests are never left broken. Not triggered.
- `test-framework-upgrade` — no test-framework/adapter package change. Not triggered.
- Execution §3 stub rules — no `// STUB:` markers. Not triggered.
- Execution §3 package-replacement research — no package is replaced or removed; the `CS0618`s are
  same-package deprecations, so the `get_instructions(kind='skill', query='<package id>')` trigger does not
  fire. The API mapping was obtained from the shipped assemblies instead (above).

Core triggers: the scope is a **specific change to named files**, not "migrate an application"; the scope is
pinned without exploratory work; the parts are not independent (the test edits depend on the `OpcUa` edits);
a single Release solution build + test run is the natural validation gate; and a partial failure would leave
an ordinary uncommitted diff, not an ambiguous half-migrated state.

**Verdict: `atomic`** — no TaskBreaker escalation.

## Behavioral API review

`OPCFoundation.NetStandard.Opc.Ua` is **not** version-changed by this task (stays 1.5.378.210), so no
`Api.0003` behavioral notice arises from a package bump. The two behavioral questions here come from the
deprecation migration itself, and both were settled with measurements rather than judgement:

| Change | Local evidence | Disposition | Check performed |
|---|---|---|---|
| `ApplicationInstance(cfg)` → `ApplicationInstance(cfg, ITelemetryContext)` — internal diagnostics move from the legacy `Utils.Trace` sink to `ILogger`/`ActivitySource`. | `DefaultTelemetry.Create(static _ => { })` yields a `DisposingLoggerFactory` with **no providers**: `IsEnabled` False at every level, and a `LogInformation`/`LogWarning` call emitted **zero** console bytes; `ActivitySource.HasListeners=False`. | Applicable, low impact — diagnostics stay silent, matching today's `TraceMasks = 0`. | Probe measurement (above) + live server run with the full console transcript captured. |
| Deleting `TraceConfiguration = new TraceConfiguration { TraceMasks = 0 }`. | `new ApplicationConfiguration().TraceConfiguration == null` → True; `new TraceConfiguration().TraceMasks == 0`. The assignment restated the default. | Applicable, low impact. | Live server start + accepted OPC UA session on net10.0 (the run is the check; a `ValidateAsync` that required a non-null trace config would fail there). |

Remaining user check: none beyond the container run, which is executed here because Docker is available.
