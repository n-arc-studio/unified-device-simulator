using System.Net.Http;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnifiedDeviceSimulator.Hosting;
using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// REST API 統合テスト用のインメモリホスト。
/// <see cref="SimulatorApiEndpoints.MapSimulatorApi"/> と <see cref="CliApiEndpoints.MapCliApi"/> を
/// <see cref="TestServer"/> 上にそのままマッピングし、実ポートをバインドせずに HTTP 疎通を行う (#33)。
/// </summary>
/// <remarks>
/// <c>/api</c> は閲覧ポリシーを要求する (#72) ため、認可ミドルウェアが無いと ASP.NET Core は
/// 「認可メタデータがあるのにミドルウェアが無い」で例外にする。そこで既定ロール（admin）の
/// テスト認証ハンドラを常に登録し、要求ヘッダでロールを差し替えられるようにした。
/// </remarks>
internal sealed class RestApiTestHost : IAsyncDisposable
{
    /// <summary>ロールを上書きして要求するためのヘッダ (#72)。空値で匿名扱い。</summary>
    public const string RolesHeader = "X-Test-Roles";

    /// <summary><see cref="CliApiEndpoints.MapCliApi"/> が受け取る実行関数の型 (#33)。</summary>
    public delegate Task<int> CliRunnerDelegate(
        string command,
        IReadOnlyList<string> args,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken);

    private readonly WebApplication _app;

    private RestApiTestHost(WebApplication app, SimulatorManager manager)
    {
        _app = app;
        Manager = manager;
        Client = ((TestServer)app.Services.GetRequiredService<IServer>()).CreateClient();
    }

    /// <summary>API が公開しているシミュレータマネージャ。</summary>
    public SimulatorManager Manager { get; }

    /// <summary>TestServer へ直接アクセスするクライアント。</summary>
    public HttpClient Client { get; }

    /// <summary>
    /// テストホストを構築・起動する。
    /// </summary>
    /// <param name="manager">公開するマネージャ</param>
    /// <param name="logSink">ログ API を有効にする場合のリングバッファ</param>
    /// <param name="settings">設定 API を有効にする場合の設定ストア (#70 でインターフェース化)</param>
    /// <param name="cliRunner">CLI プロキシの実行関数。指定すると <c>/api/cli</c> を追加</param>
    /// <param name="pathRoot">スナップショット / シナリオの許可ディレクトリ。null で無制限 (#33)</param>
    /// <param name="opcua">OPC UA 公開サービス。指定すると <c>/api/opcua</c> を追加 (#47)</param>
    /// <param name="profiles">構成 API を有効にする場合の構成ストア (#70)</param>
    /// <param name="roles">既定のテストユーザーに付与するロール (#72)。null なら admin。</param>
    /// <param name="audit">監査 API を有効にする場合の監査ログ (#72)</param>
    public static async Task<RestApiTestHost> CreateAsync(
        SimulatorManager manager,
        InMemoryLogSink? logSink = null,
        IAppSettingsStore? settings = null,
        CliRunnerDelegate? cliRunner = null,
        string? pathRoot = null,
        OpcUaPublishingService? opcua = null,
        IProfileStore? profiles = null,
        IReadOnlyList<string>? roles = null,
        IAuditLog? audit = null)
    {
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

        app.MapSimulatorApi(manager, logSink, settings, pathRoot, opcua, profiles, audit);

        if (audit is not null)
        {
            app.MapAuditApi(audit);
        }

        if (cliRunner is not null)
        {
            app.MapCliApi((command, args, stdout, stderr, cancellationToken) =>
                cliRunner(command, args, stdout, stderr, cancellationToken));
        }

        await app.StartAsync();
        return new RestApiTestHost(app, manager);
    }

    /// <summary>シミュレータを 1 つ起動して ID を返す（TCP/UDP は OS 払い出し）。</summary>
    public async Task<string> StartSimulatorAsync(string protocol = "mitsubishi", string? series = null)
    {
        var info = await Manager.StartAsync(new SimulatorConfig { Protocol = protocol, Series = series, Tcp = 0 });
        return info.Id;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}

/// <summary><see cref="TestAuthHandler"/> の既定ロール設定 (#72)。</summary>
internal sealed class TestAuthOptions : AuthenticationSchemeOptions
{
    /// <summary>ヘッダが無かった場合に付与するロール。</summary>
    public IReadOnlyList<string> DefaultRoles { get; set; } = [];
}

/// <summary>
/// ヘッダでロールを切り替えられるテスト用認証ハンドラ (#72)。
/// <c>X-Test-Roles</c> が無い場合は既定ロール、空値の場合は匿名として扱う。
/// </summary>
internal sealed class TestAuthHandler : AuthenticationHandler<TestAuthOptions>
{
    /// <summary>スキーム名。</summary>
    public const string SchemeName = "Test";

    /// <summary>
    /// 新しいインスタンスを初期化する。
    /// </summary>
    /// <param name="options">スキームオプション</param>
    /// <param name="loggerFactory">ログファクトリ</param>
    /// <param name="urlEncoder">URL エンコーダ</param>
    public TestAuthHandler(IOptionsMonitor<TestAuthOptions> options, ILoggerFactory loggerFactory, UrlEncoder urlEncoder)
        : base(options, loggerFactory, urlEncoder)
    {
    }

    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var roles = Request.Headers.TryGetValue(RestApiTestHost.RolesHeader, out var header)
            ? header.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [.. Options.DefaultRoles];

        if (roles.Length == 0)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "test-user"),
            new(ClaimTypes.Name, "test-user"),
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var identity = new ClaimsIdentity(claims, SchemeName);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
