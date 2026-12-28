using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Hosting;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// 値の自動変化（ダイナミクス）API の統合テスト (#50)。
/// <c>/api/dynamics</c> の一覧・置換・有効化・削除と、<c>simulator.json</c> の
/// <c>simulators[].dynamics</c> が起動時に適用されることを検証する。
/// </summary>
public class DynamicsApiEndpointTests
{
    private static DynamicValueRule Increment(string id, int address, int step = 1) => new()
    {
        Id = id,
        Type = "D",
        Address = address,
        Mode = DynamicValueModes.Increment,
        IntervalMs = 1000,
        Step = step,
        Min = 0,
        Max = 999,
    };

    #region /api/dynamics

    [Fact]
    public async Task Dynamics_Put_ReplacesRulesAndReturnsThem()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var response = await host.Client.PutAsJsonAsync($"/api/dynamics/{id}", new[]
        {
            Increment("counter", 100),
            new DynamicValueRule { Id = "noise", Type = "D", Address = 101, Mode = DynamicValueModes.Random, Min = 10, Max = 20 },
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var applied = await response.Content.ReadFromJsonAsync<List<DynamicValueDto>>();
        applied.Should().HaveCount(2);
        applied!.Select(d => d.Id).Should().ContainInOrder("counter", "noise");
        applied!.Single(d => d.Id == "noise").Mode.Should().Be("random");
        applied.Should().OnlyContain(d => d.SimulatorId == id);

        var listed = await host.Client.GetFromJsonAsync<List<DynamicValueDto>>($"/api/dynamics?simulatorId={id}");
        listed.Should().HaveCount(2);
    }

    [Fact]
    public async Task Dynamics_PutTwice_ReplacesNotAppends()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        await host.Client.PutAsJsonAsync($"/api/dynamics/{id}", new[] { Increment("a", 100), Increment("b", 101) });
        var response = await host.Client.PutAsJsonAsync($"/api/dynamics/{id}", new[] { Increment("c", 102) });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var applied = await response.Content.ReadFromJsonAsync<List<DynamicValueDto>>();
        applied.Should().ContainSingle().Which.Id.Should().Be("c");
    }

    [Fact]
    public async Task Dynamics_GetWithoutSimulatorId_AggregatesAllSimulators()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var first = await host.StartSimulatorAsync("mitsubishi");
        var second = await host.StartSimulatorAsync("omron");

        await host.Client.PutAsJsonAsync($"/api/dynamics/{first}", new[] { Increment("a", 100) });
        await host.Client.PutAsJsonAsync($"/api/dynamics/{second}", new[] { Increment("b", 200) });

        var all = await host.Client.GetFromJsonAsync<List<DynamicValueDto>>("/api/dynamics");

