# .NET Version Upgrade Plan

## Overview

**Target**: `UnifiedDeviceSimulator.sln` — 11 SDK-style projects (10 under `src\`, 1 test project) moving from `net8.0` to `net10.0` (.NET 10 LTS), plus `src\UnifiedDeviceSimulator.OpcUaServer`, which sits on disk at `net10.0` but is not referenced by the solution.

**Scope**: medium solution — ~19k LOC across 83 code files, 43 NuGet packages all compatible with the target, 0 API incidents, 0 code files with incidents, no .NET Framework projects, no non-SDK-style projects. The `net8.0` → `net10.0` retarget itself is **already committed** (`5e5b1b8`): every csproj TFM, every `packages.lock.json`, `Dockerfile`, `.github/workflows/ci.yml`, `README.md`, `.github/copilot-instructions.md` and `.github/ISSUE_TEMPLATE/bug_report.md`. What remains is validation of that atomic change and any follow-up fixes it uncovers.

### Selected Strategy

**Top-Down (Application-First)** — Applications upgraded first, libraries multi-targeted temporarily.

**Rationale**: The user deliberately overrode the All-at-Once recommendation. Applied to a solution whose TFM bump is already in one commit, Top-Down's value is not the TFM ordering — it is **per-application validation with a bounded blast radius**: each entry point and the library subtree it pulls in is proven green independently, so a `net10.0` break found in the Web host does not stall the Console release, and each of the three release artifacts (MSI/tar.gz, Web host, OPC UA container) gets its own checkpoint. Multi-targeting is therefore a **contingency, not a default** here: the whole solution already sits at `net10.0`, so a `net8.0` fallback target is added to a shared library only if a fix cannot be made to hold while a not-yet-validated consumer still has to build — and Phase 2 removes anything added.

**Application vs library classification**

Applications (priority order):

1. `UnifiedDeviceSimulator.Console` — primary shipped artifact (MSI on Windows, tar.gz on Linux/macOS) and a compile-time project reference of the Web host, so it must be right first.
2. `UnifiedDeviceSimulator.Web` — ASP.NET Core host (REST API + SPA), second release artifact; depends on Console, so it follows it.
3. `UnifiedDeviceSimulator.OpcUaServer` — container-only host published to GHCR; validated last because it is outside the solution and needs its own build wiring.

Libraries (touched only when an application above needs them, never upgraded ahead of their consumers): `Core`, `Hosting`, `OpcUa`, `Protocols.Keyence`, `Protocols.Mitsubishi`, `Protocols.Modbus`, `Protocols.Omron`, `Simulators`.

Test project: `UnifiedDeviceSimulator.Tests` — already at `net10.0`; its work belongs to whichever application task caused it, never a standalone task.

**Application dependency map** (direct project references)

- `Console` → `Core`, `Protocols.Mitsubishi`, `Protocols.Omron`, `Simulators`, `Hosting`
- `Web` → `Core`, `Hosting`, `Console`
- `OpcUaServer` → `OpcUa`, `Simulators`, `Protocols.Mitsubishi` — *not referenced by the solution*
- `Tests` → `Core`, `Hosting`, `OpcUa`, `Protocols.Keyence`, `Protocols.Mitsubishi`, `Protocols.Modbus`, `Protocols.Omron`, `Simulators`, `Console`

**Phase 2 trigger**: all three applications validated green, and no project, lock file or CI leg still needs a pre-`net10` target.

## Upgrade Options

| Option | Selected | Why |
|--------|----------|-----|
| Upgrade Strategy | Top-Down | User override of the All-at-Once recommendation — with the TFM bump already committed, upgrading entry points first and validating each with its library subtree keeps every release artifact independently provable and confines any `net10.0` break to one host instead of the whole solution. |

## Tasks

### 01-toolchain-baseline: Verify the .NET 10 toolchain and record the true starting state

No source changes are expected here; this task establishes what the rest of the run is working against. Confirm a .NET `10.0.x` SDK is installed locally (CI pins `DOTNET_VERSION: 10.0.x` in `.github/workflows/ci.yml`). There is no `global.json` in the repo, so there is nothing to re-pin — confirm with the user whether they want SDK pinning added, and leave the repo unchanged if not.

Then run the four checks CI runs, in CI's exact form: `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` (this is what proves every `packages.lock.json` is still in sync with the retargeted TFMs), `dotnet build UnifiedDeviceSimulator.sln --configuration Release`, `dotnet test` with `CodeCoverage.runsettings`, and `dotnet format UnifiedDeviceSimulator.sln --verify-no-changes`. Because the retarget is already committed, this is the task that reveals how much follow-up work actually exists.

**Done when**: a `10.0.x` SDK is confirmed present; restore, build, test and format-verify have each been run and their results recorded; every failure and every new compiler warning is attributed as pre-existing or upgrade-caused; and the upgrade-caused items are named in the scope of tasks 02–05 rather than left implicit.

---

### 02-console-host: Validate and fix the Console application and its library subtree

Scope is `src\UnifiedDeviceSimulator.Console` together with the libraries it pulls in — `Core`, `Hosting`, `Simulators`, `Protocols.Mitsubishi`, `Protocols.Omron`, and transitively `Protocols.Modbus`, `Protocols.Keyence` and `OpcUa`. Console is validated first because it is the primary shipped artifact and because the Web host project-references it: anything wrong here propagates into task 03.

The assessment reports 0 package issues, 0 API issues and 0 estimated LOC impact for this subtree, so the expected work is compiler-warning triage and runtime verification rather than API migration. Multi-targeting is contingency only: add a `net8.0` target to a shared library here solely if a fix cannot hold on `net10.0` while the not-yet-validated Web host still has to build, and record every such target for Phase 2 removal.

Test work for this subtree belongs in this task — `tests\UnifiedDeviceSimulator.Tests` references `Console` directly for the non-interactive `CliClient` integration tests, so a Console-side fix and its test update land together.

**Done when**: `dotnet build src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj --configuration Release` succeeds with no new warnings; the Console- and CLI-related tests pass; `dotnet publish` for `win-x64 --self-contained true` produces an app that starts and runs a simulation session; and any temporary multi-targeting added to a shared library is listed for task 05.

---

### 03-web-host: Validate and fix the ASP.NET Core Web host

Scope is `src\UnifiedDeviceSimulator.Web` plus `Core` and `Hosting`; `Console` was proven in task 02. The Web host is the second release artifact and carries the REST API and the SPA.

The static assessment found no API incidents, so the realistic risk is **behavioral** rather than compile-time: ASP.NET Core changes between 8 and 10 around routing and minimal APIs, DI lifetimes, logging, and JSON defaults can alter responses without breaking the build. The existing integration tests are the primary evidence, and they run in-memory through `Microsoft.AspNetCore.TestHost` pinned to `10.0.16` to match the `net10.0` shared framework — keep that pin aligned with the runtime the solution actually resolves, and note that `Hosting` needs its `FrameworkReference` to `Microsoft.AspNetCore.App` or the test host will fail to start.

The SPA under `frontend\` is Node/Vite and out of scope for this scenario, but the Web build copies `frontend/dist` into `wwwroot`, so a local Web build may need that output present.

**Done when**: the Web host builds Release with no new warnings; the TestHost-based integration tests pass; `dotnet publish src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj --configuration Release -r win-x64 --self-contained true` succeeds; and the published host starts and serves the REST API end to end.

---

### 04-opcuaserver-host: Validate the out-of-solution OPC UA server host and close its build-coverage gap

Scope is `src\UnifiedDeviceSimulator.OpcUaServer` (referencing `OpcUa`, `Simulators`, `Protocols.Mitsubishi`) **and** the build/CI wiring that compiles it.

This is the one project the upgrade cannot be assumed to have covered. It exists on disk and was retargeted to `net10.0`, but `UnifiedDeviceSimulator.sln` references only 11 of the 12 projects, so every CI job that runs against the solution — `test`, `lint`, `docs`, `nuget` — never compiles it. The only place it is built is the `docker` job, which runs **only on `v*` tags**. A `net10.0` break here would therefore first surface at release time. The gap is pre-existing and not caused by the upgrade, but the upgrade is what makes closing it worthwhile.

How to close it is a user decision: (a) add the project to `UnifiedDeviceSimulator.sln` so restore, build, test and CI all cover it — lowest cost, since it is already SDK-style and `IsPackable=false` keeps it out of `dotnet pack`; or (b) add an explicit `dotnet build src/UnifiedDeviceSimulator.OpcUaServer/UnifiedDeviceSimulator.OpcUaServer.csproj` leg to the CI `test` job. (a) is the recommendation unless the project is deliberately kept out of the solution. Research starting point: the OPC UA stack is reflection-dependent (the project sets `PublishTrimmed=false`), so confirm the server actually starts and accepts a session on `net10.0` — compiling is not sufficient evidence.

**Done when**: the project builds Release on `net10.0`; it is compiled by the solution build or by a dedicated CI leg per the confirmed choice; `docker build -f Dockerfile .` succeeds locally; and the container starts and accepts an OPC UA session on port 4840.

---

### 05-library-consolidation: Phase 2 — consolidate the libraries and run the full-solution validation

Phase 2 runs only after all three applications are green. Sweep all eight libraries, the test project and the out-of-solution host to confirm the end state of the repository: remove any temporary `<TargetFrameworks>` multi-targeting and any TFM-conditional compilation (`#if NET8_0` / `#if NET10_0`) introduced during tasks 02–04. Clean up **target-framework symbols only** — a symbol that guards something other than a framework difference, such as a test-mode authentication bypass, is not scaffolding, does not become dead when a TFM is dropped, stays in place, and must be reported. Confirm no `net8.0` survives in any `TargetFramework*` property and that every `packages.lock.json` still matches its project.

This task carries the whole-solution validation for the run, so it is also where the deferred post-upgrade recommendations get recorded rather than started: Aspire integration and ARM64 migration are the two applicable follow-ups for this repo.

**Done when**: all 12 csproj files single-target `net10.0`; no `TargetFrameworks` property and no upgrade-introduced TFM-only `#if` remains; `dotnet restore UnifiedDeviceSimulator.sln --locked-mode`, `dotnet build UnifiedDeviceSimulator.sln --configuration Release`, `dotnet test UnifiedDeviceSimulator.sln --configuration Release` with every test passing, and `dotnet format UnifiedDeviceSimulator.sln --verify-no-changes` all succeed; no vulnerable package versions remain (the advisories already remediated in-tree — GHSA-23fw-v26w-5fgq via SourceLink, GHSA-7jgj-8wvc-jh57 / GHSA-cmhx-cq75-c4mj via xunit — stay remediated); and the Aspire-integration and ARM64-migration follow-ups are recorded as deferred.
