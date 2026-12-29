# 02-console-host — progress details

## Environment

| Item | Value |
|---|---|
| Working directory | `D:\source\repos\unified-device-simulator` |
| Branch / HEAD at start | `feature/upgrade-dotnet-10` @ `f6a33c6` (task 01's commit) |
| Working tree at start | `M` on 4 workflow artifacts only (`scenario-instructions.md`, `scenario.json`, `tasks.md`, `tasks/02-console-host/task.md`); no source changes pending |
| OS / RID | Windows_NT, `win-x64` |
| SDK | `10.0.405` (`dotnet --version`), no `global.json` (unchanged, per scenario decision) |
| Env overrides | None. No `DOTNET_*` variables set or unset for any command below. |

All commands were run from the repository root unless stated. No `.csproj`, `.props`,
`.lock.json`, `Dockerfile` or workflow file was modified (see **Files changed**).

## Source changes made by this task

**3 files, all in `tests\UnifiedDeviceSimulator.Tests`.** No production code and no project file
was touched — the Console subtree compiled clean on `net10.0` with zero warnings of its own.

| File | Change | Reason |
|---|---|---|
| `tests\UnifiedDeviceSimulator.Tests\IntegrationTests.cs` (was 466) | Capture `ReadAsync` return into `requestBytes`; throw `IOException` if 0 | `CA2022` (upgrade-caused) |
| `tests\UnifiedDeviceSimulator.Tests\Integration\RoundTripIntegrationTests.cs` (was 349) | same | `CA2022` (upgrade-caused) |
| `tests\UnifiedDeviceSimulator.Tests\Integration\RoundTripIntegrationTests.cs` (was 385) | same | `CA2022` (upgrade-caused) |
| `tests\UnifiedDeviceSimulator.Tests\Integration\SimulatorApiCatalogTests.cs` (124) | `series[0]` → `var serverSeries = series![0];` then assert on the local | `CS8602` (pre-existing, in a unit this task touched) |

`git diff --stat -- tests src` → `3 files changed, 32 insertions(+), 5 deletions(-)`.

### Triage of the 3 `CA2022` sites

All three are fake-TCP-server helpers inside `Task.Run` that discarded the byte count returned by
`NetworkStream.ReadAsync`. Fix applied identically at each site:

```csharp
var requestBytes = await serverStream.ReadAsync(buf);
if (requestBytes == 0)
{
    throw new IOException("対向クライアントから要求が届かなかった");
}
```

Why this shape:
- The helpers never inspect the request body — they only need "a request reached the fake server"
  before either going silent (2 sites) or writing a canned PLC error response (1 site). A count check
  is therefore behaviour-preserving.
- `0` from `ReadAsync` means the peer closed the stream, i.e. the test's own precondition failed.
  Failing loudly there is strictly better than the previous silent discard, and cannot fire in a run
  that would otherwise have passed: the client sends its request before either timing out or
  disconnecting, and bytes already in the TCP receive buffer are delivered ahead of EOF.
- No `#pragma warning disable`, no `NoWarn`, no analyzer suppression anywhere.
- The repo already had a correct reference pattern for consuming the count (`ReadBytesExactlyAsync`,
  `IntegrationTests.cs` ~line 896); the fix is consistent with it in spirit, though these helpers do
  not need an exact-length loop because they never parse the request.

### Triage of the pre-existing warnings in the touched unit

Rule applied: "fix every warning in units you touched". The only unit touched is the test project.

| Warning | Disposition |
|---|---|
| `CS8602` `SimulatorApiCatalogTests.cs(124,9)` | **Fixed.** Nullability annotation issue, zero behaviour change, one local. |
| 11 × `CS0618` `Integration\OpcUaRoundTripTests.cs` (70, 73, 90, 101, 118, 188, 222, 234, 272, 304, 321) | **Not fixed — reported, not silenced.** These are obsolete `OPCFoundation.NetStandard.Opc.Ua` APIs whose suggested replacements are real API migrations (`SelectEndpoint`→`SelectEndpointAsync`, `Session.Create`→`ISessionFactory.CreateAsync`, sync `Read`/`Write`/`Browse`→`…Async`, `SessionObsolete.Close`→`CloseAsync`, `NodeCacheObsolete.Find`→`FindAsync`). That is a rewrite of OPC UA integration-test code whose subject matter is exactly task 04's (OpcUaServer / OPC UA runtime), and none of it is verifiable by Console-subtree tests. Task 01 already attributed them as pre-existing (package-driven, identical in the `net8.0` control). **Flagged to the Orchestrator to fold into task 04.** |
| 2 × `CS0618` `src\...\OpcUaServerHost.cs` (43, 135) | **Not fixed.** Same OPC UA obsolete-API family, and in a project this task did not modify. Same recommendation for task 04. |
| 1 × `NuGet.Build.Tasks.Pack.targets(204,6)` packaging-disabled notice (Web) | **Not fixed.** Pre-existing `Directory.Build.props` / `IsPackable=false` interaction, present in the `net8.0` control; not a compiler warning and not in a unit this task touched. |

## Commands run (exact form, in order)

### 1. Baseline targeted build of the task's declared scope (before any edit)

```
dotnet build src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj --configuration Release --no-incremental
```
**Exit 0. 2 warnings, 0 errors.** Both `CS0618` in `src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs`
(43,24) and (135,13) — the two task 01 attributed as pre-existing. **Zero warnings originate in
Console, Core, Hosting, Simulators, Protocols.Mitsubishi / Omron / Modbus / Keyence.**
Log: `%TEMP%\uds-02-console-build-pre.log`.

### 2. Targeted build of the modified unit (after the `CA2022` fixes)

```
dotnet build tests\UnifiedDeviceSimulator.Tests\UnifiedDeviceSimulator.Tests.csproj --configuration Release --no-incremental
```
**Exit 0, 14 warnings, 0 errors. `CA2022` absent.** Log: `%TEMP%\uds-02-tests-build.log`.

### 3. CI `test` job restore leg, verbatim

```
dotnet restore UnifiedDeviceSimulator.sln --locked-mode
```
**Exit 0**, no `NU1004`. Log: `%TEMP%\uds-02-restore.log`.

### 4. CI `test` job build leg, verbatim

```
dotnet build UnifiedDeviceSimulator.sln --no-restore --configuration Release --no-incremental
```
**Exit 0. MSBuild summary: `14 個の警告 / 0 エラー`.**

The console log wraps long lines and cannot be parsed reliably, so the same build was repeated with
an MSBuild file logger for an authoritative warning inventory:

```
dotnet build UnifiedDeviceSimulator.sln --no-restore --configuration Release --no-incremental "-flp:logfile=%TEMP%\uds-02-sln-build-flp.log;verbosity=normal;encoding=UTF-8"
```
**Exit 0.** Inventory from that log (28 raw lines = 14 unique × 2 passes):

| Code | Unique count | Locations |
|---|---|---|
| `CS0618` | **13** | 11 × `Integration\OpcUaRoundTripTests.cs`, 2 × `src\...\OpcUaServerHost.cs` |
| `CS8602` | **0** | — (was 1 at task 01's baseline; fixed here) |
| `CA2022` | **0** | — (was 3 at task 01's baseline; fixed here) |
| `NuGet.Build.Tasks.Pack.targets(204,6)` | **1** | Web packaging-disabled notice |
| **Total** | **14** | |
| `: error` | **0** | |

Task 01's baseline was **18** (17 compiler/analyzer + 1 packaging notice). 18 − 3 `CA2022` − 1 `CS8602`
= **14**, and the remaining 14 are exactly task 01's pre-existing set. No new warning was introduced.

### 5. CI `test` job test leg, verbatim

```
dotnet test UnifiedDeviceSimulator.sln --no-build --configuration Release --collect:"XPlat Code Coverage" --settings CodeCoverage.runsettings --results-directory ./coverage
```
**Exit 0.**
```
成功! -失敗: 0、合格: 423、スキップ: 0、合計: 423、期間: 10 s - UnifiedDeviceSimulator.Tests.dll (net10.0)
```
Coverage: `coverage\6289756d-903e-4c1b-ab4d-f29ca1ccea78\coverage.cobertura.xml`.
Log: `%TEMP%\uds-02-test.log`. **No test was edited to make it green** — the only test-code edits are
the 3 `CA2022` fixes and the `CS8602` local, and the suite count is unchanged at 423.

### 6. Console/CLI-scoped subset, explicit

```
dotnet test tests\UnifiedDeviceSimulator.Tests\UnifiedDeviceSimulator.Tests.csproj --no-build --configuration Release --filter "FullyQualifiedName~CliClientTests|FullyQualifiedName~ConsoleApplicationTests|FullyQualifiedName~RoundTripIntegrationTests|FullyQualifiedName~MitsubishiMCProtocol_TCP_ReadAsync_Should_Timeout_When_Server_Silent"
```
**Exit 0. 42 passed / 0 failed / 0 skipped.** This covers `CliClientTests` (10),
`ConsoleApplicationTests` (19), `RoundTripIntegrationTests` (incl. the 2 `CA2022` sites) and the third
`CA2022` site's test by name.

### 7. Publish — CI `package` job leg, verbatim (with `rid=win-x64`)

```
dotnet publish src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj -c Release -r win-x64 --self-contained true -o publish\app
```
**Exit 0.** Log: `%TEMP%\uds-02-publish.log`. Artifact verified to exist (not just a good exit code):

| File | Size |
|---|---|
| `publish\app\UnifiedDeviceSimulator.Console.exe` | 162,816 B |
| `publish\app\UnifiedDeviceSimulator.Console.dll` | 59,392 B |
| `publish\app\UnifiedDeviceSimulator.Console.runtimeconfig.json` | 468 B |
| `publish\app\coreclr.dll` | present (4,614,440 B) → **self-contained confirmed**, not framework-dependent |
| total files under `publish\app` | 357 |

`runtimeconfig.json` reads `"tfm": "net10.0"` with `includedFrameworks`
`Microsoft.NETCore.App 10.0.16` + `Microsoft.AspNetCore.App 10.0.16`.
`publish/` is git-ignored (`.gitignore:14`).

### 8. Runtime smoke run against the published artifact

Simulator started from the published exe (background):
```
.\publish\app\UnifiedDeviceSimulator.Console.exe mitsubishi --port 15020
```
Its own stdout confirmed a real session, including the write landing in the simulated device table:
```
✓ QJ71E71_Binary_Station1 シミュレータがポート 15020 で開始されました
… TCPクライアント 127.0.0.1:63182 が接続されました（接続中: 1）
… デバイス D100 に値 D2-04 を設定しました        ← the CLI write (0x04D2 = 1234)
… TCPクライアント 127.0.0.1:63183 / :63184 が接続されました   ← the two reads
```
Client commands, all from the **same published exe**:

| Command | Result | Exit |
|---|---|---|
| `status --port 15020 --json` | `"listening": true` | 0 |
| `write --protocol mitsubishi --port 15020 --address D100 --value 1234 --json` | `"success": true` | 0 |
| `read --protocol mitsubishi --port 15020 --address D100 --json` | `"value": 1234, "raw": "0xD204"` | 0 |
| `read … --format hex` | `D100 = 0xD204` | 0 |
| `--help` | 129 lines of usage | 0 |
| `list-devices --protocol mitsubishi --series QJ71E71_Binary_Station1` | 55 lines | 0 |
| `bogus` (unknown command) | `不明なコマンド: bogus` | **1** (matches documented `1=failure`) |

Then the Omron FINS path on the same artifact:
```
.\publish\app\UnifiedDeviceSimulator.Console.exe omron --port 15021
```
`status --protocol omron --port 15021 --json` → `listening: true` (0);
`write --protocol omron --port 15021 --address DM100 --value 4321 --json` → `success: true` (0);
`read --protocol omron --port 15021 --address DM100 --json` → `"value": 4321, "raw": "0xE110"` (0).

**The write→read round-trip through the published self-contained binary is the evidence that the app
"starts and runs a simulation session"**, not merely that it launches.

Note on an intermediate measurement: the first `--help` / `list-devices` / `bogus` exit codes read
back as `-1`. That was an artifact of piping through `Select-Object -First N`, which terminates the
upstream native command; re-measured with `Out-String` (no pipeline truncation) they are 0 / 0 / 1 as
tabulated above. The `-1` readings are not results.

Shutdown: the simulator processes were stopped with `Stop-Process` (process-tree termination). After
stopping, port 15020 and port 15030 both returned to non-connectable, confirming the listener released.

### 9. Second publish + smoke on the final tree state

After the lock-file revert (see below) the publish was re-run verbatim and re-smoked so the recorded
evidence matches the state the task ends in:

```
dotnet publish src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj -c Release -r win-x64 --self-contained true -o publish\app   # exit 0
.\publish\app\UnifiedDeviceSimulator.Console.exe mitsubishi --port 15030 --snapshot-out %TEMP%\uds-02-snapshot.json
status --port 15030 --json → listening: true (0)
write --port 15030 --address D500 --value 9999 --json → success: true (0)
read  --port 15030 --address D500 --json → "value": 9999, "raw": "0x0F27" (0)
```
Log: `%TEMP%\uds-02-publish-final.log`. Artifact exe timestamp `2026-12-27 12:02:40`.

### 10. Final gate on the final tree state

```
dotnet build UnifiedDeviceSimulator.sln --no-restore --configuration Release --no-incremental "-flp:logfile=%TEMP%\uds-02-sln-build-final.log;verbosity=normal;encoding=UTF-8"
```
**Exit 0. `UNIQUE_WARNINGS=14` (CS0618=13, CS8602=0, CA2022=0, packaging notice=1), `ERRORS=0`.**

```
dotnet test UnifiedDeviceSimulator.sln --no-build --configuration Release --collect:"XPlat Code Coverage" --settings CodeCoverage.runsettings --results-directory ./coverage
```
**Exit 0. 423 passed / 0 failed / 0 skipped.**

```
dotnet restore UnifiedDeviceSimulator.sln --locked-mode
```
**Exit 0** (final state).

## Issue found on the way: the release publish dirties every lock file and then breaks CI's own gate

This is the one genuinely new finding of the task, and it is a trap for any developer (and for task 05)
who runs the release publish locally.

`dotnet publish … -r win-x64` performs an implicit restore **with a RuntimeIdentifier**. Because
`Directory.Build.props` sets `RestorePackagesWithLockFile=true` repo-wide, that restore **rewrote 9
`packages.lock.json` files** in the Console subtree, appending one line each:

```diff
-    }
+    },
+    "net10.0/win-x64": {}
```

Rather than assume this was harmless noise, it was tested. With those rewritten lock files present:

```
dotnet restore UnifiedDeviceSimulator.sln --locked-mode
```
**Exit 1 — `error NU1004` on all 9 projects**: *"プロジェクトのランタイム識別子の変更元。プロジェクトの
ランタイム識別子: 、ロック ファイルのランタイム識別子 win-x64。パッケージ ロック ファイルはプロジェクトの
依存関係と一貫性がないため、ロック モードで復元を実行できません。"*

So: **running the release publish locally breaks the very `restore --locked-mode` command CI's `test`
job gates on.** CI itself is unaffected (its `package` job runs on a throwaway checkout and never
re-restores in locked mode afterwards), but a developer who publishes then commits would ship 9
spurious lock-file diffs and locally poison their own next restore.

Attribution: **not upgrade-caused.** The mechanism is the `RestorePackagesWithLockFile` × RID
interaction, which is independent of the target framework. *Unverified inference:* it would reproduce
identically on the `net8.0` tree — this was reasoned from the mechanism, not measured on the control.

Attempted mitigation, tested and **rejected**:
```
dotnet publish … -p:RestorePackagesWithLockFile=false
```
**Exit 1 — `error NU1005`** on every project: *"RestorePackagesWithLockFile プロパティが False に設定
されているが、…packages.lock.json にパッケージ ロック ファイルが存在する場合、復元入力が無効です。"*
You cannot disable lock-file generation while the lock files exist. `--no-restore` is not a mitigation
either: a RID-less `obj/project.assets.json` cannot serve a self-contained `-r win-x64` publish.

**Resolution applied:** the 9 lock files were reverted with
`git checkout -- ":(glob)**/packages.lock.json"`, after which `restore --locked-mode` returned to
**exit 0**. The final recorded publish (step 9) was run verbatim and reverted again by the same
command, so the task ends with a clean tree.

**Recommended for task 05 (recorded, not implemented here):** either revert `**/packages.lock.json`
immediately after any local `dotnet publish -r …`, or run the publish on a throwaway copy of the repo.
A durable fix (e.g. a `Publish`-time `RestorePackagesWithLockFile` condition in `Directory.Build.props`,
or a CI-independent publish script) is a repo-hygiene change outside this upgrade's scope and was
deliberately not attempted.

## Temporary multi-targeting added

**None.** No `TargetFrameworks` property, no `net8.0` target, and no TFM-conditional `#if` was added
anywhere. Nothing to hand to task 05 on this count. The fix landed entirely in the test project, which
has no not-yet-validated consumer, so the contingency never triggered.

## Deviations from `task.md`

- **One extra warning fixed beyond the plan.** `CS8602` in `SimulatorApiCatalogTests.cs` was not in the
  task description; it was fixed because the "fix all warnings in units you touched" rule applies to the
  test project this task modified. Behaviour-neutral.
- **An Omron FINS smoke run was added** beyond the Mitsubishi one, to cover the second shipped protocol
  in this subtree. Not required by "Done when".
- **`installer\Product.wxs` / `dotnet wix` was not exercised.** The task's "Done when" stops at "produces
  an app that starts and runs a simulation session". The publish output layout was confirmed to match
  what the WiX source consumes (`!(bindpath.publish)\app\**`), but building the MSI needs
  `dotnet tool restore` + `dotnet wix build` and was not run. **Not verified.**
- **Graceful Ctrl+C shutdown and `--snapshot-out` were not exercised.** The smoke runs terminated the
  simulator by process kill, which does not run the `finally` path; `%TEMP%\uds-02-snapshot.json` was
  confirmed **absent**, i.e. no snapshot was written. Shutdown-after-Ctrl+C and snapshot-on-shutdown
  remain a **user check**, not a verified behaviour.

## Blockers

None.

## Decomposition verdict

Loaded `execution.md` (Sections 0, 3, 5) and the Breakdown Hints files for the flavors in scope:
`breakdown-hints/common.md` (always) and `breakdown-hints/test.md` (test projects in scope).
`framework-migration.md` / `framework-web-migration.md` not loaded — no .NET Framework or System.Web
project exists in this repo. `get_instructions(kind='scenario-extension', query='Execution')` →
*"No scenario extensions apply at the 'Execution' scope."*

No hint fired; each non-firing is argued in `task.md` → "Decomposition assessment". Notably
`multi-project-dependency-ordering` does not fire despite 9 projects with inter-project references,
because its detection condition also requires a TFM change, multi-targeting, or significant package
updates — this task does none (all 9 already `net10.0`, 0 incompatible packages).

**Verdict: `atomic`** — no TaskBreaker escalation.

## Assessment consultation (execution.md Section 0)

`query_dotnet_assessment` was called for both projects this task modifies:

| Project | Files | Issues | Mandatory / Potential / Optional | Packages |
|---|---|---|---|---|
| `src\UnifiedDeviceSimulator.Console` | 4 | **0** | 0 / 0 / 0 | 18, all ✅ Compatible |
| `tests\UnifiedDeviceSimulator.Tests` | 34 | **0** | 0 / 0 / 0 | 28, all ✅ Compatible |

**Package actions: none** → execution.md §3's *Package Replacement Research* trigger did not fire, so no
`get_instructions(kind='skill', query='<package id>')` lookup was required. **0 `Api.0003` behavioral
notices** exist for either project, so no `## Behavioral API review` section is required for this task.

`grep "// STUB:"` over `src` and `tests` → **no matches**; the stub-discovery and stub-resolution
decomposition triggers did not fire.

## Format leg (informational only, per the recorded user decision)

`dotnet format --verify-no-changes` was **not** run in this task. Per `scenario-instructions.md` →
Decisions, the `ENDOFLINE` failure is pre-existing, Windows-local and explicitly out of scope; the user
chose to record it and exclude it from this upgrade's gates, with instructions not to add
`.gitattributes`, change git config, or reformat files. Recorded here as informational so the omission
is visible rather than silent. The 3 edited files were written to match their surrounding style.

---

## Review

**IntegrityReviewer verdict: `CHANGES SUGGESTED`** — advisory findings only, **no blocking integrity
defect**. Review file:
`D:\source\repos\unified-device-simulator\.github\upgrades\scenarios\dotnet-version-upgrade\tasks\02-console-host\review.md`

The reviewer re-derived the change set (`3 files changed, 32 insertions(+), 5 deletions(-)`, zero diff on
any csproj / props / lock / Dockerfile / workflow), and independently confirmed: the 3 `CA2022` sites are
the only `ReadAsync(buf` occurrences left (the 4th match is `ReadBytesExactlyAsync`, correctly excluded)
and the fix cannot fire in a run that would previously have passed — `MitsubishiMCProtocol.ConnectAsync`
(`MitsubishiMCProtocol.cs:53-62`) opens a plain `TcpClient` with no handshake write, so the fake server's
accept owns the data connection, TCP delivers buffered bytes ahead of FIN, and the client only closes
after its 500 ms timeout, by which point the server's read is pending on a populated buffer; the warning
arithmetic (28 raw = 14 unique × 2 passes; 13 `CS0618` at exactly the claimed locations; `CA2022`=0,
`CS8602`=0, errors=0; task 01's log has 3 unique `CA2022` at 349/385/466); the 423 tests are honest
(`uds-01-test.log` and `uds-02-test.log` byte-identical apart from GUID/duration, and the diff touches no
assertion, `[Fact]`/`[Theory]` or `[InlineData]`; the filtered 42 = 10+19+12+1); the publish artifact
figures (357 files, `coreclr.dll` 4,614,440 B, exe 162,816 B, dll 59,392 B, runtimeconfig 468 B, exe
timestamp `2026-12-27 12:02:40`) and `runtimeconfig.json` verbatim — plus an **independent reproduction**
of the round-trip against the same artifact (`write D777=24681` → `read` → `value: 24681, raw: 0x6960`);
that nothing was suppressed; that the "not exercised" flags (`--snapshot-out`, graceful Ctrl+C) are
accurate; and that the final tree is genuinely clean of `"net10.0/win-x64"` (`git grep` exit 1) while
`obj\Release\net10.0\win-x64` and `bin\Release\net10.0\win-x64` prove the RID publish really ran.

### Advisory findings and dispositions

| ID | Finding | Disposition |
|---|---|---|
| R2-01 | The `NU1004` result was quoted in the voice of a measurement but no preserved log contained it; the companion `NU1005` log existed and was never cited. | **Fixed by establishing the fact, not by re-tagging.** Re-ran the experiment with both legs tee'd: `dotnet publish … -r win-x64` → 9 lock files dirty (`%TEMP%\uds-02-publish-dirty.log`), then `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` → **exit 1, 9 × `NU1004`** in `%TEMP%\uds-02-restore-locked-dirty.log`. Lock files reverted, `--locked-mode` back to exit 0. The `NU1005` log (`uds-02-publish-clean.log`, 9 lines) is now cited. |
| R2-02 | The 13 deferred `CS0618` sites lived only in task 02's prose; task 04's and task 05's plans never mentioned them, so the deferral was not durable. | **Fixed.** Added a "Carried in from task 02" section to `tasks\04-opcuaserver-host\task.md` with the full site table (file, line, obsolete API → suggested replacement from the compiler message), the pre-existing attribution, the ordering note about task 05's gate, and the lock-file trap that also affects task 04's publish/docker legs. |
| R2-03 | The smoke-run transcript was quoted verbatim with no preserved log (the reviewer had to reproduce it to believe it). | **Fixed.** Re-ran the smoke with the simulator's stdout tee'd: `.\publish\app\UnifiedDeviceSimulator.Console.exe mitsubishi --port 15040 2>&1 \| Tee-Object -FilePath %TEMP%\uds-02-simulator-smoke.log` → 113 lines preserved, including `✓ … ポート 15040 で開始されました`, `TCPクライアント … が接続されました` and `デバイス D100 に値 D2-04 を設定しました`. Client side again `status`→listening (0), `write D100=1234`→success (0), `read D100`→`value: 1234, raw: "0xD204"` (0). Port 15040 returned to non-connectable after stop. |
| R2-04 | The new `throw` is awaited from a `finally` (`await serverTask`) in two tests, so it can mask a genuine assertion failure behind `対向クライアントから要求が届かなかった`. | **Accepted trade-off, code unchanged.** The alternative the finding implies — returning quietly instead of throwing — is worse: in the two timeout tests the expected outcome *is* `null` after a timeout, so a server that silently exits when no request arrived would let the test **pass spuriously**. The `throw` converts a would-be silent pass into a loud failure. The masking it introduces only affects diagnostics on a run where the test's own precondition has already been violated, i.e. a run that fails either way. Loud failure was chosen over a silent pass. |
| R2-05 | The "`--no-restore` is not a mitigation either" claim was untested but untagged, unlike the adjacent correctly-tagged `net8.0` inference. | **Fixed by measurement.** `dotnet restore UnifiedDeviceSimulator.sln` (RID-less, exit 0, lock files left clean) then `dotnet publish … -r win-x64 --self-contained true -o publish\app-norestore --no-restore` → **exit 1, `error NETSDK1047`**: *資産ファイル `…\obj\project.assets.json` に `net10.0/win-x64` のターゲットがありません*. Log: `%TEMP%\uds-02-publish-norestore.log`. The scratch output folder was removed. The claim is now evidence-backed rather than inferred. |

### Post-review verification (commands actually run after the review)

```
dotnet publish src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj -c Release -r win-x64 --self-contained true -o publish\app   # exit 0
dotnet restore UnifiedDeviceSimulator.sln --locked-mode        # exit 1, 9 × NU1004  (evidence run, then reverted)
git checkout -- ":(glob)**/packages.lock.json"                 # exit 0
dotnet restore UnifiedDeviceSimulator.sln                      # exit 0, lock files left clean
dotnet publish … -o publish\app-norestore --no-restore         # exit 1, NETSDK1047  (evidence run)
.\publish\app\UnifiedDeviceSimulator.Console.exe mitsubishi --port 15040   # tee'd smoke, exit 0 on all client commands
dotnet restore UnifiedDeviceSimulator.sln --locked-mode        # exit 0  (final state)
dotnet build UnifiedDeviceSimulator.sln --no-restore --configuration Release   # exit 0, 0 errors
```

The last build is **incremental** — most projects were up-to-date, so MSBuild reported only 3 warnings.
That is **not** a fresh warning inventory; the authoritative inventory for this task remains the two
`--no-incremental` file-logger runs above (`UNIQUE_WARNINGS=14`, `CS0618=13`, `CS8602=0`, `CA2022=0`,
1 packaging notice, `ERRORS=0`). No source file changed after the 423-pass test run, so the recorded test
result still describes the final tree.

### Final tree state

```
 M .github/upgrades/scenarios/dotnet-version-upgrade/scenario-instructions.md
 M .github/upgrades/scenarios/dotnet-version-upgrade/scenario.json
 M .github/upgrades/scenarios/dotnet-version-upgrade/tasks.md
 M .github/upgrades/scenarios/dotnet-version-upgrade/tasks/02-console-host/task.md
 M .github/upgrades/scenarios/dotnet-version-upgrade/tasks/04-opcuaserver-host/task.md
 M tests/UnifiedDeviceSimulator.Tests/Integration/RoundTripIntegrationTests.cs
 M tests/UnifiedDeviceSimulator.Tests/Integration/SimulatorApiCatalogTests.cs
 M tests/UnifiedDeviceSimulator.Tests/IntegrationTests.cs
?? .github/upgrades/scenarios/dotnet-version-upgrade/tasks/02-console-host/progress-details.md
?? .github/upgrades/scenarios/dotnet-version-upgrade/tasks/02-console-host/review.md
```

Source changes remain exactly the 3 test files. No lock file, project file, props file, Dockerfile or
workflow file is modified, and no temporary multi-targeting exists.

The advisory fixes above are record/cross-task-note edits plus evidence runs — no source, dependency or
build behaviour was changed — so per the review protocol they were verified by the targeted commands
listed rather than by a second review round. The reviewer's `CHANGES SUGGESTED` verdict is the
first-round verdict, left as returned; the findings were recorded as open by the reviewer and have not
been self-relabelled as resolved.
