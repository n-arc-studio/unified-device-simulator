using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// シミュレータ制御用 REST API（ASP.NET Core Minimal API）のエンドポイントをマッピングする (#29)。
/// </summary>
public static class SimulatorApiEndpoints
{
    /// <summary>
    /// <paramref name="app"/> に <c>/api</c> 配下のシミュレータ制御エンドポイントを登録する。
    /// </summary>
    /// <param name="app">エンドポイントルートビルダー</param>
    /// <param name="manager">管理対象のシミュレータマネージャ</param>
    /// <param name="logSink">ログリングバッファ。指定すると <c>/api/logs</c> を追加 (#33)</param>
    /// <param name="settings">設定ストア。指定すると <c>/api/settings</c> を追加 (#33)</param>
    /// <param name="pathRoot">
    /// スナップショット / シナリオで許可する基準ディレクトリ (#33)。
    /// 指定すると、クライアントが渡したパスはこの配下に限定される（ディレクトリ外は 403）。
    /// null の場合は制限しないため、HTTP サーバーでは必ず指定すること。
    /// </param>
    /// <param name="opcua">OPC UA 公開サービス。指定すると <c>/api/opcua</c> を追加 (#47)</param>
    /// <param name="profiles">シミュレータ構成ストア。指定すると <c>/api/profiles</c> を追加 (#70)</param>
    /// <param name="audit">監査ログ。指定すると、変更系エンドポイントをまとめて記録する (#72)</param>
    /// <returns>入力されたビルダー（ Fluent ）</returns>
    public static IEndpointRouteBuilder MapSimulatorApi(
        this IEndpointRouteBuilder app,
        SimulatorManager manager,
        InMemoryLogSink? logSink = null,
        IAppSettingsStore? settings = null,
        string? pathRoot = null,
        OpcUaPublishingService? opcua = null,
        IProfileStore? profiles = null,
        IAuditLog? audit = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(manager);

        // タグはエンドポイントごとに付与する (#64)。グループ共通のタグを付けると二重に列挙される。
        var group = app.MapGroup("/api");

        // /api 配下はすべて閲覧権限を要求する (#72)。変更系エンドポイントにはこの上に
        // Operate / Configure / Purge が重ねて課される（複数ポリシーは AND 条件）。
        // 認可ミドルウェアを登録していないホスト（インメモリ統合テストなど）では強制されない。
        group.RequireAuthorization(SimulatorPolicies.View);

        if (audit is not null)
        {
            group.AddEndpointFilter(new AuditEndpointFilter(audit));
        }

        MapCatalog(group);
        MapRuntimeStats(group, manager);
        MapDynamics(group, manager);

        // GET /api/simulators — 起動中のシミュレータ一覧
        group.MapGet("/simulators", () => Results.Ok(manager.List())).WithTags("Simulators").WithSummary("起動中のシミュレータ一覧");

        // POST /api/simulators — シミュレータ起動
        group.MapPost("/simulators", async (SimulatorConfig config, CancellationToken cancellationToken) =>
        {
            // シナリオのパスもスナップショットと同じ境界を通す (#101)。ここを通さない場合、
            // 相対パスが許可ディレクトリではなくプロセスのカレントディレクトリ基準で解決され、
            // `--path-root` をずらすと GET /api/scenario-files の一覧から選んでも起動に失敗する。
            if (!string.IsNullOrWhiteSpace(config.Scenario))
            {
                try
                {
                    config.Scenario = ResolveAllowedPath(config.Scenario, pathRoot);
                }
                catch (UnauthorizedAccessException ex)
                {
                    return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status403Forbidden);
                }
                catch (ArgumentException ex)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            }

            try
            {
                var info = await manager.StartAsync(config, cancellationToken);
                return Results.Created($"/api/simulators/{info.Id}", info);
            }
            catch (SimulatorEndpointInUseException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (InvalidDataException ex)
            {
                // シナリオファイルが無い / 壊れているケース。設定ミスなので 500 ではなく 400 (#101)。
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Operate).WithTags("Simulators").WithSummary("シミュレータ起動");

        // DELETE /api/simulators/{id} — 停止
        group.MapDelete("/simulators/{id}", async (string id) =>
        {
            var stopped = await manager.StopAsync(id);
            return stopped
                ? Results.NoContent()
                : Results.NotFound(new { error = $"シミュレータが見つかりません: {id}" });
        }).RequireAuthorization(SimulatorPolicies.Operate).WithTags("Simulators").WithSummary("停止");

        // GET /api/devices/{id}/{type}/{address} — 値読み取り
        group.MapGet("/devices/{id}/{type}/{address:int}", (string id, string type, int address, int size = 1) =>
        {
            var snapshot = manager.Read(id, type, address, size);
            return snapshot is null
                ? Results.NotFound(new { error = $"シミュレータが見つかりません: {id}" })
                : Results.Ok(snapshot);
        }).WithTags("Devices").WithSummary("値読み取り");

        // PUT /api/devices/{id}/{type}/{address} — 値設定
        group.MapPut("/devices/{id}/{type}/{address:int}", (string id, string type, int address, DeviceWriteRequest body, HttpContext http, int size = 1) =>
        {
            var bytes = body.ToBytes();
            if (bytes is null)
            {
                return Results.BadRequest(new { error = "word / bit / bytes のいずれかを指定してください。" });
            }

            // 監査ログには「どの値を書いたか」まで残す (#72)。ルート値だけでは再現できないためここで補う。
            http.Items[AuditEndpointFilter.DetailItemKey] = DescribeWrite(body, size);

            if (!manager.Write(id, type, address, bytes, size))
            {
                return Results.NotFound(new { error = $"シミュレータが見つかりません: {id}" });
            }

            return Results.Ok(manager.Read(id, type, address, size));
        }).RequireAuthorization(SimulatorPolicies.Operate).WithTags("Devices").WithSummary("値設定");

        // POST /api/devices/{id}/bulk-read — 複数アドレスのバルク読み (#131)
        // 監視ポーリング（数十〜数百アドレス）を 1 往復にするためのもので、メモリマップビューの
        // ウィンドウ読み（#138: type + start + count）とも同じ項目形で共用する。
        // 意味的には読み取りなので、閲覧権限のまま監査ログには残さない。
        group.MapPost("/devices/{id}/bulk-read", (string id, DeviceBulkReadRequest body, HttpContext http) =>
        {
            http.Items[AuditEndpointFilter.SkipAuditItemKey] = true;

            if (body.Items is null || body.Items.Count == 0)
            {
                return Results.BadRequest(new { error = "items を 1 件以上指定してください。" });
            }

            if (body.Items.Count > SimulatorManager.MaxBulkReadItems)
            {
                return Results.BadRequest(new
                {
                    error = $"items は {SimulatorManager.MaxBulkReadItems} 件まで指定できます（現在 {body.Items.Count} 件）。",
                });
            }

            var snapshots = manager.BulkRead(id, body.Items);
            return snapshots is null
                ? Results.NotFound(new { error = $"シミュレータが見つかりません: {id}" })
                : Results.Ok(new DeviceBulkReadResponse(snapshots));
        }).WithTags("Devices").WithSummary("バルク読み（監視ポーリング / ウィンドウ読み）");

        // GET /api/scenarios — 適用中シナリオ一覧
        group.MapGet("/scenarios", () => Results.Ok(manager.ListScenarios())).WithTags("Scenarios").WithSummary("適用中シナリオ一覧");

        // POST /api/scenarios — シナリオ読込・適用
        group.MapPost("/scenarios", (ScenarioApplyRequest body) =>
        {
            string path;
            try
            {
                path = ResolveAllowedPath(body.Path, pathRoot);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status403Forbidden);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }

            try
            {
                manager.ApplyScenarioTo(body.SimulatorId, path);
                return Results.Ok(new { simulatorId = body.SimulatorId, path });
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Operate).WithTags("Scenarios").WithSummary("シナリオ読込・適用");

        // GET /api/scenario-files — ディスク上にあるシナリオ ファイルの一覧 (#101)
        // 「適用中シナリオ」を出す GET /api/scenarios とは別物。GUI のセレクト欄が、
        // 存在するパスしか選べないようにするための下支えである。
        group.MapGet("/scenario-files", () => Results.Ok(ListScenarioFiles(pathRoot)))
            .WithTags("Scenarios")
            .WithSummary("読み込めるシナリオ ファイルの一覧（許可ディレクトリ配下）");

        // POST /api/simulators/{id}/snapshot — 全デバイス値をファイルへ保存 (#33)
        group.MapPost("/simulators/{id}/snapshot", async (string id, SnapshotRequest body, CancellationToken cancellationToken) =>
        {
            string path;
            try
            {
                path = ResolveAllowedPath(body.Path, pathRoot);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status403Forbidden);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }

            try
            {
                var saved = await manager.SnapshotAsync(id, path, cancellationToken).ConfigureAwait(false);
                return saved is null
                    ? Results.NotFound(new { error = $"シミュレータが見つかりません: {id}" })
                    : Results.Ok(new { simulatorId = id, path = saved });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Operate).WithTags("Simulators").WithSummary("全デバイス値をファイルへ保存");

        if (logSink is not null)
        {
            MapLogs(group, logSink);
        }

        if (settings is not null)
        {
            MapSettings(group, settings, opcua);
        }

        if (profiles is not null)
        {
            MapProfiles(group, profiles);
        }

        if (opcua is not null)
        {
            MapOpcUa(group, opcua);
        }

        return app;
    }

    /// <summary>
    /// デバイス書き込みの内容を監査ログ向けの 1 行へ整形する (#72)。
    /// </summary>
    /// <param name="body">書き込み要求</param>
    /// <param name="size">指定されたサイズ</param>
    /// <returns>表示文字列</returns>
    private static string DescribeWrite(DeviceWriteRequest body, int size)
    {
        var value = body.Bit is not null
            ? $"bit={body.Bit.Value.ToString().ToLowerInvariant()}"
            : body.Word is not null
                ? $"word={body.Word.Value}"
                : $"bytes={string.Join(' ', body.Bytes!.Select(b => b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)))}";

        return size > 1 ? $"{value} size={size}" : value;
    }

    /// <summary>
    /// クライアント指定のファイルパスを <paramref name="pathRoot"/> 配下に限定する (#33)。
    /// HTTP 経由の任意ファイル書き込み / 読み取りを防ぐための境界。
    /// </summary>
    /// <param name="raw">クライアントが指定したパス（相対または絶対）</param>
    /// <param name="pathRoot">許可する基準ディレクトリ。null の場合は無制限</param>
    /// <returns>正規化された絶対パス（<paramref name="pathRoot"/> が null の場合は入力のまま）</returns>
    /// <exception cref="ArgumentException">パスが空の場合</exception>
    /// <exception cref="UnauthorizedAccessException">基準ディレクトリの外を指す場合</exception>
    private static string ResolveAllowedPath(string raw, string? pathRoot)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new ArgumentException("パスを指定してください。", nameof(raw));
        }

        if (pathRoot is null)
        {
            return raw;
        }

        var root = Path.GetFullPath(pathRoot);
        var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.IsPathRooted(raw) ? raw : Path.Combine(root, raw));

        if (!full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                $"許可されたディレクトリの外のパスは指定できません。基準: {root}");
        }

        return full;
    }

