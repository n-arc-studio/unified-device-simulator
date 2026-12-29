# 01-toolchain-baseline: Verify the .NET 10 toolchain and record the true starting state

No source changes are expected here; this task establishes what the rest of the run is working against. Confirm a .NET `10.0.x` SDK is installed locally (CI pins `DOTNET_VERSION: 10.0.x` in `.github/workflows/ci.yml`). There is no `global.json` in the repo, so there is nothing to re-pin — confirm with the user whether they want SDK pinning added, and leave the repo unchanged if not.

Then run the four checks CI runs, in CI's exact form: `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` (this is what proves every `packages.lock.json` is still in sync with the retargeted TFMs), `dotnet build UnifiedDeviceSimulator.sln --configuration Release`, `dotnet test` with `CodeCoverage.runsettings`, and `dotnet format UnifiedDeviceSimulator.sln --verify-no-changes`. Because the retarget is already committed, this is the task that reveals how much follow-up work actually exists.

**Done when**: a `10.0.x` SDK is confirmed present; restore, build, test and format-verify have each been run and their results recorded; every failure and every new compiler warning is attributed as pre-existing or upgrade-caused; and the upgrade-caused items are named in the scope of tasks 02–05 rather than left implicit.

---

## Research findings (confirmed against the repo before execution)

### Toolchain

- `dotnet --info` → SDK **10.0.405** (commit `13555f31c6`, MSBuild 18.9.25), host 10.0.16, `win-x64`, OS 10.0.26300.
- Installed SDKs: `8.0.428`, `10.0.405`. Installed runtimes include `Microsoft.NETCore.App 10.0.14` / `10.0.16`,
  `Microsoft.AspNetCore.App 10.0.16`, `Microsoft.WindowsDesktop.App 10.0.16` (plus the 8.0.x set).
- CI requirement `DOTNET_VERSION: '10.0.x'` (`.github/workflows/ci.yml`, `env:` block) → **satisfied**.
- `dotnet --info` reports `global.json file: Not found`. Confirmed: no `global.json` anywhere in the repo.
  **Decision already taken by the user: do NOT add one** (`scenario-instructions.md` → Decisions → "No `global.json`").
  The repo stays unchanged on this point; nothing to re-pin.
- Consequence of not pinning: an SDK 11.x or 12.x on `PATH` would be picked up by `dotnet` here. Not a blocker for this run;
  recorded as a residual risk only.
- Environment difference vs CI: CI runs `ubuntu-latest`, this baseline runs on **Windows** (`win-x64`).
  Results are therefore "as-close-as-possible local reproduction", not byte-identical CI. Any Linux-only failure
  (path casing, `netsh`/signal handling, file locks) cannot be caught by this task.

### Scope inventory (verified, not assumed)

