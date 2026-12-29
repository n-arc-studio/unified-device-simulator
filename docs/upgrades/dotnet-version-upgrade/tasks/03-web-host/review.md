# Integrity review — 03-web-host

Scenario: `dotnet-version-upgrade` · Branch `feature/upgrade-dotnet-10` · HEAD `532a482`
Reviewer pass 1 · 2026-12-27

## Verdict

**CHANGES NEEDED** — 1 blocking, 5 advisory.

The task's substantive claim holds: **no production or test source was changed**, and the
"no source change needed" conclusion is correct. The blocking finding is not about the Web host —
it is a durable hand-off record that has been deleted from the working tree this task leaves behind.

---

## What was independently confirmed (no action)

| Claim | Evidence |
|---|---|
| Zero `src\` / `tests\` change | `git status --porcelain` lists only `.github/upgrades/**` paths. `03-web-host/task.md` diff is 186 insertions / **0 deletions** (pure enrichment). |
| `publish/web` git-ignored | `git check-ignore -q publish/web` → exit 0. |
| No dirty lock file | `git status --porcelain -- ":(glob)**/packages.lock.json"` → empty. |
| 14 unique warnings, 0 errors | `uds-03-sln-build.log` → `14 個の警告` / `0 エラー`; 28 warning lines collapse to exactly 14 unique: 11 `CS0618` in `tests\...\Integration\OpcUaRoundTripTests.cs` (70,24 / 73,22 / 90,9 / 101,9 / 118,9 / 188,21 / 222,28 / 234,21 / 272,21 / 304,21 / 321,27), 2 in `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` (43,24 / 135,13), 1 `NuGet.Build.Tasks.Pack.targets(204,6)` pack notice on Web. Composition matches the record exactly. |
| Publish artifact | `publish\web` = 364 files; `coreclr.dll` = 4,614,440 B; `UnifiedDeviceSimulator.Web.exe` present; `runtimeconfig.json` `includedFrameworks` = `Microsoft.NETCore.App 10.0.16` + `Microsoft.AspNetCore.App 10.0.16`. |
| Live E2E | `uds-03-e2e-final.log` ends `=== SUMMARY: PASS=56 FAIL=0 ===`; 55 `PASS` lines + 1 = 56 counted, 0 `FAIL`; `uds-03-e2e.ps1` contains exactly 56 `Check` invocations. Check names correspond to the record's coverage table (catalog, stats, lifecycle incl. 409 duplicate-port, device round-trip D100/M50, `{address:int}` → 404, logs, settings + on-disk persistence, snapshot 403 outside `--path-root`, scenarios, CLI bridge incl. disallowed → 400 + `exitCode 2`, JSON 404, SPA fallback 200, negotiate, port released). |
| SignalR hub broadcast | `uds-03-e2e-final.log` L66–67: real `@microsoft/signalr` client, `CONNECTED transport=LongPollingTransport`, `COUNTS {"stats":6,"simulators":3}`, `RESULT [longPolling] hub broadcast received=true`. `uds-03-sigclient\probe.js` + `node_modules\@microsoft\signalr` present. |
| Development DI-validation | `uds-03-dev.log` → `Hosting environment: Development`, `Application started`, no `InvalidOperationException`. |
| Coverage gap is real | `UnifiedDeviceSimulator.Tests.csproj` references Core, 4× Protocols, Simulators, OpcUa, Console, Hosting — **no** `UnifiedDeviceSimulator.Web`. `RestApiTestHost.CreateAsync` builds its own `WebApplication` and maps only `MapSimulatorApi` / `MapCliApi`. The five Web files genuinely have zero automated coverage. |
| **Behavioral API review table holds** | Independent grep over all of `src` for `WithOpenApi\|AddOpenApi\|IncludeOpenAPIAnalyzers\|UseExceptionHandler\|IExceptionHandler\|AddControllers\|AddMvc\|ForwardedHeaders\|KnownNetworks\|KnownProxies\|UseSession\|UseAuthentication\|UseAuthorization\|CreateDefaultBuilder\|UseHttps\|Antiforgery\|DataProtection\|ProtectData\|UseStatusCodePages\|UseHsts\|UseHttpsRedirection\|OutputCache\|ResponseCache\|HttpLogging\|RateLimit\|Blazor\|Razor\|ApiDescription` → **zero matches**. Every "Not applicable" row's justification is confirmed. `AddScoped` → **zero matches in all of `src`**, so the DI-validation row's "no scoped service is registered at all" premise is true. `builder.WebHost.UseUrls(...)` (`SimulatorApiHost.cs:40`) is an `IWebHostBuilder` member, not the obsolete `WebHostBuilder`. **No applicable breaking change was skipped.** |
| Nothing silenced | `STUB:` / `#pragma warning disable` / `NoWarn` / `TreatWarningsAsErrors` / `SuppressMessage` / skipped or ignored tests → **zero matches** in `src` + `tests`. |
| Cited line numbers | `Program.cs:63` `AddSignalR().AddJsonProtocol`, `:68` `AddHostedService<LiveTicker>`, `:106` `MapHub<LiveHub>`, `:110` `app.Urls.Add`; `WebHostOptions.cs:92` `--help`, `:97` `default: throw`; `SimulatorApiEndpoints.cs:250` `group.MapGet("/stats"…)`; `Tests.csproj:17` TestHost 10.0.16, `:39` `FrameworkReference`; `CliApiEndpointTests.cs:136` `BadRequest` + `:140` `ExitCode 2`; `ci.yml:229`; `DeviceSimulatorBase.cs:452`; `frontend\package.json:13` `@microsoft/signalr ^11.0.0`; Web in `.sln` GUID `{C134A581-…}`; Hosting = 13 files; `frontend\dist` and `src\...\Web\wwwroot` both absent. All accurate. (Only nit: `Hosting.csproj` `FrameworkReference` is line **13**, not 11.) |

