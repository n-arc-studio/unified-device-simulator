# Review — 01-toolchain-baseline

## Round 1 — 2026-12-27

**Verdict: CHANGES SUGGESTED** (advisory only — no blocking findings)

Scope reviewed: the two artifact files authored by this task (`task.md`, `progress-details.md`).
`git status --short` → only `?? .github/upgrades/`; no source, project, lock, workflow or props file
was touched. There is therefore no code diff to review — the review target is the factual record
that tasks 02–05 will be planned against.

### Method

Every repo-level claim was re-derived from the repository, and every check-level claim was
re-derived from the executor's own preserved logs in `%TEMP%` (`uds-01-restore.log`,
`uds-01-build-post2.log`, `uds-01-build-pre2.log`, `uds-01-test.log`, `uds-01-format.log`,
`uds-01-format-pre.log`, `uds-01-opcuaserver.log`). The control-tree EOL precondition was tested
directly by re-running `git archive 5e5b1b8~1` and byte-comparing the output.

### Confirmed accurate (no action)

| Claim | Evidence |
|---|---|
| 12 csproj, all single-target `net10.0`, no `TargetFrameworks` | 12 csproj on disk; one `<TargetFramework>net10.0</TargetFramework>` each |
| Solution references only 11; `OpcUaServer` absent | 11 `Project(...)` csproj entries in the sln; zero matches for `OpcUaServer`; restore log lists exactly 11 restored projects |
| 12 `packages.lock.json` (incl. OpcUaServer) | 12 files found |
| No `global.json`; no `.gitattributes`; `core.autocrlf=true` | recursive scan → none; `Test-Path .gitattributes` → False; `git config --get core.autocrlf` → `true` |
| `.editorconfig` `end_of_line = lf` | line 7 |
| 170 tracked files `i/lf w/crlf` | `git ls-files --eol` → 170 `i/lf w/crlf` + 2 `i/none w/none` (svg) |
| `frontend\dist` and `Web\wwwroot` absent | both `Test-Path` → False; `ImportSpaDist` condition is `Exists('$(SpaDistDir)\index.html')` |
| No `// STUB:` markers | ripgrep over `src`, `tests` → no matches |
| `5e5b1b8` = 29 files, no `.cs` | `git show --name-status` → 29 paths, 0 `.cs` |
| Restore: exit 0, 11 projects, 0 warnings | `uds-01-restore.log` → 11 restore lines, 0 `: warning ` |
| Build: exit 0, 0 errors, 18 warnings | `uds-01-build-post2.log` → `18 個の警告 / 0 エラー`; 36 warning lines = 18 × 2 |
| Test: 423 / 0 / 0, coverage GUID | `uds-01-test.log` → `失敗: 0、合格: 423、スキップ: 0`; `coverage\3df7448c-52ad-4a98-af6f-de19f1541e18\coverage.cobertura.xml` exists |
| OpcUaServer standalone: 0 warnings, 0 errors | `uds-01-opcuaserver.log` → `0 個の警告 / 0 エラー` |
| **Exactly 3 upgrade-caused warnings, all CA2022** | post log CA2022 = 3 unique; **pre log CA2022 = 0**; every other category identical (CS0618 13/13, CS8602 1/1, pack 1/1). Defensible. |
| The three CA2022 sites are real | `IntegrationTests.cs(466,19)`, `RoundTripIntegrationTests.cs(349,19)` and `(385,19)` — all three are `await serverStream.ReadAsync(buf);` on a `NetworkStream` from `server.GetStream()`, return value discarded |
| The 14 pre-existing sites are real | `OpcUaServerHost.cs(43,24)`/`(135,13)`; `OpcUaRoundTripTests.cs` 70, 73, 90, 101, 118, 188, 222, 234, 272, 304, 321; `SimulatorApiCatalogTests.cs(124,9)` — all match the logs verbatim |
| Control-tree SourceLink noise = 16 | 8 × `Microsoft.Build.Tasks.Git` "リポジトリが見つかりません" + 8 × SourceLink.Common, one pair per packable library |
| Pack-notice mechanism | `Directory.Build.props` is imported before the project body, so `'$(IsPackable)' != 'false'` passes and sets `GeneratePackageOnBuild=true`; the Web csproj then sets `IsPackable=false` → the SDK's "パッケージ化が無効" notice. The record's explanation is correct. |
| Assessment figures | `assessment.md` → 11 projects, 43 packages, 100% compatible, 0 API incidents, 0 files with incidents, 83 code files, 19 044 LOC, `0+` |
| CI command forms | all four commands match `.github/workflows/ci.yml` `test` + `lint` verbatim, incl. `--no-restore` / `--no-build` |

