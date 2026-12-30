using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Data;
using UnifiedDeviceSimulator.Hosting;
using UnifiedDeviceSimulator.Hosting.Security;
using UnifiedDeviceSimulator.Web;
using CliClient = UnifiedDeviceSimulator.Console.CliClient;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// Web ホストのエントリポイント。SPA（wwwroot）と REST API / SignalR を同一ポートで提供する (#33)。
/// </summary>
internal static class Program
{
    private const int DefaultPort = 5080;
    private const string DefaultBind = "localhost";

    /// <summary>Windows サービス登録名 (#94)。ServiceInstall の Name / DisplayName と一致させる。</summary>
    internal const string WindowsServiceName = "UnifiedDeviceSimulatorWeb";

    /// <summary>
    /// プログラムのメインエントリポイント。
    /// </summary>
    /// <param name="args">コマンドライン引数</param>
    /// <returns>終了コード</returns>
    public static async Task<int> Main(string[] args)
    {
        var options = WebHostOptions.Parse(args);
        if (options.ShowHelp)
        {
            PrintUsage();
            return 0;
        }

        // Windows サービスとしての起動判定 (#94)。サービスでは CWD が System32 になるため、
        // コンテンツルートは常に exe の配置ディレクトリへ寄せる。
        var isWindowsService = WindowsServiceHelpers.IsWindowsService();
        if (isWindowsService)
        {
            // サービスではブラウザ起動が無意味 (--open を無視)。
            options.OpenBrowser = false;

            // サービスではカレントディレクトリが C:\Windows\System32 のため、
            // --path-root 未指定時の既定を ProgramData 配下へ切り替える。
            if (!options.PathRootSpecified)
            {
                options.AllowedPathRoot = SimulatorDatabase.ProgramDataDirectory;
            }
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });

        if (isWindowsService)
        {
            builder.Services.AddWindowsService(o => o.ServiceName = WindowsServiceName);
        }

        // SPA はプロジェクト直下の wwwroot に配置されるため、実行場所から検索して明示的に配信する。
        var spaWebRoot = ResolveWebRoot();

        // --- ログ: コンソール + メモリ内リングバッファ（API / SignalR 配信用） ---
        var logLevel = ParseLogLevel(options.LogLevel);
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(o =>
        {
            o.SingleLine = true;
            o.TimestampFormat = "HH:mm:ss ";
        });
        builder.Logging.SetMinimumLevel(logLevel);
        // サービス実行時はコンソール出力が捨てられるため、ProgramData 配下の
        // ファイルログを併用する (#94)。障害追跡の唯一の永続手段になる。
        if (isWindowsService)
        {
            builder.Logging.AddProvider(new ServiceFileLoggerProvider(
                Path.Combine(SimulatorDatabase.ProgramDataDirectory, "logs"), logLevel));
        }
        // フレーム・SQL・リクエスト単位のログはログ画面のノイズになるため、既定では警告のみ残す (#99)。
        // EF Core の DbCommand は 1 操作ごとに Information を出すので、シミュレータの重要情報が埋まる。
        if (logLevel <= LogLevel.Information)
        {
            builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
            builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
        }

        var logSink = new InMemoryLogSink();
        builder.Logging.AddProvider(new RingBufferLoggerProvider(logSink, logLevel));

        // --- サービス ---
        builder.Services.AddSingleton(logSink);
        // 永続化を SQLite 1 ファイルへ集約 (#70)。設定・シミュレータ構成・ユーザー情報が同じ DB に載る。
        builder.Services.AddSimulatorData(options.DatabasePath);
        // 認証基盤 (#70 で格納、#72 で認可を適用)。
        // Cookie 認証を使う (#72)。SPA は同一オリジンで配信されるため JWT より管理が軽く、
        // SameSite=Lax により他サイトからの fetch にクッキーが添付されないので CSRF の主な防御になる。
        builder.Services
            .AddIdentityCore<ApplicationUser>(o =>
            {
                o.Password.RequiredLength = 8;
                o.Password.RequireNonAlphanumeric = false;
                o.User.AllowedUserNameCharacters =
                    "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-";
            })
            .AddRoles<IdentityRole>()
            .AddSignInManager()
            .AddEntityFrameworkStores<SimulatorDbContext>();

        builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        builder.Services.ConfigureApplicationCookie(o =>
        {
            // SPA が 401 を受け取ったら自前でログイン画面を出す。リダイレクトは JSON に置き換える。
            o.LoginPath = "/";
            o.AccessDeniedPath = "/";
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = true;
            o.Cookie.Name = "uds.auth";
            o.Cookie.HttpOnly = true;
            // Lax: 同一サイトの fetch とトップレベル遷移のみ添付。跨ぎの POST には添付されない = CSRF 防御。
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            o.Events.OnRedirectToLogin = context => WriteAuthJsonAsync(context.HttpContext, StatusCodes.Status401Unauthorized, "認証が必要です。");
            o.Events.OnRedirectToAccessDenied = context => WriteAuthJsonAsync(context.HttpContext, StatusCodes.Status403Forbidden, "この操作を行う権限がありません。");
        });

        // /api・/hubs が要求するポリシーを登録する (#72)。
        builder.Services.AddSimulatorAuthorization();
        builder.Services.AddSingleton(sp => new SimulatorManager(
            sp.GetRequiredService<ILoggerFactory>(),
            // 構成に保存した値の自動変化ルールを起動時に注入し、実行中の変更を書き戻す (#76)。
            sp.GetRequiredService<IProfileStore>()));
        // OPC UA はシミュレータではなく公開レイヤ。起動中のシミュレータを常時アドレス空間へ写す (#47)。
        // 設定は DB 由来 (#70)。マイグレーション直後に読むため、解決は初回取得時まで遅延させる。
        builder.Services.AddSingleton(sp => new OpcUaPublishingService(
            sp.GetRequiredService<SimulatorManager>(),
            sp.GetRequiredService<ILoggerFactory>(),
            options.ResolveOpcUaSettings(sp.GetRequiredService<IAppSettingsStore>().Get().OpcUa)));
        builder.Services.AddSignalR().AddJsonProtocol(o =>
        {
            o.PayloadSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        });
        builder.Services.AddSingleton<LiveBroadcaster>();
        builder.Services.AddHostedService<LiveTicker>();
        builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
            .WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));

        // OpenAPI 文書 (#64)。産業ネットワーク内の自己運用ツールなので本番でも公開し、
        // GUI の HTTP ランナーが同じオリジンのこの文書を読む。api.exposeOpenApi=false で停止できる。
        builder.Services.AddOpenApi();

        var app = builder.Build();

        if (options.LegacySettingsSpecified)
        {
            app.Logger.LogWarning(
                "--settings は廃止されました (#70)。指定値は旧設定の移行元としてのみ使用し、以降の保存は {Db} へ行います。",
                options.DatabasePath);
        }

        // --- データベース起動処理 (#70) ---
        // インストール構成で既定（ProgramData）を指していて、旧 %USERPROFILE% 配下の DB しかない場合は
        // 一度だけコピーしてから開く (#95)。
        UserProfileDatabaseMigration.TryMigrate(options.DatabasePath, app.Logger);

        // マイグレーション適用と旧 settings.json の取り込み。失敗しても GUI / REST API は継続する
        // （現行 JSON ストアの「起動を失敗させない」方針を踏襲し、状態は /api/health に露出する）。
        var dbHealth = await DatabaseBootstrapper.PrepareAsync(
            app.Services,
            options.ResolvedLegacySettingsPath,
            app.Logger,
            CancellationToken.None);

        if (options.MigrateOnly)
        {
            System.Console.WriteLine($"データベース: {options.DatabasePath}");
            System.Console.WriteLine($"  適用済みマイグレーション: {(dbHealth.Applied.Count > 0 ? string.Join(", ", dbHealth.Applied) : "なし")}");
            System.Console.WriteLine($"  未適用: {(dbHealth.Pending.Count > 0 ? string.Join(", ", dbHealth.Pending) : "なし")}");
            if (dbHealth.Error is not null)
            {
                System.Console.Error.WriteLine($"  エラー: {dbHealth.Error}");
            }

            return dbHealth.Ok ? 0 : 1;
        }

        // 管理者の作成 (#72)。既定パスワードを置かない方針のため、作成できない場合は起動を中止する。
        // インストール時に設定したシードがあればコンソール入力は発生しない (#95)。
        var adminError = await AdminUserBootstrapper.EnsureAdminAsync(
            app.Services, app.Logger, CancellationToken.None, options.BootstrapFilePath);
        if (adminError is not null)
        {
            app.Logger.LogError("{AdminError}", adminError);
            System.Console.Error.WriteLine(adminError);
            return 1;
        }

        var manager = app.Services.GetRequiredService<SimulatorManager>();
        var broadcaster = app.Services.GetRequiredService<LiveBroadcaster>();
        var opcua = app.Services.GetRequiredService<OpcUaPublishingService>();

        // ログシンク → SignalR 配信
        logSink.EntryWritten += entry => broadcaster.BroadcastLog(entry);

        app.UseCors();

        // 認証 → 認可の順 (#72)。SignalR の /hubs/live もこの認可を通る。
        app.UseAuthentication();
        app.UseAuthorization();

        // OpenAPI 文書: /openapi/v1.json (#64)。GUI の HTTP ランナーも同じオリジンから読む。
        if (options.ExposeOpenApi)
        {
            app.MapOpenApi();
        }

        // SPA 配信: wwwroot を明示的なプロバイダで提供する。
        // コンテンツルート（実行場所）と wwwroot の位置がズレても確実に配信するため。
        var spaProvider = spaWebRoot is null ? null : new PhysicalFileProvider(spaWebRoot);
        if (spaProvider is not null)
        {
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = spaProvider });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = spaProvider });
        }
        else
        {
            app.UseDefaultFiles();
            app.UseStaticFiles();
        }

        app.MapSimulatorApi(
            manager,
            logSink,
            app.Services.GetRequiredService<IAppSettingsStore>(),
            options.AllowedPathRoot,
            opcua,
            app.Services.GetRequiredService<IProfileStore>(),
            app.Services.GetRequiredService<IAuditLog>());

        // 認証・ユーザー管理・監査ログ (#72)。
        // /api/auth は未認証で到達する必要があるため MapSimulatorApi のグループとは別に登録し、
        // /api/users は admin 専用、/api/audit は閲覧ポリシーで守る。
        var audit = app.Services.GetRequiredService<IAuditLog>();
        app.MapAuthApi(audit);
        app.MapUserApi(audit);
        app.MapAuditApi(audit);

        // ヘルスチェック (#70)。匿名では status のみ、詳細は閲覧権限の上に置く (#87)。
        app.MapHealthApi(
            app.Services.GetRequiredService<IDbContextFactory<SimulatorDbContext>>(),
            dbHealth,
            options.DatabasePath,
            options.AllowedPathRoot);

        if (options.EnableCliBridge)
        {
            app.MapCliApi(
                (command, cliArgs, stdout, stderr, _) => CliClient.RunAsync(command, cliArgs, stdout, stderr),
                app.Services.GetRequiredService<IAuditLog>());
        }

        // SignalR も閲覧ポリシーを要求する (#72)。匿名購読でログと全デバイス値が流れる状態を塞ぐ。
        app.MapHub<LiveHub>("/hubs/live").RequireAuthorization(SimulatorPolicies.View);

        MapSpaFallback(app, spaWebRoot);

        app.Urls.Add($"http://{options.Bind}:{options.Port}");

        using var cts = new CancellationTokenSource();
        System.Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        try
        {
            await app.StartAsync(cts.Token);
        }
        catch (Exception ex)
        {
            System.Console.Error.WriteLine($"起動に失敗しました: {ex.Message}");
            return 1;
        }

        // OPC UA 公開。ポート競合で失敗しても GUI / REST API は継続する（理由 Status に残す）。
        await opcua.StartAsync(cts.Token);
        var opcuaStatus = opcua.Status;

        System.Console.WriteLine($"Unified Device Simulator Web Host");
        System.Console.WriteLine($"  UI     : http://{options.Bind}:{options.Port}/");
        System.Console.WriteLine($"  REST   : http://{options.Bind}:{options.Port}/api");
        if (options.ExposeOpenApi)
        {
            System.Console.WriteLine($"  OpenAPI: http://{options.Bind}:{options.Port}/openapi/v1.json");
        }

        System.Console.WriteLine($"  SignalR: ws://{options.Bind}:{options.Port}/hubs/live");
        System.Console.WriteLine($"  DB     : {options.DatabasePath}{(dbHealth.Ok ? string.Empty : "  (準備に失敗 - /api/health 参照)")}");
        System.Console.WriteLine($"  OPC UA : {DescribeOpcUa(opcuaStatus)}");
        System.Console.WriteLine($"  CLI API: {(options.EnableCliBridge ? "有効" : "無効 (--no-cli-bridge)")}");
        System.Console.WriteLine("Ctrl+C で停止します...");

        LogStartupSecurityWarnings(app.Logger, options, opcuaStatus);

        if (options.OpenBrowser)
        {
            // ワイルドカードバインドはブラウザ向けに localhost として開く
            var host = options.Bind is "0.0.0.0" or "*" or "::" or "[::]" ? "localhost" : options.Bind;
            OpenBrowser($"http://{host}:{options.Port}/");
        }

        // 設定ファイルによる先読み起動
        if (!string.IsNullOrWhiteSpace(options.ConfigPath))
        {
            try
            {
                var config = ConfigLoader.Load(options.ConfigPath!);
                await manager.StartFromConfigAsync(config, cts.Token);
            }
            catch (Exception ex)
            {
                System.Console.Error.WriteLine($"設定ファイルの読み込みに失敗しました: {ex.Message}");
                return 1;
            }
        }

        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        app.Lifetime.ApplicationStopping.Register(() => stopped.TrySetResult());
        cts.Token.Register(() => stopped.TrySetResult());

        try
        {
            await stopped.Task;
        }
        catch (Exception ex)
        {
            System.Console.Error.WriteLine($"予期しない終了です: {ex.Message}");
        }

        await app.StopAsync();
        await opcua.DisposeAsync();
        return 0;
    }

    /// <summary>
    /// OPC UA 公開状態を起動ログ向けの 1 行へ整形する (#47)。
    /// </summary>
    /// <param name="status">公開状態</param>
    /// <returns>表示文字列</returns>
    private static string DescribeOpcUa(OpcUaStatusDto status) => status switch
    {
        { Running: true } => $"{status.EndpointUrl}（公開 {status.Published.Count} 台）",
        { Enabled: false } => "無効（設定で有効化できます）",
        _ => $"起動に失敗しました: {status.Error}",
    };

    /// <summary>
    /// 誤った公開設定に気づけるよう、起動設定の注意を警告として残す (#87)。
    /// <see cref="ILogger"/> 経由なのでコンソールとメモリ内ログシンクの両方に乗り、
    /// GUI のログ画面と <c>GET /api/logs</c> からも確認できる。
    /// </summary>
    /// <param name="logger">ホストのロガー</param>
    /// <param name="options">起動オプション</param>
    /// <param name="opcuaStatus">OPC UA 公開の実状態</param>
    internal static void LogStartupSecurityWarnings(ILogger logger, WebHostOptions options, OpcUaStatusDto opcuaStatus)
    {
        if (!LoopbackBind.IsLoopback(options.Bind))
        {
            logger.LogWarning(
                "--bind {Bind} で起動しました。REST API と SignalR は認証で保護されますが、{OpcUa}" +
                "LAN 外へ公開する場合は docs/anonymous-access-audit.md の手順を確認してください。" +
                "CLI ブリッジ（POST /api/cli）は {Cli}、ファイルパス制限は {Path} です。",
                options.Bind,
                DescribeOpcUaExposure(opcuaStatus),
                options.EnableCliBridge ? "有効（ホスト上でコマンドが実行できます）" : "無効",
                options.AllowedPathRoot is null ? "--allow-any-path により撤廃されています" : $"{options.AllowedPathRoot} 配下に限定");
        }

        if (options.AllowedPathRoot is null)
        {
            logger.LogWarning(
                "--allow-any-path が指定されています。スナップショットとシナリオの読み書きがホストの任意パスへ及びます。" +
                "信頼できる環境だけで使い、それ以外では --path-root <dir> で基準ディレクトリを指定してください。");
        }
    }

    /// <summary>
    /// 対外バインド時の警告文に添えるため、OPC UA が実際に開いているかを一文にする (#87)。
    /// </summary>
    /// <param name="status">OPC UA 公開状態</param>
    /// <returns>接続可能性を表す一文（末尾に句点を含む）</returns>
    internal static string DescribeOpcUaExposure(OpcUaStatusDto status) => status switch
    {
        { Running: true } => $"OPC UA 公開（{status.EndpointUrl}）は認証なしで同じネットワークの誰でも接続できます。",
        { Enabled: false } => "OPC UA 公開は無効です。",
        _ => "OPC UA 公開は起動に失敗しているため開放されていません。",
    };

    /// <summary>
    /// SPA 用フォールバックをマッピングする。ビルド済み SPA が無い場合は案内を返す。
    /// </summary>
    /// <param name="app">アプリケーション</param>
    private static void MapSpaFallback(WebApplication app, string? spaWebRoot)
    {
        var index = spaWebRoot is null ? null : Path.Combine(spaWebRoot, "index.html");

        if (index is not null && File.Exists(index))
        {
            app.MapFallback(async context =>
            {
                if (IsApiOrHubPath(context.Request.Path))
                {
                    await WriteApiNotFoundAsync(context);
                    return;
                }

                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.SendFileAsync(index);
            });
            return;
        }

        app.MapFallback(async context =>
        {
            // API 配下の未定義パスを SPA にフォールバックすると、JSON の代わりに案内文を返してしまう。
            if (IsApiOrHubPath(context.Request.Path))
            {
                await WriteApiNotFoundAsync(context);
                return;
            }

            app.Logger.LogWarning("wwwroot/index.html が見つかりません。SPA をビルドしてください (npm run build)。");
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(
                "SPA が配置されていません。\n\n" +
                "  cd frontend\n" +
                "  npm install\n" +
                "  npm run build\n\n" +
                "ビルド成果物を src/UnifiedDeviceSimulator.Web/wwwroot に配置すると、ここで表示されます。\n" +
                "REST API は /api で稼働中です。\n");
        });
    }

    /// <summary>
    /// API / SignalR の配下パスかどうかを判定する。
    /// </summary>
    /// <param name="path">リクエストパス</param>
    /// <returns>該当する場合は true。</returns>
    private static bool IsApiOrHubPath(PathString path) =>
        path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 認証・認可の失敗を JSON で返す (#72)。SPA はリダイレクトではなくステータスコードで分岐する。
    /// </summary>
    /// <param name="context">リクエストコンテキスト</param>
    /// <param name="statusCode">返すステータスコード</param>
    /// <param name="message">エラーメッセージ</param>
    /// <returns>完了を表すタスク</returns>
    private static Task WriteAuthJsonAsync(HttpContext context, int statusCode, string message)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(new { error = message });
    }

    /// <summary>
    /// 未定義の API パスに対して JSON の 404 を返す。
    /// </summary>
    /// <param name="context">リクエストコンテキスト</param>
    /// <returns>完了を表すタスク</returns>
    private static Task WriteApiNotFoundAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return context.Response.WriteAsJsonAsync(new { error = $"未知の API パスです: {context.Request.Path}" });
    }

    /// <summary>
    /// SPA 用 wwwroot（index.html を含む）を、実行ディレクトリとプロジェクトディレクトリから検索する。
    /// </summary>
    /// <returns>見つかった wwwroot の絶対パス。存在しない場合は null。</returns>
    private static string? ResolveWebRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            for (var depth = 0; depth < 6 && dir is not null; depth++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "wwwroot");
                if (File.Exists(Path.Combine(candidate, "index.html")))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// ログレベル名を解析する。
    /// </summary>
    /// <param name="name">レベル名（大文字小文字無視）</param>
    /// <returns>対応する <see cref="LogLevel"/>。不明な場合は Information。</returns>
    private static LogLevel ParseLogLevel(string name) =>
        Enum.TryParse<LogLevel>(name, ignoreCase: true, out var level) ? level : LogLevel.Information;

    /// <summary>
    /// 使い方を表示する。
    /// </summary>
    /// <summary>
    /// 既定のブラウザで URL を開く。失敗してもホスト自体は停止させない。
    /// </summary>
    /// <param name="url">開く URL</param>
    private static void OpenBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Console.Error.WriteLine($"ブラウザを開けませんでした: {ex.Message}");
            System.Console.Error.WriteLine($"  手動で開いてください: {url}");
        }
    }

    private static void PrintUsage()
    {
        System.Console.WriteLine("""
            Unified Device Simulator Web Host

            USAGE:
              UnifiedDeviceSimulator.Web [options]

            OPTIONS:
              --port <n>          待ち受けポート (既定: 5080)
              --bind <addr>       待ち受けアドレス (既定: localhost。外部公開時は 0.0.0.0)
              --config <path>     起動時に読み込む JSON 設定
              --db <path>         SQLite データベースの保存先 (既定: ~/.unified-device-simulator/device-simulator.db。サービス構成では %ProgramData%\Unified Device Simulator)
              --migrate-only      マイグレーションを適用して終了する (Docker 初期化用)
              --bootstrap-file <path>
                                  初期管理者シードのブートストラップファイル (既定: %ProgramData%\Unified Device Simulator\bootstrap.txt) (#95)
              --settings <path>   [廃止] 旧 settings.json。初回起動時の移行元としてのみ使用 (#70)
              --log-level <lvl>   Trace|Debug|Information|Warning|Error|Critical|None
              --no-cli-bridge     /api/cli を無効化する
              --no-openapi        OpenAPI 文書 (/openapi/v1.json) の公開を停止する
              --path-root <dir>   スナップショット / シナリオで許可する基準ディレクトリ (既定: カレントディレクトリ)
              --allow-any-path    上記の制限を撤廃する (信頼できる環境のみ)
              --open              起動完了後に既定のブラウザで UI を開く
              --opcua-port <n>    OPC UA 公開のポートを上書き (既定: 設定ファイルの 4840。0 で自動)
              --opcua-bind <addr> OPC UA 公開の待ち受けアドレス (--bind に追従。既定: localhost)
              --opcua-allow-insecure  OPC UA で MessageSecurityMode.None も広告する (既定は Basic256Sha256 のみ)
              --no-opcua          OPC UA 公開を無効化する
              --opcua-pki-root <dir>  OPC UA 証明書の保存先を上書き (コンテナでの永続化用)
              --help, -h          このヘルプを表示

            """);
    }
}
