# Integrity review — 02-console-host

## Round 1 — 2026-12-27

**Verdict: `CHANGES SUGGESTED`** — advisory findings only. No blocking integrity defect.

Integrity categories all clear: **nothing invented** (no package, version, TFM or API surface was
touched at all, so there was nothing to invent), **nothing substituted** (zero `// STUB:` markers in
`src`/`tests`; no new `.cs` file), **no drift** (the change set is exactly what `task.md` scoped, plus
one disclosed extra), **nothing silenced** (zero `#pragma warning` / `NoWarn` /
`TreatWarningsAsErrors` / `SuppressMessage` anywhere in `src`+`tests`; no `.editorconfig` diff; no test
skipped, deleted or weakened).

---

## Findings

### R2-01 — advisory — OPEN — the `NU1004` result is written as measured but has no preserved log

Location: `tasks\02-console-host\progress-details.md` → *"Issue found on the way"*, `NU1004` paragraph.

The record states `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` → **"Exit 1 — `error
NU1004` on all 9 projects"** and quotes the localized message. No `uds-02-*.log` in `%TEMP%` contains
`NU1004`; the only preserved restore log (`uds-02-restore.log`, 11:56:29) is the successful exit-0 run
(10 restored + 1 up-to-date = 11 projects).

This is **not** a fabrication finding: the companion `NU1005` claim *is* evidenced —
`uds-02-publish-clean.log` (12:01:57) carries 9 `NU1005` errors over exactly the 9 Console-closure
projects (Console, Core, Hosting, Simulators, Mitsubishi, Omron, Modbus, Keyence, OpcUa) — which shows
the lock-file × RID experiment really was run. But that log is never cited anywhere in the record, and
the `NU1004` line is the one load-bearing result in the section with no artifact behind it.

Required: cite `uds-02-publish-clean.log` for the `NU1005` result, and either preserve a log for the
failing `--locked-mode` run or re-tag that line as reasoned-from-mechanism (as the record already does
correctly for the `net8.0` reproduction).

### R2-02 — advisory — OPEN — the CS0618 deferral to task 04 is not recorded in task 04

Location: `tasks\02-console-host\progress-details.md` → triage table; `tasks\04-opcuaserver-host\task.md`.

11 × `CS0618` (`Integration\OpcUaRoundTripTests.cs` 70, 73, 90, 101, 118, 188, 222, 234, 272, 304, 321)
and 2 × `CS0618` (`src\UnifiedDeviceSimulator.OpcUa\OpcUaServerHost.cs` 43, 135) are deferred with
*"Flagged to the Orchestrator to fold into task 04"*. Grepping the task tree for `CS0618` /
`OpcUaRoundTripTests` matches only tasks 01, 02 and 03 — **`tasks\04-opcuaserver-host\task.md` and
`tasks\05-library-consolidation\task.md` contain no mention of them**, and `tasks.md` was only updated
to flip task 02 to 🔄. The deferral therefore exists only inside task 02's prose, which is exactly how a
deferral becomes a drop.

Required: add the 13 sites (and the `SelectEndpoint`→`SelectEndpointAsync`,
`Session.Create`→`ISessionFactory.CreateAsync`, sync `Read`/`Write`/`Browse`→`…Async`,
`SessionObsolete.Close`→`CloseAsync`, `NodeCacheObsolete.Find`→`FindAsync` mapping the record already
worked out) into task 04's `task.md` before task 04 starts.

### R2-03 — advisory — OPEN — the smoke-run transcript has no preserved log

Location: `progress-details.md` §8.

The simulator stdout block (`デバイス D100 に値 D2-04 を設定しました`, the three connection lines) and the
seven-row client-command table are quoted verbatim, but no smoke log exists among `uds-02-*` (the ten
preserved logs are build/restore/publish/test only).

Mitigated by independent reproduction: I re-ran the round-trip against the same artifact on port 15999
and got `status` → `"listening": true` (exit 0), `write D777=24681` → `"success": true` (exit 0),
`read D777` → `"value": 24681, "raw": "0x6960"` (exit 0), `read --format hex` → `D777 = 0x6960`
(exit 0), `bogus` → `不明なコマンド: bogus` (exit 1). The claim is substantiated; only its evidence
retention is weak. Required: tee the simulator stdout to a log in future smoke runs.

### R2-04 — advisory — OPEN — the new `throw` can mask the original test failure

Location: `IntegrationTests.cs` ~470, `RoundTripIntegrationTests.cs` ~352 and ~396.

At all three sites the helper runs inside `Task.Run` and is awaited from a `finally`
(`await serverTask;`). If the test body has already thrown, the `IOException` rethrown from the
`finally` replaces it, so a genuine assertion failure would surface as
`対向クライアントから要求が届かなかった`. Not a behaviour or correctness defect — the precondition really did
fail in that case and the test fails either way — but it is a diagnosability cost the fix introduces.
Optional: capture the server exception and rethrow it only when the test body succeeded.

### R2-05 — advisory — OPEN — one untested claim is not tagged as an inference

Location: `progress-details.md` → *"`--no-restore` is not a mitigation either: a RID-less
`obj/project.assets.json` cannot serve a self-contained `-r win-x64` publish."*

Correct NuGet behaviour, but unlike the adjacent `net8.0` line (correctly tagged *"Unverified
inference"*) this reads as established. Tag it, or drop it.

---

## Notes — authorized / no action required

- **`CS8602` fix in `SimulatorApiCatalogTests.cs` is legitimate, not scope creep.** It is in the one
  project this task modified, is behaviour-neutral (one local), is disclosed as a deviation, and
  empirically clears the warning (`CS8602` = 0 in both FLP logs). The touched-unit rule applies.
- **Deferring the 13 `CS0618` is substantively defensible.** Verified the sites really are obsolete
  OPC UA stack APIs (`CoreClientUtils.SelectEndpoint`, `Session.Create`, …) in
  `OpcUaRoundTripTests.cs` / `OpcUaServerHost.cs` — package-driven, outside the Console subtree, and
  task 01's `net8.0` control build attributes them as pre-existing. Task 02's "Done when" requires *no
  new* warnings, not zero warnings, and the scenario constraint says libraries are touched only when
  the validated application needs a fix. The problem is R2-02 (the deferral is not durable), not the
  deferral.
- **The `CA2022` pattern deviates from task 01's suggestion, legitimately.** Task 01 said "loop until
  the expected request length is consumed (**or assert on it**)"; the chosen shape asserts. `task.md`
  documents the reasoning (the helpers never parse the request body).
- **The format-leg omission is authorized** by the recorded user decision in
  `scenario-instructions.md` → Decisions (`ENDOFLINE` out of scope; do not add `.gitattributes` or
  change git config). Disclosed as informational, not silent.

---

## Independently re-derived (all confirmed)

**Change set.** Exactly 3 source files; `git diff --stat -- tests src` → `3 files changed, 32
insertions(+), 5 deletions(-)` (matches the record verbatim). Zero diff on `*.csproj`, `*.props`,
`*.lock.json`, `Dockerfile`, `.github/workflows/*`, `.editorconfig`. Untracked = only
`progress-details.md`.

**Lock files.** 12 on disk; `net10.0/win-x64` found nowhere (filesystem scan of non-`bin/obj/publish/
coverage` lock files, and `git grep "win-x64" -- "*packages.lock.json"` exit 1). The revert really is
clean. The RID publish really happened: `obj\Release\net10.0\win-x64` and
`bin\Release\net10.0\win-x64` both exist.

**Warning arithmetic — re-derived from both FLP logs.** `uds-02-sln-build-flp.log` and
`uds-02-sln-build-final.log` each: 28 raw `: warning ` lines = 14 unique × 2 passes; 26 `CS0618` lines
→ **13 unique** at exactly the 11 `OpcUaRoundTripTests.cs` + 2 `OpcUaServerHost.cs` locations; 2 lines →
**1** `NuGet.Build.Tasks.Pack.targets(204,6)` notice on `UnifiedDeviceSimulator.Web.csproj`;
`CA2022` = **0**, `CS8602` = **0**, `: error` = **0**. Task 01's `uds-01-build-post2.log` has 6
`CA2022` lines = 3 unique at exactly `RoundTripIntegrationTests.cs(349,19)`, `(385,19)`,
`IntegrationTests.cs(466,19)`. 18 − 3 − 1 = 14, and the surviving 14 are identical to task 01's
pre-existing set. **The arithmetic holds.**
`uds-02-tests-build.log` = 28 lines = 13 `CS0618` + 1 `CS8602` = 14 — i.e. captured after the `CA2022`
fixes and before the `CS8602` fix, internally consistent with the narrative order.
`uds-02-console-build-pre.log` = 4 lines = 2 unique, both `OpcUaServerHost.cs` `CS0618` ✓.

**Tests are honest.** `uds-01-test.log` and `uds-02-test.log` are byte-identical apart from the coverage
GUID and duration: 423 passed / 0 failed / 0 skipped in both. The source diff touches no assertion, no
`[Fact]`/`[Theory]`, no `[InlineData]`. Filtered-subset arithmetic checks out: `CliClientTests` 10 +
`ConsoleApplicationTests` 19 + `RoundTripIntegrationTests` 12 + 1 named `IntegrationTests` test = **42** ✓.

**Publish artifact is real.** `publish\app` = **357 files**; `coreclr.dll` 4,614,440 B (self-contained
confirmed); exe 162,816 B; dll 59,392 B; `runtimeconfig.json` 468 B; exe timestamp
`2026-12-27 12:02:40` — every figure matches the record. `runtimeconfig.json` content matches verbatim
(`"tfm": "net10.0"`, `includedFrameworks` `Microsoft.NETCore.App 10.0.16` +
`Microsoft.AspNetCore.App 10.0.16`). `uds-02-publish.log` and `uds-02-publish-final.log` both show a
9-project RID restore and `-> publish\app\`.

**`CA2022` fix is behaviour-preserving.** `MitsubishiMCProtocol.ConnectAsync`
(`MitsubishiMCProtocol.cs:53-62`) opens a plain `TcpClient` and calls `GetStream()` — **no probe, no
handshake write** — so the fake server's `AcceptTcpClientAsync` grabs the real data connection and the
client's `ReadAsync`/`ReadWithResultAsync` writes the request before it waits. For 0 to be returned the
peer must close with nothing buffered; TCP delivers buffered data ahead of FIN, and the client only
closes after its 500 ms timeout, by which time the server's read has long been pending on a populated
receive buffer. A hard RST would *throw*, and threw identically before the fix. **No interleaving in
which the first read legitimately returns 0.** `ReadAsync(buf` now appears at exactly 3 sites, all
fixed; the 4th match (`IntegrationTests.cs:905`) is inside `ReadBytesExactlyAsync` (declared at 894),
the pre-existing correct pattern — correctly excluded.

**Other claims confirmed.** `bogus` → `不明なコマンド: bogus` exit 1 (`Program.cs:59`/`61`), matching the
documented `0=success 1=failure 2=error`. `--snapshot-out` exists (`Program.cs:121`, `175`, `231`,
`236`) and `%TEMP%\uds-02-snapshot.json` is **absent** → the "not exercised" flag is accurate.
`installer/Product.wxs:47` consumes `!(bindpath.publish)\app\**` ✓. `.gitignore:14` = `publish/` ✓.
`Directory.Build.props` sets `RestorePackagesWithLockFile=true` and `GeneratePackageOnBuild=true` only
when `IsPackable != 'false'`; `Console.csproj` is `net10.0`, `IsPackable=false`, no `RuntimeIdentifier`,
no `TargetFrameworks` ✓. **CI claim verified:** `package` job (`ci.yml:188`) contains no
`restore --locked-mode` (only `test`:50, `lint`:89, `docs`:161 do), so "CI itself is unaffected" is
grounded, not asserted. **EOL:** the 3 edited files are `i/lf w/crlf`, identical to the repo's
pre-existing 170-file state — no new line-ending class introduced.

**Honest-flag audit.** Every item the record marks unverified really is unverified and nothing similar
is smuggled through as measured: graceful Ctrl+C shutdown (not exercised — process kill), `--snapshot-out`
(file absent), MSI build (not run), `net8.0` reproduction of the lock-file behaviour (reasoned only). The
`-1` exit-code retraction is a positive: an intermediate mis-measurement was disclosed and corrected
rather than quietly dropped. Only R2-01 and R2-05 fall short of that standard.

---

## Summary

| ID | Severity | Status | Location | One line |
|---|---|---|---|---|
| R2-01 | advisory | open | `progress-details.md` → lock-file section | `NU1004` exit-1 result quoted as measured with no preserved log; `NU1005` evidence (`uds-02-publish-clean.log`) exists but is uncited |
| R2-02 | advisory | open | `tasks\04-opcuaserver-host\task.md` | 13 deferred `CS0618` sites are recorded only in task 02's prose; task 04's plan does not carry them |
| R2-03 | advisory | open | `progress-details.md` §8 | Smoke-run transcript quoted with no log; claim independently reproduced, evidence retention weak |
| R2-04 | advisory | open | `IntegrationTests.cs:~470`, `RoundTripIntegrationTests.cs:~352,~396` | New `throw` awaited from `finally` can mask the original assertion failure |
| R2-05 | advisory | open | `progress-details.md` → lock-file section | Untested `--no-restore` claim not tagged as an inference |
