# 02-console-host: Validate and fix the Console application and its library subtree

Scope is `src\UnifiedDeviceSimulator.Console` together with the libraries it pulls in — `Core`, `Hosting`, `Simulators`, `Protocols.Mitsubishi`, `Protocols.Omron`, and transitively `Protocols.Modbus`, `Protocols.Keyence` and `OpcUa`. Console is validated first because it is the primary shipped artifact and because the Web host project-references it: anything wrong here propagates into task 03.

The assessment reports 0 package issues, 0 API issues and 0 estimated LOC impact for this subtree, so the expected work is compiler-warning triage and runtime verification rather than API migration. Multi-targeting is contingency only: add a `net8.0` target to a shared library here solely if a fix cannot hold on `net10.0` while the not-yet-validated Web host still has to build, and record every such target for Phase 2 removal.

Test work for this subtree belongs in this task — `tests\UnifiedDeviceSimulator.Tests` references `Console` directly for the non-interactive `CliClient` integration tests, so a Console-side fix and its test update land together.

**Done when**: `dotnet build src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj --configuration Release` succeeds with no new warnings; the Console- and CLI-related tests pass; `dotnet publish` for `win-x64 --self-contained true` produces an app that starts and runs a simulation session; and any temporary multi-targeting added to a shared library is listed for task 05.

---

## Research findings (confirmed against the repo before any edit)

Everything below was re-derived from the repository in this session, not carried over from the
task description. Where the description was imprecise, the correction is stated.

### Environment

| Item | Value |
|---|---|
| Working directory | `D:\source\repos\unified-device-simulator` |
| Branch / HEAD | `feature/upgrade-dotnet-10` @ `f6a33c6` (task 01 commit) |
| SDK | `10.0.405` (`dotnet --version`), no `global.json` |
| OS / RID | Windows_NT, `win-x64` |

### Actual dependency closure of `Console` (confirmed from the csproj files)

`task.md` described the subtree as "Console + Core, Hosting, Simulators, Protocols.Mitsubishi,
Protocols.Omron, transitively Protocols.Modbus, Protocols.Keyence and OpcUa". Confirmed exactly,
and the restore graph is **9 projects**:

```
Console
├─ Core
├─ Protocols.Mitsubishi
├─ Protocols.Omron
├─ Simulators
│  ├─ Protocols.Modbus      (Simulators.csproj:18)
│  └─ Protocols.Keyence     (Simulators.csproj:19)
└─ Hosting
   ├─ Core, Protocols.Mitsubishi, Protocols.Omron
   ├─ Protocols.Keyence     (Hosting.csproj:20)
   ├─ Simulators
   └─ OpcUa                 (Hosting.csproj:24)  ← brings OPCFoundation.* 1.5.378.210
```

All 9 are single-target `net10.0`. `Console.csproj` has no `TargetFrameworks` property and no
`RuntimeIdentifier`; `Directory.Build.props` sets `RestorePackagesWithLockFile=true` repo-wide and
adds `Microsoft.SourceLink.GitHub` 10.0.111 only when `IsPackable != 'false'` (Console and Tests are
`IsPackable=false`, so neither is packable and neither gets SourceLink).

### Assessment consultation (`query_dotnet_assessment`, execution.md Section 0)

| Project | Files | Issues | Mandatory / Potential / Optional | Packages |
|---|---|---|---|---|
| `src\UnifiedDeviceSimulator.Console` | 4 | **0** | 0 / 0 / 0 | 18 (2 explicit: `Microsoft.Extensions.DependencyInjection` 10.0.16, `Microsoft.Extensions.Logging.Console` 10.0.16) — all ✅ Compatible |
| `tests\UnifiedDeviceSimulator.Tests` | 34 | **0** | 0 / 0 / 0 | 28 — all ✅ Compatible |

**Package actions: none.** No package needs a version bump, replacement or removal, so execution.md
Section 3's *Package Replacement Research* trigger does **not** fire and no `get_instructions(kind='skill', query='<package id>')`
lookup is required. No `Api.0003` behavioral notices exist for either project, so no
`## Behavioral API review` section is required (0 incidents reported by the assessment for both).

### Baseline build of the target scope (measured in this session, before any edit)

```
dotnet build src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj --configuration Release --no-incremental
```
Exit code **0**, **2 warnings**, 0 errors. Log: `%TEMP%\uds-02-console-build-pre.log`.

Both warnings are `CS0618` in `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` (43,24) and
(135,13) — the two entries task 01 attributed as **pre-existing** (tracked to the
`OPCFoundation.NetStandard.Opc.Ua` 1.5.378.210 package, identical in the `net8.0` control build).
**Zero warnings originate in Console, Core, Hosting, Simulators or any Protocols project.**

### The work actually in scope

