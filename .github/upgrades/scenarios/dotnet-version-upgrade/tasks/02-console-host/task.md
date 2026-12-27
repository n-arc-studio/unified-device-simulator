# 02-console-host: Validate and fix the Console application and its library subtree

Scope is `src\UnifiedDeviceSimulator.Console` together with the libraries it pulls in — `Core`, `Hosting`, `Simulators`, `Protocols.Mitsubishi`, `Protocols.Omron`, and transitively `Protocols.Modbus`, `Protocols.Keyence` and `OpcUa`. Console is validated first because it is the primary shipped artifact and because the Web host project-references it: anything wrong here propagates into task 03.

The assessment reports 0 package issues, 0 API issues and 0 estimated LOC impact for this subtree, so the expected work is compiler-warning triage and runtime verification rather than API migration. Multi-targeting is contingency only: add a `net8.0` target to a shared library here solely if a fix cannot hold on `net10.0` while the not-yet-validated Web host still has to build, and record every such target for Phase 2 removal.

Test work for this subtree belongs in this task — `tests\UnifiedDeviceSimulator.Tests` references `Console` directly for the non-interactive `CliClient` integration tests, so a Console-side fix and its test update land together.

### Carried in from task 01-toolchain-baseline (upgrade-caused, assigned here)

Task 01 established the baseline by building the pre-retarget tree (`5e5b1b8~1`, `net8.0`) and the retargeted tree
(`net10.0`) on the same machine with the same SDK 10.0.405, so the TFM was the only variable. **Exactly three
warnings are upgrade-caused**, all `CA2022` (*avoid incorrect reads via `NetworkStream.ReadAsync`*), surfaced by the
`net10.0` default `AnalysisLevel` and absent from the `net8.0` control build:

| File | Line |
|---|---|
| `tests\UnifiedDeviceSimulator.Tests\IntegrationTests.cs` | 466 |
| `tests\UnifiedDeviceSimulator.Tests\Integration\RoundTripIntegrationTests.cs` | 349 |
| `tests\UnifiedDeviceSimulator.Tests\Integration\RoundTripIntegrationTests.cs` | 385 |

All three are the same pattern — `await serverStream.ReadAsync(buf);` on a `NetworkStream` from
`server.GetStream()` inside a fake-TCP-server helper, with the returned byte count discarded. They back the
`MitsubishiMCProtocol` timeout and error-response tests, which is why they land in this task rather than a standalone
one. Fix: capture the returned count and loop until the expected request length is consumed (or assert on it).
Behaviour-preserving and test-local.

Everything else task 01 found is **pre-existing** and not this task's scope: 13 × `CS0618` obsolete-API from
`OPCFoundation.NetStandard.Opc.Ua` 1.5.378.210, 1 × `CS8602` in `SimulatorApiCatalogTests.cs`, and the
`NuGet.Build.Tasks.Pack.targets(204,6)` "packaging disabled" notice on the Web project.

**Done when**: `dotnet build src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj --configuration Release` succeeds with no new warnings; the Console- and CLI-related tests pass; `dotnet publish` for `win-x64 --self-contained true` produces an app that starts and runs a simulation session; and any temporary multi-targeting added to a shared library is listed for task 05.
