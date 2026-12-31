using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Hosting;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// シミュレータ制御 API（起動・停止・デバイス読み書き・スナップショット・シナリオ適用）の統合テスト (#33)。
/// TestServer 上使用するため HTTP の実ポートはバインドしない。
/// </summary>
public class SimulatorApiEndpointTests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static string CreateTempDirectory()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"plc-api-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void DeleteTempDirectory(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (IOException)
        {
            // テスト終了後の残骸は無視する。
        }
    }

    #region /api/simulators

    [Fact]
    public async Task Simulators_Post_ReturnsCreatedWithAllConfiguredFields()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.PostAsJsonAsync(
            "/api/simulators",
            new SimulatorConfig { Protocol = "mitsubishi", Series = "QJ71E71_Binary_Station1", Tcp = 0 });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await response.Content.ReadFromJsonAsync<RunningSimulatorInfo>();
        created.Should().NotBeNull();
        created!.Id.Should().StartWith("mitsubishi-");
        response.Headers.Location!.ToString().Should().Be($"/api/simulators/{created.Id}");
        created.Protocol.Should().Be("mitsubishi");
        created.Series.Should().Be("QJ71E71_Binary_Station1");
        created.Tcp.Should().NotBeNull();
        created.Udp.Should().BeNull();
        created.Running.Should().BeTrue();
    }

    [Fact]
    public async Task Simulators_PostThenGet_ListsStartedSimulator()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var created = await host.Client.PostAsJsonAsync("/api/simulators", new SimulatorConfig { Protocol = "omron", Tcp = 0 });
        var id = (await created.Content.ReadFromJsonAsync<RunningSimulatorInfo>())!.Id;

        var list = await host.Client.GetFromJsonAsync<List<RunningSimulatorInfo>>("/api/simulators");

        list.Should().ContainSingle(s => s.Id == id)
            .Which.Protocol.Should().Be("omron");
    }

    [Fact]
    public async Task Simulators_Delete_StopsSimulatorAndSecondDeleteReturnsNotFound()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var first = await host.Client.DeleteAsync($"/api/simulators/{id}");
        first.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var list = await host.Client.GetFromJsonAsync<List<RunningSimulatorInfo>>("/api/simulators");
        list!.Should().BeEmpty();

        var second = await host.Client.DeleteAsync($"/api/simulators/{id}");
        second.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await ReadJsonAsync(second);
        body.GetProperty("error").GetString().Should().Contain(id);
    }

    [Fact]
    public async Task Simulators_Post_UnknownProtocol_ReturnsBadRequestWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.PostAsJsonAsync("/api/simulators", new SimulatorConfig { Protocol = "siemens", Tcp = 0 });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("siemens");
        manager.List().Should().BeEmpty();
    }

    [Fact]
    public async Task Simulators_Post_InvalidSeries_ReturnsBadRequestWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.PostAsJsonAsync(
            "/api/simulators",
            new SimulatorConfig { Protocol = "mitsubishi", Series = "NotARealSeries", Tcp = 0 });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("NotARealSeries");
    }

    [Fact]
    public async Task Simulators_Post_RelativeScenario_ResolvesAgainstAllowedRoot()
    {
        var dir = CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "examples"));
            File.WriteAllText(
                Path.Combine(dir, "examples", "s.json"),
                """{ "name": "rel", "protocol": "Mitsubishi", "devices": [ { "type": "D", "address": 21, "value": 777, "format": "short" } ] }""");

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);

            // GET /api/scenario-files が返す相対パスをそのまま送れること。
            var response = await host.Client.PostAsJsonAsync(
                "/api/simulators",
                new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0, Scenario = "examples/s.json" });

            response.StatusCode.Should().Be(HttpStatusCode.Created);
            var created = await response.Content.ReadFromJsonAsync<RunningSimulatorInfo>();
            var d21 = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{created!.Id}/D/21");
            d21!.Word.Should().Be(777);
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Simulators_Post_ScenarioOutsideAllowedRoot_ReturnsForbidden()
    {
        var dir = CreateTempDirectory();
        try
        {
            var outside = Path.Combine(Path.GetTempPath(), $"pls-escape-start-{Guid.NewGuid():N}.json");
            File.WriteAllText(outside, """{ "name": "x", "protocol": "Mitsubishi", "devices": [] }""");

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);

            try
            {
                var response = await host.Client.PostAsJsonAsync(
                    "/api/simulators",
                    new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0, Scenario = outside });

                response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
                var body = await ReadJsonAsync(response);
                body.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
                manager.List().Should().BeEmpty();
            }
            finally
            {
                File.Delete(outside);
            }
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Simulators_Post_MissingScenario_ReturnsBadRequestNotServerError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var missing = Path.Combine(Path.GetTempPath(), $"plc-no-such-start-{Guid.NewGuid():N}.json");

        var response = await host.Client.PostAsJsonAsync(
            "/api/simulators",
            new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0, Scenario = missing });

        // 存在しないシナリオは設定ミス。500 ではなく 400 で返す (#101)。
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
        manager.List().Should().BeEmpty();
    }

    [Fact]
    public async Task Simulators_Post_ScenarioWithIllegalPathChar_ReturnsBadRequest()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);

            // NUL 文字は Path.GetFullPath が ArgumentException を投げる唯一の現実的な入力。
            // 500 ではなく 400 で返すこと。
            var response = await host.Client.PostAsJsonAsync(
                "/api/simulators",
                new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0, Scenario = "a\0b.json" });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var body = await ReadJsonAsync(response);
            body.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
            manager.List().Should().BeEmpty();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    #endregion

    #region /api/devices

    [Fact]
    public async Task Devices_PutWord_ThenGet_ReturnsSameWord()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/0", new DeviceWriteRequest { Word = 4321 });
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var putSnapshot = await put.Content.ReadFromJsonAsync<DeviceSnapshot>();
        putSnapshot!.Word.Should().Be(4321);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/0");
        get!.Word.Should().Be(4321);
        get.Id.Should().Be(id);
        get.Type.Should().Be("D");
        get.Address.Should().Be(0);
    }

    [Fact]
    public async Task Devices_PutBitTrue_ThenGet_ReturnsBitTrue()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/M/5", new DeviceWriteRequest { Bit = true });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/M/5");
        get!.Bit.Should().BeTrue();
    }

    [Fact]
    public async Task Devices_PutBitFalse_ThenGet_DistinguishesFromUnset()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/M/6", new DeviceWriteRequest { Bit = false });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/M/6");
        get!.Bit.Should().BeFalse();
        get.Word.Should().Be(0);
    }

    [Fact]
    public async Task Devices_PutBytes_ThenGet_ReturnsSameBytes()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/30", new DeviceWriteRequest { Bytes = new[] { 10, 20 } });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/30");
        get!.Bytes.Should().Equal(10, 20);
        // ワード値は先頭 2 バイト（リトルエンディアン）から算出される。
        get.Word.Should().Be(10 + (20 * 256));
    }

    [Fact]
    public async Task Devices_SizeQuery_IsEchoedBackInSnapshot()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync(
            $"/api/devices/{id}/D/40?size=2",
            new DeviceWriteRequest { Bytes = new[] { 1, 2, 3, 4 } });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/40?size=2");
        get!.Size.Should().Be(2);
        get.Bytes.Should().HaveCount(4);
    }

    [Fact]
    public async Task Devices_Get_TwoWordRead_ReturnsBothConsecutiveWords()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/50", new DeviceWriteRequest { Word = 0x1234 });
        await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/51", new DeviceWriteRequest { Word = 0x5678 });

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/50?size=2");

        // size=2 は先頭語だけでなく 2 語ぶんのバイト列を返す (#74)。
        get!.Bytes.Should().Equal(0x34, 0x12, 0x78, 0x56);
    }

    [Fact]
    public async Task Devices_Get_TwoWordRead_PreservesFullFloatSpan()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        const float expected = 1234.5f;
        var bytes = BitConverter.GetBytes(expected);
        await host.Client.PutAsJsonAsync(
            $"/api/devices/{id}/D/100?size=2",
            new DeviceWriteRequest { Bytes = bytes.Select(b => (int)b).ToArray() });

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/100?size=2");

        // 従来は先頭 16bit しか返らず、D100/D101 にまたがる 32bit 値を復元できなかった (#74)。
        get!.Bytes.Should().HaveCount(4);
        BitConverter.ToSingle([.. get.Bytes.Select(b => (byte)b)], 0).Should().Be(expected);
        // 便宜フィールドの word は依然として先頭 2 バイトのみ。
        get.Word.Should().Be(BitConverter.ToUInt16(bytes, 0));
    }

    [Fact]
    public async Task Devices_Put_TwoWordWrite_WritesEachWordToItsOwnAddress()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync(
            $"/api/devices/{id}/D/70?size=2",
            new DeviceWriteRequest { Bytes = new[] { 0x11, 0x22, 0x33, 0x44 } });
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        var low = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/70");
        var high = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/71");

        low!.Word.Should().Be(0x2211);
        high!.Word.Should().Be(0x4433);
    }

    [Fact]
    public async Task Devices_Get_TwoWordRead_WhenUpperWordUnset_ReturnsEmptyBytes()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/60", new DeviceWriteRequest { Word = 7 });

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/60?size=2");

        // 32bit 値として成立しないので「未設定」扱い。半分だけの値を返さない (#74)。
        get!.Bytes.Should().BeEmpty();
        get.Word.Should().BeNull();
    }

    [Fact]
    public async Task Devices_Get_OversizedSizeQuery_IsClampedToMaxAccessWords()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/80?size=999999");

        // size はクエリ文字列。語単位アクセスすると巨大値がそのままループ回数になるため上限で抑える (#74)。
        get!.Size.Should().Be(SimulatorManager.MaxAccessWords);
    }

    [Fact]
    public async Task Devices_PutWithoutValue_ReturnsBadRequestWithJapaneseMessage()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var put = await host.Client.PutAsJsonAsync($"/api/devices/{id}/DM/0", new DeviceWriteRequest());

        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(put);
        body.GetProperty("error").GetString().Should().Be("word / bit / bytes のいずれかを指定してください。");
    }

    [Fact]
    public async Task Devices_Get_UnknownSimulator_ReturnsNotFoundWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.GetAsync("/api/devices/no-such-sim/D/0");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("no-such-sim");
    }

    [Fact]
    public async Task Devices_Put_UnknownSimulator_ReturnsNotFoundWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.PutAsJsonAsync(
            "/api/devices/no-such-sim/D/0",
            new DeviceWriteRequest { Word = 1 });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("no-such-sim");
    }

    [Fact]
    public async Task Devices_Get_UnsetDevice_ReturnsEmptyBytesAndNullWord()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var get = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/9999");

        get!.Bytes.Should().BeEmpty();
        get.Word.Should().BeNull();
        get.Bit.Should().BeNull();
    }

    [Fact]
    public async Task Devices_BulkRead_ReturnsOneSnapshotPerItemInRequestOrder()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/200", new DeviceWriteRequest { Word = 1234 });
        await host.Client.PutAsJsonAsync($"/api/devices/{id}/M/7", new DeviceWriteRequest { Bit = true });

        var response = await host.Client.PostAsJsonAsync(
            $"/api/devices/{id}/bulk-read",
            new DeviceBulkReadRequest
            {
                Items =
                [
                    new DeviceReadRequest { Type = "D", Address = 200 },
                    new DeviceReadRequest { Type = "M", Address = 7 },
                    new DeviceReadRequest { Type = "D", Address = 201 },
                ],
            });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var items = (await response.Content.ReadFromJsonAsync<DeviceBulkReadResponse>())!.Items;

        // 要求と同じ順序・同じ件数。未取得の行は 1 件読みと同じく空バイト列 (#131)。
        items.Should().HaveCount(3);
        items[0].Address.Should().Be(200);
        items[0].Word.Should().Be(1234);
        items[1].Type.Should().Be("M");
        items[1].Bit.Should().BeTrue();
        items[2].Bytes.Should().BeEmpty();
    }

    [Fact]
    public async Task Devices_BulkRead_WindowItem_ReadsConsecutiveWords()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        for (var i = 0; i < 3; i++)
        {
            await host.Client.PutAsJsonAsync($"/api/devices/{id}/D/{300 + i}", new DeviceWriteRequest { Word = 100 + i });
        }

        var response = await host.Client.PostAsJsonAsync(
            $"/api/devices/{id}/bulk-read",
            new DeviceBulkReadRequest { Items = [new DeviceReadRequest { Type = "D", Address = 300, Size = 3 }] });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var items = (await response.Content.ReadFromJsonAsync<DeviceBulkReadResponse>())!.Items;

        // size=N のウィンドウ読み。メモリマップビュー（#138）の type + start + count をそのまま表せる (#131)。
        items.Should().HaveCount(1);
        items[0].Size.Should().Be(3);
        items[0].Bytes.Should().Equal(0x64, 0x00, 0x65, 0x00, 0x66, 0x00);
    }

    [Fact]
    public async Task Devices_BulkRead_EmptyItems_ReturnsBadRequest()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var response = await host.Client.PostAsJsonAsync(
            $"/api/devices/{id}/bulk-read", new DeviceBulkReadRequest());

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("items");
    }

    [Fact]
    public async Task Devices_BulkRead_TooManyItems_ReturnsBadRequest()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var request = new DeviceBulkReadRequest();
        for (var i = 0; i <= SimulatorManager.MaxBulkReadItems; i++)
        {
            request.Items.Add(new DeviceReadRequest { Type = "D", Address = i });
        }

        var response = await host.Client.PostAsJsonAsync($"/api/devices/{id}/bulk-read", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("items");
    }

    [Fact]
    public async Task Devices_BulkRead_UnknownSimulator_ReturnsNotFoundWithError()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await host.Client.PostAsJsonAsync(
            "/api/devices/no-such-sim/bulk-read",
            new DeviceBulkReadRequest { Items = [new DeviceReadRequest { Type = "D", Address = 0 }] });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().Contain("no-such-sim");
    }

    [Fact]
    public async Task Devices_BulkRead_IsNotRecordedInAuditLog()
    {
        var audit = new InMemoryAuditLog();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, audit: audit);
        var id = await host.StartSimulatorAsync();

        var response = await host.Client.PostAsJsonAsync(
            $"/api/devices/{id}/bulk-read",
            new DeviceBulkReadRequest { Items = [new DeviceReadRequest { Type = "D", Address = 10 }] });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        // メソッドは POST でも中身は読み取り。監視ポーリングごとに走るので監査へ残さない (#131)。
        audit.Query().Should().NotContain(e => e.Action.Contains("bulk-read", StringComparison.Ordinal));
    }

    #endregion

    #region /api/simulators/{id}/snapshot

    [Fact]
    public async Task Snapshot_Post_WritesFileAndReturnsResolvedPath()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager);
            var id = await host.StartSimulatorAsync();
            manager.Write(id, "D", 100, BitConverter.GetBytes((ushort)1234));

            var requestPath = Path.Combine(dir, "snap-{timestamp}.json");
            var response = await host.Client.PostAsJsonAsync($"/api/simulators/{id}/snapshot", new SnapshotRequest { Path = requestPath });

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await ReadJsonAsync(response);
            var written = body.GetProperty("path").GetString();
            body.GetProperty("simulatorId").GetString().Should().Be(id);

            written.Should().NotBe(requestPath);
            written.Should().NotContain("{timestamp}");
            File.Exists(written).Should().BeTrue();

            using var snapshot = JsonDocument.Parse(File.ReadAllText(written!));
            snapshot.RootElement.GetProperty("devices").GetArrayLength().Should().BeGreaterThan(0);
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Snapshot_Post_UnknownSimulator_ReturnsNotFound()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager);

            var response = await host.Client.PostAsJsonAsync(
                "/api/simulators/no-such-sim/snapshot",
                new SnapshotRequest { Path = Path.Combine(dir, "snap.json") });

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var body = await ReadJsonAsync(response);
            body.GetProperty("error").GetString().Should().Contain("no-such-sim");
            Directory.GetFiles(dir).Should().BeEmpty();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Snapshot_Post_EmptyPath_ReturnsBadRequest()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var response = await host.Client.PostAsJsonAsync($"/api/simulators/{id}/snapshot", new SnapshotRequest { Path = string.Empty });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Snapshot_Post_PathOutsideAllowedRoot_ReturnsForbidden()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);
            var id = await host.StartSimulatorAsync();

            var outside = Path.Combine(Path.GetTempPath(), $"pls-escape-{Guid.NewGuid():N}.json");
            var response = await host.Client.PostAsJsonAsync(
                $"/api/simulators/{id}/snapshot",
                new SnapshotRequest { Path = outside });

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var body = await ReadJsonAsync(response);
            body.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
            File.Exists(outside).Should().BeFalse();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Snapshot_Post_PathWithTraversalOutsideRoot_ReturnsForbidden()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);
            var id = await host.StartSimulatorAsync();

            var response = await host.Client.PostAsJsonAsync(
                $"/api/simulators/{id}/snapshot",
                new SnapshotRequest { Path = Path.Combine("..", "..", "escaped.json") });

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            File.Exists(Path.Combine(Path.GetDirectoryName(dir)!, "escaped.json")).Should().BeFalse();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Snapshot_Post_RelativePathInsideAllowedRoot_WritesFile()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);
            var id = await host.StartSimulatorAsync();

            var response = await host.Client.PostAsJsonAsync(
                $"/api/simulators/{id}/snapshot",
                new SnapshotRequest { Path = Path.Combine("out", "snap.json") });

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await ReadJsonAsync(response);
            var written = body.GetProperty("path").GetString();
            written.Should().Be(Path.Combine(dir, "out", "snap.json"));
            File.Exists(written).Should().BeTrue();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    #endregion

    #region /api/scenarios

    [Fact]
    public async Task Scenarios_Post_AppliesValuesAndListsScenario()
    {
        var dir = CreateTempDirectory();
        try
        {
            var scenarioPath = Path.Combine(dir, "scenario.json");
            File.WriteAllText(scenarioPath, """
            {
              "name": "api-scenario",
              "protocol": "Mitsubishi",
              "devices": [
                { "type": "D", "address": 100, "value": 1234, "format": "short" },
                { "type": "M", "address": 10, "value": true }
              ]
            }
            """);

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager);
            var id = await host.StartSimulatorAsync();

            var response = await host.Client.PostAsJsonAsync(
                "/api/scenarios",
                new ScenarioApplyRequest { SimulatorId = id, Path = scenarioPath });

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await ReadJsonAsync(response);
            body.GetProperty("simulatorId").GetString().Should().Be(id);
            body.GetProperty("path").GetString().Should().Be(scenarioPath);

            // 適用結果がデバイス値へ反映されていること。
            var d100 = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/100");
            d100!.Word.Should().Be(1234);

            var applied = await host.Client.GetFromJsonAsync<List<ScenarioInfo>>("/api/scenarios");
            applied!.Should().ContainSingle(s => s.SimulatorId == id)
                .Which.Should().Match<ScenarioInfo>(s => s.Name == "api-scenario" && s.DeviceCount == 2);
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Scenarios_Post_UnknownSimulator_ReturnsNotFound()
    {
        var dir = CreateTempDirectory();
        try
        {
            var scenarioPath = Path.Combine(dir, "scenario.json");
            File.WriteAllText(scenarioPath, """{ "name": "x", "protocol": "Mitsubishi", "devices": [] }""");

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager);

            var response = await host.Client.PostAsJsonAsync(
                "/api/scenarios",
                new ScenarioApplyRequest { SimulatorId = "no-such-sim", Path = scenarioPath });

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var body = await ReadJsonAsync(response);
            body.GetProperty("error").GetString().Should().Contain("no-such-sim");
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Scenarios_Post_MissingFile_ReturnsBadRequest()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var missing = Path.Combine(Path.GetTempPath(), $"plc-no-such-scenario-{Guid.NewGuid():N}.json");

        var response = await host.Client.PostAsJsonAsync(
            "/api/scenarios",
            new ScenarioApplyRequest { SimulatorId = id, Path = missing });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await ReadJsonAsync(response);
        body.GetProperty("error").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Scenarios_Post_PathOutsideAllowedRoot_ReturnsForbidden()
    {
        var dir = CreateTempDirectory();
        try
        {
            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);
            var id = await host.StartSimulatorAsync();

            var outside = Path.Combine(Path.GetTempPath(), $"pls-escape-scenario-{Guid.NewGuid():N}.json");
            File.WriteAllText(outside, """{ "name": "x", "protocol": "Mitsubishi", "devices": [] }""");

            try
            {
                var response = await host.Client.PostAsJsonAsync(
                    "/api/scenarios",
                    new ScenarioApplyRequest { SimulatorId = id, Path = outside });

                response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
                var body = await ReadJsonAsync(response);
                body.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
                manager.ListScenarios().Should().BeEmpty();
            }
            finally
            {
                File.Delete(outside);
            }
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task Scenarios_Get_WithoutAppliedScenario_ReturnsEmptyList()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var applied = await host.Client.GetFromJsonAsync<List<ScenarioInfo>>("/api/scenarios");

        applied.Should().NotBeNull();
        applied!.Should().BeEmpty();
    }

    #endregion

    #region /api/scenario-files

    [Fact]
    public async Task ScenarioFiles_Get_ListsJsonFilesRecursivelyAsRelativePaths()
    {
        var dir = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir, "z-last.json"), "{}");
            File.WriteAllText(Path.Combine(dir, "a-first.json"), "{}");
            Directory.CreateDirectory(Path.Combine(dir, "examples"));
            File.WriteAllText(Path.Combine(dir, "examples", "scenario-timer.json"), "{}");
            File.WriteAllText(Path.Combine(dir, "readme.md"), "not a scenario");

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);

            var listed = await host.Client.GetFromJsonAsync<ScenarioFileInfo>("/api/scenario-files");

            listed.Should().NotBeNull();
            listed!.Listed.Should().BeTrue();
            listed.Truncated.Should().BeFalse();
            listed.Files.Should().Equal("a-first.json", "examples/scenario-timer.json", "z-last.json");
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task ScenarioFiles_Get_ListedPathRoundTripsIntoApply()
    {
        var dir = CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "examples"));
            File.WriteAllText(
                Path.Combine(dir, "examples", "s.json"),
                """{ "name": "listed", "protocol": "Mitsubishi", "devices": [ { "type": "D", "address": 7, "value": 42, "format": "short" } ] }""");

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);
            var id = await host.StartSimulatorAsync();

            var listed = await host.Client.GetFromJsonAsync<ScenarioFileInfo>("/api/scenario-files");
            var relative = listed!.Files.Should().ContainSingle().Subject;

            // GUI は一覧の値をそのまま保存する。POST に通っても同じファイルに解決されること。
            var response = await host.Client.PostAsJsonAsync(
                "/api/scenarios",
                new ScenarioApplyRequest { SimulatorId = id, Path = relative });

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var d7 = await host.Client.GetFromJsonAsync<DeviceSnapshot>($"/api/devices/{id}/D/7");
            d7!.Word.Should().Be(42);
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task ScenarioFiles_Get_SkipsKnownGeneratedDirectories()
    {
        var dir = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir, "keep.json"), "{}");
            foreach (var noise in new[] { "node_modules", "bin", "obj", ".git" })
            {
                Directory.CreateDirectory(Path.Combine(dir, noise));
                File.WriteAllText(Path.Combine(dir, noise, "drop.json"), "{}");
            }

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);

            var listed = await host.Client.GetFromJsonAsync<ScenarioFileInfo>("/api/scenario-files");

            listed!.Files.Should().Equal("keep.json");
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task ScenarioFiles_Get_WithoutPathRoot_ReportsNotListed()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var listed = await host.Client.GetFromJsonAsync<ScenarioFileInfo>("/api/scenario-files");

        listed.Should().NotBeNull();
        listed!.Listed.Should().BeFalse();
        listed.Files.Should().BeEmpty();
        listed.Truncated.Should().BeFalse();
    }

    [Fact]
    public async Task ScenarioFiles_Get_DoesNotDiscloseAbsoluteRootPath()
    {
        var dir = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir, "s.json"), "{}");
            Directory.CreateDirectory(Path.Combine(dir, "examples"));
            File.WriteAllText(Path.Combine(dir, "examples", "nested.json"), "{}");

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);

            // 匿名で読めるため、応答にサーバ側の絶対パスを含めない (#101)。
            var json = await host.Client.GetStringAsync("/api/scenario-files");

            json.Should().NotContain(dir);
            json.Should().NotContain("root");
            json.Should().Contain("\"listed\":true");
            json.Should().Contain("examples/nested.json");
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task ScenarioFiles_Get_StopsAtFileCountLimit()
    {
        var dir = CreateTempDirectory();
        try
        {
            // 上限（200）を超える分を作る。一覧は 200 件で打ち切られ、truncated が立つ。
            for (var i = 0; i < 205; i++)
            {
                File.WriteAllText(Path.Combine(dir, $"s{i:D3}.json"), "{}");
            }

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);

            var listed = await host.Client.GetFromJsonAsync<ScenarioFileInfo>("/api/scenario-files");

            listed!.Truncated.Should().BeTrue();
            listed.Files.Should().HaveCount(200);
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task ScenarioFiles_Get_WhenPathRootIsNotADirectory_ReturnsEmptyList()
    {
        var dir = CreateTempDirectory();
        try
        {
            var notADirectory = Path.Combine(dir, "afile.txt");
            File.WriteAllText(notADirectory, "x");

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: notADirectory);

            // 設定ミスで基準がディレクトリでない場合も 500 にはせず、空の一覧で応える (#101)。
            var listed = await host.Client.GetFromJsonAsync<ScenarioFileInfo>("/api/scenario-files");

            listed!.Files.Should().BeEmpty();
            listed.Truncated.Should().BeFalse();
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    [Fact]
    public async Task ScenarioFiles_Get_StopsAtDepthLimit()
    {
        var dir = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(dir, "keep.json"), "{}");

            // 深さ 4 まで（直下 = 0）は降りるが、それより深いは走査しない。
            var withinDepth = dir;
            for (var i = 0; i < 4; i++)
            {
                withinDepth = Path.Combine(withinDepth, $"d{i}");
            }

            Directory.CreateDirectory(withinDepth);
            File.WriteAllText(Path.Combine(withinDepth, "deep.json"), "{}");

            var beyondDepth = Path.Combine(withinDepth, "d4");
            Directory.CreateDirectory(beyondDepth);
            File.WriteAllText(Path.Combine(beyondDepth, "toodeep.json"), "{}");

            await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
            await using var host = await RestApiTestHost.CreateAsync(manager, pathRoot: dir);

            var listed = await host.Client.GetFromJsonAsync<ScenarioFileInfo>("/api/scenario-files");

            listed!.Files.Should().Equal("d0/d1/d2/d3/deep.json", "keep.json");
        }
        finally
        {
            DeleteTempDirectory(dir);
        }
    }

    #endregion
}
