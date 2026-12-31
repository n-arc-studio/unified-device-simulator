using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Hosting;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// デバイスカタログ API（<c>/api/catalog/*</c>）と稼働統計 API（<c>/api/stats</c>）の統合テスト (#33)。
/// </summary>
public class SimulatorApiCatalogTests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    #region /api/catalog/protocols

    [Fact]
    public async Task Catalog_Protocols_ReturnsEveryModuleWithSimulatorAvailability()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var protocols = await host.Client.GetFromJsonAsync<List<ProtocolDto>>("/api/catalog/protocols");

        protocols.Should().NotBeNull();
        protocols!.Select(p => p.Id).Should().BeEquivalentTo("mitsubishi", "omron", "keyence", "modbus");

        // 実装済みプロトコルはすべてシミュレータを起動できること。
        protocols.Should().OnlyContain(p => p.SimulatorAvailable);
        protocols.Should().OnlyContain(p => p.Transports.Count > 0);
        protocols.Should().OnlyContain(p => !string.IsNullOrWhiteSpace(p.DisplayName));
    }

    [Fact]
    public async Task Catalog_Protocols_Mitsubishi_ExposesSeriesNames()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var protocols = await host.Client.GetFromJsonAsync<List<ProtocolDto>>("/api/catalog/protocols");

        var mitsubishi = protocols!.Single(p => p.Id == "mitsubishi");
        mitsubishi.DefaultPort.Should().Be(5000);
        mitsubishi.Series.Should().BeEquivalentTo(Enum.GetNames<MitsubishiPLCSeries>());
    }

    #endregion

    #region /api/catalog/series

    [Fact]
    public async Task Catalog_Series_Omron_ReturnsFinsSeriesWithMemoryAreas()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var series = await host.Client.GetFromJsonAsync<List<SeriesDto>>("/api/catalog/series?protocol=omron");

        series.Should().ContainSingle();
        series![0].Protocol.Should().Be("omron");
        series[0].Name.Should().Be("FINS");
        series[0].DefaultPort.Should().Be(9600);
        series[0].Devices.Should().NotBeEmpty();
        series[0].Devices.Should().Contain(d => d.Type == "DM" && d.IsWord);
    }

    [Theory]
    [InlineData("mc")]
    [InlineData("melsec")]
    [InlineData("MITSUBISHI")]
    public async Task Catalog_Series_ProtocolAlias_IsNormalized(string protocol)
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var series = await host.Client.GetFromJsonAsync<List<SeriesDto>>($"/api/catalog/series?protocol={protocol}");

        series.Should().NotBeEmpty();
        series!.Should().OnlyContain(s => s.Protocol == "mitsubishi");
    }

    [Fact]
    public async Task Catalog_Series_WithoutProtocol_DefaultsToMitsubishi()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var series = await host.Client.GetFromJsonAsync<List<SeriesDto>>("/api/catalog/series");

        series!.Count.Should().Be(Enum.GetValues<MitsubishiPLCSeries>().Length);
        series.Should().OnlyContain(s => s.Protocol == "mitsubishi");
    }

    [Fact]
    public async Task Catalog_Series_UnknownProtocol_ReturnsBadRequestWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.GetAsync("/api/catalog/series?protocol=siemens");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("siemens");
    }

    [Fact]
    public async Task Catalog_Series_OpcUa_IsRejectedBecausePublishingIsNotASimulator()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        // OPC UA はシミュレータではなく公開レイヤ (#47)。プロトコルカタログからは外れ、
        // 起動は /api/opcua の設定で行う。
        var response = await host.Client.GetAsync("/api/catalog/series?protocol=opcua");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("opcua");
    }

    #endregion

    #region /api/catalog/devices

    [Fact]
    public async Task Catalog_Devices_MitsubishiSeries_ReturnsWordAndBitDevices()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var devices = await host.Client.GetFromJsonAsync<List<DeviceInfoDto>>(
            "/api/catalog/devices?protocol=mitsubishi&series=QJ71E71_Binary_Station1");

        devices.Should().NotBeNull();
        devices!.Should().Contain(d => d.Type == "D" && d.IsWord);
        devices.Should().Contain(d => d.Type == "M" && !d.IsWord);
        devices.Should().OnlyContain(d => d.Type.Length > 0);
    }

    [Fact]
    public async Task Catalog_Devices_ExposeAddressRanges_ForMapNavigation()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        // Modbus は 5 桁表記が裏付けなので範囲を出す (#138)
        var modbus = await host.Client.GetFromJsonAsync<List<DeviceInfoDto>>(
            "/api/catalog/devices?protocol=modbus");
        modbus.Should().NotBeEmpty();
        modbus!.Should().OnlyContain(d => d.MinAddress == 0 && d.MaxAddress == 9999);

        // シリーズごとに上限が異なる社は範囲不明（null）だが、下限 0 とともにナビゲーションは可能 (#138)
        var mitsubishi = await host.Client.GetFromJsonAsync<List<DeviceInfoDto>>(
            "/api/catalog/devices?protocol=mitsubishi");
        mitsubishi.Should().NotBeEmpty();
        mitsubishi!.Should().OnlyContain(d => d.MinAddress == 0 && d.MaxAddress == null);
    }

    [Fact]
    public async Task Catalog_Devices_SeriesOmitted_ReturnsDeduplicatedUnion()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var devices = await host.Client.GetFromJsonAsync<List<DeviceInfoDto>>("/api/catalog/devices?protocol=mitsubishi");

        devices.Should().NotBeEmpty();
        devices!.Select(d => d.Type).Should().OnlyHaveUniqueItems();
        devices.Should().BeInAscendingOrder(d => d.Type, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Catalog_Devices_UnknownSeries_ReturnsBadRequestWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.GetAsync("/api/catalog/devices?protocol=mitsubishi&series=FX3U_OLD");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("FX3U_OLD");
    }

    #endregion

    #region /api/stats

    [Fact]
    public async Task Stats_NoSimulators_ReportsOffline()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var stats = await host.Client.GetFromJsonAsync<RuntimeStatsDto>("/api/stats");

        stats.Should().NotBeNull();
        stats!.SystemOnline.Should().BeFalse();
        stats.RunningCount.Should().Be(0);
        stats.TotalCount.Should().Be(0);
        stats.ReadOperations.Should().Be(0);
        stats.WriteOperations.Should().Be(0);
    }

    [Fact]
    public async Task Stats_CountersIncreaseAfterReadAndWrite()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var before = await host.Client.GetFromJsonAsync<RuntimeStatsDto>("/api/stats");
        before!.SystemOnline.Should().BeTrue();
        before.RunningCount.Should().Be(1);
        before.TotalCount.Should().Be(1);

        // PUT は内部で 1 回の書き込み + 1 回の読み戻しを行うため、両方のカウンタが増える。
        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/0", new DeviceWriteRequest { Word = 111 });
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        await host.Client.GetAsync($"/api/devices/{id}/D/0");

        var after = await host.Client.GetFromJsonAsync<RuntimeStatsDto>("/api/stats");
        after!.WriteOperations.Should().BeGreaterThan(before.WriteOperations);
        after.ReadOperations.Should().BeGreaterThan(before.ReadOperations);
        after.ThroughputPerSec.Should().BeGreaterThanOrEqualTo(0d);
        after.SampledAt.Should().BeOnOrAfter(before.SampledAt);
    }

    [Fact]
    public async Task Stats_AfterStop_CountsDropToZero()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        await host.Client.DeleteAsync($"/api/simulators/{id}");

        var stats = await host.Client.GetFromJsonAsync<RuntimeStatsDto>("/api/stats");
        stats!.SystemOnline.Should().BeFalse();
        stats.RunningCount.Should().Be(0);
        stats.TotalCount.Should().Be(0);
    }

    #endregion
}
