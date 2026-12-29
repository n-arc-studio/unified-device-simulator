# Task 03-web-host — progress details

## Environment

| Item | Value |
|---|---|
| Working directory | `D:\source\repos\unified-device-simulator` |
| Branch / HEAD at start | `feature/upgrade-dotnet-10` / `532a482` |
| SDK | `10.0.405` (`dotnet --version`), no `global.json` (deliberate, task 01) |
| MSBuild used | `dotnet build` (SDK); no VS MSBuild needed — no legacy-format project in scope |
| Configuration | `Release` everywhere |
| RID | `win-x64` |
| Installed shared frameworks | `Microsoft.AspNetCore.App` 8.0.34 **and** 10.0.16; `Microsoft.NETCore.App` 10.0.x |
| Node (for the SignalR client probe only) | `v26.15.1` |
| Shell | Windows PowerShell 5.1 (user default) — every command run single-line, no `&&`/`||` |
| Proxy | none |

## Outcome

**No production or test source was changed.** The ASP.NET Core Web host compiles, runs, and
serves its full surface unchanged on `net10.0`. Every gate below is validation evidence, not a
fix record. The only file this task edited is its own `task.md`.

---

## Commands run, in order, with real results

### 1. Targeted Web build (pre-change baseline)

```
dotnet build src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj -c Release
```
- exit **0**
- **3 warnings, 0 errors**: 2 × `CS0618` in `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs`
  (43,24 / 135,13 — transitive dependency, owned by task 04) + 1 pack notice on
  `UnifiedDeviceSimulator.Web.csproj` (`IsPackable=false`).
- **Zero warnings originate in `Web` or `Hosting` source.**
- Log: `%TEMP%\uds-03-web-build.log`. The first run of this command was not persisted; the log was
  regenerated after review pass 1 with
  `dotnet build src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj -c Release --no-incremental -flp:logfile=%TEMP%\uds-03-web-build.log`
  → exit 0, `3 個の警告` / `0 エラー`, the same three warnings. (`--no-incremental` is required for the
  two `OpcUa` `CS0618` to reappear, since an incremental build skips that project.)

### 2. CI-equivalent whole-solution gate

```
dotnet restore UnifiedDeviceSimulator.sln --locked-mode
dotnet build UnifiedDeviceSimulator.sln -c Release --no-incremental -flp:logfile=$env:TEMP\uds-03-sln-build.log
```
(both from `D:\source\repos\unified-device-simulator`)
- restore exit **0**; build exit **0**
- **0 errors** (`0 エラー` in the log)
- **28 warning lines → 14 unique warnings**, identical to the task 02 end state:
  - 13 × `CS0618` — 2 in `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` (43,24 / 135,13),
    11 in `tests\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs`
    (70,24 / 73,22 / 90,9 / 101,9 / 118,9 / 188,21 / 222,28 / 234,21 / 272,21 / 304,21 / 321,27).
    All OPC UA SDK deprecations → **owned by task 04**, not introduced here.
  - 1 × `NuGet.Build.Tasks.Pack.targets(204,6): warning` — "packaging disabled" on
    `UnifiedDeviceSimulator.Web.csproj` (`IsPackable=false`). Pre-existing, informational.
- **No new warnings from this task.**
- Log: `%TEMP%\uds-03-sln-build.log`

### 3. Full test run

