using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Hosting.Security;
using UnifiedDeviceSimulator.Tests.Persistence;
using UnifiedDeviceSimulator.Web;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// <c>GET /api/health</c> の匿名応答を縮小し、詳細を <c>GET /api/health/detail</c> へ分離したことを検証する (#87)。
/// </summary>
public sealed class HealthApiEndpointTests
{
    [Fact]
    public async Task Anonymous_Health_ExposesOnlyStatusAndPathRestriction()
    {
        using var host = await HealthTestHost.CreateAsync(Path.GetTempPath(), roles: []);

        var response = await host.Client.GetAsync("/api/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await ReadAsync(response);
        payload.RootElement.EnumerateObject().Select(p => p.Name)
            .Should().BeEquivalentTo(["status", "pathRestriction", "version"], "DB パスとマイグレーション履歴は匿名で見せない (#87)");
        payload.RootElement.GetProperty("status").GetString().Should().Be("healthy");
        // Web GUI 右上のバージョン表記はここから取る (#108)。
        payload.RootElement.GetProperty("version").GetString().Should().Be(HealthApiEndpoints.ProductVersion);
        payload.RootElement.GetRawText().Should().NotContain(host.Database.DatabasePath);
    }

    [Theory]
    [InlineData(null, HealthApiEndpoints.UnrestrictedPath)]
    [InlineData(@"C:\snapshots", HealthApiEndpoints.RestrictedPath)]
    public async Task Anonymous_Health_ReportsPathRestriction(string? pathRoot, string expected)
    {
        using var host = await HealthTestHost.CreateAsync(pathRoot, roles: []);

        var payload = await ReadAsync(await host.Client.GetAsync("/api/health"));

        payload.RootElement.GetProperty("pathRestriction").GetString().Should().Be(expected);
    }

    [Fact]
    public async Task HealthDetail_RequiresAuthentication()
    {
        using var host = await HealthTestHost.CreateAsync(Path.GetTempPath(), roles: []);

        var response = await host.Client.GetAsync("/api/health/detail");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "DB の絶対パスとマイグレーション履歴は閲覧権限の上へ移す (#87)");
    }

    [Fact]
    public async Task HealthDetail_ReturnsDatabaseDetails_ForViewer()
    {
        using var host = await HealthTestHost.CreateAsync(Path.GetTempPath());

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/health/detail");
        request.Headers.Add(RestApiTestHost.RolesHeader, SimulatorRoles.Viewer);
        var response = await host.Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await ReadAsync(response);
        payload.RootElement.GetProperty("pathRoot").GetString().Should().Be(Path.GetTempPath());
        payload.RootElement.GetProperty("database").GetProperty("path").GetString().Should().Be(host.Database.DatabasePath);
        payload.RootElement.GetProperty("database").GetProperty("appliedMigrations").GetArrayLength().Should().BeGreaterThan(0);
        payload.RootElement.GetProperty("database").GetProperty("connected").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Anonymous_Health_ReportsDegraded_WhenMigrationsPending()
    {
        using var host = await HealthTestHost.CreateAsync(Path.GetTempPath(), migrate: false, roles: []);

        var response = await host.Client.GetAsync("/api/health");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable, "Docker の healthcheck は status だけで十分判定できる (#87)");
        var payload = await ReadAsync(response);
        payload.RootElement.GetProperty("status").GetString().Should().Be("degraded");
        // 障害理由（例外メッセージ）は詳細エンドポイント側にだけ置く (#87)。
        payload.RootElement.EnumerateObject().Select(p => p.Name).Should().NotContain("error");
    }

    [Fact]
    public void ProductVersion_IsAssemblyInformationalVersion_WithoutSourceRevision()
    {
        // Directory.Build.props の <Version> が InformationalVersion に流れ、
        // Source Link の +<commit> は落としている (#108)。
        HealthApiEndpoints.ProductVersion.Should().NotBeNullOrWhiteSpace();
        HealthApiEndpoints.ProductVersion.Should().NotContain("+");
        HealthApiEndpoints.ProductVersion.Should().NotBe("unknown");
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(stream);
    }

    /// <summary><see cref="HealthApiEndpoints.MapHealthApi"/> を TestServer へ載せた最小ホスト (#87)。</summary>
    private sealed class HealthTestHost : IDisposable
    {
        private readonly WebApplication _app;

        private HealthTestHost(WebApplication app, SqliteTestDatabase database)
        {
            _app = app;
            Database = database;
            Client = ((TestServer)app.Services.GetRequiredService<IServer>()).CreateClient();
        }

        public HttpClient Client { get; }

        public SqliteTestDatabase Database { get; }

        /// <param name="pathRoot">スナップショット / シナリオの許可ディレクトリ。null で無制限。</param>
        /// <param name="migrate">マイグレーションを適用した状態で作るかどうか。</param>
        /// <param name="roles">既定のテストユーザーのロール。空配列で匿名 (#72)。</param>
        public static async Task<HealthTestHost> CreateAsync(
            string? pathRoot,
            bool migrate = true,
            IReadOnlyList<string>? roles = null)
        {
            var database = SqliteTestDatabase.Create(migrate);
            var applied = migrate ? await AppliedAsync(database) : [];
            var boot = new DatabaseHealth(migrate, applied, [], false, migrate ? null : "テスト用に未適用のまま起動");

            var builder = WebApplication.CreateBuilder(Array.Empty<string>());
            builder.Logging.ClearProviders();
            builder.WebHost.UseTestServer();
            builder.Services
                .AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<TestAuthOptions, TestAuthHandler>(
                    TestAuthHandler.SchemeName,
                    o => o.DefaultRoles = roles ?? [SimulatorRoles.Admin]);
            builder.Services.AddSimulatorAuthorization();

            var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapHealthApi(database.Factory, boot, database.DatabasePath, pathRoot);
            await app.StartAsync();

            return new HealthTestHost(app, database);
        }

        /// <summary>マイグレーション適用済み一覧。起動処理が /api/health/detail へ渡す値そのもの (#87)。</summary>
        private static async Task<IReadOnlyList<string>> AppliedAsync(SqliteTestDatabase database)
        {
            await using var db = database.Factory.CreateDbContext();
            return (await db.Database.GetAppliedMigrationsAsync()).ToList();
        }

        public void Dispose()
        {
            Client.Dispose();
            _app.StopAsync().GetAwaiter().GetResult();
            _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            Database.Dispose();
        }
    }
}
