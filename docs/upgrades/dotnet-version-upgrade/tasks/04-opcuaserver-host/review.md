# Integrity review — `04-opcuaserver-host`

Repository: `D:\source\repos\unified-device-simulator` · branch `feature/upgrade-dotnet-10` · HEAD `a9c9233`
Reviewer: IntegrityReviewer · Round 1 · 2026-12-27

## Verdict

**CHANGES SUGGESTED** — no blocking findings. Three advisory findings, none of which is a
correctness defect introduced by this task.

## Change set reviewed

Established from the working tree, not from the dispatch list (`git status --porcelain`):

| File | Diff |
|---|---|
| `UnifiedDeviceSimulator.sln` | +15 / −0 |
| `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` | +7 / −5 |
| `tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs` | +63 / −51 |
| `.github\upgrades\...\scenario.json`, `tasks.md`, `tasks\04-opcuaserver-host\task.md` | workflow artifacts, context only |

`git status --porcelain -- ":(glob)**/packages.lock.json"` → **clean** (independently re-verified).
No untracked files in the repo other than this workflow's own `progress-details.md`.
`Directory.Build.props`, `Dockerfile`, `.github\workflows\ci.yml`, `.gitattributes` and git config are
untouched. No `net8.0` multi-targeting anywhere in the diff.

## Integrity categories — result

