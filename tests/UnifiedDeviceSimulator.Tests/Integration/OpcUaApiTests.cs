using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Hosting;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// <c>/api/opcua</c> の統合テスト (#47)。
/// OPC UA はシミュレータではなく公開レイヤであるため、有効化・ポート・公開対象を
/// REST から操作できること、および起動中のシミュレータが公開対象へ反映されることを検証する。
/// </summary>
public class OpcUaApiTests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    /// <summary>テスト中に 4840 へ衝突しないよう、ポートは常に OS 払い出し (0) を使う。</summary>
    private static OpcUaSettings EphemeralSettings(bool enabled = true) => new()
    {
        Enabled = enabled,
        Port = 0,
        Range = 10,
    };

    [Fact]
    public async Task OpcUa_Get_ReflectsDisabledSettingsWithoutStartingServer()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var service = new OpcUaPublishingService(manager, NullLoggerFactory.Instance, EphemeralSettings(enabled: false));
        await using var host = await RestApiTestHost.CreateAsync(manager, opcua: service);

        var response = await host.Client.GetAsync("/api/opcua");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await ReadJsonAsync(response);
        json.GetProperty("enabled").GetBoolean().Should().BeFalse();
        json.GetProperty("running").GetBoolean().Should().BeFalse();
        json.GetProperty("endpointUrl").GetString().Should().BeEmpty();
        json.GetProperty("published").EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task OpcUa_Put_Enable_StartsServerAndReportsEndpoint()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var service = new OpcUaPublishingService(manager, NullLoggerFactory.Instance, EphemeralSettings(enabled: false));
        await using var host = await RestApiTestHost.CreateAsync(manager, opcua: service);

        var response = await host.Client.PutAsJsonAsync("/api/opcua", new { enabled = true, port = 0, range = 20 });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await ReadJsonAsync(response);
        json.GetProperty("enabled").GetBoolean().Should().BeTrue();
        json.GetProperty("running").GetBoolean().Should().BeTrue();
        json.GetProperty("endpointUrl").GetString().Should().StartWith("opc.tcp://");
        json.GetProperty("port").GetInt32().Should().BeGreaterThan(0);
        json.GetProperty("range").GetInt32().Should().Be(20);
        json.GetProperty("error").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task OpcUa_Put_Disable_StopsServer()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var service = new OpcUaPublishingService(manager, NullLoggerFactory.Instance, EphemeralSettings());
        await using var host = await RestApiTestHost.CreateAsync(manager, opcua: service);

        (await host.Client.PutAsJsonAsync("/api/opcua", new { enabled = true, port = 0, range = 10 }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await host.Client.PutAsJsonAsync("/api/opcua", new { enabled = false, port = 0, range = 10 });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await ReadJsonAsync(response);
        json.GetProperty("enabled").GetBoolean().Should().BeFalse();
        json.GetProperty("running").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task OpcUa_Put_ZeroRange_IsRejected()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var service = new OpcUaPublishingService(manager, NullLoggerFactory.Instance, EphemeralSettings(enabled: false));
        await using var host = await RestApiTestHost.CreateAsync(manager, opcua: service);

        var response = await host.Client.PutAsJsonAsync("/api/opcua", new { enabled = true, port = 0, range = 0 });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 不正な設定は適用されないため、サーバは起動しない。
        (await ReadJsonAsync(await host.Client.GetAsync("/api/opcua")))
            .GetProperty("running").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task OpcUa_Put_PortOutOfRange_IsRejected()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var service = new OpcUaPublishingService(manager, NullLoggerFactory.Instance, EphemeralSettings(enabled: false));
        await using var host = await RestApiTestHost.CreateAsync(manager, opcua: service);

        var response = await host.Client.PutAsJsonAsync("/api/opcua", new { enabled = true, port = 70000, range = 10 });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task OpcUa_PublishedList_FollowsSimulatorStartAndStop()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var service = new OpcUaPublishingService(manager, NullLoggerFactory.Instance, EphemeralSettings());
        await using var host = await RestApiTestHost.CreateAsync(manager, opcua: service);
        await service.StartAsync();

        // 起動前に起動していたシミュレータも公開対象になる。
        var before = await host.StartSimulatorAsync("mitsubishi");
        var after = await host.StartSimulatorAsync("modbus");

        var published = await GetPublishedAsync(host.Client);
        published.Should().Contain(before).And.Contain(after);

        (await manager.StopAsync(after)).Should().BeTrue();
        published = await GetPublishedAsync(host.Client);
        published.Should().Contain(before).And.NotContain(after);
    }

    [Fact]
    public async Task Settings_Put_AppliesOpcUaSection()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var settingsPath = Path.Combine(Path.GetTempPath(), $"uds-opcua-api-{Guid.NewGuid():N}.json");
        var store = new AppSettingsStore(settingsPath);
        await using var service = new OpcUaPublishingService(manager, NullLoggerFactory.Instance, EphemeralSettings(enabled: false));
        await using var host = await RestApiTestHost.CreateAsync(manager, settings: store, opcua: service);

        try
        {
            var payload = new
            {
                autoRefresh = true,
                refreshIntervalMs = 2000,
                logBufferLimit = 1000,
                restoreOnStartup = false,
                restApiBaseUrl = "/api",
                hubUrl = "/hubs/live",
                logLevel = "Information",
                enabledProtocols = new[] { "mitsubishi" },
                opcua = new { enabled = true, port = 0, range = 33 },
            };

            (await host.Client.PutAsJsonAsync("/api/settings", payload)).StatusCode.Should().Be(HttpStatusCode.OK);

            var json = await ReadJsonAsync(await host.Client.GetAsync("/api/opcua"));
            json.GetProperty("enabled").GetBoolean().Should().BeTrue();
            json.GetProperty("running").GetBoolean().Should().BeTrue();
            json.GetProperty("range").GetInt32().Should().Be(33);

            // 永続化された設定にも残っていること。
            store.Get().OpcUa.Range.Should().Be(33);
        }
        finally
        {
            File.Delete(settingsPath);
        }
    }

    private static async Task<string[]> GetPublishedAsync(HttpClient client)
    {
        var json = await ReadJsonAsync(await client.GetAsync("/api/opcua"));
        return json.GetProperty("published").EnumerateArray().Select(e => e.GetString()!).ToArray();
    }
}