    /// <summary>一覧に戻すシナリオ ファイルの件数上限 (#101)。既定の基準ディレクトリが広い場合の暴走防止。</summary>
    private const int MaxScenarioFiles = 200;

    /// <summary>シナリオ ファイル探索の深さ上限 (#101)。基準ディレクトリ直下を 0 とする。</summary>
    private const int MaxScenarioDepth = 4;

    /// <summary>探索から飛ばす既知ディレクトリ (#101)。ビルド生成物や依存関係の下にシナリオは無い。</summary>
    private static readonly HashSet<string> SkippedScenarioDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules",
        "bin",
        "obj",
        "dist",
        "packages",
        "publish",
        "TestResults",
    };

    /// <summary>
    /// <paramref name="pathRoot"/> 配下にあるシナリオ ファイル（<c>*.json</c>）を再帰的に列挙する (#101)。
    /// GUI のシナリオ欄はここで返す相対パスをそのまま保存するため、
    /// <see cref="ResolveAllowedPath"/> を通しても同じファイルに解決される。
    /// </summary>
    /// <remarks>
    /// 既定の基準ディレクトリは起動時のカレントディレクトリで、リポジトリ直下になり得る。
    /// 走査が膨らまないよう深さと件数に上限を置き、既知の生成物ディレクトリとドット始まりの
    /// ディレクトリは降りない。読み取れないディレクトリ（権限不足など）は飛ばすだけにする。
    /// </remarks>
    /// <param name="pathRoot">探索する基準ディレクトリ。null（無制限運用）では空の一覧を返す。</param>
    /// <returns>一覧が取得できたかどうか、相対パスの一覧、打ち切りフラグ。基準ディレクトリの絶対パスは含めない。</returns>
    private static ScenarioFileInfo ListScenarioFiles(string? pathRoot)
    {
        // 無制限運用では「どこを走査すべきか」が定まらないため、一覧を出さない。
        if (pathRoot is null)
        {
            return new ScenarioFileInfo(false, [], false);
        }

        var root = Path.GetFullPath(pathRoot);
        var files = new List<string>();
        var truncated = false;
        var pending = new Queue<(string Directory, int Depth)>();
        pending.Enqueue((root, 0));

        while (pending.Count > 0 && !truncated)
        {
            var (directory, depth) = pending.Dequeue();

            EnumerateOrSkip(() =>
            {
                foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
                {
                    if (files.Count >= MaxScenarioFiles)
                    {
                        truncated = true;
                        break;
                    }

                    files.Add(Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'));
                }
            });

            if (truncated || depth >= MaxScenarioDepth)
            {
                continue;
            }

            EnumerateOrSkip(() =>
            {
                foreach (var child in Directory.EnumerateDirectories(directory))
                {
                    var name = Path.GetFileName(child);
                    if (name.Length == 0 || name[0] == '.' || SkippedScenarioDirectories.Contains(name))
                    {
                        continue;
                    }

                    pending.Enqueue((child, depth + 1));
                }
            });
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        // root の絶対パスは意図的に返さない。匿名で読めるエンドポイントが
        // サーバ側の配置（リポジトリのチェックアウト先など）を漏らすことになるため (#101)。
        return new ScenarioFileInfo(true, files, truncated);
    }

    /// <summary>
    /// 読み取れないディレクトリ（権限不足・削除競合・基準がディレクトリでない等）を飛ばすために、
    /// 列挙まるごとを例外から守る (#101)。
    /// </summary>
    /// <remarks>
    /// <c>Directory.Enumerate*</c> は遅延イテレータを返すため、例外は取得時ではなく列挙の最中に届く。
    /// 列挙の呼び出しだけを try で囲んでも守れないので、ループごと渡す。
    /// </remarks>
    private static void EnumerateOrSkip(Action enumerate)
    {
        try
        {
            enumerate();
        }
        catch (Exception)
        {
            // 一覧の一部が欠けるだけで、要求全体を 500 にしない。
        }
    }

    /// <summary>プロトコル / シリーズ / デバイスのカタログエンドポイント (#33)。</summary>
    private static void MapCatalog(RouteGroupBuilder group)
    {
        // GET /api/catalog/protocols — プロトコルモジュール一覧
        group.MapGet("/catalog/protocols", () => Results.Ok(DeviceCatalog.Protocols())).WithTags("Catalog").WithSummary("プロトコルモジュール一覧");

        // GET /api/catalog/series?protocol=... — 指定プロトコルのシリーズ一覧
        group.MapGet("/catalog/series", (string protocol = "mitsubishi") =>
        {
            try
            {
                return Results.Ok(DeviceCatalog.Series(protocol));
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).WithTags("Catalog").WithSummary("指定プロトコルのシリーズ一覧");

        // GET /api/catalog/devices?protocol=...&series=... — 対応デバイス一覧
        group.MapGet("/catalog/devices", (string protocol = "mitsubishi", string? series = null) =>
        {
            try
            {
                return Results.Ok(DeviceCatalog.Devices(protocol, series));
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).WithTags("Catalog").WithSummary("対応デバイス一覧");
    }

    /// <summary>稼働統計エンドポイント (#33)。</summary>
    private static void MapRuntimeStats(RouteGroupBuilder group, SimulatorManager manager)
    {
        // GET /api/stats — システム全体の稼働統計
        group.MapGet("/stats", () => Results.Ok(manager.Stats())).WithTags("Stats").WithSummary("システム全体の稼働統計");
    }

    /// <summary>
    /// 値の自動変化（ダイナミクス）エンドポイント (#50)。
    /// インクリメント・乱数・正弦波などのルールを起動中シミュレータへ登録・変更する。
    /// </summary>
    private static void MapDynamics(RouteGroupBuilder group, SimulatorManager manager)
    {
        // GET /api/dynamics — 登録済みルール一覧（simulatorId 省略で全体）
        group.MapGet("/dynamics", (string? simulatorId) =>
        {
            var list = manager.ListDynamics(simulatorId);
            return list is null
                ? Results.NotFound(new { error = $"シミュレータが見つかりません: {simulatorId}" })
                : Results.Ok(list);
        }).WithTags("Dynamics").WithSummary("登録済みルール一覧（simulatorId 省略で全体）");

        // PUT /api/dynamics/{simulatorId} — ルールをまとめて置換（永続ルールへも書き戻す #76）
        group.MapPut("/dynamics/{simulatorId}", (string simulatorId, List<DynamicValueRule> body) =>
        {
            if (body is null)
            {
                return Results.BadRequest(new { error = "ルール配列を指定してください。" });
            }

            try
            {
                var applied = manager.ReplaceDynamics(simulatorId, body);
                return applied is null
                    ? Results.NotFound(new { error = $"シミュレータが見つかりません: {simulatorId}" })
                    : Results.Ok(applied);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (ConcurrentUpdateException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Operate).WithTags("Dynamics").WithSummary("ルールをまとめて置換");

        // PATCH /api/dynamics/{simulatorId}/{ruleId} — 有効 / 無効の切り替え
        group.MapPatch("/dynamics/{simulatorId}/{ruleId}", (string simulatorId, string ruleId, DynamicEnabledRequest body) =>
        {
            try
            {
                if (!manager.SetDynamicEnabled(simulatorId, ruleId, body.Enabled))
                {
                    return Results.NotFound(new { error = $"ルールが見つかりません: {simulatorId}/{ruleId}" });
                }
            }
            catch (ConcurrentUpdateException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }

            var list = manager.ListDynamics(simulatorId)!;
            var updated = list.FirstOrDefault(d => string.Equals(d.Id, ruleId, StringComparison.OrdinalIgnoreCase));
            return updated is null ? Results.NoContent() : Results.Ok(updated);
        }).RequireAuthorization(SimulatorPolicies.Operate).WithTags("Dynamics").WithSummary("有効 / 無効の切り替え");

        // DELETE /api/dynamics/{simulatorId}/{ruleId} — 1 件削除
        group.MapDelete("/dynamics/{simulatorId}/{ruleId}", (string simulatorId, string ruleId) =>
        {
            try
            {
                return manager.RemoveDynamic(simulatorId, ruleId)
                    ? Results.NoContent()
                    : Results.NotFound(new { error = $"ルールが見つかりません: {simulatorId}/{ruleId}" });
            }
            catch (ConcurrentUpdateException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        })
            .RequireAuthorization(SimulatorPolicies.Operate).WithTags("Dynamics").WithSummary("1 件削除");

        // DELETE /api/dynamics/{simulatorId} — 全削除
        group.MapDelete("/dynamics/{simulatorId}", (string simulatorId) =>
        {
            try
            {
                var cleared = manager.ClearDynamics(simulatorId);
                return cleared is null
                    ? Results.NotFound(new { error = $"シミュレータが見つかりません: {simulatorId}" })
                    : Results.Ok(new { simulatorId, cleared });
            }
            catch (ConcurrentUpdateException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Operate).WithTags("Dynamics").WithSummary("全削除");
    }

    /// <summary>ログ一覧エンドポイント (#33)。</summary>
    private static void MapLogs(RouteGroupBuilder group, InMemoryLogSink sink)
    {
        // GET /api/logs — 保持中ログの絞り込み取得
        group.MapGet("/logs", (string? level, string? source, string? text, long? after, int? take) =>
        {
            LogLevel? minLevel = null;
            if (!string.IsNullOrWhiteSpace(level))
            {
                if (!Enum.TryParse<LogLevel>(level, ignoreCase: true, out var parsed) || parsed == LogLevel.None)
                {
                    return Results.BadRequest(new
                    {
                        error = $"未対応のログレベルです: {level}",
                    });
                }

                minLevel = parsed;
            }

            return Results.Ok(sink.Query(minLevel, source, text, after, take ?? 500));
        }).WithTags("Logs").WithSummary("保持中ログの絞り込み取得");

        // GET /api/logs/count — 保持件数と容量
        group.MapGet("/logs/count", () => Results.Ok(new { count = sink.Count, capacity = sink.Capacity })).WithTags("Logs").WithSummary("保持件数と容量");

        // DELETE /api/logs — バッファを空にし、削除件数を返す
        group.MapDelete("/logs", () =>
        {
            var cleared = sink.Count;
            sink.Clear();
            return Results.Ok(new { cleared });
        }).RequireAuthorization(SimulatorPolicies.Purge).WithTags("Logs").WithSummary("バッファを空にし、削除件数を返す");
    }

    /// <summary>
    /// 設定エンドポイント (#33)。
    /// <paramref name="opcua"/> を指定すると、設定保存と同時に OPC UA 公開へ反映する (#47)。
    /// 保存は同時実行トークン付きで、他クライアントが先に更新していた場合は 409 を返す (#70)。
    /// </summary>
    private static void MapSettings(RouteGroupBuilder group, IAppSettingsStore store, OpcUaPublishingService? opcua)
    {
        // GET /api/settings — 現在の設定
        group.MapGet("/settings", () => Results.Ok(store.Get())).WithTags("Settings").WithSummary("現在の設定");

        // PUT /api/settings — 設定を置換
        group.MapPut("/settings", async (UiSettings body, CancellationToken cancellationToken) =>
        {
            try
            {
                var saved = store.Set(body);
                if (opcua is not null)
                {
                    await opcua.UpdateAsync(saved.OpcUa, cancellationToken).ConfigureAwait(false);
                }

                return Results.Ok(saved);
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (ConcurrentUpdateException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Configure).WithTags("Settings").WithSummary("設定を置換");

        // POST /api/settings/reset — 既定値へ戻す
        group.MapPost("/settings/reset", async (CancellationToken cancellationToken) =>
        {
            try
            {
                var saved = store.Reset();
                if (opcua is not null)
                {
                    await opcua.UpdateAsync(saved.OpcUa, cancellationToken).ConfigureAwait(false);
                }

                return Results.Ok(saved);
            }
            catch (ConcurrentUpdateException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Configure).WithTags("Settings").WithSummary("既定値へ戻す");
    }

    /// <summary>
    /// シミュレータ構成エンドポイント (#70)。
    /// 構成はブラウザの localStorage ではなくサーバー側の 1 データベースに保存する。
    /// </summary>
    private static void MapProfiles(RouteGroupBuilder group, IProfileStore store)
    {
        // GET /api/profiles — 保存済みの構成一覧（表示順）
        group.MapGet("/profiles", () => Results.Ok(store.Get())).WithTags("Profiles").WithSummary("保存済みのシミュレータ構成");

        // PUT /api/profiles — 一覧ごと置換
        group.MapPut("/profiles", (IReadOnlyList<SimulatorProfile> body) =>
        {
            try
            {
                return Results.Ok(store.Set(body));
            }
            catch (ArgumentOutOfRangeException ex)
            {
                // ArgumentOutOfRangeException は ArgumentException の派生。ポート範囲外の指摘をそのまま返す。
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (ConcurrentUpdateException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Configure).WithTags("Profiles").WithSummary("シミュレータ構成を一覧ごと置換");

        // POST /api/profiles/reset — 構成一覧を既定値へ戻す
        group.MapPost("/profiles/reset", () =>
        {
            try
            {
                return Results.Ok(store.Reset());
            }
            catch (ConcurrentUpdateException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Configure).WithTags("Profiles").WithSummary("シミュレータ構成を既定値へ戻す");

        // --- 構成に保存した値の自動変化ルール (#76) -------------------------
        // 起動中インスタンス (/api/dynamics) と違い、シミュレータが停止していても参照・編集できる。

        // GET /api/profiles/{id}/dynamics — 永続ルール（起動状態に依らず取得可能）
        group.MapGet("/profiles/{id}/dynamics", (string id) =>
        {
            var list = store.GetDynamics(id);
            return list is null
                ? Results.NotFound(new { error = $"シミュレータ構成が見つかりません: {id}" })
                : Results.Ok(list);
        }).WithTags("Profiles").WithSummary("構成に保存した値の自動変化ルール");

        // PUT /api/profiles/{id}/dynamics — 一覧ごと置換
        group.MapPut("/profiles/{id}/dynamics", (string id, List<DynamicValueRule> body) =>
        {
            if (body is null)
            {
                return Results.BadRequest(new { error = "ルール配列を指定してください。" });
            }

            try
            {
                var saved = store.ReplaceDynamics(id, body);
                return saved is null
                    ? Results.NotFound(new { error = $"シミュレータ構成が見つかりません: {id}" })
                    : Results.Ok(saved);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (ConcurrentUpdateException ex)
            {
                return Results.Conflict(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Configure).WithTags("Profiles").WithSummary("構成の値の自動変化ルールを一覧ごと置換");

        // PATCH /api/profiles/{id}/dynamics/{ruleId} — 有効 / 無効の切り替え
        group.MapPatch("/profiles/{id}/dynamics/{ruleId}", (string id, string ruleId, DynamicEnabledRequest body) =>
        {
            var outcome = store.SetDynamicEnabled(id, ruleId, body.Enabled);
            return outcome switch
            {
                DynamicRuleOutcome.Updated => Results.NoContent(),
                DynamicRuleOutcome.RuleNotFound => Results.NotFound(new { error = $"ルールが見つかりません: {id}/{ruleId}" }),
                _ => Results.NotFound(new { error = $"シミュレータ構成が見つかりません: {id}" }),
            };
        }).RequireAuthorization(SimulatorPolicies.Configure).WithTags("Profiles").WithSummary("保存済みルールの有効 / 無効を切り替え");

        // DELETE /api/profiles/{id}/dynamics/{ruleId} — 1 件削除
        group.MapDelete("/profiles/{id}/dynamics/{ruleId}", (string id, string ruleId) =>
        {
            var outcome = store.RemoveDynamic(id, ruleId);
            return outcome switch
            {
                DynamicRuleOutcome.Updated => Results.NoContent(),
                DynamicRuleOutcome.RuleNotFound => Results.NotFound(new { error = $"ルールが見つかりません: {id}/{ruleId}" }),
                _ => Results.NotFound(new { error = $"シミュレータ構成が見つかりません: {id}" }),
            };
        }).RequireAuthorization(SimulatorPolicies.Configure).WithTags("Profiles").WithSummary("保存済みルールを 1 件削除");
    }

    /// <summary>OPC UA 公開エンドポイント (#47)。</summary>
    private static void MapOpcUa(RouteGroupBuilder group, OpcUaPublishingService opcua)
    {
        // GET /api/opcua — 公開状態（エンドポイント URL と公開中のシミュレータ）
        group.MapGet("/opcua", () => Results.Ok(opcua.Status)).WithTags("OpcUa").WithSummary("公開状態（エンドポイント URL と公開中のシミュレータ）");

        // PUT /api/opcua — 公開設定を適用（有効化 / ポート・バインド変更 / 書き込み許可 / 公開アドレス数変更）
        group.MapPut("/opcua", async (OpcUaSettings body, CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await opcua.UpdateAsync(body, cancellationToken).ConfigureAwait(false));
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization(SimulatorPolicies.Configure).WithTags("OpcUa").WithSummary("公開設定を適用（有効化 / ポート・バインド変更 / 書き込み許可 / 公開アドレス数変更）");
    }
}