### Answers to the four integrity questions

1. **Unverifiable / invented results?** No invention found. Every load-bearing number was reproduced
   from a surviving artifact except: the §1 pre-build log and the §10 exit-code table (R2), the
   WebSocket/SSE legs of §8 (R1), and the `dotnet test` 423/423 + 61/61 counts, which have no
   retained artifact — test-execution counts are the validation flow's remit, not a review finding,
   and nothing observed contradicts them.
2. **Harness defect or papered-over .NET 10 regression?** **Harness defect — nothing was papered over.**
   The failing raw-HTTP check was *replaced by a strictly stronger positive check* (the real client
   the frontend actually ships), which passes with 6 `stats` + 3 `simulators` messages over a live
   long-poll. The failure was documented, not hidden, and no assertion was weakened to green.
   The *diagnostic detail* behind the call, however, is not in the logs the record points at (R3).
3. **Does "no source change needed" hold?** **Yes.** See the behavioural-table row above — every
   disposition was independently re-verified by grep against the actual code.
4. **Zero-coverage claim true?** **Yes**, confirmed two ways (csproj references + `RestApiTestHost`).

---

## Findings

### R4 — blocking — Durable CS0618 hand-off deleted from task 04's plan; new pointer to it is dangling

**Location:** `.github\upgrades\scenarios\dotnet-version-upgrade\tasks\04-opcuaserver-host\task.md`
(working tree, −50 lines / +0)

The whole `## Carried in from task 02` section is gone: the 13-site `CS0618` table
(file → line → obsolete API → suggested replacement) and the RID-publish lock-file trap write-up.

The framing that this is "pre-existing from earlier tasks (01/02)" is **not supported by git**:
`git log` shows that section was **added by `532a482` — task 02's own commit** — and removed only in
the working tree, i.e. after task 02 committed and during this task's window. Task 03 is the only
task in progress (`scenario.json`: `"03-web-host": "InProgress"`).

At the same time the uncommitted `scenario-instructions.md` adds a bullet asserting
*"The API mapping is recorded in `tasks/04-opcuaserver-host/task.md`"* — now a **dangling pointer**.
Task 04's `task.md` is 1,778 bytes and contains no record of what to fix. The data survives only in
prose at `tasks\02-console-host\progress-details.md:386`, which task 04 is not told to read.

`progress-details.md` states "The only file this task edited is its own `task.md`" and lists two
changed files, so **attribution is unresolved** — the orchestrator may own this edit. It is reported
because the tree state is a defect regardless and the next agent will be misled.

