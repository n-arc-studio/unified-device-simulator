using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Hosting;
using UnifiedDeviceSimulator.Tests.Persistence;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// シミュレータ構成 API（<c>/api/profiles*</c>）の統合テスト (#70, #71)。
/// ブラウザの localStorage にあった構成をサーバー側へ移し、全クライアントが共有する。
/// </summary>
public class ProfilesApiTests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static object Payload(string id, string protocol = "mitsubishi", int? tcp = 5000) => new
    {
        id,
        protocol,
        series = "QJ71E71_Binary_Station1",
        tcp,
        udp = (int?)null,
    };

    [Fact]
    public async Task Profiles_Get_ReturnsEmptyListWhenNothingSaved()
    {
        await using var db = SqliteTestDatabase.Create();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var json = await ReadJsonAsync(await host.Client.GetAsync("/api/profiles"));

        json.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Profiles_Put_ReplacesListAndPreservesOrder()
    {
        await using var db = SqliteTestDatabase.Create();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var first = await host.Client.PutAsJsonAsync("/api/profiles", new[] { Payload("a"), Payload("b", "omron") });
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        Ids(await ReadJsonAsync(first)).Should().Equal("a", "b");

        var second = await host.Client.PutAsJsonAsync("/api/profiles", new[] { Payload("c", "modbus") });
        second.StatusCode.Should().Be(HttpStatusCode.OK);

        Ids(await ReadJsonAsync(await host.Client.GetAsync("/api/profiles"))).Should().Equal("c");
    }

    private static IEnumerable<string?> Ids(JsonElement array) =>
        array.EnumerateArray().Select(e => e.GetProperty("id").GetString());

    [Fact]
    public async Task Profiles_Put_DuplicateId_ReturnsBadRequest()
    {
        await using var db = SqliteTestDatabase.Create();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var response = await host.Client.PutAsJsonAsync("/api/profiles", new[] { Payload("dup"), Payload("dup") });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("error").GetString().Should().Contain("重複");
        db.Profiles.Get().Should().BeEmpty();
    }

    [Fact]
    public async Task Profiles_Put_PortOutOfRange_ReturnsBadRequest()
    {
        await using var db = SqliteTestDatabase.Create();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        var response = await host.Client.PutAsJsonAsync("/api/profiles", new[] { Payload("a", tcp: 70000) });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("error").GetString().Should().Contain("TCP ポート");
    }

    [Fact]
    public async Task Profiles_Put_WithTheSameIdsTwice_UpdatesInPlace()
    {
        // フロントは構成を 1 件編集するたびに一覧全体を PUT する。既存 ID を再送する経路が
        // 主キー制約で落ちないことをここで押さえる。
        await using var db = SqliteTestDatabase.Create();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        await host.Client.PutAsJsonAsync("/api/profiles", new[] { Payload("a"), Payload("b", "omron") });

        var second = await host.Client.PutAsJsonAsync("/api/profiles", new[] { Payload("a", tcp: 5001), Payload("b", "omron") });
        second.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await ReadJsonAsync(await host.Client.GetAsync("/api/profiles"));
        Ids(json).Should().Equal("a", "b");
        json.EnumerateArray().First(e => e.GetProperty("id").GetString() == "a")
            .GetProperty("tcp").GetInt32().Should().Be(5001);
    }

    [Fact]
    public async Task Profiles_Reset_RestoresTheDefaults()
    {
        await using var db = SqliteTestDatabase.Create();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, profiles: db.Profiles);

        await host.Client.PutAsJsonAsync("/api/profiles", new[] { Payload("a"), Payload("b") });

        var response = await host.Client.PostAsync("/api/profiles/reset", content: null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Ids(await ReadJsonAsync(response)).Should().Equal("p-mitsubishi", "p-omron");

        var json = await ReadJsonAsync(await host.Client.GetAsync("/api/profiles"));
        Ids(json).Should().Equal("p-mitsubishi", "p-omron");
    }

    [Fact]
    public async Task Profiles_Endpoints_AreAbsentWhenStoreNotProvided()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        (await host.Client.GetAsync("/api/profiles")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await host.Client.PostAsync("/api/profiles/reset", content: null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