**Invented — none.** Every replacement was resolved against the shipped
`OPCFoundation.NetStandard.Opc.Ua.*` **1.5.378.210** assemblies (XML doc member lists under
`%USERPROFILE%\.nuget\packages\...\1.5.378.210\lib\net10.0\`). All ten signatures exist with the
exact argument shape used at the call sites:

| Call site | Shipped declaration |
|---|---|
| `DefaultTelemetry.Create(static _ => { })` | `M:Opc.Ua.DefaultTelemetry.Create(System.Action{Microsoft.Extensions.Logging.ILoggingBuilder})` — `Opc.Ua.Core` ✔ |
| `new ApplicationInstance(configuration, Telemetry)` | `M:Opc.Ua.Configuration.ApplicationInstance.#ctor(Opc.Ua.ApplicationConfiguration,Opc.Ua.ITelemetryContext)` ✔ |
| `CoreClientUtils.SelectEndpointAsync(cfg, url, bool, int, ITelemetryContext, CancellationToken)` | `M:Opc.Ua.Client.CoreClientUtils.SelectEndpointAsync(ApplicationConfiguration,String,Boolean,Int32,ITelemetryContext,CancellationToken)` ✔ (arg order exact) |
| `SessionFactory.CreateAsync(cfg, ep, updateBeforeConnect, sessionName, sessionTimeout, identity, preferredLocales, ct)` | `M:Opc.Ua.Client.ISessionFactory.CreateAsync(ApplicationConfiguration,ConfiguredEndpoint,Boolean,String,UInt32,IUserIdentity,IList{String},CancellationToken)` ✔ (the 8-arg overload, not the 9-arg one) |
| `new DefaultSessionFactory(Telemetry)` | `M:Opc.Ua.Client.DefaultSessionFactory.#ctor(Opc.Ua.ITelemetryContext)` ✔ |
| `session.ReadAsync(null, 0, TimestampsToReturn.Both, ids, ct)` | `M:Opc.Ua.ISessionClientMethods.ReadAsync(RequestHeader,Double,TimestampsToReturn,ReadValueIdCollection,CancellationToken)` ✔ |
| `session.WriteAsync(null, ops, ct)` | `M:Opc.Ua.ISessionClientMethods.WriteAsync(RequestHeader,WriteValueCollection,CancellationToken)` ✔ |
| `session.BrowseAsync(null, null, 0, descs, ct)` | `M:Opc.Ua.ISessionClientMethods.BrowseAsync(RequestHeader,ViewDescription,UInt32,BrowseDescriptionCollection,CancellationToken)` ✔ |
| `session.CloseAsync(CancellationToken.None)` | `M:Opc.Ua.IClientBase.CloseAsync(CancellationToken)` ✔ |
| `session.NodeCache.FindAsync(typeNode, ct)` | `M:Opc.Ua.IAsyncNodeTable.FindAsync(ExpandedNodeId,CancellationToken)` ✔ (`INodeCache` itself only declares the `IList<>` overload — the single-id form comes from `IAsyncNodeTable`, as the record states) |

`ISession.NodeCache` and `ISession.NamespaceUris` both exist on the interface, so the
`Session` → `ISession` widening is sound. The record's two assembly-placement claims are also
correct: `ITelemetryContext` is declared in **`Opc.Ua.Types`** (namespace `Opc.Ua`), `DefaultTelemetry`
in **`Opc.Ua.Core`**.

**Substituted — none.** No new `.cs` file, no `// STUB:` marker anywhere in `src`/`tests`, no
`PackageReference` removed or added, no local imitation of a package type.

**Drifted — none.** The diff is confined to the three files the task and `scenario-instructions.md`
name. No `TargetFramework`/`TargetFrameworks` moved, no package touched (the pinned 1.5.378.210 is
unchanged), no lock file rewritten, no CI workflow edited. Editing
`src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` is authorized: `scenario-instructions.md`
names it as one of the two `CS0618` owners to be fixed in this task, and the Top-Down constraint
permits touching a library when the application being validated needs the fix.

**Silenced — none.**
- No `#pragma warning disable`, `NoWarn`, `WarningsNotAsErrors`, `TreatWarningsAsErrors`,
  `WarningLevel`, `SuppressMessage`, or `.editorconfig` change in the diff or in any props file.
- `[Fact]`/`[Theory]` count: **5 before, 5 after** — no test deleted, commented out, or attributed
  `[Ignore]`/`[TestCategory("Skip")]`.
- FluentAssertions `.Should()` count: **23 before → 24 after**. Every original assertion survives the
  async rewrite (`results.Should().HaveCount(1)` → `response.Results.Should().HaveCount(1)`,
  `results[0].StatusCode.Code` → `response.Results[0].StatusCode.Code`, `references.Should().NotBeEmpty`,
  `subtypes.Should().HaveCount(1)`, the bidirectional-synchronisation and bit-device assertions all
  unchanged). The single added assertion is the new `secured.Should().NotBeNull(...)`. Nothing weakened.
- No `catch` block added; no exception-swallowing introduced.
- The `TraceConfiguration` block deletion is an API migration, not a suppression — see the assessment
  below.

## Standing constraints — result

| Constraint | Result |
|---|---|
| No warning suppression of any kind | ✔ held |
| No `.gitattributes`, no git-config change, no reformatting | ✔ held (diff is semantic only; no whitespace-only hunks) |
| `Directory.Build.props` not modified | ✔ held |
| No RID publish → lock files clean | ✔ verified independently: `git status -- ":(glob)**/packages.lock.json"` empty |
| No temporary `net8.0` multi-targeting | ✔ held |
| Option (a): project in `.sln`, **no** separate CI build leg | ✔ held — `ci.yml` untouched |
| `IsPackable=false` keeps it out of `dotnet pack` | ✔ `<IsPackable>false</IsPackable>` present in the csproj; `Directory.Build.props` gates `GeneratePackageOnBuild` on `'$(IsPackable)' != 'false'`, so the property is never set for this project |

## `.sln` edit — well-formed and complete

`{E62C6577-9A40-4AC4-9AA4-E9F69E18648E}` occurs exactly 15 times and nowhere collides with an
existing project. All three required sections are present and match the conventions of the other
11 projects:

- `Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}")` entry (line 32) with the correct relative path
  (`Test-Path` → `True`) and no spurious `ProjectTypeGuids`.
- All 12 `ProjectConfigurationPlatforms` rows (Debug/Release × `Any CPU`/`x64`/`x86`, each
  `ActiveCfg` + `Build.0`, all mapped to `Any CPU`) — identical shape to `{C134A581-…}` (Web).
- `NestedProjects` row (line 198) under `src` `{827E0CD3-B72D-47B6-A68D-7590B98EB39B}`, consistent
  with Modbus/Keyence/OpcUa/Hosting/Web.

Downstream effects checked: `dotnet test` skips the project (no `Microsoft.NET.Test.Sdk`, so
`IsTestProject` is unset); the `Dockerfile` publishes the csproj directly and is unaffected by the
sln membership; no script or workflow enumerates solution projects in a way the 12th entry breaks.

## `TraceConfiguration` deletion — accepted

The deletion is safe. `TraceConfiguration.TraceMasks` is documented in the shipped assembly as
`None = 0x0` being "do not output any messages", and the deleted assignment set exactly that value,
so it restated the default rather than selecting a non-default one. The only way the deletion could
change behaviour is if `ApplicationConfiguration`'s default `TraceConfiguration` carried non-zero
masks, which the shipped metadata does not support. `ApplicationConfiguration.ValidateAsync` clearly
tolerates the absent value — the server starts and accepts sessions in the runtime evidence.

I attempted to reproduce the record's two specific measurements
(`new ApplicationConfiguration().TraceConfiguration == null` → `True`,
`new TraceConfiguration().TraceMasks == 0`) by reflecting over
`opcfoundation.netstandard.opc.ua.core\1.5.378.210\lib\net48\Opc.Ua.Core.dll`; the assembly loaded
(`1.5.378.0`) but `Activator.CreateInstance` threw `TypeInitializationException` on the missing
net48 dependency chain, so the instance-level values are **not independently reproduced here**.
The conclusion does not depend on them: the observable outcome (legacy trace sink silent) is the
same under either default, and the runtime evidence in `progress-details.md` §5 shows a clean start
with empty stderr and no trace output. Not a finding.

## `DefaultTelemetry.Create(static _ => { })` lifetime — no defect

The user asked specifically about the process-wide static. Checked and clear:

- `Opc.Ua.ITelemetryContext` declares only `CreateMeter`, `LoggerFactory`, `ActivitySource` — **no
  `Dispose`**. Nothing can dispose the context through the interface.
- `Opc.Ua.Configuration.ApplicationInstance` exposes no documented `Dispose`/`Dispose(bool)` in
  1.5.378.210 (only `StartAsync(ServerBase)` / `StopAsync()`), and `OpcUaServerHost.StopAsync()`
  calls only `StopAsync()` — so no consumer takes ownership of the shared instance.
- Thread-safety: `static readonly` initialization is lazy and thread-safe under .NET 10; the field
  is written once. `DefaultSessionFactory` is likewise stateless beyond the telemetry reference.
- Blast radius: `OpcUaServerHost` is consumed by `OpcUaSimulator.cs`, `Program.cs` (OpcUaServer) and
  the four test methods. One context per process is the intended shape.

Recorded as verified, not as a finding.

## Async conversion of the test helpers — semantics preserved

`ReadValue`/`WriteValue`/`BrowseChildren`/`BrowseSingle` → `…Async` taking `ISession`; `ConnectAsync`
→ `Task<ISession>`. No `finally` lost a cleanup step (all four still close the session, dispose the
host, stop the simulator, in the same order). No unawaited task: every `…Async` call in the file is
either `await`ed or is the method's own returned `Task`. No `.Result` / `GetAwaiter().GetResult()`
introduced. `ConfigureAwait` usage is unchanged from the file's pre-existing style (the test file
never used it; `OpcUaServerHost` still uses it consistently) — with no blocking waits, xUnit's
`AsyncTestSyncContext` poses no deadlock risk. `NodeCache.FindAsync` keeps `Find`'s semantics
(cache lookup, `null` when absent, no fetch) and the `node.Should().NotBeNull(...)` guard is intact.

