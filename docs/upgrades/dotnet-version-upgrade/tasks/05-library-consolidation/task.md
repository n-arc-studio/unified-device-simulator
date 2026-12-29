# 05-library-consolidation: Phase 2 — consolidate the libraries and run the full-solution validation

Phase 2 runs only after all three applications are green. Sweep all eight libraries, the test project and the out-of-solution host to confirm the end state of the repository: remove any temporary `<TargetFrameworks>` multi-targeting and any TFM-conditional compilation (`#if NET8_0` / `#if NET10_0`) introduced during tasks 02–04. Clean up **target-framework symbols only** — a symbol that guards something other than a framework difference, such as a test-mode authentication bypass, is not scaffolding, does not become dead when a TFM is dropped, stays in place, and must be reported. Confirm no `net8.0` survives in any `TargetFramework*` property and that every `packages.lock.json` still matches its project.

This task carries the whole-solution validation for the run, so it is also where the deferred post-upgrade recommendations get recorded rather than started: Aspire integration and ARM64 migration are the two applicable follow-ups for this repo.

**Done when**: all 12 csproj files single-target `net10.0`; no `TargetFrameworks` property and no upgrade-introduced TFM-only `#if` remains; `dotnet restore UnifiedDeviceSimulator.sln --locked-mode`, `dotnet build UnifiedDeviceSimulator.sln --configuration Release`, `dotnet test UnifiedDeviceSimulator.sln --configuration Release` with every test passing, and `dotnet format UnifiedDeviceSimulator.sln --verify-no-changes` all succeed; no vulnerable package versions remain (the advisories already remediated in-tree — GHSA-23fw-v26w-5fgq via SourceLink, GHSA-7jgj-8wvc-jh57 / GHSA-cmhx-cq75-c4mj via xunit — stay remediated); and the Aspire-integration and ARM64-migration follow-ups are recorded as deferred.

## Research findings (confirmed against the repo, before any edit)

Executed inline by the Orchestrator: the sub-agent quota was exhausted (`402 You have exceeded your monthly quota`)
before this task could be dispatched to TaskExecutor, so the scenario's fallback path applies and the stage was run
directly, loading the task's matched skills (`managing-target-frameworks`, `building-projects`,
`modifying-project-properties`).

**Sweep of the actual repo, not the plan's assumptions:**

- **TFMs** — `grep 'TargetFrameworks?>|net[0-9]' **/*.csproj`: exactly **12** `<TargetFramework>` properties, **all `net10.0`**,
  **zero** `<TargetFrameworks>`. Projects: Core, Hosting, Simulators, Protocols.{Mitsubishi,Omron,Modbus,Keyence}, OpcUa,
  OpcUaServer, Console, Web, Tests. Nothing to consolidate — tasks 02–04 added no temporary multi-targeting, as each reported.
- **TFM-conditional compilation** — `grep '#\s*(if|elif|else if)\s+.*(NET[0-9]|NETCOREAPP|NETFRAMEWORK|NET4)' **/*.{cs,props,targets}`:
  **no matches anywhere**. So there is no upgrade scaffolding to remove, and equally **no non-TFM symbol was at risk** — the
  "leave test-mode auth-bypass guards in place" caveat is moot here (nothing to report as preserved scaffolding).
- **Stray `net8.0`** — repo-wide grep excluding `bin/obj/node_modules/dist/.git`: the only hits are inside
  `.github/upgrades/` (this scenario's own prose describing the migration). `Dockerfile` is `sdk:10.0` → `runtime:10.0`;
  `.github/workflows/ci.yml` pins `DOTNET_VERSION: '10.0.x'` and uses it in all five `setup-dotnet` steps;
  `Directory.Build.props` declares no TFM. `global.json` is absent, as decided.
- **Solution membership** — `dotnet sln list` returns 14 entries = 12 projects + the `src` / `tests` solution folders.
  `UnifiedDeviceSimulator.OpcUaServer` is now in the solution (task 04), so the build-coverage gap is closed.
- **Lock files** — 12 `packages.lock.json` on disk (one per project); `restore --locked-mode` exits 0, which is the proof that
  each still matches its project.
- **Advisories still remediated** — `Microsoft.SourceLink.GitHub` **10.0.111** in `Directory.Build.props:41` (GHSA-23fw-v26w-5fgq);
  `xunit` **2.9.3** in the test project (GHSA-7jgj-8wvc-jh57 / GHSA-cmhx-cq75-c4mj). Confirmed independently by
  `dotnet list package --vulnerable --include-transitive` over all 12 projects: **no vulnerable packages** in any of them.

**Conclusion on the consolidation half of this task: nothing to change.** The end state was already reached by tasks 02–04;
this task's remaining job is the whole-solution validation gate and recording the deferred follow-ups.

