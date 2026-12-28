using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Hosting;
using UnifiedDeviceSimulator.Hosting.Security;
using UnifiedDeviceSimulator.Tests.Persistence;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// 認可ポリシーの統合テスト (#72)。
/// 4 経路のうち REST / CLI ブリッジについて、ロールごとに 200 / 401 / 403 を <see cref="RestApiTestHost"/> で確認する。
/// 未認証は 401（認証チャレンジ）、認証済みだがロール不足は 403 を返すのが ASP.NET Core の既定であり、
/// SPA はこの違いで「ログインへ戻す」か「権限不足を表示する」かを分岐する。
/// </summary>
public class AuthorizationPolicyTests
{
    /// <summary>指定ロールのヘッダを付けた要求を送る。</summary>
    private static async Task<HttpResponseMessage> SendAsAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string? roles,
        HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, path);
        // roles に null を渡すとヘッダを付けず、既定ロール（このホストでは admin）になる。
        // 匿名を試すときは ""（空値）で TestAuthHandler が NoResult を返す。
        if (roles is not null)
        {
            request.Headers.Add(RestApiTestHost.RolesHeader, roles);
        }

        request.Content = content;
        return await client.SendAsync(request);
    }

    private static HttpContent Json(object body) => JsonContent.Create(body);

    #region View — admin / operator / viewer が成立、匿名は 401

    [Theory]
    [InlineData(SimulatorRoles.Admin)]
    [InlineData(SimulatorRoles.Operator)]
    [InlineData(SimulatorRoles.Viewer)]
    public async Task View_RoleEndpoints_AllowAllBuiltInRoles(string role)
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await SendAsAsync(host.Client, HttpMethod.Get, "/api/simulators", role);

        response.StatusCode.Should().Be(HttpStatusCode.OK, $"{role} は /api グループの閲覧を通すべき");
    }

    [Fact]
    public async Task View_Anonymous_Returns401()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        // 既定ロールを空にすると TestAuthHandler が常に NoResult（＝匿名）になる。
        // HttpClient は空値ヘッダを送らないため、ヘッダではなくホスト側で匿名化する。
        await using var host = await RestApiTestHost.CreateAsync(manager, roles: []);

        var response = await host.Client.GetAsync("/api/simulators");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "匿名は閲覧ポリシーで弾かれ、SPA がログインへ戻す");
    }

    #endregion

    #region Operate — admin / operator が成立、viewer は 403

    [Theory]
    [InlineData(SimulatorRoles.Admin)]
    [InlineData(SimulatorRoles.Operator)]
    public async Task Operate_Start_AllowsAdminAndOperator(string role)
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await SendAsAsync(
            host.Client, HttpMethod.Post, "/api/simulators", role,
            Json(new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0 }));

        response.StatusCode.Should().Be(HttpStatusCode.Created, $"{role} はシミュレータを起動できる");
    }

    [Fact]
    public async Task Operate_Start_DeniesViewer()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);

        var response = await SendAsAsync(
            host.Client, HttpMethod.Post, "/api/simulators", SimulatorRoles.Viewer,
            Json(new SimulatorConfig { Protocol = "mitsubishi", Tcp = 0 }));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "viewer は起動・書き込み不可");
        manager.List().Should().BeEmpty("403 の要求は実行前に拒否される");
    }

    [Fact]
    public async Task Operate_DeviceWrite_DeniesViewer()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager);
        var id = await host.StartSimulatorAsync();

        var response = await SendAsAsync(
            host.Client, HttpMethod.Put, $"/api/devices/{id}/D/100", SimulatorRoles.Viewer,
            Json(new DeviceWriteRequest { Word = 1 }));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "デバイス値の書き込みは操作ポリシー");
    }

    #endregion

    #region Purge — admin のみ（証跡を失わせる操作）

    [Theory]
    [InlineData(SimulatorRoles.Operator)]
    [InlineData(SimulatorRoles.Viewer)]
    public async Task Purge_Logs_DeniesNonAdmin(string role)
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var sink = new InMemoryLogSink(capacity: 10);
        await using var host = await RestApiTestHost.CreateAsync(manager, sink);
        sink.Add(LogLevel.Information, "test", "ログ", null);

        var response = await SendAsAsync(host.Client, HttpMethod.Delete, "/api/logs", role);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{role} はログ消去不可");
        sink.Count.Should().Be(1, "403 で消去は実行されない");
    }

    [Fact]
    public async Task Purge_Logs_AllowsAdmin()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var sink = new InMemoryLogSink(capacity: 10);
        await using var host = await RestApiTestHost.CreateAsync(manager, sink);
        sink.Add(LogLevel.Information, "test", "ログ", null);

        var response = await SendAsAsync(host.Client, HttpMethod.Delete, "/api/logs", SimulatorRoles.Admin);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        sink.Count.Should().Be(0);
    }

    #endregion

    #region Configure — admin のみ（設定・構成）

    [Fact]
    public async Task Configure_SettingsPut_DeniesOperatorAndViewer()
    {
        await using var db = SqliteTestDatabase.Create();
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, settings: db.Settings);

        foreach (var role in new[] { SimulatorRoles.Operator, SimulatorRoles.Viewer })
        {
            var response = await SendAsAsync(
                host.Client, HttpMethod.Put, "/api/settings", role,
                Json(new UiSettings { RefreshIntervalMs = 1234 }));

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{role} は設定変更不可");
        }
    }

    #endregion

    #region CLI — admin のみ（任意コマンド実行）

    [Theory]
    [InlineData(SimulatorRoles.Operator)]
    [InlineData(SimulatorRoles.Viewer)]
    public async Task Cli_DeniesNonAdmin(string role)
    {
        var executed = false;
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(
            manager,
            cliRunner: (command, args, stdout, stderr, cancellationToken) =>
            {
                executed = true;
                return Task.FromResult(0);
            });

        var response = await SendAsAsync(
            host.Client, HttpMethod.Post, "/api/cli", role,
            Json(new CliRunRequest { Command = "status" }));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"CLI ブリッジは {role} に開かない");
        executed.Should().BeFalse("403 の要求はランナーへ到達しない");
    }

    [Fact]
    public async Task Cli_AllowsAdmin()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(
            manager,
            cliRunner: (command, args, stdout, stderr, cancellationToken) => Task.FromResult(0));

        var response = await SendAsAsync(
            host.Client, HttpMethod.Post, "/api/cli", SimulatorRoles.Admin,
            Json(new CliRunRequest { Command = "status" }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    #endregion

    #region Audit — 閲覧ポリシー（admin / operator / viewer）、既定値で取得できる

    [Theory]
    [InlineData(SimulatorRoles.Admin)]
    [InlineData(SimulatorRoles.Operator)]
    [InlineData(SimulatorRoles.Viewer)]
    public async Task Audit_Query_AllowAllBuiltInRoles(string role)
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var audit = new InMemoryAuditLog();
        await audit.RecordAsync(new AuditEntry { Action = "POST /api/auth/login", UserName = "admin" });
        await using var host = await RestApiTestHost.CreateAsync(manager, audit: audit);

        var response = await SendAsAsync(host.Client, HttpMethod.Get, "/api/audit?take=10", role);

        response.StatusCode.Should().Be(HttpStatusCode.OK, $"{role} は監査ログを閲覧できる");
    }

    [Fact]
    public async Task Audit_Query_Anonymous_Returns401()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        await using var host = await RestApiTestHost.CreateAsync(manager, roles: [], audit: new InMemoryAuditLog());

        var response = await host.Client.GetAsync("/api/audit?take=10");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "監査ログは認証済みでないと閲覧不可");
    }

    [Fact]
    public async Task Audit_Query_WithoutParameters_Returns200WithDefaultTake()
    {
        await using var manager = new SimulatorManager(NullLoggerFactory.Instance);
        var audit = new InMemoryAuditLog();
        for (var i = 0; i < 250; i++)
        {
            await audit.RecordAsync(new AuditEntry { Action = $"PUT /api/devices/sim/{i}", UserName = "admin" });
        }

        await using var host = await RestApiTestHost.CreateAsync(manager, audit: audit);

        var response = await host.Client.GetAsync("/api/audit");

        response.StatusCode.Should().Be(HttpStatusCode.OK, "take を省略しても 400 ではなく既定件数で応答する");
        var entries = await response.Content.ReadFromJsonAsync<List<AuditEntry>>();
        entries.Should().HaveCount(200, "既定の取得件数は 200");
    }

    #endregion
}
