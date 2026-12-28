using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Hosting;
using UnifiedDeviceSimulator.Hosting.Security;
using UnifiedDeviceSimulator.Tests.Persistence;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// 値の自動変化ルールの永続化 (#76) の統合テスト。
/// 構成に保存したルールはシミュレータが停止していても一覧・編集でき、
/// 起動時には <c>simulator.json</c> よりも後に適用されて最優先になる。
/// </summary>
public class ProfileDynamicsApiTests
{
    private static SimulatorProfile Profile(
        string id,
        string protocol = "mitsubishi",
        string? series = null,
        int? tcp = 0,
        int? udp = null) => new()
        {
            Id = id,
            Protocol = protocol,
            Series = series,
            Tcp = tcp,
            Udp = udp,
        };

    private static DynamicValueRule Rule(
        string id,
        string mode = DynamicValueModes.Increment,
        int address = 100,
        int step = 1) => new()
        {
            Id = id,
            Type = "D",
            Address = address,
            Mode = mode,
            IntervalMs = 1_000,
            Step = step,
            Min = 0,
            Max = 999,
        };

    // --- /api/profiles/{id}/dynamics -------------------------------------

    [Fact]
    public async Task ProfileDynamics_Get_OnStoppedProfile_ReturnsEmptyList()
    {
        // 停止中に見れないのが本 Issue の出発点。404 ではなく空配列で返す。
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var listed = await host.Client.GetFromJsonAsync<List<DynamicValueRule>>("/api/profiles/p1/dynamics");

        listed.Should().BeEmpty();
    }

