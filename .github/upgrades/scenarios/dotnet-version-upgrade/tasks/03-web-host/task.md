# 03-web-host: Validate and fix the ASP.NET Core Web host

Scope is `src\UnifiedDeviceSimulator.Web` plus `Core` and `Hosting`; `Console` was proven in task 02. The Web host is the second release artifact and carries the REST API and the SPA.

The static assessment found no API incidents, so the realistic risk is **behavioral** rather than compile-time: ASP.NET Core changes between 8 and 10 around routing and minimal APIs, DI lifetimes, logging, and JSON defaults can alter responses without breaking the build. The existing integration tests are the primary evidence, and they run in-memory through `Microsoft.AspNetCore.TestHost` pinned to `10.0.16` to match the `net10.0` shared framework — keep that pin aligned with the runtime the solution actually resolves, and note that `Hosting` needs its `FrameworkReference` to `Microsoft.AspNetCore.App` or the test host will fail to start.

The SPA under `frontend\` is Node/Vite and out of scope for this scenario, but the Web build copies `frontend/dist` into `wwwroot`, so a local Web build may need that output present.

**Done when**: the Web host builds Release with no new warnings; the TestHost-based integration tests pass; `dotnet publish src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj --configuration Release -r win-x64 --self-contained true` succeeds; and the published host starts and serves the REST API end to end.
