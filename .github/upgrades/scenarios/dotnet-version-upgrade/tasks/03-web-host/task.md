# 03-web-host: Validate and fix the ASP.NET Core Web host

Scope is `src\UnifiedDeviceSimulator.Web` plus `Core` and `Hosting`; `Console` was proven in task 02. The Web host is the second release artifact and carries the REST API and the SPA.

The static assessment found no API incidents, so the realistic risk is **behavioral** rather than compile-time: ASP.NET Core changes between 8 and 10 around routing and minimal APIs, DI lifetimes, logging, and JSON defaults can alter responses without breaking the build. The existing integration tests are the primary evidence, and they run in-memory through `Microsoft.AspNetCore.TestHost` pinned to `10.0.16` to match the `net10.0` shared framework — keep that pin aligned with the runtime the solution actually resolves, and note that `Hosting` needs its `FrameworkReference` to `Microsoft.AspNetCore.App` or the test host will fail to start.

The SPA under `frontend\` is Node/Vite and out of scope for this scenario, but the Web build copies `frontend/dist` into `wwwroot`, so a local Web build may need that output present.

**Done when**: the Web host builds Release with no new warnings; the TestHost-based integration tests pass; `dotnet publish src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj --configuration Release -r win-x64 --self-contained true` succeeds; and the published host starts and serves the REST API end to end.

---

## Research findings (confirmed against the actual repo, before any edit)

Environment: SDK `10.0.405`, branch `feature/upgrade-dotnet-10` @ `532a482`, RID `win-x64`,
installed `Microsoft.AspNetCore.App` shared frameworks: **8.0.34 and 10.0.16**.

### Scope inventory — what the Web host actually is

`src\UnifiedDeviceSimulator.Web` is **5 code files / 613 LOC** (confirmed, matches the assessment):

| File | Role |
|---|---|
| `Program.cs` | Entry point. `WebApplication.CreateBuilder` + `ContentRootPath = AppContext.BaseDirectory`; logging (SimpleConsole + `RingBufferLoggerProvider`), DI, CORS, static files via explicit `PhysicalFileProvider`, `MapSimulatorApi`, `MapCliApi`, `MapHub<LiveHub>("/hubs/live")`, `MapFallback`, `app.Urls.Add(...)`, Ctrl+C shutdown, config preload |
| `WebHostOptions.cs` | CLI switch parser (`--port/--bind/--config/--settings/--log-level/--no-cli-bridge/--path-root/--allow-any-path/--open/--help`) |
| `LiveHub.cs` | `Hub` subclass, 3 method-name constants only |
| `LiveBroadcaster.cs` | `IHubContext<LiveHub>` wrapper (`log` / `stats` / `simulators`) |
| `LiveTicker.cs` | `BackgroundService`, 1 s stats + 2 s simulator-list broadcast |

`Hosting` (13 files) owns the actual REST surface: `SimulatorApiEndpoints.MapSimulatorApi`
(`/api` group), `CliApiEndpoints.MapCliApi` (`/api/cli`), `SimulatorApiHost` (standalone Kestrel
wrapper — **not used by the Web host**, which builds its own `WebApplication`), `InMemoryLogSink`,
`AppSettingsStore`, `Models.cs`, `SimulatorManager`, `ConfigLoader`, `DeviceCatalog`.

### Corrections / additions to the task description

1. **`Hosting` already has the `FrameworkReference`** to `Microsoft.AspNetCore.App`
   (`UnifiedDeviceSimulator.Hosting.csproj:11`), and the **test project has it too**
   (`UnifiedDeviceSimulator.Tests.csproj:39`). The task's caveat is satisfied on arrival — no
   change needed. Confirmed by the fact that the TestHost suite runs.
2. **The TestHost suite does not test the Web project.** `UnifiedDeviceSimulator.Tests.csproj`
   references Core, the 4 Protocols, Simulators, OpcUa, Console and **Hosting** — it does **not**
   reference `UnifiedDeviceSimulator.Web`. `RestApiTestHost` maps `MapSimulatorApi` / `MapCliApi`
   directly onto its own `WebApplication`. So the 61 REST tests prove the **Hosting endpoint
   contract** on .NET 10; they prove **nothing** about `Program.cs`, `LiveHub`, `LiveBroadcaster`,
   `LiveTicker` or `WebHostOptions`. Those are covered only by the live end-to-end run below —
   which is therefore load-bearing, not a formality.
3. **`Microsoft.AspNetCore.TestHost` pin is correct as-is.** `10.0.16` is declared
   (`Tests.csproj:17`); the assembly actually resolved into `bin\Release\net10.0` is
   `10.0.1626.57010`, and the installed shared framework is `Microsoft.AspNetCore.App 10.0.16`.
   Aligned → **no change**. (The `runtimeconfig.json` rolls forward from the `10.0.0` floor.)
4. **`frontend/dist` is ABSENT** and `src\UnifiedDeviceSimulator.Web\wwwroot` is ABSENT. The
   `ImportSpaDist` target is `Condition="Exists('$(SpaDistDir)\index.html')"` so it no-ops and the
   API-only build/publish passes. Consequence for the E2E run: the SPA fallback takes the
   *"SPA が配置されていません"* branch (HTTP **200**, `text/plain`), **not** the `index.html`
   branch. Node/Vite is out of scope for this scenario, so the SPA-delivery branch is a
   **user check**, not something this task can verify.
5. **The Web project IS in the solution** (`UnifiedDeviceSimulator.sln`, GUID
   `{C134A581-...}`), so solution build/test/CI already compile it. Unlike `OpcUaServer`, it needs
   no coverage closure.
6. **The Web project references `Console` (an Exe)** for the in-process CLI bridge
   (`Program.cs` → `CliClient.RunAsync`). Task 02 proved Console green, so that edge is covered.
7. **CI parity**: `.github/workflows/ci.yml:229` publishes the Web host exactly as this task's
   "Done when" does (`-c Release -r <rid> --self-contained true -o publish/app`), so the
   lock-file trap from task 02 applies verbatim here and the revert rule is mandatory.

### Baseline measured before any edit

```
dotnet build src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj -c Release --no-incremental
```
**Exit 0, 3 warnings, 0 errors** — 2 × `CS0618` in `src\...\OpcUa\OpcUaServerHost.cs` (43, 135) and
1 × the `NuGet.Build.Tasks.Pack.targets(204,6)` packaging-disabled notice on Web itself. All three
are in task 01's pre-existing set; **zero warnings originate in Web or Hosting source**.

### Patterns in play (what a fix would have to look like, if one were needed)

- Every outbound DTO in `Models.cs` / `CliApiEndpoints.cs` / `InMemoryLogSink.cs` carries explicit
  `[JsonPropertyName]` on every member, and `DeviceSnapshot.Bytes` is deliberately `int[]` rather
  than `byte[]` (avoids base64). So JSON naming-policy / byte-encoding default changes are already
  neutralized by the code's own style.
- SignalR JSON is explicitly configured to camelCase (`Program.cs` `AddSignalR().AddJsonProtocol`),
  so SignalR payload naming is likewise pinned by the code, not by framework defaults.
- No authentication, no authorization, no MVC/controllers, no Razor, no OpenAPI, no Data
  Protection, no forwarded headers, no exception-handler middleware — see the behavioral table.

## Assessment consultation (execution.md Section 0)

`query_dotnet_assessment` → `summary` for both projects in scope:

| Project | Files | Issues | Mandatory / Potential / Optional | Packages |
|---|---|---|---|---|
| `src\UnifiedDeviceSimulator.Web` | 5 | **0** | 0 / 0 / 0 | 6, all ✅ Compatible (all Transitive: Newtonsoft.Json 13.0.4, OPCFoundation.* 1.5.378.210) |
| `src\UnifiedDeviceSimulator.Hosting` | 13 | **0** | 0 / 0 / 0 | 9, all ✅ Compatible (incl. Explicit `Microsoft.SourceLink.GitHub` 10.0.111) |

**Package actions: none** → execution.md §3 *Package Replacement Research* trigger did **not** fire;
no `get_instructions(kind='skill', query='<package id>')` lookup was required.
**0 `Api.0003` behavioral notices** were emitted by the assessment for either project, so the
mandatory `## Behavioral API review` table is not assessment-driven — the table below is built from
the published ASP.NET Core 9/10 breaking-change lists instead, because the task description itself
names routing / minimal APIs / DI / logging / JSON as the realistic risk.