**Required fix:** restore the section — `git checkout -- ":(glob)**/tasks/04-opcuaserver-host/task.md"`
— or, if the orchestrator deliberately restructured it, move the mapping into task 04's `task.md`
and correct the `scenario-instructions.md` pointer. Must land **before task 04 runs**.

---

### R1 — advisory — "all three transports" is overstated; only long-poll is evidenced

**Location:** `progress-details.md` §8 (and the summary line "proven … on all three transports")

Only the **longPolling** run is captured anywhere (`uds-03-e2e-final.log` L66–67; `uds-03-e2e.ps1:267`
runs `node $probe $port longPolling` and nothing else). No file in `%TEMP%` contains
`CONNECTED transport=WebSocketTransport` or any `webSockets` run. `uds-03-signalr3.log` — the file
nominated for the real-client run — holds only the port-15088 host startup banner, no client output.
The `default` / `webSockets` rows of §8's result block are uncaptured console output.

Not a correctness defect: `negotiate` advertises `WebSockets,ServerSentEvents,LongPolling` (check 50)
and the hub path is proven end to end over long-poll. **Fix:** scope the claim to "long-poll verified
end to end; WebSocket/SSE advertised by negotiate, client connect observed in an uncaptured run", or
re-run the two probes with `> uds-03-signalr-ws.log 2>&1`.

### R2 — advisory — two cited logs do not exist

**Location:** `progress-details.md` §1 (`%TEMP%\uds-03-web-build-pre.log`), §10 and the
"Scratch artifacts" list (`uds-03-opt.log`)

Neither file is present in `%TEMP%` (all 19 other listed artifacts are). §1's "3 warnings, 0 errors"
and §10's `--help` / `/?` / `--bogus-option` exit-code table therefore have no retained evidence.
Both are consistent with surviving evidence — §1's three warnings are a subset of the verified
solution-build set, and §10 is confirmed by the code (`WebHostOptions.cs:97` `default: throw`, and
`Program.Main` calls `WebHostOptions.Parse(args)` with no surrounding try/catch, so an unhandled
`ArgumentException` → `0xE0434352`). **Fix:** drop the citations or regenerate the logs.

### R3 — advisory — handshake-error evidence missing; wording overstates the conclusion

**Location:** `progress-details.md` "Harness bugs" items 6 and 7; `uds-03-e2e.ps1:263`

`uds-03-signalr.log` and `uds-03-signalr2.log` contain **only host startup banners** — no
`{"error":"Handshake was cancelled."}`, no `An unexpected error occurred during connection handshake.`,
no digit-string payload. The `byte[]`→`{"error":"Handshake was cancelled."}` + `0x1E` decode is
self-consistent but rests on uncaptured output. Separately, `uds-03-e2e.ps1:263` states "a raw client
never completes the SignalR JSON handshake" — that is true of *this* harness's client (which per
`uds-03-signalr2.ps1:33` sent a malformed `{}` handshake reply), not of raw HTTP clients in general.
**Fix:** reword to "this harness's raw client did not complete the handshake"; the disposition itself
needs no change.

### R5 — advisory — wrong paths in the uncommitted `scenario-instructions.md` bullet