        all.Should().HaveCount(2);
        all!.Select(d => d.SimulatorId).Should().Contain(new[] { first, second });
    }

    [Fact]
    public async Task Dynamics_GetUnknownSimulator_ReturnsNotFound()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.GetAsync("/api/dynamics?simulatorId=missing-0");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Dynamics_Patch_TogglesEnabled()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();
        await host.Client.PutAsJsonAsync($"/api/dynamics/{id}", new[] { Increment("counter", 100) });

        var off = await host.Client.PatchAsJsonAsync(
            $"/api/dynamics/{id}/counter",
            new DynamicEnabledRequest { Enabled = false });

        off.StatusCode.Should().Be(HttpStatusCode.OK);
        (await off.Content.ReadFromJsonAsync<DynamicValueDto>())!.Enabled.Should().BeFalse();

        var missing = await host.Client.PatchAsJsonAsync(
            $"/api/dynamics/{id}/unknown",
            new DynamicEnabledRequest { Enabled = true });
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Dynamics_DeleteRule_RemovesSingleRule()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();
        await host.Client.PutAsJsonAsync($"/api/dynamics/{id}", new[] { Increment("a", 100), Increment("b", 101) });

        var removed = await host.Client.DeleteAsync($"/api/dynamics/{id}/a");
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var again = await host.Client.DeleteAsync($"/api/dynamics/{id}/a");
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var listed = await host.Client.GetFromJsonAsync<List<DynamicValueDto>>($"/api/dynamics?simulatorId={id}");
        listed.Should().ContainSingle().Which.Id.Should().Be("b");
    }

    [Fact]
    public async Task Dynamics_DeleteAll_ClearsRulesAndReportsCount()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();
        await host.Client.PutAsJsonAsync($"/api/dynamics/{id}", new[] { Increment("a", 100), Increment("b", 101) });

        var response = await host.Client.DeleteAsync($"/api/dynamics/{id}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ClearResult>();
        body!.Cleared.Should().Be(2);

        var listed = await host.Client.GetFromJsonAsync<List<DynamicValueDto>>($"/api/dynamics?simulatorId={id}");
        listed.Should().BeEmpty();
    }

    [Fact]
    public async Task Dynamics_PutWithUnknownMode_ReturnsBadRequest()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var response = await host.Client.PutAsJsonAsync($"/api/dynamics/{id}", new[]
        {
            new DynamicValueRule { Type = "D", Address = 1, Mode = "spiral" },
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    #endregion

    #region 起動設定との連携

    [Fact]
    public async Task StartAsync_WithConfiguredDynamics_RegistersThem()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);

        var info = await manager.StartAsync(new SimulatorConfig
        {
            Protocol = "mitsubishi",
            Tcp = 0,
            Dynamics = { Increment("setpoint", 100, 5) },
        });

        var listed = manager.ListDynamics(info.Id);
        listed.Should().ContainSingle()
            .Which.Should().Match<DynamicValueDto>(d => d.Id == "setpoint" && d.Step == 5 && d.Enabled);
    }

    [Fact]
    public async Task StartAsync_WithScenarioAndInlineDynamics_MergesBoth()
    {
        var scenarioPath = Path.Combine(Path.GetTempPath(), $"dynamics-merge-{Guid.NewGuid():N}.json");
        File.WriteAllText(scenarioPath, """
            {
              "name": "merge",
              "protocol": "Mitsubishi",
              "devices": [],
              "dynamics": [
                { "id": "from-scenario", "type": "D", "address": 10, "mode": "random", "min": 0, "max": 5 },
                { "id": "shared", "type": "D", "address": 20, "mode": "toggle", "min": 0, "max": 1 }
              ]
            }
            """);

        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            var info = await manager.StartAsync(new SimulatorConfig
            {
                Protocol = "mitsubishi",
                Tcp = 0,
                Scenario = scenarioPath,
                Dynamics =
                {
                    new DynamicValueRule { Id = "shared", Type = "D", Address = 20, Mode = DynamicValueModes.Sequence, Values = { 1, 2, 3 } },
                },
            });

            var listed = manager.ListDynamics(info.Id)!;
            listed.Should().HaveCount(2);
            listed.Single(d => d.Id == "from-scenario").Mode.Should().Be("random");
            listed.Single(d => d.Id == "shared").Mode.Should().Be("sequence", "simulator.json の指定が優先される");
        }
        finally
        {
            File.Delete(scenarioPath);
        }
    }

    [Fact]
    public void ExampleSimulatorConfig_IsLoadableWithDynamics()
    {
        var repoRoot = FindRepositoryRoot();
        var config = ConfigLoader.Load(Path.Combine(repoRoot, "examples", "simulator.json"));

        config.Simulators.Should().NotBeEmpty();
        config.Simulators.Should().Contain(s => s.Dynamics.Count > 0);
        config.Simulators
            .SelectMany(s => s.Dynamics)
            .Should().OnlyContain(d => DynamicValueModes.All.Contains(d.Mode));
    }

    #endregion

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "UnifiedDeviceSimulator.sln")))
        {
            dir = dir.Parent;
        }

        dir.Should().NotBeNull("テスト実行ディレクトリからリポジトリルートを特定できるはず");
        return dir!.FullName;
    }

    private sealed record ClearResult(
        [property: System.Text.Json.Serialization.JsonPropertyName("simulatorId")] string SimulatorId,
        [property: System.Text.Json.Serialization.JsonPropertyName("cleared")] int Cleared);
}