**ENDOFLINE attribution is sound.** The control experiment's key precondition was tested directly:
`git archive --format=zip 5e5b1b8~1` applies `core.autocrlf`, so the extracted tree lands as CRLF
(sample file: 6669 bytes / 193 CR / 193 LF, byte-identical to the current worktree file). The
`net8.0` control therefore had the same on-disk line endings as the real tree, and it fails
identically — 83 files, `error ENDOFLINE` only. The competing explanation ("the control was
extracted LF, so the comparison is meaningless") is ruled out empirically. The root-cause chain
(`autocrlf=true` + 170 `i/lf w/crlf` + `end_of_line = lf` + no `.gitattributes`) is fully verified.

**83 is the right number, independently.** 84 `.cs` files are tracked, all `i/lf w/crlf`; exactly 1
belongs to the out-of-solution `OpcUaServer`. 84 − 1 = 83 in-solution `.cs` files = the reported
count, in both trees.

**Assignment to task 02 is consistent with the plan.** The plan states the test project's work
"belongs to whichever application task caused it, never a standalone task"; task 02 owns
`Protocols.Mitsubishi`, and all three sites are fake-TCP helpers backing `MitsubishiMCProtocol`
timeout / error-code tests. Correct owner.

**Leaving the format failure unfixed does not violate "Done when".** The "Done when" requires the
four checks to be *run*, *recorded*, *attributed*, and the upgrade-caused items *named* — not
repaired. The task text says "No source changes are expected here", and re-normalising 170 files
would be an unrelated diff outside this run's scope. Correctly escalated to the user as a
`.gitattributes` decision instead.

**Integrity categories: all clear.** No invented version, API or type (CA2022 is emitted by the
compiler itself; SourceLink 10.0.111, TestHost 10.0.16, xunit 2.9.3 all match the csproj files).
No substitution (no new `.cs` file, no `// STUB:` marker anywhere). No drift (`git status` clean
apart from workflow artifacts; nothing outside the task's scope was touched). No silencing (no
`#pragma warning disable`, no `<NoWarn>`, no lowered `.editorconfig` severity, no `[Ignore]` /
skipped or weakened test — 423 passed, 0 skipped).

**CI parity is honestly disclaimed.** The record states up front that CI runs `ubuntu-latest` and
this ran on Windows, and calls the result "as-close-as-possible local reproduction", not
byte-identical CI. No parity is claimed that it does not have.

---

### Findings

**R1-01 — advisory — open — `progress-details.md` §"4. Format verify" / `task.md` Results table**
The statement "**every** diagnostic is error code `ENDOFLINE` … **No other analyzer/whitespace code
appeared**" is contradicted by the task's own log. The last three lines of `uds-01-format.log` are
`warning CA2022` at `RoundTripIntegrationTests.cs(349,19)`, `RoundTripIntegrationTests.cs(385,19)`
and `IntegrationTests.cs(466,19)`. The exit-2 cause is still ENDOFLINE alone (the `net8.0` control
run had zero CA2022 and the same 83 files), so no attribution changes — but the sentence is false,
and it is the sentence task 05 will rely on: `dotnet format` *does* surface CA2022, so the three
call sites sit on the format leg's critical path as well as the build leg's.
*Fix:* restate as "83 files with `error ENDOFLINE`, plus 3 non-fatal `warning CA2022` at the same
three sites the build reports".

**R1-02 — advisory — open — `task.md` Results, "Pre-existing — 14 warnings" bullet**
The label says 14 but the enumeration that follows lists 15 items (13 × CS0618 + 1 × CS8602 +
1 × `NuGet.Build.Tasks.Pack.targets(204,6)`). `progress-details.md`'s comparison table is correct
(14 compiler/analyzer warnings, with the pack notice as its own row); only the `task.md` summary
miscounts.
*Fix:* relabel to "Pre-existing — 14 compiler warnings + 1 packaging notice".

**R1-03 — advisory — open — `progress-details.md` §A "Control-tree caveat"**
The caveat is incomplete for the format leg. `uds-01-format-pre.log` line 1 is a workspace-load
warning that the real-tree run did not emit — `ワークスペースの読み込み中に警告が発生しました。詳細オプションを
'診断' レベルに設定して、警告をログに記録してください。` — so "the **only** variable is the TFM" is
slightly overstated for that leg (the extracted tree is not a git repo, which is also what produced
the 16 SourceLink warnings the record *does* normalise). The conclusion survives unchanged: 83
files, ENDOFLINE-only errors, identical in both trees.
*Fix:* add the workspace-load warning to the existing control-tree caveat rather than leaving it
only in the log.

**R1-04 — advisory — open — `tasks/02-console-host/task.md`**
The "Done when" clause "the upgrade-caused items are named in the scope of tasks 02–05 rather than
left implicit" is satisfied only inside task 01's own record. `tasks/02-console-host/task.md` is
unchanged and still says only "the expected work is compiler-warning triage"; a grep for `CA2022`
across all five task files matches task 01 alone. The owner choice is right (see above) — only the
hand-off is implicit, so task 02's executor must know to read task 01's results.
*Fix:* add the three file/line sites to task 02's scope text, or state explicitly in the record
that the naming lives in 01's results section and 02 must read it.

**R1-05 — advisory — open — `progress-details.md` F1 row / `task.md` Results**
"CI runs on `ubuntu-latest`, where checkout is LF, so it passes there" is an inference about a
system this task did not observe, stated in the same voice as the measured results. Nothing in the
repo establishes that CI's `lint` leg is currently green. The inference is sound, but it should be
marked as unverified so a later task does not treat "CI is green" as an established baseline fact.
*Fix:* tag it as inference (e.g. "expected to pass on CI — not verified from this machine").

---

### Resolved

None (first round).