1. **3 × `CA2022`** (upgrade-caused per task 01's control experiment) — all in the **test project**,
   all the same shape: a fake-TCP-server helper that discards `NetworkStream.ReadAsync`'s return value.
   Confirmed by grep (`ReadAsync\(buf`) at exactly these sites and nowhere else:

   | File | Line | Enclosing test |
   |---|---|---|
   | `tests\UnifiedDeviceSimulator.Tests\IntegrationTests.cs` | 466 | `MitsubishiMCProtocol_TCP_ReadAsync_Should_Timeout_When_Server_Silent` |
   | `tests\UnifiedDeviceSimulator.Tests\Integration\RoundTripIntegrationTests.cs` | 349 | `McBinary_Tcp_Should_Surface_Plc_ErrorCode_On_Invalid_Request` |
   | `tests\UnifiedDeviceSimulator.Tests\Integration\RoundTripIntegrationTests.cs` | 385 | `McBinary_Tcp_Should_TimeOut_When_Server_Silent` |

   (`IntegrationTests.cs:896` also matches `ReadAsync` but is `ReadBytesExactlyAsync`, which already
   consumes the return value correctly — it is the repo's existing correct pattern and is not a finding.)

   **Pattern to apply**: capture the returned byte count and fail loudly if the request never arrived,
   rather than discarding it. These helpers only need "at least one request byte reached the fake
   server"; they never inspect the request body, so a count check is behaviour-preserving. No new
   test infrastructure, no `#pragma warning disable` (forbidden without recorded approval).

2. **Pre-existing warnings in the modified units.** The rule is "fix all warnings in projects you
   touched". The only project I touch is the **test project**, whose pre-existing warnings are
   11 × `CS0618` in `Integration\OpcUaRoundTripTests.cs` and 1 × `CS8602` in
   `Integration\SimulatorApiCatalogTests.cs:124`. Judgement recorded here, before editing:
   - The 11 `CS0618` are **obsolete OPC UA stack APIs**, not upgrade regressions (identical in the
     `net8.0` control). The suggested replacements (`ITelemetryContext`-based overloads) change how the
     OPC UA client is constructed and are exercised only by `OpcUaRoundTripTests`; migrating them is
     **task 04's** (OpcUaServer / OPC UA runtime) concern, where the same package surface is the whole
     subject. Touching them here would validate OPC UA under a Console task and blur task 04's scope.
   - The `CS8602` is a possible-null-dereference in an API-catalog test, unrelated to the upgrade.
   - **Decision: not fixed in this task; reported to the Orchestrator** rather than silently left.
     Console itself has zero warnings, so no library project is modified at all.

3. **Publish + runtime smoke run** — must mirror CI's release leg, which is the only place the
   self-contained Console artifact is produced (`.github/workflows/ci.yml`, `package` job):
   `dotnet publish src/UnifiedDeviceSimulator.Console/UnifiedDeviceSimulator.Console.csproj -c Release -r <rid> --self-contained true -o publish/app`.
   Locally: `-r win-x64`. "Runs a simulation session" is provable end-to-end with the published exe
   alone: `mitsubishi --port <p>` starts a headless simulator that waits for Ctrl+C, and the same exe's
   `status` / `write` / `read --json` client commands (`CliClient`) drive it.

### Facts confirmed / corrected

- `git show --stat 5e5b1b8 -- src/UnifiedDeviceSimulator.Console tests/UnifiedDeviceSimulator.Tests`
  → **4 files only**: the two csproj + their two `packages.lock.json`. **No `.cs` file in this subtree
  was touched by the retarget**, consistent with 0 API incidents. The CA2022 warnings therefore come
  from the analyzer level the `net10.0` TFM enables, not from edited code.
- `grep "// STUB:"` over `src` and `tests` → **no matches**. execution.md Section 3's stub-discovery
  and stub-resolution decomposition triggers do **not** fire.
- Console/CLI test surface: `CliClientTests.cs` (10 tests, in-process `CliClient.RunAsync` against
  real loopback simulators) and `ConsoleApplicationTests.cs` (19 tests, incl. `Program` arg parsing).
- `installer\Product.wxs` consumes `!(bindpath.publish)\app\**` — i.e. exactly the `-o publish/app`
  layout CI produces, so the local publish run also proves the MSI input layout (building the MSI
  itself needs `dotnet wix` + a tool restore and is out of this task's "Done when").

### Decomposition assessment (execution.md Section 3 + Section 5)

Loaded: `execution.md` (Sections 0, 3, 5) and the hint files for the flavors in scope —
`breakdown-hints/common.md` (always) and `breakdown-hints/test.md` (test projects in scope).
`framework-migration.md` / `framework-web-migration.md` not loaded: no .NET Framework or System.Web
project exists in this repo.

| Hint | Fired? | Why |
|---|---|---|
| common / `multi-project-dependency-ordering` | **No** | Scope does span 9 projects with inter-project references, but the detection condition also requires "TFM change, multi-targeting, or significant package updates". This task does none: all 9 are already `net10.0` and already build green together. There is no per-project migration step to order. |
| common / `large-package-replacement-batch` | **No** | 0 incompatible packages, 0 replacements. |
| test / `test-project-lifecycle` | **No** | Test projects do reference the modified projects, but no code moves between projects and no project reference changes, so there is nothing to update. The test edit is 3 local sites, not "significant rework". |
| test / `test-framework-upgrade` | **No** | No TFM change in this task; xunit 2.9.3 / Microsoft.NET.Test.Sdk 17.8.0 already resolve and run on `net10.0` (423 tests green in task 01). |
| execution.md §3 stub discovery / stub resolution | **No** | No `// STUB:` markers. |
| execution.md §3 package replacement research | **No** | No package needs replacement or removal. |

**Verdict: `atomic`** — no TaskBreaker escalation. The task is one coherent unit: fix 3 known
analyzer sites in one test project, then validate one artifact (Console) with build + tests + publish
+ smoke run. Partial failure cannot leave a half-migrated state because no project's TFM or package
graph changes.

### Multi-targeting contingency

Not expected to be needed: the fix is in the test project, which has no not-yet-validated consumer.
If any shared library ever needs a temporary `net8.0` target it will be listed here and in
`progress-details.md` for task 05 removal.