    [Fact]
    public async Task ProfileDynamics_Put_ThenGet_RoundTripsWhileStopped()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var response = await host.Client.PutAsJsonAsync("/api/profiles/p1/dynamics", new[]
        {
            Rule("gui", DynamicValueModes.Random, step: 11),
            Rule("noise", DynamicValueModes.Sine, address: 101),
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var saved = (await host.Client.GetFromJsonAsync<List<DynamicValueRule>>("/api/profiles/p1/dynamics"))!;
        saved.Select(r => r.Id).Should().Equal("gui", "noise");
        saved.Single(r => r.Id == "gui").Mode.Should().Be("random");
        saved.Single(r => r.Id == "gui").Step.Should().Be(11);

        // 起動していないだけ。サーバーを再起動しても同じ一覧が読める。
        using var reopened = db.Reopen();
        reopened.Profiles.GetDynamics("p1")!.Select(r => r.Id).Should().Equal("gui", "noise");
    }

    [Fact]
    public async Task ProfileDynamics_Get_UnknownProfile_ReturnsNotFound()
    {
        await using var db = SqliteTestDatabase.Create();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var response = await host.Client.GetAsync("/api/profiles/ghost/dynamics");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ProfileDynamics_Put_InvalidRule_ReturnsBadRequest()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var response = await host.Client.PutAsJsonAsync("/api/profiles/p1/dynamics", new[]
        {
            new DynamicValueRule { Id = "broken", Type = "", Address = 100 },
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        db.Profiles.GetDynamics("p1").Should().BeEmpty();
    }

    [Fact]
    public async Task ProfileDynamics_Patch_TogglesEnabledWhileStopped()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        db.Profiles.ReplaceDynamics("p1", [Rule("gui")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var response = await host.Client.PatchAsJsonAsync(
            "/api/profiles/p1/dynamics/gui", new { enabled = false });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        db.Profiles.GetDynamics("p1")!.Single().Enabled.Should().BeFalse();
    }

    [Fact]
    public async Task ProfileDynamics_Patch_UnknownRuleOrProfile_ReturnsNotFound()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        db.Profiles.ReplaceDynamics("p1", [Rule("gui")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        (await host.Client.PatchAsJsonAsync("/api/profiles/p1/dynamics/ghost", new { enabled = false }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await host.Client.PatchAsJsonAsync("/api/profiles/ghost/dynamics/gui", new { enabled = false }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ProfileDynamics_Delete_RemovesOneRule()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        db.Profiles.ReplaceDynamics("p1", [Rule("one"), Rule("two")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var response = await host.Client.DeleteAsync("/api/profiles/p1/dynamics/one");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        db.Profiles.GetDynamics("p1")!.Select(r => r.Id).Should().Equal("two");
    }

    [Fact]
    public async Task ProfileDynamics_Delete_UnknownProfile_ReturnsNotFound()
    {
        await using var db = SqliteTestDatabase.Create();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        (await host.Client.DeleteAsync("/api/profiles/ghost/dynamics/one"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ProfileDynamics_Endpoints_AreAbsentWhenStoreNotProvided()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        (await host.Client.GetAsync("/api/profiles/p1/dynamics")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await host.Client.PutAsJsonAsync("/api/profiles/p1/dynamics", Array.Empty<DynamicValueRule>()))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ProfileDynamics_Put_RequiresConfigureRole()
    {
        // 構成に紐づく挙動設定なので、構成そのものと同じ Configure ポリシーで守る (#72)。
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(
            manager, profiles: db.Profiles, roles: [SimulatorRoles.Viewer]);

        (await host.Client.GetAsync("/api/profiles/p1/dynamics")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await host.Client.PutAsJsonAsync("/api/profiles/p1/dynamics", new[] { Rule("gui") }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // --- 起動中インスタンスからの書き戻し ---------------------------------

    [Fact]
    public async Task Dynamics_Put_OnRunningSimulator_WritesThroughToTheProfile()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var info = await manager.StartAsync(new SimulatorConfig
        {
            Protocol = "mitsubishi",
            Tcp = 0,
            ProfileId = "p1",
        });

        var response = await host.Client.PutAsJsonAsync($"/api/dynamics/{info.Id}", new[] { Rule("gui", step: 7) });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        db.Profiles.GetDynamics("p1")!.Single().Step.Should().Be(7);
    }

    [Fact]
    public async Task Dynamics_DeleteAll_OnRunningSimulator_ClearsTheProfileToo()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        db.Profiles.ReplaceDynamics("p1", [Rule("gui")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var info = await manager.StartAsync(new SimulatorConfig
        {
            Protocol = "mitsubishi",
            Tcp = 0,
            ProfileId = "p1",
        });

        var response = await host.Client.DeleteAsync($"/api/dynamics/{info.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        db.Profiles.GetDynamics("p1").Should().BeEmpty();
    }

    [Fact]
    public async Task Dynamics_Put_WithoutProfileLink_DoesNotTouchTheDatabase()
    {
        // 他端末や CLI が起動したインスタンスを、見知らぬ構成へ書き込んではいけない。
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var info = await manager.StartAsync(new SimulatorConfig { Protocol = "omron", Tcp = 0 });

        var response = await host.Client.PutAsJsonAsync($"/api/dynamics/{info.Id}", new[] { Rule("loose") });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        db.Profiles.GetDynamics("p1").Should().BeEmpty();
    }

    // --- 起動時注入と優先順位 ---------------------------------------------

    [Fact]
    public async Task StartAsync_AppliesPersistedProfileRules()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        db.Profiles.ReplaceDynamics("p1", [Rule("gui", step: 11)]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);

        var info = await manager.StartAsync(new SimulatorConfig
        {
            Protocol = "mitsubishi",
            Tcp = 0,
            ProfileId = "p1",
        });

        var listed = manager.ListDynamics(info.Id)!;
        listed.Should().ContainSingle();
        listed.Single().Id.Should().Be("gui");
        listed.Single().Step.Should().Be(11);
    }

    [Fact]
    public async Task StartAsync_PersistedRulesWinOverSimulatorJson()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1")]);
        db.Profiles.ReplaceDynamics("p1", [Rule("shared", DynamicValueModes.Sequence)]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);

        var info = await manager.StartAsync(new SimulatorConfig
        {
            Protocol = "mitsubishi",
            Tcp = 0,
            ProfileId = "p1",
            Dynamics =
            {
                new DynamicValueRule
                {
                    Id = "shared",
                    Type = "D",
                    Address = 20,
                    Mode = DynamicValueModes.Increment,
                    Step = 5,
                },
                Rule("json-only", address: 30),
            },
        });

        var listed = manager.ListDynamics(info.Id)!;
        listed.Should().HaveCount(2);
        listed.Single(d => d.Id == "shared").Mode.Should().Be("sequence", "GUI で編集した永続ルールが最優先");
        listed.Single(d => d.Id == "json-only").Address.Should().Be(30, "永続ルールに無い ID は simulator.json が残る");
    }

    [Fact]
    public async Task StartAsync_PriorityBoundary_GuiWinsOverJsonAndScenario()
    {
        // 同一 ID がシナリオ・simulator.json・GUI に揃って存在する境界。
        var scenarioPath = Path.Combine(Path.GetTempPath(), $"dynamics-priority-{Guid.NewGuid():N}.json");
        File.WriteAllText(scenarioPath, """
            {
              "name": "priority",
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
            await using var db = SqliteTestDatabase.Create();
            db.Profiles.Set([Profile("p1")]);
            db.Profiles.ReplaceDynamics("p1", [Rule("shared", DynamicValueModes.Sine)]);
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);

            var info = await manager.StartAsync(new SimulatorConfig
            {
                Protocol = "mitsubishi",
                Tcp = 0,
                ProfileId = "p1",
                Scenario = scenarioPath,
                Dynamics =
                {
                    new DynamicValueRule { Id = "shared", Type = "D", Address = 20, Mode = DynamicValueModes.Sequence },
                },
            });

            var listed = manager.ListDynamics(info.Id)!;
            listed.Should().HaveCount(2);
            listed.Single(d => d.Id == "from-scenario").Mode.Should().Be("random", "シナリオ固有のルールは残る");
            listed.Single(d => d.Id == "shared").Mode.Should().Be("sine", "GUI 永続ルール > simulator.json > シナリオ");
        }
        finally
        {
            File.Delete(scenarioPath);
        }
    }

    [Fact]
    public async Task StartAsync_MatchesTheProfileByProtocolAndPorts_WhenProfileIdIsOmitted()
    {
        // simulator.json 由来の起動は構成 ID を送ってこない。ポート等が一致する構成が
        // 1 件だけなら同じ行とみなして永続ルールを注入する。
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1", protocol: "mitsubishi", tcp: 0)]);
        db.Profiles.ReplaceDynamics("p1", [Rule("gui", step: 13)]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);

        var info = await manager.StartAsync(new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0 });

        manager.ListDynamics(info.Id)!.Single().Step.Should().Be(13);
    }

    [Fact]
    public async Task StartAsync_WhenSeveralProfilesMatch_DoesNotGuess()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("p1", tcp: 0), Profile("p2", tcp: 0)]);
        db.Profiles.ReplaceDynamics("p1", [Rule("gui", step: 13)]);
        db.Profiles.ReplaceDynamics("p2", [Rule("gui", step: 99)]);
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance, db.Profiles);

        var info = await manager.StartAsync(new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0 });

        manager.ListDynamics(info.Id).Should().BeEmpty("複数一致では推測しない");
    }
}