- `git rev-parse --abbrev-ref HEAD` → `feature/upgrade-dotnet-10`. `git status --short` → only
  `?? .github/upgrades/` (this workflow's own artifacts). **Working tree is otherwise clean**, so every result below
  is attributable to commit `5e5b1b8` and not to local drift.
- `git show --stat 5e5b1b8` confirms the retarget commit touched exactly 29 files: 12 `*.csproj`, 12 `packages.lock.json`,
  `Dockerfile`, `.github/workflows/ci.yml`, `README.md`, `.github/copilot-instructions.md`,
  `.github/ISSUE_TEMPLATE/bug_report.md`. No `.cs` file was touched by the retarget.
- **12 csproj on disk, all `<TargetFramework>net10.0</TargetFramework>`** (single-target, no `TargetFrameworks` anywhere):
  Console, Core, Hosting, OpcUa, **OpcUaServer**, Protocols.Keyence, Protocols.Mitsubishi, Protocols.Modbus,
  Protocols.Omron, Simulators, Web, Tests.
- **12 `packages.lock.json`** — one per csproj, including `OpcUaServer`. `Directory.Build.props` sets
  `RestorePackagesWithLockFile=true` for every project, so `--locked-mode` is meaningful repo-wide.
- **The solution references only 11 of the 12 projects.** `UnifiedDeviceSimulator.sln` project entries:
  Core, Protocols.Mitsubishi, Protocols.Omron, Simulators, Console, Tests, Protocols.Modbus, Protocols.Keyence,
  OpcUa, Hosting, Web (+ two solution folders `src`, `tests`). **`UnifiedDeviceSimulator.OpcUaServer` is absent** —
  so CI's `test` / `lint` / `docs` / `nuget` jobs never compile it; only the tag-only `docker` job does.
  This is the pre-existing coverage gap that task **04** owns.
- `Directory.Build.props` also pins `Microsoft.SourceLink.GitHub` 10.0.111 (GHSA-23fw-v26w-5fgq) for all
  `IsPackable != false` projects, and sets `Version=1.0.0` + assembly metadata.
- `tests\...\Tests.csproj`: `net10.0`, `Microsoft.AspNetCore.TestHost` **10.0.16** (deliberately pinned to the
  resolved `Microsoft.AspNetCore.App` 10.0.16 shared framework), `Microsoft.NET.Test.Sdk` 17.8.0,
  xunit 2.9.3 (GHSA-7jgj-8wvc-jh57 / GHSA-cmhx-cq75-c4mj), xunit.runner.visualstudio 2.5.3, coverlet.collector 6.0.0,
  FluentAssertions 6.12.0, Moq 4.20.69, `OPCFoundation.NetStandard.Opc.Ua.Client` 1.5.378.210, and an explicit
  `FrameworkReference Microsoft.AspNetCore.App` (required or `testhost.exe` fails to start — comment references #29).
  It project-references 9 projects including `Console` and `Hosting`.
- `src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj` has an `ImportSpaDist` target that copies
  `frontend\dist` → `wwwroot` **only when `frontend\dist\index.html` exists**. Checked: `frontend\dist` does **not**
  exist and `src\...\Web\wwwroot` does **not** exist. So the Web project builds API-only here — expected, and it means
  this baseline does **not** exercise the SPA path (task 03's concern).
- `CodeCoverage.runsettings` uses `friendlyName="XPlat code coverage"`, cobertura format, `IncludeDirectory src`.
- `.editorconfig` exists → `dotnet format --verify-no-changes` has real rules to enforce (including a charset/BOM rule,
  per commit `d64aac5`).
- `bin`/`obj` from a previous local build are present in all 11 solution projects (`OpcUaServer` has `obj` only).
  Stale `obj/project.assets.json` against a retargeted TFM is a known phantom-failure source, so the restore step is
  run fresh and its output read carefully rather than trusted from exit code alone.

### The four checks, in CI's exact form

CI's `test` job (ubuntu-latest) runs, in order:

```
dotnet restore UnifiedDeviceSimulator.sln --locked-mode
dotnet build UnifiedDeviceSimulator.sln --no-restore --configuration Release
dotnet test UnifiedDeviceSimulator.sln --no-build --configuration Release --collect:"XPlat Code Coverage" --settings CodeCoverage.runsettings --results-directory ./coverage
```

CI's `lint` job runs `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` then
`dotnet format UnifiedDeviceSimulator.sln --verify-no-changes --no-restore`.

So the four checks reproduce as the four commands above, run in that order, from the repo root, with
`--no-restore` / `--no-build` preserved so a format or test failure cannot be masked by an implicit restore/build.
`--locked-mode` is the check that proves all 12 lock files are in sync with the `net10.0` TFMs.

### Assessment consultation

Per `execution.md` Section 0, `query_dotnet_assessment` is skipped for prerequisite tasks — this task modifies no
projects. `assessment.md` was read as the index: 11 projects, 43 packages, **100% compatible / 0 incompatible /
0 upgrade-recommended**, **0 API incidents**, **0 code files with incidents**, estimated LOC impact `0+`.
`assessment/api-issues/most-frequent-api-issues.md` is therefore empty — there is no known breaking API to look for,
which raises the value of running the real checks rather than reasoning from the static report.

### No stubs

`grep "// STUB:"` over `src` and `tests` → no matches. No `STUB:package` / `STUB:api` markers exist, so the
Section 3 stub-resolution decomposition trigger does not fire.

### Decomposition assessment (gate)

Loaded `execution.md` (Section 3 Decomposition Rules + Section 5 Breakdown Hints flavor index) and the hint files
matching the flavors in scope: `breakdown-hints/common.md` and `breakdown-hints/test.md`.
`framework-migration.md` and `framework-web-migration.md` were **not** loaded — the assessment confirms no
.NET Framework and no System.Web project exists in this repo, so those flavors are absent from scope.

- `common.md / multi-project-dependency-ordering`: detection requires a task that *performs* a TFM change,
  multi-targeting, or significant package updates across 2+ projects. This task changes no project. **Not triggered.**
- `common.md / large-package-replacement-batch`: requires >5 packages with no compatible version. Assessment shows 0.
  **Not triggered.**
- `test.md / test-project-lifecycle`: applies to tasks that move code between projects or modify project references.
  Neither happens. **Not triggered.**
- `test.md / test-framework-upgrade`: applies to TFM upgrade / multi-targeting tasks. No TFM change here (already done
  in `5e5b1b8`). **Not triggered.**
- Core triggers: the scope is one coherent unit (run four commands, record results, attribute findings); the scope is
  known up-front without exploratory work; no part depends on another part's *output* in a way that needs a gate
  between them (the four commands are a fixed sequence, and a failure in one is recorded and the rest still run);
  partial failure cannot leave a half-migrated state because nothing is mutated.

**Verdict: `atomic` — no TaskBreaker escalation.**

### Expected follow-up mapping

Upgrade-caused findings are to be named into: **02** Console subtree, **03** Web host, **04** OpcUaServer + its
build-coverage gap, **05** Phase-2 consolidation / full-solution gate. Pre-existing findings are recorded here and
left out of the upgrade's scope unless an upgrade fix touches them.

---

## Results (executed — full evidence in `progress-details.md`)

| CI check (exact form) | Result |
|---|---|
| `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` | **PASS** (exit 0, 0 warnings) — all 11 in-solution lock files in sync with `net10.0` |
| `dotnet build UnifiedDeviceSimulator.sln --no-restore --configuration Release` | **PASS** (exit 0) — **0 errors, 18 warnings** |
| `dotnet test … --collect:"XPlat Code Coverage" --settings CodeCoverage.runsettings --results-directory ./coverage` | **PASS** (exit 0) — **423 passed / 0 failed / 0 skipped** |
| `dotnet format UnifiedDeviceSimulator.sln --verify-no-changes --no-restore` | **FAIL** (exit 2) — `error ENDOFLINE` on 83 `.cs` files; the same run also surfaces the 3 non-fatal `warning CA2022` listed below, so task 05's format leg must clear both |

Attribution was established with a **control build**: the pre-retarget tree (`5e5b1b8~1`, `net8.0`) was extracted and
built on the same machine with the same SDK 10.0.405, so the TFM is the only variable.

- **Upgrade-caused — exactly 3 warnings, all `CA2022`** (`NetworkStream.ReadAsync` return value discarded), new only
  at the `net10.0` default `AnalysisLevel`:
  `tests\UnifiedDeviceSimulator.Tests\IntegrationTests.cs(466)`,
  `tests\...\Integration\RoundTripIntegrationTests.cs(349)` and `(385)`.
  → **Named into task 02's scope** (Mitsubishi/protocol integration tests; test work belongs to the application task
  that caused it). Fix: capture the returned byte count and loop/assert instead of discarding it.
- **Pre-existing — 14 compiler warnings + 1 packaging notice**, byte-identical in the control build: 13 × `CS0618` obsolete-API from
  `OPCFoundation.NetStandard.Opc.Ua` 1.5.378.210 (`OpcUaServerHost.cs` 43/135; `OpcUaRoundTripTests.cs` ×11),
  1 × `CS8602` (`SimulatorApiCatalogTests.cs` 124), plus 1 × `NuGet.Build.Tasks.Pack.targets(204,6)` "packaging disabled"
  on the Web project (a build notice, not a compiler warning). Not this run's scope.
- **The `dotnet format` failure is pre-existing / environment-caused, not upgrade-caused.** The `net8.0` control tree
  fails **identically** (exit 2, `ENDOFLINE` only, 83 files). Root cause: `core.autocrlf=true` + 170 tracked files at
  `i/lf w/crlf` + `.editorconfig end_of_line = lf` + **no `.gitattributes`**. CI runs on `ubuntu-latest` where checkout
  is LF, so it passes there. Left unfixed (repo hygiene, out of scope; re-normalising 170 files is an unrelated diff) —
  **reported to the user** with the recommended `.gitattributes` (`* text=auto eol=lf`).
- **Supplementary**: `dotnet build src\UnifiedDeviceSimulator.OpcUaServer\…csproj -c Release` → **exit 0, 0 warnings,
  0 errors**. The out-of-solution host already compiles clean on `net10.0`, so **task 04's** remaining risk is the
  build-coverage wiring plus the runtime "accepts an OPC UA session" check, not compilation.
- **Task 03 note**: `frontend\dist` and `Web\wwwroot` are absent, so this baseline built the Web host **API-only**;
  the SPA→`wwwroot` path is still unexercised.
- **Task 05 note**: the full-solution gate is currently green on restore/build/test; the format leg will stay red on
  any Windows box with `core.autocrlf=true` unless the `.gitattributes` decision is taken.
