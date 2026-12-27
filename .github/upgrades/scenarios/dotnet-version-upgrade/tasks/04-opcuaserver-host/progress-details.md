# Task 04 — OPC UA server host: build coverage, CS0618 cleanup, runtime validation

**Task id:** `04-opcuaserver-host`
**Executed by:** TaskExecutor (one pass, no subtask split)
**Repository:** `D:\source\repos\unified-device-simulator` — branch `feature/upgrade-dotnet-10`, HEAD `a9c9233` at start (changes left uncommitted for the Orchestrator)
**Toolchain:** .NET SDK `10.0.405` (`C:\Program Files\dotnet`), Visual Studio-side MSBuild not required
**Shell:** Windows PowerShell 5.1 (user shell). All commands run single-line, no `&&`/`||`.
**Date:** 2026-12-27

---

## 1. Files changed (in the repo)

| File | Change |
|---|---|
| `UnifiedDeviceSimulator.sln` | `+15 / -0` (purely additive). Added project `UnifiedDeviceSimulator.OpcUaServer` (GUID `{E62C6577-9A40-4AC4-9AA4-E9F69E18648E}`, `ProjectTypeGuids` absent, `ProjectGuid` type `{FAE04EC0-…}` C#), 12 `ProjectConfigurationPlatforms` lines (Debug/Release × Any CPU/x64/x86), and 1 `NestedProjects` line putting it under solution folder `src` (`{827E0CD3-B72D-47B6-A68D-7590B98EB39B}`). |
| `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` | `+7 / -5`. 3 edits — see §3.1. |
| `tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs` | `+63 / -51`. 11 `CS0618` sites + the follow-on `CS8602` guard — see §3.2. |
| `.github\upgrades\...\tasks\04-opcuaserver-host\task.md` | Research enrichment (hard gate), landed **before** the first source edit. |

Not changed, deliberately: `Directory.Build.props`, `Dockerfile`, `.github\workflows\ci.yml`, any `packages.lock.json`, `.gitattributes`, git config.

`Dockerfile` was already on `mcr.microsoft.com/dotnet/sdk:10.0` / `dotnet/runtime:10.0` before this task (last touched by commit `5e5b1b8`); no edit was needed and none was made.

---

## 2. Build-coverage gap — option (a), as decided

Command used (the flag is `--solution-folder`, alias `-s`; `--in-folder` is **not** a valid `dotnet sln add` option and errored with `プロジェクトまたはディレクトリ '--in-folder' が見つかりませんでした`):

```
dotnet sln UnifiedDeviceSimulator.sln add src\UnifiedDeviceSimulator.OpcUaServer\UnifiedDeviceSimulator.OpcUaServer.csproj --solution-folder src
```
Exit code 0.

Consequences verified, not assumed:
- **Restore now covers it:** `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` restored **12 projects** (was 11) and included `UnifiedDeviceSimulator.OpcUaServer`. Exit 0.
- **No lock-file regeneration was needed.** The project already carried an in-sync `src\UnifiedDeviceSimulator.OpcUaServer\packages.lock.json`; `--locked-mode` accepted it. Nothing under `**/packages.lock.json` is dirty (verified twice, see §6).
- **CI coverage:** every CI job that operates on the solution (`restore`, `build`, `test`, `pack`) now picks the project up automatically; no separate CI leg was added, per the decision.
- **`IsPackable=false` still keeps it out of `dotnet pack`** — see §4.

---

## 3. The 13 `CS0618` warnings — fixed, not suppressed

No `#pragma warning disable`, no `NoWarn`, no `<WarningsNotAsErrors>` was added anywhere. All 13 were replaced with the non-obsolete API. Every replacement signature below was **read out of the shipped `OPCFoundation.NetStandard.Opc.Ua.*` 1.5.378.210 assemblies by reflection** (throwaway probe projects under `%TEMP%\uds-04-probe{,2..7}`, each with `RestorePackagesWithLockFile=false` so the repo was never touched) — none of it was written from memory.

### 3.1 `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` (2 warnings)

| Line (before) | Obsolete API | Replacement |
|---|---|---|
| `new ApplicationInstance(configuration)` | `ApplicationInstance(ApplicationConfiguration)` | `new ApplicationInstance(configuration, Telemetry)` |
| `TraceConfiguration = new TraceConfiguration { TraceMasks = 0 }` | `ApplicationConfiguration.TraceConfiguration` | assignment deleted |

Supporting edit: added a static telemetry context next to the `_application` field so the new ctor has something to pass and the field is allocated once per process:

```csharp
private static readonly ITelemetryContext Telemetry = DefaultTelemetry.Create(static _ => { });
```

Why this is behaviour-preserving (all three facts measured by the probes, not asserted):
- `ITelemetryContext` is declared in namespace `Opc.Ua` but in assembly **`Opc.Ua.Types`** — not in `Opc.Ua.Configuration`, which is where a `using` hunt would naively look.
- `DefaultTelemetry.Create(null)` throws `NullReferenceException`, hence the explicit no-op lambda. `Create(static _ => { })` yields a `LoggerFactory+DisposingLoggerFactory` with **zero providers**: `IsEnabled` returned `False` at Trace/Debug/Information/Warning/Error/Critical, and the probe produced **zero console bytes**. Its `ActivitySource` (`Opc.Ua.Types, …`) had `HasListeners=False`. So the stack stays as silent as today's `TraceMasks = 0`.
- `new ApplicationConfiguration().TraceConfiguration == null` is `True`, and `new TraceConfiguration().TraceMasks == 0` — i.e. the deleted assignment was restating the default. Removing it changes nothing observable.

### 3.2 `tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs` (11 warnings)

| Obsolete API | Replacement |
|---|---|
| `CoreClientUtils.SelectEndpoint(appConfig, url, useSecurity)` | `await CoreClientUtils.SelectEndpointAsync(appConfig, url, useSecurity, discoverTimeout, Telemetry, CancellationToken.None)` |
| `session factory` / `Session.Create(...)` | `SessionFactory.CreateAsync(...)` where `SessionFactory = new DefaultSessionFactory(Telemetry)` (`DefaultSessionFactory()` and `.Instance` are themselves obsolete) |
| `session.Read(...)` | `await session.ReadAsync(header, ttl, TimestampsToReturn.Both, ids, CancellationToken.None)` → `.Results` |
| `session.Write(...)` | `await session.WriteAsync(header, ops, CancellationToken.None)` → `.Results` |
| `session.Browse(...)` | `await session.BrowseAsync(header, view, max, descriptions, CancellationToken.None)` → `.Results` |
| `session.Close()` | `await session.CloseAsync(CancellationToken.None)` |
| `session.NodeCache.Find(nodeId)` | `await session.NodeCache.FindAsync(nodeId, CancellationToken.None)` |

Structural consequences of going async (all four test bodies):
- `ConnectAsync` now returns `Task<ISession>` instead of `Session`.
- Helpers renamed and awaited: `ReadValue`→`ReadValueAsync`, `WriteValue`→`WriteValueAsync`, `BrowseChildren`→`BrowseChildrenAsync`, `BrowseSingle`→`BrowseSingleAsync`; each takes `ISession`.
- Locals are `ISession? session = null`; every `finally` is now `if (session != null) { await session.CloseAsync(CancellationToken.None); }`.
- `FindAsync` is reachable on `ISession` only because `INodeCache : IAsyncNodeTable` declares `ValueTask<INode> FindAsync(ExpandedNodeId, CancellationToken)` — the concrete `NodeCache` class alone was not sufficient evidence.
- `ExpandedNodeId.ToNodeId(...)` and `EndpointConfiguration.Create(ApplicationConfiguration)` were checked and are **not** obsolete, so they were left alone.

### 3.3 Regression I introduced and fixed

Switching to `SelectEndpointAsync` introduced a **new** warning the baseline did not have:

```
tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs(343,13): warning CS8602: Dereference of a possibly null reference.
```

`SelectEndpointAsync` is nullable-annotated (`ValueTask<EndpointDescription?>`-shaped) where the sync `SelectEndpoint` was not. Fixed in `Server_AdvertisesBasic256Sha256Endpoint` with an explicit FluentAssertions guard plus `secured!`, so a null endpoint now fails the test with a readable message instead of throwing `NullReferenceException`:

```csharp
secured.Should().NotBeNull("the server must advertise a secured endpoint");
secured!.SecurityPolicyUri.Should().Be(...);
```

---

## 4. Validation — exact commands, scope, and results

All from `D:\source\repos\unified-device-simulator`, `-c Release`, unless stated. Logs under `%TEMP%`.

| # | Command | Exit | Result |
|---|---|---|---|
| 1 | `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` | 0 | **12 projects** restored (OpcUaServer now included); no `NU1004`. |
| 2 | `dotnet build UnifiedDeviceSimulator.sln --no-restore -c Release --no-incremental` (first run, log `%TEMP%\uds-04-sln-build.log`) | 0 | 0 errors, **2 warnings**: my new `CS8602` + the pre-existing Web `IsPackable` pack notice. |
| 3 | same command after the `CS8602` fix (log `%TEMP%\uds-04-sln-build2.log`) | 0 | 0 errors, **1 warning**, and that one is `NuGet.Build.Tasks.Pack.targets(204,6)` on `UnifiedDeviceSimulator.Web` only — pre-existing, informational, not a compiler warning. **Compiler warnings: 0. Nothing suppressed.** |
| 4 | `dotnet test UnifiedDeviceSimulator.sln --no-build -c Release --collect:"XPlat Code Coverage" --settings CodeCoverage.runsettings --results-directory ./coverage` | 0 | **423 passed / 0 failed / 0 skipped.** Coverage: `coverage\2ceb2691-497b-4266-99c7-b52bda44e124\coverage.cobertura.xml`. |
| 5 | `dotnet pack UnifiedDeviceSimulator.sln --no-build -c Release -o %TEMP%\uds-04-nupkg` | 0 | 8 library `.nupkg`; `Get-ChildItem -Filter *OpcUaServer*` → **0 matches**, so `IsPackable=false` still holds after joining the solution. |
| 6 | `dotnet publish src\UnifiedDeviceSimulator.OpcUaServer\UnifiedDeviceSimulator.OpcUaServer.csproj -c Release -o %TEMP%\uds-04-opcuaserver` (framework-dependent, **no `-r`**) | 0 | Published `exe`/`dll`/`runtimeconfig` with `tfm: net10.0`. |

Warning accounting against the baseline: task 01 recorded **14 unique warnings** (13 `CS0618` + 1 `IsPackable` notice). After this task: **0 compiler warnings + 1 pre-existing pack notice**. The transient `CS8602` I introduced existed only in run #2 and is gone in run #3.

Test-scope note: run #4 is the whole solution, so the 423 includes the 4 `OpcUaRoundTripTests` that now exercise the new telemetry + async session path end-to-end against a live in-process server. That is the first proof that `OpcUaServerHost` still starts and accepts OPC UA sessions on `net10.0` after the `ApplicationInstance` ctor change and the `TraceConfiguration` removal.

---

## 5. Runtime evidence (the point of this task, beyond compiling)

The OPC UA stack is reflection-dependent (`PublishTrimmed=false`), so compilation alone was not accepted as evidence. Two independent runtime proofs were produced with a purpose-built standalone OPC UA **client** probe, because nothing in the repo is a client.

### 5.1 Harness (built outside the repo on purpose)

`%TEMP%\uds-04-client\Uds04OpcUaClient.csproj` + `Program.cs` — a standalone console client referencing the same `OPCFoundation.NetStandard.Opc.Ua` 1.5.378.210 packages. Kept outside the repo so `Directory.Build.props`, the solution and the lock files are unaffected. `%TEMP%\uds-04-run.ps1` starts the **published** host, waits for the port, runs the client, then tears the server down and dumps both transcripts.

First client build failed twice on properties that do not exist on `ApplicationDescription` (`BuildString`, then `Hostnames`); both were removed and the probe rebuilt clean (`0 warnings`, exit 0). Recorded so the fix trail is visible.

The probe asserts, in order: client config `ValidateAsync` → endpoint discovery (unsecured) → **secured `Basic256Sha256` / `SignAndEncrypt` endpoint is offered** → **session created** → namespace table dumped → browse `ObjectsFolder → DeviceSet → SimulatorConfiguration → Resources` → **all 4 protocol resources published by `Program.cs` present** (Mitsubishi, Omron, Modbus, Keyence — this distinguishes the standalone host from the test host, which publishes only one source) → browse `Resources/Mitsubishi/GlobalVars/D0` → read initial value → **write 777 → read-back 777 → restore 0** → `CloseAsync`. Prints `=== SUMMARY: FAIL=n ===`.

### 5.2 Local host process on `net10.0`

```
powershell -NoProfile -ExecutionPolicy Bypass -File %TEMP%\uds-04-run.ps1 -Port 4840 -Label local
```
- Port 4840 free before start: `False` in use. Server pid `29928`, **listening on 4840 after 1 s**.
- Server stdout: `OPC UA server started. Endpoint: opc.tcp://localhost:4840/unified-device-simulator`. **stderr empty.**
- Client runtime: `.NET 10.0.16`. **`=== SUMMARY: FAIL=0 ===`, client exit 0.** Every check above `PASS`; `D0` read `0` (CLR type `UInt16`), written `777`, read back `777`, restored to `0`. Namespaces advertised: `http://opcfoundation.org/UA/`, `urn:unified-device-simulator:opcua`, `urn:unified-device-simulator:devices`, `http://PLCopen.org/OpcUa/IEC61131-3/`, `http://opcfoundation.org/UA/Diagnostics`.

### 5.3 Docker — **RUN** (Docker is available on this machine)

Environment: Docker Desktop 4.103.0 (build 249122), Engine 29.10.2, API 1.57, context `desktop-linux`.
(Caution recorded: `docker version` from PowerShell printed both client and server yet left `$LASTEXITCODE = -1`; re-check with `docker info` rather than reading that as failure.)

```
docker build -f Dockerfile . -t uds-04-opcuaserver:local      # exit 0, log %TEMP%\uds-04-docker-build.log
```
Build used `mcr.microsoft.com/dotnet/sdk:10.0` (build stage) → `mcr.microsoft.com/dotnet/runtime:10.0` (runtime stage), `dotnet publish src/UnifiedDeviceSimulator.OpcUaServer/...`, image `uds-04-opcuaserver:local`, manifest `sha256:162e181dbb66…`. Two warnings inside the build stage are expected and unrelated to this task: `Microsoft.Build.Tasks.Git.targets(25,5): Unable to locate repository with working directory that contains directory '/src/...'` and `Microsoft.SourceLink.Common.targets(56,5): Source control information is not available` — `.git` is not in the Docker build context.

```
powershell -NoProfile -ExecutionPolicy Bypass -File %TEMP%\uds-04-docker-run.ps1
```
- Container `8d6367dcf889…`, **listening on 4840 after 0 s**.
- Same client probe against the container: **`=== SUMMARY: FAIL=0 ===`, client exit 0** — endpoints discovered, `Basic256Sha256`/`SignAndEncrypt` offered, session created, all 4 resources browsed, `D0` 0 → 777 → read-back 777 → restored 0, session closed cleanly.
- `docker stop -t 15 uds-04-opcuaserver` → exit 0; final state `exited exit=143 OOM=false`.

**Honest limitation on graceful shutdown:** the container log contains only `OPC UA server started. …`; the `Shutting down OPC UA server...` line at `src\UnifiedDeviceSimulator.OpcUaServer\Program.cs:83` was **not** emitted, and exit code 143 (128+SIGTERM) indicates the process was terminated by the signal rather than completing its own shutdown path. `Program.cs` is **not modified by this task** (`git status` shows only the three files in §1), so this is pre-existing container-shutdown behaviour of the unchanged host, not a regression introduced here. It is reported rather than claimed. For the same reason no graceful-shutdown claim is made from the local run — the harness has no console to send Ctrl+C to, so it `Kill()`s the process (the local transcript is labelled `process killed by harness`).

---

## 6. Lock-file and workspace hygiene

- No RID publish was used anywhere in this task, so the known `packages.lock.json` trap (`"net10.0/<rid>": {}` appended → `NU1004` on the next `restore --locked-mode`) was never triggered.
- `git status --porcelain -- ":(glob)**/packages.lock.json"` → **clean**, checked after the publish (§4 #6) and again at the end of the task.
- Final `git status --porcelain` shows only: the 3 files in §1 plus workflow artifacts (`scenario.json`, `tasks.md`, `tasks/04-opcuaserver-host/task.md`). No stray build output, no untracked files in the repo. All probes/harness/publish output live under `%TEMP%`.
- `coverage\` gained a new timestamped run directory from §4 #4, which is the CI-normal location for that artifact.

---

## 7. Deviations, decisions and notes

1. **`dotnet sln add --in-folder` does not exist** → used `--solution-folder`. `--include-references` defaults to true; harmless here because all three projects OpcUaServer references were already in the solution.
2. **New `CS8602` self-inflicted, then fixed** (§3.3) — the only warning this task ever added, and it does not survive into the final build.
3. **Assessment gap (recorded, not fixed — out of scope):** `assessment/projects/` contains **11** project documents and has **no `UnifiedDeviceSimulator.OpcUaServer.md`**, because the assessor enumerated projects from the solution and the host was out of solution at assessment time. Detail for this task therefore came from `assessment/projects/UnifiedDeviceSimulator.OpcUa.md` (0 binary/source-incompatible, 0 behavioral entries) plus direct repo inspection. `query_dotnet_assessment` was not called.
4. **No temporary multi-targeting was added.** Nothing in this task needed a `net8.0` target; the whole solution already sits at `net10.0`. **Nothing to hand to task 05 on that front.**
5. **`dotnet format --verify-no-changes` still fails with `ENDOFLINE`** — out of scope by the standing user decision. No `.gitattributes`, no git-config change, no reformatting was done. (Git also re-warns `LF will be replaced by CRLF` on `task.md`, same root cause.)
6. **No package was added, removed, replaced or re-versioned** by this task. The `CS0618` fixes are same-package API migrations within the already-installed `OPCFoundation.NetStandard.Opc.Ua` 1.5.378.210.

---

## 8. Decomposition assessment (gate, before first source edit)

Loaded the scenario **Execution** stage `execution.md` (all 7 sections) from the scenario skill root, plus `breakdown-hints/common.md` and `breakdown-hints/test.md` for the flavors in scope. `framework-migration.md` / `framework-web-migration.md` were not loaded — there is no .NET Framework or `System.Web` project in this task's scope.

**Verdict: `atomic` — no TaskBreaker escalation.** No hint fired:
- `multi-project-dependency-ordering` — needs a TFM change, multi-targeting, or a significant package change; none present (the sln edit adds a project that is already `net10.0` and already builds).
- `large-package-replacement-batch` — 0 packages replaced.
- `test-project-lifecycle` — no code moves between projects; one test project updated in the same task as the production code it covers.
- `test-framework-upgrade` — no test package change.
- `execution.md` §3 stub rules — no `// STUB:` markers in scope; the §3 package-replacement research trigger does not fire (same-package deprecations, no replacement package).

The three work streams (solution wiring, obsolete-API cleanup, runtime validation) are one coherent unit: the wiring is what makes the host buildable/testable by CI, the API cleanup is what the task owns, and the runtime proof is the acceptance evidence for both. Partial failure would not leave a half-migrated state — the sln edit is additive and revertible on its own.

---

## 9. Behavioral API review

- **`ApplicationInstance` telemetry ctor** — the new ctor requires a non-null `ITelemetryContext`. `DefaultTelemetry.Create(static _ => { })` yields a provider-less logger factory (measured: `IsEnabled` false at every level, zero console output, `ActivitySource` with no listeners), so the server's diagnostic output is unchanged from `TraceMasks = 0`. If a future task wants OPC UA logs or traces, that single field is the seam.
- **`TraceConfiguration` removal** — verified the property defaults to `null` and that `new TraceConfiguration().TraceMasks == 0`, so the deleted block restated the default. Confirmed empirically: `ValidateAsync` and server startup still succeed in 423/423 tests and in both runtime proofs.
- **`SelectEndpointAsync` nullability** — the async overload is nullable where the sync one was not; any future call site must null-check. Handled in the one place this task touched.
- **`ISession` vs `Session`** — the test helpers now depend on the `ISession` interface. `ReadAsync`/`WriteAsync`/`BrowseAsync` resolve via `ISessionClientMethods` on `ISession` (on the concrete `Session` they come from `SessionClientBatched`); `CloseAsync` comes from `IClientBase`. Any future helper must keep to interface members.

---

## 10. Integrity review (round 1)

**Reviewer verdict: `CHANGES SUGGESTED` — 0 blocking, 3 advisory.**
Review record: `.github\upgrades\scenarios\dotnet-version-upgrade\tasks\04-opcuaserver-host\review.md`

The reviewer independently resolved **all ten** obsolete-API replacements against the shipped `OPCFoundation.NetStandard.Opc.Ua.*` 1.5.378.210 assembly metadata and found **nothing invented, substituted, drifted, silenced or stubbed**; it confirmed the 8-arg `ISessionFactory.CreateAsync` overload and that the single-id `FindAsync(ExpandedNodeId, CancellationToken)` really comes from `IAsyncNodeTable`, and it independently verified the lock files are clean, `Directory.Build.props` / `ci.yml` / `.gitattributes` untouched, no `net8.0` multi-targeting, no suppression of any kind, `[Fact]` count 5 → 5 and FluentAssertions `.Should()` 23 → 24 (one added, none removed or weakened). It accepted the `TraceConfiguration` deletion (the deleted assignment restated `TraceMasks = None = 0x0`) and the static `ITelemetryContext` (no lifetime/thread-safety defect — the interface declares no `Dispose` and `ApplicationInstance` takes no ownership). It credited rather than penalised the negative disclosure about the container shutdown line.

### Actions taken

| Finding | Severity | Action |
|---|---|---|
| **R4-01** — `ConnectAsync` did not null-check the result of `SelectEndpointAsync`, so a null endpoint flowed into `new ConfiguredEndpoint(null, endpoint, …)` and would surface as an opaque `NullReferenceException`. | advisory | **FIXED.** Added `endpoint.Should().NotBeNull($"the server must advertise an endpoint at {endpointUrl}")` plus `endpoint!` before the `ConfiguredEndpoint` construction. This is the same nullable-annotation hazard that produced the `CS8602` in §3.3, so it is in scope for this task. |
| **R4-02** — in each of the 4 tests, `session.CloseAsync` is the first statement in `finally`, so a throw there would skip `host.DisposeAsync()` / `simulator.StopAsync()` (leaked port + temp PKI) and mask the real assertion failure. | advisory | **NOT FIXED — recorded as a follow-up.** The reviewer states explicitly this is the *pre-existing* `finally` shape, not a regression from this task; my rewrite (`session?.Close()` → `if (session != null) { await session.CloseAsync(...); }`) preserved the ordering exactly. Restructuring 4 `finally` blocks into nested `try`/`finally` is behaviour-neutral test-hygiene work outside this task's "Done when" and outside the upgrade's scope. Suggested fix for whoever takes it: nest `try { await session.CloseAsync(...); } finally { host/simulator teardown }`. |
| **R4-03** — `src\UnifiedDeviceSimulator.OpcUaServer\Program.cs:61` registers only `Console.CancelKeyPress`, no SIGTERM handler, so `docker stop` terminates at exit 143 and the shutdown path at `Program.cs:83` is unreachable. | advisory | **NOT FIXED — recorded as a follow-up.** Pre-existing, in a file this task does not modify, and outside "Done when". This is the root cause of the §5.3 observation, which the reviewer confirmed as technically correct. Suggested fix: register `PosixSignalRegistration.Create(PosixSignal.SIGTERM, ...)` (or rely on `AppDomain.CurrentDomain.ProcessExit`, already wired at `Program.cs:66`) so the existing `cts.Cancel()` path completes. |

### Re-validation after the R4-01 fix

| Command | Exit | Result |
|---|---|---|
| `dotnet build UnifiedDeviceSimulator.sln -c Release` (log `%TEMP%\uds-04-sln-build3.log`) | 0 | 0 errors, **1 warning** — still only the pre-existing `NuGet.Build.Tasks.Pack.targets(204,6)` notice on `UnifiedDeviceSimulator.Web`. **Compiler warnings: 0.** |
| `dotnet test UnifiedDeviceSimulator.sln --no-build -c Release --collect:"XPlat Code Coverage" --settings CodeCoverage.runsettings --results-directory ./coverage` (log `%TEMP%\uds-04-test2.log`) | 0 | **423 passed / 0 failed / 0 skipped**, 12 s. Coverage: `coverage\0f37ca57-fd19-4123-bcea-e5f6c8202b0b\coverage.cobertura.xml`. |

The runtime and Docker proofs in §5 were **not** re-run after the R4-01 fix: that fix touches only `ConnectAsync` in the test project, and the published host binary and the container image are byte-for-byte the ones already proven. Final `git status --porcelain` shows only the 3 code files plus workflow artifacts; `git status --porcelain -- ":(glob)**/packages.lock.json"` is **clean**.

**Final review state: no blocking finding open; 1 advisory fixed, 2 advisories recorded as follow-ups.**