```
dotnet test UnifiedDeviceSimulator.sln -c Release --settings CodeCoverage.runsettings
```
- exit **0** — **423 passed / 0 failed / 0 skipped** (identical to task 02's final count; no regression)

### 4. Scoped REST / TestHost subset

```
dotnet test tests\UnifiedDeviceSimulator.Tests\UnifiedDeviceSimulator.Tests.csproj -c Release --filter "FullyQualifiedName~SimulatorApiEndpointTests|FullyQualifiedName~SimulatorApiCatalogTests|FullyQualifiedName~CliApiEndpointTests|FullyQualifiedName~LogsAndSettingsApiTests"
```
- exit **0** — **61 passed / 0 failed**

### 5. TestHost version pin verification

- `tests\UnifiedDeviceSimulator.Tests\UnifiedDeviceSimulator.Tests.csproj:17` declares
  `Microsoft.AspNetCore.TestHost` **10.0.16**.
- Resolved assembly version: **10.0.1626.57010**.
- Installed shared framework: **Microsoft.AspNetCore.App 10.0.16**.
- ⇒ aligned with the app's TFM; **no change needed**.
- `tests\...csproj:39` already had `<FrameworkReference Include="Microsoft.AspNetCore.App" />`;
  `src\UnifiedDeviceSimulator.Hosting\UnifiedDeviceSimulator.Hosting.csproj` likewise. The task
  description's "add the FrameworkReference" step was **already satisfied** — nothing to do.

### 6. Publish (mirrors `.github\workflows\ci.yml:229`)

```
dotnet publish src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj -c Release -r win-x64 --self-contained true -o publish\web
```
- exit **0**
- Artifact verified (not just exit code):
  - `publish\web\UnifiedDeviceSimulator.Web.exe` present; **364 files** in the output folder.
  - `coreclr.dll` = **4,614,440 bytes** ⇒ genuinely self-contained (framework-dependent
    publishes do not carry the runtime).
  - `UnifiedDeviceSimulator.Web.runtimeconfig.json` → `includedFrameworks`:
    `Microsoft.NETCore.App 10.0.16` + `Microsoft.AspNetCore.App 10.0.16`.
- Log: `%TEMP%\uds-03-publish.log`

### 7. Live end-to-end REST API run against the **published** exe

Harness: `%TEMP%\uds-03-e2e.ps1` (56 assertions). It starts
`publish\web\UnifiedDeviceSimulator.Web.exe --port 15080 --bind 127.0.0.1 --log-level Information
--path-root %TEMP%\uds-03-e2e-root`, drives it over real HTTP, then stops it.

- Final run: **`=== SUMMARY: PASS=56 FAIL=0 ===`**
- Log: `%TEMP%\uds-03-e2e-final.log` (per-check PASS lines + full host console transcript)

Coverage of the 56 checks:

| Area | Checks | Result |
|---|---|---|
| Startup / banner / `app.Urls` binding | host listening on 15080, `Application started`, `Hosting environment: Production` | PASS |
| Catalog | `/api/catalog/protocols`, `/catalog/series`, `/catalog/devices` | PASS |
| Stats | `/api/stats` camelCase DTO shape | PASS |
| Simulator lifecycle | `POST /api/simulators` (mitsubishi) → 201, `GET /api/simulators` lists it, `DELETE` → 204, list empty, `DELETE` unknown → 404 | PASS |
| Device I/O | `PUT /api/devices/{id}/{type}/{addr}` → read-back round trip (D100, M50) | PASS |
| Route constraints | `/api/devices/x/D/abc` → **404** (the `{address:int}` constraint rejects it) | PASS |
| Logging pipeline | `/api/logs` contains the real `TCPシミュレータがポート 15100 で開始されました` line; `/api/logs/count`; `DELETE /api/logs` | PASS |
| Settings | `GET/PUT /api/settings`, `POST /api/settings/reset`, on-disk persistence under `--settings` path | PASS |
| Path boundary (#33) | snapshot inside `--path-root` → 200; `..` traversal → **403** | PASS |
| Scenarios | `GET /api/scenarios`, `POST /api/scenarios` | PASS |
| CLI bridge | `GET /api/cli/commands`; `POST /api/cli list-devices` → `exitCode 0` + stdout; **disallowed command → 400 + `exitCode 2` + stderr** | PASS |
| 404 handler | unknown `/api/*` → 404 JSON `{"error":"未知の API パスです: ..."}` | PASS |
| SPA fallback | `GET /` → 200 "SPA が配置されていません" notice; `GET /some/spa/route` → 200 (not 404) | PASS |
| SignalR | `POST /hubs/live/negotiate?negotiateVersion=1` → 200 with `connectionToken` + `WebSockets,ServerSentEvents,LongPolling`; **live hub broadcast received** | PASS |
| Shutdown | port 15080 non-connectable after stop | PASS |

### 8. SignalR live broadcast — proven with the real client

The hub path (`LiveTicker` → `LiveBroadcaster` → `IHubContext<LiveHub>`) has **no automated
coverage** (see "Coverage gap" below), so it was verified against the published exe with the
**real `@microsoft/signalr` v11 client** — the exact package `frontend\package.json:13` depends on
(`^11.0.0`), installed into `%TEMP%\uds-03-sigclient` (outside the repo).

```
node probe.js 15088 default       -> CONNECTED transport=WebSocketTransport     COUNTS {"simulators":3,"stats":6}  exit=0
node probe.js 15088 longPolling   -> CONNECTED transport=LongPollingTransport   COUNTS {"stats":6,"simulators":3}  exit=0
node probe.js 15088 webSockets    -> CONNECTED transport=WebSocketTransport     COUNTS {"stats":6,"simulators":3}  exit=0
```
Sample received payload:
`RECV stats: {"systemOnline":true,"runningCount":1,"totalCount":1,"connections":0,"readOperations":3,"writeOperations":2,"throughputPerSec":0,"sampledAt":"2026-12-27T04:12:54.4945887Z"}`
`RECV simulators: [{"id":"mitsubishi-0","protocol":"mitsubishi","series":null,"tcp":15100,"udp":null,"running":true,"uptimeSec":2,"connections":0,"readOperations":3,"writeOperations":2}]`

⇒ `AddSignalR().AddJsonProtocol(...)` (`Program.cs:63`), `AddHostedService<LiveTicker>()`
(`Program.cs:68`) and `MapHub<LiveHub>("/hubs/live")` all work on .NET 10, with correct camelCase JSON,
over the two transports actually connected: **WebSocket** and **LongPolling**.
Note: the `default` and `webSockets` invocations both resolve to `WebSocketTransport`, so these are
two distinct transports, not three. `ServerSentEvents` is advertised by `/negotiate` but was **not
exercised** — no SSE claim is made.

### 9. Development-environment start (.NET 9 DI-validation behaviour)

.NET 9 turned on `ValidateOnBuild` / `ValidateScopes` in **Development** only. Started the
published exe with `ASPNETCORE_ENVIRONMENT=Development`:
```
GET /api/stats -> 200 {"systemOnline":false,...,"sampledAt":"2026-12-27T04:14:17.0831238Z"}
GET /api/nope  -> 404 {"error":"未知の API パスです: /api/nope"}
log: "Application started." / "Hosting environment: Development"
```
- **No `InvalidOperationException` from DI validation** — the container graph is valid under the
  stricter Development rules. Consistent with the analysis: no scoped services are registered, so
  the change is low-impact.
- Log: `%TEMP%\uds-03-dev.log`

### 10. CLI option exit codes (published exe)

| Arg | Exit code | Output |
|---|---|---|
| `--help` | **0** | `PrintUsage()` (usage text, all options listed) |
| `/?` | **-532462766** (`0xE0434352`) | unhandled `System.ArgumentException: 不明なオプション: /?` at `WebHostOptions.cs:97` ← `Program.Main` |
| `--bogus-option` | **-532462766** | same |

`--help`/`-h` are handled (`WebHostOptions.cs:92-95` → `Program.cs:25-29` returns 0). `/?` is
**not** in the switch, so it falls to `default: throw` (`WebHostOptions.cs:97`) and `Main` has no
try/catch. **Pre-existing UX defect, not .NET 10 behaviour** — the unhandled-exception exit code is
CLR-level and identical on .NET 8. Out of scope (fixing it is a behaviour change); recorded for the
user.

### 11. Lock-file operating rule (mandatory, from tasks 01–02)

The RID publish dirtied **10** `packages.lock.json` files (Console, Core, Hosting, OpcUa,
Protocols.Keyence, Protocols.Mitsubishi, Protocols.Modbus, Protocols.Omron, Simulators, **Web** —
Web's own is the 10th; task 02 saw 9):
```
git checkout -- ":(glob)**/packages.lock.json"        # exit 0
git status --porcelain -- ":(glob)**/packages.lock.json"   # -> empty  (CLEAN)
dotnet restore UnifiedDeviceSimulator.sln --locked-mode    # exit 0
```
⇒ Tree ends with **no dirty lock file**; locked-mode restore is green again.

---

## Harness bugs found and fixed (all were the harness, never the app)

Each was isolated with a focused probe before touching the assertion, so none of them masked or
invented an app result.

1. **UTF-8 without BOM read as cp932.** Windows PowerShell 5.1 decodes BOM-less `.ps1` as the ANSI
   code page (Shift-JIS here); multi-byte UTF-8 swallowed following ASCII and broke quotes/`&`,
   producing bogus parse errors. Fix: made the harness **ASCII-only** (match on port `15100`, not on
   Japanese words); verified 0 non-ASCII chars and `PSParser::Tokenize` → 0 errors.
   (Related repo fact: commit `d64aac5 fix(ci): add UTF-8 BOM so files match the editorconfig charset rule`.)
2. **`new-object` inside a method-call argument expression** — invalid; assigned to a variable first.
3. **`ProtocolViolationException: Cannot send a content-body with this verb-type.`**
   PowerShell 5.1 coerces a `$null` argument bound to a `[string]`-typed parameter into `''`, so
   `if ($null -ne $body)` was always true and every GET was sent with a body. Fix:
   `-not [string]::IsNullOrEmpty($body)`. Probe evidence: plain call OK, explicit `-Method GET` OK,
   `HttpClient` OK, function call failed ⇒ the bug was in the helper, not the app.
4. **Two wrong assertions of mine** (the app was right both times):
   - I expected HTTP 200 for a disallowed `/api/cli` command. The app returns **400 + `exitCode 2`**,
     which is the contract already asserted at
     `tests\UnifiedDeviceSimulator.Tests\Integration\CliApiEndpointTests.cs:136`. The live published
     Kestrel host reproduces the TestHost expectation exactly — positive cross-evidence.
   - I expected **202** for the SignalR long-poll connect; it returns **200**.
5. **`-match` on a non-scalar returns an array, not a bool**, which cannot bind to a `[bool]`
   parameter and silently aborted the enclosing `try`, skipping the delete checks. Fix: coerce with
   `[string]::Join('', @($x))` / use `.Contains()`.
6. **`Invoke-WebRequest` returns `Content` as `byte[]` for `application/octet-stream`.** This is why
   the SignalR poll payload printed as a digit string (`123341011141141111143458347297...`), which
   decodes to `{"error":"Handshake was cancelled."}` + `0x1E`.
7. **A hand-rolled raw-HTTP long-poll is not a conforming SignalR client.** It never completes the
   JSON handshake, so the server replies `{"error":"Handshake was cancelled."}` (and, after a
   malformed `{}` POST, `{"error":"An unexpected error occurred during connection handshake."}`) and
   **never sends a hub message**. This was the single FAIL in the first E2E run. It is **not an app
   defect**: the real `@microsoft/signalr` v11 client receives `stats` and `simulators` over the
   WebSocket and LongPolling transports (step 8). The harness check was rewritten to use the real
   client; the raw-HTTP approach was discarded as evidence rather than patched into a false positive.

---

## Coverage gap found (informational, pre-existing — not fixed)

`tests\UnifiedDeviceSimulator.Tests\Integration\RestApiTestHost.cs` builds its own host and maps
**only** `Hosting`'s endpoints; **no test project references `UnifiedDeviceSimulator.Web`**.
Consequently these Web-project files have **zero automated coverage**, and the live E2E run above is
the only evidence that they work:

- `src\UnifiedDeviceSimulator.Web\Program.cs` (logging setup, DI, CORS, `PhysicalFileProvider`
  static files, `MapSimulatorApi`, `MapCliApi`, `MapHub<LiveHub>`, `MapSpaFallback`,
  `app.Urls.Add(...)`, `ResolveWebRoot()`)
- `src\UnifiedDeviceSimulator.Web\LiveHub.cs`
- `src\UnifiedDeviceSimulator.Web\LiveBroadcaster.cs`
- `src\UnifiedDeviceSimulator.Web\LiveTicker.cs`
- `src\UnifiedDeviceSimulator.Web\WebHostOptions.cs`

Adding a `WebApplicationFactory`-based suite would be new test infrastructure beyond this task's
scope; flagged for the Orchestrator/user rather than silently built.

## Other pre-existing observations (informational, NOT changed)

- **`fail: Simulator.mitsubishi[0] ... SocketException (995)` in `AcceptClientsAsync`**
  (`src\UnifiedDeviceSimulator.Simulators\DeviceSimulatorBase.cs:452`) appears in the host console at
  shutdown — the listener is closed while `AcceptAsync` is pending. Shutdown noise, unrelated to the
  Web host, present before the upgrade.
- **`warn: StaticFileMiddleware[16] The WebRootPath was not found: ...\publish\web\wwwroot`** —
  expected: `frontend/dist` and `wwwroot` are both absent, so the SPA fallback takes the
  "not built" branch (and returns the correct 200 notice).
- **`WebHostOptions.Parse` throws unhandled on an unknown option ⇒ process crash** (see step 10).
- **`dotnet format --verify-no-changes` fails with `ENDOFLINE`** — **OUT OF SCOPE by user decision.**
  Pre-existing, Windows-local (`core.autocrlf=true`, no `.gitattributes`), CI unaffected. Not
  attempted: no `.gitattributes` added, no git config change, no reformatting.

## Deviations from `task.md`

1. **"Add the `FrameworkReference` to Hosting"** — already present; nothing changed.
2. **SignalR evidence method** — switched from a raw-HTTP long-poll to the real
   `@microsoft/signalr` v11 client after proving the raw client cannot complete the handshake.
   Stronger evidence, same objective.
3. **`/api/status` does not exist** — the endpoint is `/api/stats`
   (`SimulatorApiEndpoints.cs:250`). My first Development-env probe used the wrong path; corrected
   and re-run (step 9).
4. Everything else in the Validation plan executed as written.

## Temporary multi-targeting for task 05

**None.** No `net8.0` (or any second) TFM was added to any project. The whole solution already sits
at `net10.0`.

## Files changed by this task

- `.github\upgrades\scenarios\dotnet-version-upgrade\tasks\03-web-host\task.md` — enriched
  (Research findings, Assessment consultation, Behavioral API review, Decomposition assessment,
  Validation plan). Landed **before** any source edit.
- `.github\upgrades\scenarios\dotnet-version-upgrade\tasks\03-web-host\progress-details.md` — this file.
- **No `src\` or `tests\` file was modified.** `publish\web\` is git-ignored
  (`git check-ignore` → yes) and holds only the publish artifact.

## Scratch artifacts (outside the repo, `%TEMP%`)

`uds-03-e2e.ps1`, `uds-03-probe.ps1`, `uds-03-probe2.ps1`, `uds-03-probe3.ps1`,
`uds-03-signalr.ps1`, `uds-03-signalr2.ps1`, `uds-03-sigclient\` (node + `probe.js`),
logs `uds-03-web-build.log`, `uds-03-sln-build.log`, `uds-03-publish.log`,
`uds-03-e2e-output.log`, `uds-03-e2e-final.log`, `uds-03-webhost.log`,
`uds-03-signalr.log`, `uds-03-signalr-raw.log`, `uds-03-signalr-raw1.log`,
`uds-03-signalr-client.log`, `uds-03-signalr-client-host.log`, `uds-03-dev.log`, `uds-03-opt.log`.

---

# Review pass 1

**Reviewer verdict: `CHANGES NEEDED`** — review file:
`.github\upgrades\scenarios\dotnet-version-upgrade\tasks\03-web-host\review.md`

The reviewer independently upheld the core conclusion: zero source/test change is genuine
(`03-web-host/task.md` = 186 insertions / 0 deletions), `publish/web` ignored, no dirty lock file,
`14 個の警告` / `0 エラー` with the exact 11+2+1 composition, publish artifact figures, `PASS=56 FAIL=0`
matching 56 `Check` calls, Development start clean, the zero-coverage claim for the five Web files,
and the behavioral table (independent grep over all of `src` returned **zero** hits for every
"Not applicable" justification, including zero `AddScoped`). It confirmed **no `STUB:`,
`#pragma warning disable`, `NoWarn`, `TreatWarningsAsErrors`, `SuppressMessage`, or skipped/weakened
test anywhere in `src`+`tests`**, and that the SignalR failure was a genuine harness defect replaced
by a stronger passing check rather than a papered-over .NET 10 regression.

## R4 — blocking — FIXED

`.github\upgrades\scenarios\dotnet-version-upgrade\tasks\04-opcuaserver-host\task.md` had **50 lines
deleted** in the working tree: the whole `## Carried in from task 02` section (the 13-site `CS0618`
obsolete-API→replacement table + the RID-publish lock-file trap). `git log -1` on that path shows the
section was **added by `532a482`** (task 02's own commit), so the deletion was a loss of committed
work, not a draft. It also left `scenario-instructions.md:34`
(`… The API mapping is recorded in tasks/04-opcuaserver-host/task.md`) pointing at content that no
longer existed.

**I did not author or edit that file** — the deletion predates my edits and its origin is
unattributable from the tree. I restored it because the restored state is the committed state and is
the one `scenario-instructions.md` refers to:

```
git checkout -- ".github/upgrades/scenarios/dotnet-version-upgrade/tasks/04-opcuaserver-host/task.md"   # exit 0
# file 1778 -> 5884 bytes; L11 "## Carried in from task 02", L13 "### 13 deferred CS0618 sites" present
# git status --porcelain for that path -> empty (clean)
```

**Flagged for the Orchestrator:** if that trim was deliberate, re-apply it — but then
`scenario-instructions.md:34` must be corrected in the same change, or task 04 loses the API mapping
it is told to consult.

## R1 — advisory — FIXED (claim now backed by a persisted artifact)

"proven on all three transports" was true of what I ran but only `longPolling` was captured to a
file. Re-ran the three probe invocations with redirected output; `%TEMP%\uds-03-signalr-client.log`
now contains (note: `default` and `webSockets` both resolve to `WebSocketTransport`, so this is two
distinct transports — see R7):

```
CONNECTED transport=WebSocketTransport   COUNTS {"simulators":3,"stats":6}  RESULT [default] received=true  exit=0
CONNECTED transport=LongPollingTransport COUNTS {"stats":6,"simulators":3}  RESULT [longPolling] received=true  exit=0
CONNECTED transport=WebSocketTransport   COUNTS {"stats":6,"simulators":3}  RESULT [webSockets] received=true  exit=0
```

## R2 — advisory — FIXED (citations now point at files that exist)

`uds-03-web-build-pre.log` and `uds-03-opt.log` were cited but never written: the first targeted
build ran without `-flp`, and the option probe read the child's streams in-process instead of
redirecting to a file. Both were re-run with persisted output:

- `%TEMP%\uds-03-web-build.log` — `dotnet build src\UnifiedDeviceSimulator.Web\...csproj -c Release
  --no-incremental -flp:logfile=…` → exit **0**, `0 エラー`, **3 unique warnings**
  (2 × `CS0618` `OpcUaServerHost.cs` 43,24 / 135,13 + the `IsPackable` pack notice).
  Citation `uds-03-web-build-pre.log` → superseded by `uds-03-web-build.log`.
- `%TEMP%\uds-03-opt.log` — `--help` exit **0** + usage text; `/?` and `--bogus-option` exit
  **-532462766** with `Unhandled exception. System.ArgumentException: 不明なオプション: …` at
  `WebHostOptions.cs:97` ← `Program.Main`. Step 10's table is unchanged.

## R3 — advisory — FIXED (evidence persisted, wording narrowed)

`uds-03-signalr.log` / `uds-03-signalr2.log` are the **host's** stdout redirect (banners only); the
probe payloads went to the console. Re-ran both probes with redirected output:

- `%TEMP%\uds-03-signalr-raw1.log` — `poll(token): status=200 len=92 ct=application/octet-stream
  body=12334101114114111114345834729711010011510497107101321199711532999711099101108101100463412530`.
  That digit string is `Invoke-WebRequest`'s `byte[]` `Content` joined without separators; decoding
  the values as UTF-8 gives `{"error":"Handshake was cancelled."}` + `0x1E`.
- `%TEMP%\uds-03-signalr-raw.log` — `poll1 status=200 len=70 body={"error":"An unexpected error
  occurred during connection handshake."}<RS>` after the malformed `{}` + `0x1E` reply.

**Wording correction (supersedes harness-bug 7 as written above):** the claim is not that *no* raw
client can work, but that **this harness's raw client** never completed the handshake — it sent a
malformed `{}` reply (`uds-03-signalr2.ps1:33`) and never read the server's handshake request. The
conclusion that stands is the narrow, evidence-backed one: the raw-HTTP check could not produce
valid evidence, so it was discarded and replaced with the real `@microsoft/signalr` v11 client, which
passes over the WebSocket and LongPolling transports.

## R5 — advisory — NOT fixed by me (orchestrator-owned file), reported instead

`scenario-instructions.md`'s `CS0618` bullet cites two wrong paths:
- `…\UnifiedDeviceSimulator.Tests\OpcUaRoundTripTests.cs` → actually
  `…\UnifiedDeviceSimulator.Tests\Integration\OpcUaRoundTripTests.cs`
- `src\UnifiedDeviceSimulator.OpcUaServer\OpcUaServerHost.cs` → actually
  `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs`

I did not author `scenario-instructions.md` and did not edit it (shared workflow state belongs to
the Orchestrator). **Action requested of the Orchestrator:** correct both paths — task 04 is pointed
at this bullet.

## R6 — advisory — informational, carried to task 05

None of the five `coverage\*\coverage.cobertura.xml` reports (including the pre-task-03 ones at
09:41/11:07) contains a `UnifiedDeviceSimulator.Hosting` package, so the coverage artifact gives no
independent evidence for "61 tests prove the Hosting contract". Pre-existing tooling gap, not caused
by this task; the 61/61 result itself is from `dotnet test` and stands on its own.

## Post-review state

- `git status --porcelain` → only `.github/upgrades/**` workflow artifacts
  (`scenario-instructions.md`, `scenario.json`, `tasks.md`, `03-web-host/task.md`,
  `03-web-host/progress-details.md`); `04-opcuaserver-host/task.md` restored to clean.
- No `packages.lock.json` dirty; `restore --locked-mode` green.
- No source, test, project, or CI file modified by this task.

---

# Review pass 2

**Reviewer verdict: `CHANGES SUGGESTED`** — no blocking finding. R1, R2, R3, R4 **resolved**;
R5, R6, R7, R8 open and advisory. The reviewer independently re-verified: the R4 restore is
byte-identical to `532a482` (a real `git checkout`, not a hand-retyped reconstruction) and
`scenario-instructions.md:34` is no longer dangling; all four regenerated `%TEMP%` artifacts exist and
contain the quoted lines (it re-decoded the 92-char digit string to
`{"error":"Handshake was cancelled."}` + `0x1E` itself); `git status --porcelain -- src tests` empty;
no dirty lock file; `publish/web` ignored; HEAD still `532a482`. It confirmed leaving **R5** to the
Orchestrator is acceptable and not a blocker for this task.

## R7 — advisory — FIXED (wording corrected in place)

Correct: `default` and `webSockets` both resolve to `WebSocketTransport`, so only **WebSocket** and
**LongPolling** were actually connected; `ServerSentEvents` is advertised by `/negotiate` but was
never exercised. Every "all three transports" claim in this record has been rewritten to name the two
transports actually connected, with an explicit note that **no SSE claim is made** (§8, harness-bug 7,
R1 and R3 responses above).

## R8 — advisory — FIXED (stale citation removed from §1)

§1 cited `uds-03-web-build-pre.log` 316 lines before the supersede note. §1 now points directly at
`%TEMP%\uds-03-web-build.log` and states inline that the log was regenerated after review pass 1 with
`--no-incremental -flp:logfile=…`, and that `--no-incremental` is required for the two `OpcUa`
`CS0618` to reappear.

## R5 / R6 — left open, by design

- **R5** (`scenario-instructions.md:32` wrong paths) — orchestrator-owned shared workflow state;
  recorded and escalated, reviewer confirmed acceptable. **Must land before task 04 runs.**
- **R6** (`coverage\*\coverage.cobertura.xml` has no `UnifiedDeviceSimulator.Hosting` package) —
  pre-existing tooling gap, carried to task 05.

## Final state after both review passes

- `git status --porcelain` → only `.github/upgrades/**` workflow artifacts; `src\` and `tests\` clean.
- No `packages.lock.json` dirty; `restore --locked-mode` exit 0.
- `04-opcuaserver-host/task.md` restored to its committed state.
- **No integrity defect, no regression, nothing invented, substituted, drifted or silenced.**