## Record integrity (`progress-details.md`)

The evidence supports the claims; nothing asserted is contradicted by the tree.

- The lock-file, suppression, scope and `IsPackable` claims all reproduce from the working tree.
- The Docker section is internally consistent and, notably, **discloses a negative**: the
  `Shutting down OPC UA server...` line at `src\UnifiedDeviceSimulator.OpcUaServer\Program.cs:83`
  was *not* observed and the container exited `143`. That disclosure is technically correct —
  `Program.cs:61` registers only `Console.CancelKeyPress` (Ctrl+C), never a SIGTERM handler, so
  `docker stop`'s SIGTERM terminates the process by default disposition (128+15 = 143) and line 83
  is unreachable. The record resists the temptation to claim graceful shutdown. Credited.
- The self-reported transient `CS8602` (§3.3) and the `--in-folder` → `--solution-folder`
  correction (§7.1) are candid and match the final code.
- Not independently re-run (out of a reviewer's remit): the build/test/pack/publish/docker command
  outcomes in §4–§5. Nothing in the tree contradicts them.

## Findings

### R4-01 · advisory · open — `tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs:76-77`

`CoreClientUtils.SelectEndpointAsync` is nullable-annotated where the sync `SelectEndpoint` was not —
the executor established this by hitting `CS8602` and added a guard at line 343. The same nullable
result is consumed **unguarded** in `ConnectAsync`: a `null` endpoint flows into
`new ConfiguredEndpoint(null, endpoint, …)` and then into `SessionFactory.CreateAsync`, so a failed
endpoint discovery surfaces as an opaque `NullReferenceException` from inside the stack rather than a
readable test failure. Not a behaviour regression (the old code would also NRE), but the fix was
applied at one of the two call sites only.

Suggested fix:
```csharp
var endpoint = await CoreClientUtils.SelectEndpointAsync(configuration, endpointUrl, false, 15000, Telemetry, CancellationToken.None);
endpoint.Should().NotBeNull($"the server must offer an unsecured endpoint at {endpointUrl}");
var configuredEndpoint = new ConfiguredEndpoint(null, endpoint!, EndpointConfiguration.Create(configuration));
```

### R4-02 · advisory · open — `OpcUaRoundTripTests.cs:191-200, 241-250, 283-292, 319-328`

`session.CloseAsync` is still guaranteed to be *called* whenever `session` is non-null (the
`?.` → `if (session != null)` rewrite is correct — a null-conditional cannot carry an `await`).
But it is the first statement in the `finally`, so if it throws, `host.DisposeAsync()` and
`simulator.StopAsync()` are skipped: the bound port and the temp PKI root leak into subsequent tests,
and the resulting exception masks the original assertion failure. Pre-existing exposure (the obsolete
`Close()` had the same shape), so not introduced here — but the async rewrite is the natural moment
to close it.

Suggested fix (guarantees teardown without swallowing anything):
```csharp
finally
{
    try
    {
        if (session != null)
        {
            await session.CloseAsync(CancellationToken.None);
        }
    }
    finally
    {
        await host.DisposeAsync();
        await simulator.StopAsync();
    }
}
```

### R4-03 · advisory · open — `src\UnifiedDeviceSimulator.OpcUaServer\Program.cs:61` (pre-existing, outside this task's file scope)

The container host handles only `Console.CancelKeyPress`; there is no SIGTERM handler. Under
`docker stop` the process dies on the signal (exit 143) and the shutdown path at `Program.cs:83`
never runs, so the OPC UA server is not closed cleanly and its certificate stores are not
quiesced. This task did not touch `Program.cs` and the task's "Done when" does not require graceful
shutdown, so this is **not** a defect of this change — it is a real gap in the container entry point
that this task's runtime proof happened to expose. Recommend recording it as a follow-up item
(e.g. `AppDomain.CurrentDomain.ProcessExit` / `PosixSignalRegistration` driving the existing
`cts.Cancel()`), not fixing it inside this task.

## Resolved

None — round 1, no prior record.
