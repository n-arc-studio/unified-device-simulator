# 01-toolchain-baseline — progress details

## Environment

| Item | Value |
|---|---|
| Working directory | `D:\source\repos\unified-device-simulator` |
| Branch | `feature/upgrade-dotnet-10` @ `5e5b1b8` |
| Working tree at start | clean except `?? .github/upgrades/` (this workflow's own artifacts) |
| OS | Windows_NT 10.0.26300, `win-x64` |
| Active SDK | **10.0.405** (commit `13555f31c6`), MSBuild 18.9.25, host 10.0.16 |
| SDKs installed | `8.0.428`, `10.0.405` |
| Runtimes relevant | `Microsoft.NETCore.App 10.0.14`/`10.0.16`, `Microsoft.AspNetCore.App 10.0.16`, `Microsoft.WindowsDesktop.App 10.0.16` (+ 8.0.x set) |
| `global.json` | **Not found** (confirmed by `dotnet --info` and by repo scan) |
| CI parity note | CI runs `ubuntu-latest`; this baseline ran on Windows. Linux-only failures cannot be caught here. |

**Toolchain requirement met**: CI pins `DOTNET_VERSION: '10.0.x'`; local SDK is `10.0.405` → satisfies `10.0.x`.

**`global.json` decision**: user already decided **not** to pin the SDK (`scenario-instructions.md` → Decisions).
The repo was left unchanged on this point — no file created. Residual risk recorded: with no pin, a future
SDK 11.x/12.x on `PATH` would be selected by `dotnet` locally.

## Source changes made by this task

**None.** `git status` after the task shows only `?? .github/upgrades/` (workflow artifacts) plus build outputs
(`bin/`, `obj/`, `coverage/`) which are git-ignored. No `.cs`, `.csproj`, `.lock.json`, `Dockerfile`, workflow or
props file was modified.

## Commands run (exact form, in order)

All from `D:\source\repos\unified-device-simulator`, default `Release`/`Debug` as stated, no env overrides.

### 1. Restore — CI `test` + `lint` step, verbatim

```
dotnet restore UnifiedDeviceSimulator.sln --locked-mode
```
**Exit code 0.** 11 projects restored, **0 warnings, 0 errors** in the restore log.
No `NU1004` / lock-mismatch diagnostics → **all 11 in-solution `packages.lock.json` files are in sync with the
`net10.0` TFMs.** This is the check the task called out as the important one; it is green.

### 2. Build — CI `test` job step, verbatim

```
dotnet build UnifiedDeviceSimulator.sln --no-restore --configuration Release
```
**Exit code 0. `0` errors, `18` warnings** (MSBuild summary: `18 個の警告 / 0 エラー`).
Log: `%TEMP%\uds-01-build-post2.log` (from the `--no-incremental` re-run used for warning attribution).

### 3. Test — CI `test` job step, verbatim

```
dotnet test UnifiedDeviceSimulator.sln --no-build --configuration Release --collect:"XPlat Code Coverage" --settings CodeCoverage.runsettings --results-directory ./coverage
```
**Exit code 0.**
```
成功! -失敗: 0、合格: 423、スキップ: 0、合計: 423、期間: 12 s - UnifiedDeviceSimulator.Tests.dll (net10.0)
```
**423 passed / 0 failed / 0 skipped.** Coverage produced at
`coverage\3df7448c-52ad-4a98-af6f-de19f1541e18\coverage.cobertura.xml`. Log: `%TEMP%\uds-01-test.log`.

### 4. Format verify — CI `lint` job step, verbatim

```
dotnet format UnifiedDeviceSimulator.sln --verify-no-changes --no-restore
```
**Exit code 2 — FAILED.** `83` distinct `.cs` files reported with error code **`ENDOFLINE`**
("行末マーカーを修正します。2 文字を `'\n'` に置き換えます"). No other analyzer or whitespace **error** code appeared.
The same run also emits the **3 non-fatal `warning CA2022`** lines already recorded in the build output
(`RoundTripIntegrationTests.cs(349,19)`, `(385,19)`, `IntegrationTests.cs(466,19)`) — they do not affect the exit code
but task 05's format leg has to clear both the `ENDOFLINE` errors and those warnings.
Log: `%TEMP%\uds-01-format.log`.

## Supplementary checks run beyond CI's four

These were run to make the attribution defensible, not as part of CI's gate.

### A. Pre-upgrade control build (the attribution experiment)

To answer "pre-existing or upgrade-caused?" with evidence rather than judgement, the **pre-retarget tree** was
extracted and built on the same machine with the same SDK, so the **only** variable is the TFM:

```
git archive --format=zip -o %TEMP%\uds-pre.zip 5e5b1b8~1
Expand-Archive → %TEMP%\uds-pre-upgrade-baseline          # confirmed <TargetFramework>net8.0</TargetFramework>
dotnet restore UnifiedDeviceSimulator.sln --locked-mode   # exit 0
dotnet build UnifiedDeviceSimulator.sln --no-restore --configuration Release --no-incremental   # exit 0, 31 warnings, 0 errors
dotnet format UnifiedDeviceSimulator.sln --verify-no-changes --no-restore                        # exit 2, ENDOFLINE only, 83 files
```
Both trees were also rebuilt with `--no-incremental` in the real repo so every warning is emitted fresh
(post: 36 warning lines = 18 unique × 2; pre: 62 lines = 31 unique × 2).

**Control-tree caveat (recorded so the numbers are read correctly):** the extracted tree is **not a git repository**,
so SourceLink emitted 16 extra warnings there that cannot occur in the real repo —
8 × `Microsoft.Build.Tasks.Git.targets(25,5): warning : ...リポジトリが見つかりません` and
8 × `Microsoft.SourceLink.Common.targets(56,5): warning : ソース コントロール情報は利用できません`
(one pair per packable library: Core, Hosting, OpcUa, Keyence, Mitsubishi, Modbus, Omron, Simulators).
These are **artifacts of the control setup, not findings**. Normalising them out:

Two further control-setup caveats, both checked so the comparison is not silently invalid:

- **Line endings are NOT a confounder.** The obvious threat to the format comparison was that `git archive` might emit
  LF, which would make the control meaningless. It does not: `git archive` applies `core.autocrlf`, so the extracted
  tree lands as CRLF exactly like the real worktree (spot-checked a file: 6669 B / 193 CR / 193 LF, byte-identical to
  its worktree counterpart). The `net8.0` control therefore had the same line endings as the upgraded tree, and its
  identical `ENDOFLINE` failure is a valid comparison.
- **The format leg's control run is not perfectly clean.** `uds-01-format-pre.log` line 1 carries a workspace-load
  warning (`ワークスペースの読み込み中に警告が発生しました…`) that the real-tree run did not emit, so "the only variable
  is the TFM" is slightly overstated for that leg specifically. The conclusion is unchanged — both legs still fail
  with `ENDOFLINE` on the same 83 files.

| | Pre-upgrade (`net8.0`) | Post-upgrade (`net10.0`) |
|---|---|---|
| Compiler/analyzer warnings | **14** (13 × CS0618, 1 × CS8602) | **17** (13 × CS0618, 3 × CA2022, 1 × CS8602) |
| `NuGet.Build.Tasks.Pack.targets(204,6)` "packaging disabled" (Web) | 1 | 1 |
| SourceLink "no repository" (control-tree artifact only) | 16 | 0 |
| MSBuild reported total | 31 | 18 |
| Errors | 0 | 0 |

### B. OpcUaServer standalone build (out of solution — informs task 04)

```
dotnet build src\UnifiedDeviceSimulator.OpcUaServer\UnifiedDeviceSimulator.OpcUaServer.csproj --configuration Release
```
**Exit code 0, 0 warnings, 0 errors.** The out-of-solution host **compiles clean on `net10.0`**.
Log: `%TEMP%\uds-01-opcuaserver.log`. This narrows task 04's remaining risk to *runtime* behaviour
(OPC UA is reflection-dependent; the project sets `PublishTrimmed=false`) and to the build-coverage wiring,
not to compilation.

## Attribution of every failure and warning

### Failures

| # | Failure | Attribution | Evidence | Owner |
|---|---|---|---|---|
| F1 | `dotnet format --verify-no-changes` exit 2, `ENDOFLINE` on 83 `.cs` files | **Pre-existing / environment-caused. NOT upgrade-caused.** | The pre-upgrade `net8.0` tree fails **identically**: exit 2, `ENDOFLINE` only, **83** files. Root cause: `git config core.autocrlf` = **`true`**, `git ls-files --eol` shows **170 tracked files** as `i/lf w/crlf` (LF in the index, CRLF on disk), `.editorconfig` line 7 sets `end_of_line = lf`, and there is **no `.gitattributes`** to override `autocrlf`. *Unverified inference (no CI run was observed):* because CI runs on `ubuntu-latest`, where checkout yields LF, this command is expected to pass there — that expectation was reasoned from the root cause above, not measured. | **Not an upgrade task.** Repo hygiene: add a `.gitattributes` (`* text=auto eol=lf`) or set `core.autocrlf=false` + re-checkout. Reported to the user below; deliberately **not** fixed here — re-normalising 170 files is a large unrelated diff and this task's scope is "leave the repo unchanged". |

Restore, build and test produced **no failures**.

### Warnings — upgrade-caused (3, all new)

`CA2022` — *Avoid incorrect reads via `NetworkStream.ReadAsync`* — appears **only** in the `net10.0` build and
**not** in the `net8.0` control build made with the same SDK on the same machine. It is an analyzer that the
`net10.0` default `AnalysisLevel` enables. All three are in the **test project**, in fake-TCP-server helpers where
the `ReadAsync` return value (bytes actually read) is discarded:

| File | Line | Code |
|---|---|---|
| `tests\UnifiedDeviceSimulator.Tests\IntegrationTests.cs` | 466 | CA2022 |
| `tests\UnifiedDeviceSimulator.Tests\Integration\RoundTripIntegrationTests.cs` | 349 | CA2022 |
| `tests\UnifiedDeviceSimulator.Tests\Integration\RoundTripIntegrationTests.cs` | 385 | CA2022 |

Suggested fix for the owner task: capture the returned count and loop until the expected request length is
consumed (or assert on it), instead of `await serverStream.ReadAsync(buf);`. These are test-only helpers backing
the Mitsubishi MC protocol timeout / error-response tests, so the fix is local and behaviour-preserving.
**Assigned to task 02** (Console subtree — the Mitsubishi/Modbus/Omron protocol tests it validates).
Not fixed here: this task is explicitly a no-source-change baseline task, and the plan states test work belongs to
whichever application task caused it.

### Warnings — pre-existing (14, unchanged by the upgrade)

Identical file/line/message in both the `net8.0` control build and the `net10.0` build:

- **13 × `CS0618` (obsolete API)** from `OPCFoundation.NetStandard.Opc.Ua` 1.5.378.210 — these track the **package**
  version, not the TFM, and the retarget commit did not change that package:
  - `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` lines 43, 135
  - `tests\...\Integration\OpcUaRoundTripTests.cs` lines 70, 73, 90, 101, 118, 188, 222, 234, 272, 304, 321
- **1 × `CS8602`** (possible null dereference) — `tests\...\Integration\SimulatorApiCatalogTests.cs` line 124
- **1 × `NuGet.Build.Tasks.Pack.targets(204,6)`** "packaging disabled" for
  `src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj` — `Directory.Build.props` sets
  `GeneratePackageOnBuild=true` for `IsPackable != 'false'`, and Web sets `IsPackable=false`; the two interact to
  emit this notice on every build. Present in both trees.

None of these were introduced by the upgrade; fixing them is out of this run's scope.

## Scope facts confirmed during research (correcting/refining the task description)

- **12 csproj on disk, all single-target `net10.0`**; no `TargetFrameworks` property anywhere.
- **The solution references only 11 of the 12** — `UnifiedDeviceSimulator.OpcUaServer` is absent from
  `UnifiedDeviceSimulator.sln`, so CI's `test`/`lint`/`docs`/`nuget` jobs never compile it. Confirmed by reading the
  sln project entries. Task 04 owns closing this.
- **12 `packages.lock.json`** exist (one per project, including OpcUaServer); `Directory.Build.props` sets
  `RestorePackagesWithLockFile=true` repo-wide. Only the 11 in-solution ones were exercised by `--locked-mode`.
- `frontend\dist` **does not exist** and `src\...\Web\wwwroot` **does not exist**, so the Web project's
  `ImportSpaDist` target was skipped and the build was **API-only**. The SPA path is untested by this baseline
  (task 03's concern).
- `grep "// STUB:"` over `src` and `tests` → **no matches**. No stub-resolution decomposition required.
- `git show --stat 5e5b1b8` → 29 files: 12 csproj + 12 lock files + `Dockerfile` + `ci.yml` + `README.md` +
  `.github/copilot-instructions.md` + `.github/ISSUE_TEMPLATE/bug_report.md`. **No `.cs` file was touched by the
  retarget**, which is consistent with the assessment's 0 API incidents.

## Deviations from `task.md`

- None in the checks run. Added two supplementary checks (pre-upgrade control build, OpcUaServer standalone build)
  because "attribute every failure/warning as pre-existing vs upgrade-caused" cannot be answered honestly without a
  control.
- `query_dotnet_assessment` was **not** called: `execution.md` Section 0 says to skip assessment querying for
  prerequisite tasks, and this task modifies no projects. `assessment.md` was read as the index instead.

## Blockers

None. One item needs a **user decision** (not blocking this task): the `dotnet format` leg of CI is red on any
Windows machine with `core.autocrlf=true`. Recommended resolution is a `.gitattributes` with `* text=auto eol=lf`;
that is a repo-hygiene change outside this upgrade's scope and was intentionally not made here.

## Decomposition verdict

Loaded `execution.md` (Section 3 Decomposition Rules, Section 5 Breakdown Hints) and the hint files for the flavors
in scope: `breakdown-hints/common.md`, `breakdown-hints/test.md`. `framework-migration.md` and
`framework-web-migration.md` not loaded — no .NET Framework / System.Web project exists in this repo.
No hint fired (see `task.md` → "Decomposition assessment"). **Verdict: `atomic`** — no TaskBreaker escalation.

## Review

**IntegrityReviewer verdict: `CHANGES SUGGESTED`** — advisory findings only, **no blocking integrity defect**.
Review file: `D:\source\repos\unified-device-simulator\.github\upgrades\scenarios\dotnet-version-upgrade\tasks\01-toolchain-baseline\review.md`

The reviewer re-derived every repo-level claim from the repository and every check-level claim from the preserved
logs in `%TEMP%`, and independently confirmed the load-bearing ones: 12 csproj single-target `net10.0`; the sln holding
exactly 11 csproj entries with zero `OpcUaServer` matches; 12 lock files; no `global.json`; no `.gitattributes`;
`core.autocrlf=true`; `.editorconfig` line 7 `end_of_line = lf`; `frontend\dist` and `Web\wwwroot` absent; no `STUB:`
markers; `5e5b1b8` = 29 paths and 0 `.cs`; 170 tracked files `i/lf w/crlf`; CA2022 3-in-post / 0-in-pre with every
other category identical; and — the key threat to the control experiment — that `git archive` applies `core.autocrlf`,
so the `net8.0` control tree really did land as CRLF and the format comparison is valid.
Integrity categories all clear: nothing invented, nothing substituted, no drift, nothing silenced.

All five advisory findings were folded in:

| ID | Finding | Action taken |
|---|---|---|
| R1-01 | "every diagnostic is `ENDOFLINE` / no other code appeared" contradicted by the 3 `warning CA2022` lines at the tail of the format log | Rewritten in `progress-details.md` §4 and in the `task.md` results table; task 05 now told the format leg must clear both |
| R1-02 | `task.md` said "14 warnings" then enumerated 15 | Corrected to "14 compiler warnings + 1 packaging notice" |
| R1-03 | Control caveat incomplete — the pre-tree format run emits a workspace-load warning the real run does not | Added to the caveats, with the conclusion noted as unchanged |
| R1-04 | Upgrade-caused CA2022 items were named only inside task 01's record; task 02 still said only "compiler-warning triage" | Added a "Carried in from task 01" section to `tasks\02-console-host\task.md` with the three sites, the shared pattern and the suggested fix |
| R1-05 | "CI … so it passes there" stated an unobserved system in the voice of measured results | Re-tagged in the F1 row as an explicit unverified inference |

These fixes are prose/scope edits to workflow artifacts only — no source, project, dependency or build behaviour was
changed — so per the review protocol they were verified by re-reading the edited sections rather than by a second
review round. The reviewer's verdict above is the first-round verdict and is left as returned; the findings were
recorded as open by the reviewer and were not self-relabelled as resolved.

