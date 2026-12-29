# .NET Version Upgrade

## Preferences
- **Flow Mode**: Automatic
- **Target Framework**: .NET 10 (LTS) — End of support 2028-11-14

## Source Control
- **Source Branch**: feature/upgrade-dotnet-10
- **Working Branch**: feature/upgrade-dotnet-10
- **Commit Strategy**: After Each Task
- **Branch Sync**: Auto (Merge)

## Decisions
- Target is .NET 10 (LTS), not .NET 11 (STS). Chosen because LTS matches the support horizon of the
  previous .NET 8 baseline and the in-tree retarget already points at `net10.0`.
- The net8.0 → net10.0 retarget was already present in the working tree when this scenario was
  initialized (12 csproj files, all `packages.lock.json`, `Dockerfile`, `.github/workflows/ci.yml`,
  `README.md`, `.github/copilot-instructions.md`, `.github/ISSUE_TEMPLATE/bug_report.md`). It was
  saved as commit `5e5b1b8` ("Save work before starting dotnet-version-upgrade") before
  initialization, so the remaining work is validation and follow-up fixes, not the retarget itself.
- Work continues on the existing `feature/upgrade-dotnet-10` branch; no dedicated branch was created.
- **OpcUaServer build coverage**: add `src\UnifiedDeviceSimulator.OpcUaServer\UnifiedDeviceSimulator.OpcUaServer.csproj`
  to `UnifiedDeviceSimulator.sln` so `dotnet build` / `dotnet test` and the CI `test` job compile it. Chosen over adding a
  dedicated CI build leg.
- **No `global.json`**: the SDK is deliberately left unpinned, matching the current repository. Do not add one.
- **`dotnet format --verify-no-changes` ENDOFLINE failure is out of scope**: it is pre-existing and Windows-local
  (`core.autocrlf=true` + 170 files at `index=LF / working=CRLF` + `.editorconfig end_of_line = lf` + no `.gitattributes`);
  it reproduces identically on the `net8.0` control build and CI (ubuntu checkout) is unaffected. The user chose to record it
  as a known pre-existing failure and exclude it from this upgrade's gates. Do NOT add `.gitattributes` and do NOT change
  git config. Task 05's format gate is therefore informational only.
- **Pre-existing `CS0618` warnings (13) are to be FIXED in task 04**, not left and not suppressed: 11 in
  `tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs` and 2 in `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs`.
  They surface to task 05's gate once `OpcUaServer` joins the solution. The API mapping is recorded in
  `tasks/04-opcuaserver-host/task.md`.
- **`dotnet publish -r <rid>` rewrites every `packages.lock.json`** (appends `"net10.0/<rid>": {}`) because
  `Directory.Build.props` sets `RestorePackagesWithLockFile=true`; the next `restore --locked-mode` then fails with `NU1004`.
  Both escape hatches were tested and rejected (`-p:RestorePackagesWithLockFile=false` → `NU1005`, `--no-restore` → `NETSDK1047`).
  The user chose the **operating rule** over a durable `Directory.Build.props` change: after any local RID publish, revert
  `**/packages.lock.json` and verify none is dirty before committing.

## Upgrade Options

### Strategy
- Upgrade Strategy: Top-Down

## Strategy
**Selected**: Top-Down (Application-First)
**Rationale**: User override of the recommended All-at-Once. The assessment shows 11 SDK-style projects all already on
`net10.0` with 0 incompatible packages and 0 API issues, so the TFM bump itself is done (`5e5b1b8`); Top-Down is chosen
so that each entry point and its library subtree is validated independently, keeping every release artifact (Console
MSI/tar.gz, Web host, OPC UA container) separately provable and confining any `net10.0` break to one host.

### Execution Constraints
- Applications first, in priority order: Console → Web → OpcUaServer. Never upgrade a library ahead of its consumers.
- Libraries (`Core`, `Hosting`, `OpcUa`, `Protocols.*`, `Simulators`) are touched only when the application being
  validated needs a fix; they are not upgraded as standalone work.
- Multi-targeting is a **contingency, not a default**: the whole solution already sits at `net10.0`, so add a `net8.0`
  fallback target to a shared library only when a fix cannot hold while a not-yet-validated consumer still has to build.
  Record every temporary target for Phase 2 removal.
- Phase 2 (library consolidation) starts only when **all three** applications are green. Remove temporary
  multi-targeting and TFM-only `#if` symbols; leave non-TFM symbols (e.g. test-mode auth bypass guards) in place and
  report them.
- Validation gate per task mirrors CI: `dotnet restore --locked-mode`, Release build, `dotnet test` with
  `CodeCoverage.runsettings`, and `dotnet format --verify-no-changes`. Commit after each task.
- `src\UnifiedDeviceSimulator.OpcUaServer` is not referenced by `UnifiedDeviceSimulator.sln`, so solution-wide build and
  CI never compile it (only the tag-only `docker` job does). It must be validated on its own and its build coverage
  closed — see the plan task for the open choice.