**Location:** `scenario-instructions.md`, new "Pre-existing `CS0618` warnings (13)" bullet
(orchestrator-authored, not this task's edit)

`tests\UnifiedDeviceSimulator.Tests\OpcUaRoundTripTests.cs` → actual
`tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs`.
`src\UnifiedDeviceSimulator.OpcUaServer\OpcUaServerHost.cs` → actual
`src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` (the build log attributes both warnings to
`UnifiedDeviceSimulator.OpcUa.csproj`; `OpcUaServer` is not in the solution). Task 03's own record
uses the correct paths. Task 04 will follow these — worth correcting alongside R4.

### R6 — advisory — coverage artifact cannot corroborate the Hosting claim (pre-existing)

All five `coverage\*\coverage.cobertura.xml` reports — including the pre-task-03 ones at 09:41 and
11:07 — contain **no `UnifiedDeviceSimulator.Hosting` package at all** (only Console, Core, OpcUa,
Protocols.×4, Simulators), so the 61 REST/TestHost tests register zero coverage for the assembly
they are cited as proving. Reproduced identically before this task, so not caused here and it does
not contradict the test results — but the coverage gate gives no independent evidence for the
"Hosting endpoint contract" claim. Informational for task 05's consolidation gate.

---

## Round 1 record

| ID | Severity | Status | Location | Summary |
|---|---|---|---|---|
| R4 | blocking | open | `tasks\04-opcuaserver-host\task.md` | Task 02's 50-line CS0618 hand-off deleted post-`532a482`; `scenario-instructions.md` pointer now dangling |
| R1 | advisory | open | `progress-details.md` §8 | "all three transports" — only longPolling captured |
| R2 | advisory | open | `progress-details.md` §1, §10 | `uds-03-web-build-pre.log`, `uds-03-opt.log` cited but absent |
| R3 | advisory | open | `progress-details.md` harness bugs 6–7; `uds-03-e2e.ps1:263` | Handshake-error evidence not in the pointed-at logs; wording overstates |
| R5 | advisory | open | `scenario-instructions.md` CS0618 bullet | Two wrong file paths (orchestrator-authored) |
| R6 | advisory | open | `coverage\*\coverage.cobertura.xml` | Hosting absent from all coverage reports (pre-existing) |

**No finding against the task's core conclusion.** Zero source change is genuine; the behavioural
dispositions are all correct; nothing was invented, substituted, or silenced.

---

# Review pass 2 — 2026-12-27

Scenario: `dotnet-version-upgrade` · Branch `feature/upgrade-dotnet-10` · HEAD `532a482`
(unchanged; commit strategy is *After Each Task*, so this task's work is still uncommitted)

## Verdict

**CHANGES SUGGESTED** — the sole blocker (R4) is resolved and verified. 4 advisory findings remain
open, none of which blocks this task; 3 resolved.

No new integrity defect. Nothing invented, substituted, drifted or silenced. The task's core
conclusion still holds under re-verification.

---

## Re-verification of the pass-1 fixes

**R4 — verified resolved in the working tree.** `tasks\04-opcuaserver-host\task.md` is **5,884 bytes**
(was 1,778), `git diff --stat HEAD -- <path>` is **empty** and the path is **absent from
`git status --porcelain`** → byte-identical to the committed state at `532a482`, so the restore was a
clean `git checkout`, not a hand-retyped reconstruction. Content confirmed present and correct:
`## Carried in from task 02 (tasks/02-console-host/progress-details.md)`, `### 13 deferred CS0618
sites`, the full 13-row file→line→obsolete-API→replacement table, the pre-existing-not-upgrade-caused
attribution, the ordering note against task 05's gate, and the RID-publish lock-file trap with its
three log citations. `scenario-instructions.md:34` (`… recorded in tasks/04-opcuaserver-host/task.md`)
is **no longer dangling**. The restored table's own paths are the correct ones
(`…\Tests\Integration\OpcUaRoundTripTests.cs`, `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs`),
so the durable hand-off task 04 will read is sound independently of R5.

**R1 — verified resolved.** `%TEMP%\uds-03-signalr-client.log` (2,158 B) contains all three runs
verbatim: `CONNECTED transport=WebSocketTransport` + `RESULT [default] hub broadcast received=true` +
`exit=0`; `CONNECTED transport=LongPollingTransport` + `RESULT [longPolling] … received=true` +
`exit=0`; `CONNECTED transport=WebSocketTransport` + `RESULT [webSockets] … received=true` + `exit=0`,
each with a `COUNTS` of 6 `stats` + 3 `simulators`. Supporting host banner in
`uds-03-signalr-client-host.log` (`Now listening on: http://127.0.0.1:15088`, `Application started`).
See R7 for the one wording residue this exposes.

**R2 — verified resolved.** `%TEMP%\uds-03-web-build.log` (7,760,995 B) → `3 個の警告` / `0 エラー`,
and the warning set collapses to exactly the three claimed: `CS0618` at
`src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs(43,24)` (`ApplicationInstance(ApplicationConfiguration)`)
and `(135,13)` (`ApplicationConfiguration.TraceConfiguration`), both attributed to
`UnifiedDeviceSimulator.OpcUa.csproj`, plus `NuGet.Build.Tasks.Pack.targets(204,6)` `IsPackable`
notice on `UnifiedDeviceSimulator.Web.csproj`. `%TEMP%\uds-03-opt.log` → `opt --help exit=0` with the
usage block; `opt /? exit=-532462766` and `opt --bogus-option exit=-532462766`, both
`Unhandled exception. System.ArgumentException: 不明なオプション: …` at
`WebHostOptions.cs:line 97` ← `Program.Main`. Independally confirmed against source: line 96 is
`default:` and line 97 is `throw new ArgumentException($"不明なオプション: {args[i]}")`.
One stale citation residue → R8.

**R3 — verified resolved.** `%TEMP%\uds-03-signalr-raw1.log` contains
`poll(token): status=200 len=92 ct=application/octet-stream body=12334101114114111114345834729711010011510497107101321199711532999711099101108101100463412530`.
The decode claim was checked independently: that 92-character digit string parses uniquely as
`123 34 101 114 114 111 114 34 58 34 72 97 110 100 115 104 97 107 101 32 119 97 115 32 99 97 110 99
101 108 101 100 46 34 125 30`, which is UTF-8 for `{"error":"Handshake was cancelled."}` + `0x1E`.
(`len=92` is the length of the joined digit string, not the 36-byte payload — a harness reporting
quirk, not a claim in the record.) `%TEMP%\uds-03-signalr-raw.log` contains
`poll1 status=200 len=70 body={"error":"An unexpected error occurred during connection handshake."}<RS>`.
The malformed-handshake attribution is accurate: `uds-03-signalr2.ps1` builds `$hs = '{}' + $RS` and
POSTs it (line 34; the cited line 33 is the step header immediately above it). The wording
correction at `progress-details.md:371-375` does narrow the claim to **this harness's** raw client.

**R5 — the executor's decision to leave it is acceptable, and is not a blocker for this task.**
`scenario-instructions.md` is orchestrator-authored shared workflow state, not a task-03 artifact;
the two wrong paths do not touch task 03's implementation, its Done-when criteria, or anything this
task changed. Impact is bounded: the authoritative mapping task 04 is pointed at — the restored
`tasks\04-opcuaserver-host\task.md` table — carries the correct paths, so task 04 is not left unable
to act. Confirmed still wrong and still unowned: `scenario-instructions.md:32` cites
`tests\UnifiedDeviceSimulator.Tests\OpcUaRoundTripTests.cs` (absent; real file is under `Integration\`)
and `src\UnifiedDeviceSimulator.OpcUaServer\OpcUaServerHost.cs` (absent — that project directory holds
only `Program.cs`, its `.csproj` and `packages.lock.json`; the real file is in
`src\UnifiedDeviceSimulator.OpcUa\`). Assigned to the Orchestrator; must land before task 04 reads it.

**R6 — accepted as recorded.** Informational, pre-existing, correctly re-scoped: the 61/61 result is
`dotnet test` output and does not depend on the cobertura artifact. Carried to task 05.

## Regression re-check (all clean)

| Check | Result |
|---|---|
| `git status --porcelain` | Only `.github/upgrades/**`: `M scenario-instructions.md`, `M scenario.json`, `M tasks.md`, `M tasks/03-web-host/task.md`, `?? tasks/03-web-host/progress-details.md`, `?? tasks/03-web-host/review.md`. **No `src\` or `tests\` entry.** |
| `git status --porcelain -- src tests` | **empty** |
| `git status --porcelain -- ":(glob)**/packages.lock.json"` | **empty** — no lock file dirtied by the RID publish |
| `git check-ignore -q publish/web` | exit **0** (ignored) |
| HEAD / branch | `532a482` / `feature/upgrade-dotnet-10` — unchanged, no stray commit |
| `scenario.json` | `"03-web-host": "InProgress"` — consistent with uncommitted work |

The pass-1 confirmations (14-unique-warning solution build, `PASS=56 FAIL=0` against 56 `Check`
calls, publish artifact figures, Development-env DI start, zero-coverage claim for the five Web
files, the behavioural table, and the absence of any `STUB:` / `#pragma warning disable` / `NoWarn` /
`TreatWarningsAsErrors` / `SuppressMessage` / skipped or weakened test) were not disturbed by any of
the edits made since — the only content added is evidence text and the restored task-04 file.

---

## Open findings

### R5 — advisory — open (Orchestrator-owned) — two wrong file paths in the `CS0618` decision bullet

**Location:** `scenario-instructions.md:32`
**Wrong:** `tests\UnifiedDeviceSimulator.Tests\OpcUaRoundTripTests.cs`,
`src\UnifiedDeviceSimulator.OpcUaServer\OpcUaServerHost.cs`
**Actual:** `tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs`,
`src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs`
**Fix:** correct both paths in the same edit that touches that bullet. Not this task's file; not a
blocker here. Owner: Orchestrator.

### R6 — advisory — open (informational, carried to task 05) — `UnifiedDeviceSimulator.Hosting` absent from all coverage reports

**Location:** `coverage\*\coverage.cobertura.xml` (all five, incl. the two pre-task-03 reports)
Pre-existing tooling gap; does not contradict the `dotnet test` results. No action for this task.

### R7 — advisory — open — "all three transports" still overstates what the client evidence covers

**Location:** `progress-details.md:144-145` (`… all work on .NET 10 across **all three transports**`)
and the §8 code block at `:135-137`

The three captured runs are three **client options**, not three transports: `default` and
`webSockets` both resolve to `WebSocketTransport` (confirmed in `uds-03-signalr-client.log`), so only
**two** distinct transports — WebSocket and LongPolling — were actually connected. `ServerSentEvents`
is advertised by `negotiate` (E2E check 50) but no client ever connected over it. The conclusion as
written invites a reader to believe SSE was exercised.
**Fix:** "…across the WebSocket and LongPolling transports (the client's `default`, `longPolling` and
`webSockets` options all connect and receive broadcasts); `ServerSentEvents` is advertised by
`negotiate` but was not exercised." Substance is unaffected — both real transports work and the hub
path is proven.

### R8 — advisory — open — §1 still cites the superseded log name

**Location:** `progress-details.md:38` (`- Log: %TEMP%\uds-03-web-build-pre.log`)

The supersede note exists, but 316 lines later at `:354`; a reader of §1 alone still chases a file
that was never written. One-line fix: point §1 at `uds-03-web-build.log` (and note the regeneration
added `--no-incremental -flp:logfile=…`, which §1's command line omits).

---

## Round 2 record

| ID | Severity | Status | Location | Summary |
|---|---|---|---|---|
| R4 | blocking | **resolved** | `tasks\04-opcuaserver-host\task.md` | Restored byte-identical to `532a482` (5,884 B, clean in `git status`); `scenario-instructions.md:34` pointer live again; restored table's own paths correct |
| R1 | advisory | **resolved** | `progress-details.md` §8 | All three client runs captured in `uds-03-signalr-client.log` with `received=true` / `exit=0` |
| R2 | advisory | **resolved** | `progress-details.md` §1, §10 | `uds-03-web-build.log` (3 warnings / 0 errors, exact composition) and `uds-03-opt.log` (exit 0 / −532462766 × 2 at `WebHostOptions.cs:97`) both exist and match |
| R3 | advisory | **resolved** | `progress-details.md` harness bugs 6–7 | Both raw probes persisted; digit-string decode independently reproduced; wording narrowed to this harness's client |
| R5 | advisory | open | `scenario-instructions.md:32` | Two wrong paths; orchestrator-owned, correctly escalated, not a task-03 blocker |
| R6 | advisory | open | `coverage\*\coverage.cobertura.xml` | Hosting absent from coverage reports; pre-existing, carried to task 05 |
| R7 | advisory | open | `progress-details.md:144-145` | "all three transports" — only WebSocket + LongPolling connected; SSE advertised, never exercised |
| R8 | advisory | open | `progress-details.md:38` | Stale `uds-03-web-build-pre.log` citation in §1 body |

**No integrity defect and no regression.** Zero source/test change remains genuine; the restore is the
committed state, not a reconstruction; nothing was invented, substituted, drifted or silenced. R5's
escalation to the Orchestrator is accepted as the correct handling of another owner's file.
