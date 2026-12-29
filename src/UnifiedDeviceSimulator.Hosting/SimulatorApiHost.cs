using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// <see cref="SimulatorManager"/> を REST API として公開するホスト (#29)。
/// ASP.NET Core Minimal API（Kestrel）を内包し、起動・停止を管理する。
/// </summary>
public sealed class SimulatorApiHost : IAsyncDisposable
{
    private WebApplication? _app;

    /// <summary>実際にリッスンしているベース URL（例: <c>http://127.0.0.1:8080</c>）。</summary>
    public string BaseUrl { get; private set; } = string.Empty;

    /// <summary>実際にリッスンしているポート。</summary>
    public int Port { get; private set; }

    /// <summary>
    /// API を起動する。
    /// </summary>
    /// <param name="manager">公開するシミュレータマネージャ</param>
    /// <param name="port">リッスンポート。0 の場合は空きポートを自動選択</param>
    /// <param name="logLevel">ログレベル（"None" で無音化）。既定は Web ホストと揃えて Information (#99)</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <param name="opcua">OPC UA 公開サービス。指定すると <c>/api/opcua</c> を公開する (#47)</param>
    public async Task StartAsync(
        SimulatorManager manager,
        int port = 8080,
        string logLevel = "Information",
        CancellationToken cancellationToken = default,
        OpcUaPublishingService? opcua = null)
    {
        ArgumentNullException.ThrowIfNull(manager);

        var builder = WebApplication.CreateBuilder(Array.Empty<string>());
        builder.Logging.ClearProviders();
        if (!string.Equals(logLevel, "None", StringComparison.OrdinalIgnoreCase))
        {
            builder.Logging.AddSimpleConsole().SetMinimumLevel(ParseLevel(logLevel));
        }

        // port が 0 の場合、Kestrel が空きポートを選んで StartAsync 後に app.Urls へ報告する。
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

        // /api は閲覧ポリシーを要求する (#72)。組み込みホストにはログイン画面が無いため、
        // ループバック接続だけを admin と認証する。待ち受けは 127.0.0.1 に固定している。
        builder.Services
            .AddAuthentication(LoopbackAdminAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, LoopbackAdminAuthHandler>(LoopbackAdminAuthHandler.SchemeName, _ => { });
        builder.Services.AddSimulatorAuthorization();

        var app = builder.Build();

        app.UseAuthentication();
        app.UseAuthorization();
        app.MapSimulatorApi(manager, opcua: opcua);

        await app.StartAsync(cancellationToken);

        var bound = app.Urls.FirstOrDefault() ?? $"http://127.0.0.1:{port}";
        BaseUrl = bound;
        Port = new Uri(bound).Port;
        _app = app;
    }

    /// <summary>API を停止する。</summary>
    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
            _app = null;
        }
    }

    private static LogLevel ParseLevel(string level) => level.Trim().ToLowerInvariant() switch
    {
        "trace" => LogLevel.Trace,
        "debug" => LogLevel.Debug,
        "information" or "info" => LogLevel.Information,
        "warning" or "warn" => LogLevel.Warning,
        "error" => LogLevel.Error,
        "critical" or "fatal" => LogLevel.Critical,
        "none" => LogLevel.None,
        _ => LogLevel.Information,
    };
}