`grep "// STUB:"` over `src` and `tests` → **no matches** (re-confirmed this task). Stub discovery
and stub-resolution decomposition triggers did not fire.

## Behavioral API review

The static assessment found 0 incidents, so this is the whole of the risk. Each published
breaking-change entry for ASP.NET Core 9 and 10 was read and compared with the code above.
Docs: [Breaking changes in ASP.NET Core 9](https://learn.microsoft.com/en-us/aspnet/core/breaking-changes/9/overview)
and
[10](https://learn.microsoft.com/en-us/aspnet/core/breaking-changes/10/overview).

| Change (version) | Type | Local evidence | Disposition |
|---|---|---|---|
| Cookie login redirects disabled for known API endpoints (10) | Behavioral | No `UseAuthentication` / `UseAuthorization` / cookie auth anywhere in `src` (grep: 0 hits). The host is unauthenticated HTTP. | **Not applicable** |
| `WithOpenApi` deprecated (10) | Source incompatible | grep `WithOpenApi|AddOpenApi|IncludeOpenAPIAnalyzers` over `src` → 0 hits; no `Microsoft.AspNetCore.OpenApi` package. | **Not applicable** |
| Exception diagnostics suppressed when `TryHandleAsync` returns true (10) | Behavioral | No `UseExceptionHandler` / `IExceptionHandler` (grep 0 hits). Errors are returned as explicit `Results.*` in each handler. | **Not applicable** |
| `IActionContextAccessor` / `ActionContextAccessor` obsolete (10) | Source/behavioral | No MVC (`AddControllers`/`AddMvc` grep 0 hits). Minimal APIs only. | **Not applicable** |
| `IPNetwork` / `ForwardedHeadersOptions.KnownNetworks` obsolete (10) | Source incompatible | No `ForwardedHeaders` middleware, no `KnownNetworks`/`KnownProxies` (grep 0 hits). | **Not applicable** |
| `Microsoft.Extensions.ApiDescription.Client` deprecated (10) | Source incompatible | Not referenced in any csproj. | **Not applicable** |
| Razor runtime compilation obsolete (10) | Source incompatible | No Razor views/pages; SPA is static files. | **Not applicable** |
| `WebHostBuilder` / `IWebHost` / `WebHost` obsolete (10) | Source incompatible | grep `CreateDefaultBuilder` → 0 hits. Code uses `WebApplication.CreateBuilder`; `builder.WebHost.UseUrls(...)` / `.UseTestServer()` are `IWebHostBuilder` members, not the obsolete `WebHostBuilder` class. Confirmed: the Release build emits no such warning. | **Not applicable** |
| `DefaultKeyResolution.ShouldGenerateNewKey` altered meaning (9) | Behavioral | Data Protection is not exercised: no antiforgery, no auth cookies, no session (`UseSession` grep 0 hits). | **Not applicable** |
| Dev cert export no longer creates folder (9) | Behavioral | Plain `http://` binding only (`app.Urls.Add($"http://{bind}:{port}")`); no `UseHttps`, no dev cert. | **Not applicable** |
| Forwarded headers middleware ignores `X-Forwarded-*` from unknown proxies (9) | Behavioral | Middleware not registered. | **Not applicable** |
| **HostBuilder enables `ValidateOnBuild`/`ValidateScopes` in Development (9)** | Behavioral | **Applicable-shaped, low impact.** The Web host registers `AddSingleton(logSink)`, `AddSingleton(SettingsStore)`, `AddSingleton(sp => new SimulatorManager(...))`, `AddSingleton<LiveBroadcaster>()`, `AddHostedService<LiveTicker>()`, `AddSignalR()`, `AddCors()`. **No scoped service is registered at all**, and `LiveBroadcaster`'s `IHubContext<LiveHub>` is singleton, so there is no captive dependency to trip scope validation. Default env is Production. | **Applicable, low impact — verified by measurement**: the published host is started once with `ASPNETCORE_ENVIRONMENT=Development` and must serve the API, which exercises the stricter container. |
| Legacy Mono/Emscripten APIs not in global namespace (9) | Source incompatible | Not Mono/Emscripten. | **Not applicable** |
| Middleware types with multiple constructors (9) | Behavioral | No custom middleware type is defined in `src`. `RingBufferLoggerProvider` is an `ILoggerProvider`, not middleware. | **Not applicable** |

**Routing / minimal APIs**: the surface is `MapGroup("/api")` + literal templates with one route
constraint (`{address:int}`), optional query parameters with defaults (`int size = 1`,
`string protocol = "mitsubishi"`), and `MapFallback`. No `[FromRoute]`/`[FromQuery]` attributes, no
`IEndpointConventionBuilder` tricks, no route-value binding to complex types. Nothing in the 9/10
lists touches this. **Verified by the 61 TestHost endpoint tests + the live E2E run.**

**DI lifetimes**: no scoped services, no `IServiceProvider` resolution inside request delegates
beyond constructor injection. **Verified by the Development-environment start above.**

**Logging**: `ClearProviders` + `AddSimpleConsole` + `SetMinimumLevel` + a custom
`ILoggerProvider`/`ILogger`. The custom logger implements `BeginScope` returning `null` and
`IsEnabled` filtering on level — no scope-dependent behavior to regress. **Verified by the live
`/api/logs` round-trip: a real simulator start must appear in the ring buffer.**

**JSON defaults**: see "Patterns in play" — every DTO member is `[JsonPropertyName]`-pinned and
SignalR is camelCase-pinned, so a framework default change cannot alter the wire format.
**Verified by asserting exact property names in the live E2E responses.**

## Decomposition assessment

Loaded `execution.md` (Sections 0, 3, 5) and the Breakdown Hints files for the flavors in scope:
`breakdown-hints/common.md` (always) and `breakdown-hints/test.md` (test projects are in scope —
the TestHost suite is a Done-when criterion). `framework-migration.md` and
`framework-web-migration.md` were **not** loaded: this is an ASP.NET Core project already on
`net10.0`; there is no .NET Framework / System.Web / MVC / WebAPI project anywhere in the repo
(grep for `AddControllers|AddMvc|System.Web` → 0 hits).
`get_instructions(kind='scenario-extension', query='Execution')` → *"No scenario extensions apply
at the 'Execution' scope."*

Hint evaluation:

| Hint | Fires? | Why |
|---|---|---|
| `multi-project-dependency-ordering` (common, MUST if 3+ in chain) | **No** | Detection needs all three of: 2+ projects, inter-project refs, **and** a TFM change / multi-targeting / significant package updates. The first two hold (Web → Hosting → Core + Console, 9 refs), but this task changes **no TFM** (all already `net10.0`) and **no package** (43/43 compatible, 0 recommended). Third condition absent. |
| `large-package-replacement-batch` (common, SHOULD) | **No** | 0 incompatible packages, 0 replacements. |
| `test-project-lifecycle` (test, MUST) | **No** | Condition is code moving between projects or project references being modified. Neither happens; no test reference is touched. |
| `test-framework-upgrade` (test, SHOULD) | **No** | xUnit 2.9.3 / `xunit.runner.visualstudio` 2.5.3 / `Microsoft.NET.Test.Sdk` 17.8.0 already restore and run green on `net10.0`; no TFM change forces a runner bump. |

Core triggers checked: the scope is **a specific change to one application** (validate + fix the Web
host), not "migrate the web app" open-endedly — the endpoint surface is 5 files + a shared endpoint
class already proven by 61 tests. The scope is pinnable without exploratory work (it is pinned
above). No part needs an earlier part's output as a decision point. Partial failure would not create
a half-migrated state: the plan is validate-then-fix-only-if-broken, and a failure is reported, not
half-applied. No internal decision point ("pick a strategy, then apply it").

**Verdict: `atomic`** — no TaskBreaker escalation.

## Validation plan (mirrors CI + the task's "Done when")

1. Targeted Release build of `Web.csproj` (baseline, done above) → then again after any fix.
2. `dotnet restore UnifiedDeviceSimulator.sln --locked-mode` (CI `test` job leg 1).
3. `dotnet build UnifiedDeviceSimulator.sln --no-restore -c Release --no-incremental` with an MSBuild
   file logger for an authoritative warning inventory → must stay at **14 unique** (13 `CS0618` +
   1 packaging notice), 0 errors.
4. `dotnet test UnifiedDeviceSimulator.sln --no-build -c Release --collect:"XPlat Code Coverage" --settings CodeCoverage.runsettings --results-directory ./coverage` → 423/423.
5. Scoped REST/TestHost subset (`SimulatorApiEndpointTests|SimulatorApiCatalogTests|CliApiEndpointTests|LogsAndSettingsApiTests`) for a Web-relevant number.
6. `dotnet publish src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj -c Release -r win-x64 --self-contained true -o publish\web` — **verify the artifact exists**, not just the exit code.
7. **Live E2E against the published exe**: start the host, then exercise every endpoint family and
   assert response shapes/property names — catalog, stats, simulator create/list/delete, device
   read/write round-trip, logs (must contain the real simulator-start line), settings get/put/reset,
   `/api/cli/commands` + `POST /api/cli`, unknown `/api/*` → JSON 404, SPA fallback branch,
   SignalR `/hubs/live/negotiate`. Plus one start with `ASPNETCORE_ENVIRONMENT=Development` for the
   DI-validation row above.
8. **Revert `**/packages.lock.json`** after the RID publish and verify none is dirty
   (task 02's operating rule), then re-run `restore --locked-mode` → exit 0.
