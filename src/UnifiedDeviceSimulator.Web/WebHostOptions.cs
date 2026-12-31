using UnifiedDeviceSimulator.Data;
using UnifiedDeviceSimulator.Hosting;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// Web ホストの起動オプション。コマンドライン引数から構築される (#33)。
/// </summary>
public sealed class WebHostOptions
{
    /// <summary>既定の待ち受けポート。</summary>
    public const int DefaultPort = 5080;

    /// <summary>待ち受けポート。</summary>
    public int Port { get; set; } = DefaultPort;

    /// <summary>待ち受けアドレス。</summary>
    public string Bind { get; set; } = "localhost";

    /// <summary><c>--bind</c> が明示的に指定されたかどうか（OPC UA のバインド追従判定に使う）。</summary>
    public bool BindSpecified { get; set; }

    /// <summary>起動時に読み込む JSON 設定ファイルのパス（省略可）。</summary>
    public string? ConfigPath { get; set; }

    /// <summary>
    /// SQLite データベースファイルのパス (#70)。
    /// 設定・シミュレータ構成・ユーザー情報がすべてこの 1 ファイルに集約される。
    /// </summary>
    public string DatabasePath { get; set; } = SimulatorDatabase.DefaultPath;

    /// <summary>
    /// 旧 <c>settings.json</c> のパス (#70)。廃止済みで、初回起動時に DB へ一度だけ移行するための元としてのみ受け付ける。
    /// </summary>
    public string? LegacySettingsPath { get; set; }

    /// <summary><c>--settings</c> が明示的に指定されたかどうか（廃止警告の判定に使う）。</summary>
    public bool LegacySettingsSpecified { get; set; }

    /// <summary>
    /// 実際に移行元として参照する旧設定ファイルのパス。
    /// 未指定なら旧既定値 (<c>~/.unified-device-simulator/settings.json</c>) を探す。
    /// </summary>
    public string ResolvedLegacySettingsPath =>
        string.IsNullOrWhiteSpace(LegacySettingsPath) ? SettingsJsonImporter.LegacySettingsDefaultPath : LegacySettingsPath;

    /// <summary>マイグレーションを適用して終了するかどうか (Docker 初期化用) (#70)。</summary>
    public bool MigrateOnly { get; set; }

    /// <summary>
    /// インストーラが書き出した初期管理者シードのブートストラップファイルのパス (#95)。
    /// 未指定なら <c>%ProgramData%\Unified Device Simulator\bootstrap.txt</c> を参照する。
    /// </summary>
    public string? BootstrapFilePath { get; set; }

    /// <summary>ログレベル名。</summary>
    public string LogLevel { get; set; } = "Information";

    /// <summary>CLI ブリッジ（<c>POST /api/cli</c>）を有効にするかどうか。</summary>
    public bool EnableCliBridge { get; set; } = true;

    /// <summary>OpenAPI 文書（<c>GET /openapi/v1.json</c>）を公開するかどうか (#64)。</summary>
    public bool ExposeOpenApi { get; set; } = true;

    /// <summary>
    /// スナップショット / シナリオでクライアントに許可する基準ディレクトリ (#33)。
    /// <c>--allow-any-path</c> で null（無制限）にできる。
    /// </summary>
    public string? AllowedPathRoot { get; set; } = Directory.GetCurrentDirectory();

    /// <summary><c>--path-root</c> / <c>--allow-any-path</c> が明示指定されたか (#94)。
    /// サービス実行時は未指定の既定 (カレントディレクトリ = System32) を ProgramData に切り替える。</summary>
    public bool PathRootSpecified { get; set; }

    /// <summary>起動完了後に既定のブラウザで UI を開くかどうか。</summary>
    public bool OpenBrowser { get; set; }

    /// <summary>
    /// OPC UA 公開のリッスンポート上書き (#47)。null で設定ファイルの値を使用。
    /// </summary>
    public int? OpcUaPort { get; set; }

    /// <summary>
    /// OPC UA 公開の有効・無効の上書き (#47)。null で設定ファイルの値を使用。
    /// </summary>
    public bool? OpcUaEnabled { get; set; }

    /// <summary>
    /// OPC UA 自己署名証明書のストアルート上書き (#47)。コンテナで証明書を永続化する際に使う。
    /// </summary>
    public string? OpcUaPkiRoot { get; set; }

    /// <summary>
    /// OPC UA 公開のバインドアドレス上書き (#86)。未指定なら <c>--bind</c> の値に追従し、
    /// <c>--bind</c> も未指定なら設定ファイルの値を使う。
    /// </summary>
    public string? OpcUaBindAddress { get; set; }

    /// <summary>
    /// OPC UA で <c>MessageSecurityMode.None</c> を広告するかどうかの上書き (#86)。
    /// 既定（未指定）は設定ファイルの値で、通常は広告しない。
    /// </summary>
    public bool? OpcUaAllowInsecure { get; set; }

    /// <summary>ヘルプ表示が要求されたかどうか。</summary>
    public bool ShowHelp { get; set; }

    /// <summary>
    /// コマンドライン引数を解析する。
    /// </summary>
    /// <param name="args">コマンドライン引数</param>
    /// <returns>解析結果</returns>
    /// <exception cref="ArgumentException">未知・不正なオプションが指定された場合</exception>
    public static WebHostOptions Parse(string[] args)
    {
        var o = new WebHostOptions();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port":
                    o.Port = RequireInt(args, i, "--port");
                    i++;
                    break;
                case "--bind":
                    o.Bind = RequireValue(args, i, "--bind");
                    o.BindSpecified = true;
                    i++;
                    break;
                case "--config":
                    o.ConfigPath = RequireValue(args, i, "--config");
                    i++;
                    break;
                case "--db":
                    o.DatabasePath = RequireValue(args, i, "--db");
                    i++;
                    break;
                case "--settings":
                    // 廃止済み (#70)。移行元としてのみ受け付け、起動時に警告を出す。
                    o.LegacySettingsPath = RequireValue(args, i, "--settings");
                    o.LegacySettingsSpecified = true;
                    i++;
                    break;
                case "--migrate-only":
                    o.MigrateOnly = true;
                    break;
                case "--bootstrap-file":
                    o.BootstrapFilePath = RequireValue(args, i, "--bootstrap-file");
                    i++;
                    break;
                case "--log-level":
                    o.LogLevel = RequireValue(args, i, "--log-level");
                    i++;
                    break;
                case "--no-cli-bridge":
                    o.EnableCliBridge = false;
                    break;

                case "--no-openapi":
                    o.ExposeOpenApi = false;
                    break;
                case "--path-root":
                    o.AllowedPathRoot = RequireValue(args, i, "--path-root");
                    o.PathRootSpecified = true;
                    i++;
                    break;
                case "--allow-any-path":
                    o.AllowedPathRoot = null;
                    o.PathRootSpecified = true;
                    break;
                case "--open":
                    o.OpenBrowser = true;
                    break;
                case "--opcua-port":
                    o.OpcUaPort = RequireInt(args, i, "--opcua-port");
                    i++;
                    break;
                case "--no-opcua":
                    o.OpcUaEnabled = false;
                    break;
                case "--opcua-pki-root":
                    o.OpcUaPkiRoot = RequireValue(args, i, "--opcua-pki-root");
                    i++;
                    break;
                case "--opcua-bind":
                    o.OpcUaBindAddress = RequireValue(args, i, "--opcua-bind");
                    i++;
                    break;
                case "--opcua-allow-insecure":
                    o.OpcUaAllowInsecure = true;
                    break;
                case "--help":
                case "-h":
                    o.ShowHelp = true;
                    break;
                default:
                    throw new ArgumentException($"不明なオプション: {args[i]}");
            }
        }

        if (o.Port is < 1 or > 65535)
        {
            throw new ArgumentException($"ポートが範囲外です: {o.Port}");
        }

        if (o.OpcUaPort is < 0 or > 65535)
        {
            throw new ArgumentException($"OPC UA ポートが範囲外です: {o.OpcUaPort}");
        }

        return o;
    }

    /// <summary>
    /// 設定ファイルの OPC UA 設定へコマンドライン上書きを適用する (#47)。
    /// バインドは <c>--opcua-bind</c> が最優先。それが無ければ <c>--bind</c> に追従し (#86)、
    /// <c>--bind</c> も未指定なら設定ファイルの値を尊重する。
    /// </summary>
    /// <param name="stored">設定ファイルに保存されていた設定</param>
    /// <returns>起動に使用する設定</returns>
    public OpcUaSettings ResolveOpcUaSettings(OpcUaSettings stored)
    {
        ArgumentNullException.ThrowIfNull(stored);

        var result = stored.Clone();
        if (OpcUaEnabled is not null)
        {
            result.Enabled = OpcUaEnabled.Value;
        }

        if (OpcUaPort is not null)
        {
            result.Port = OpcUaPort.Value;
        }

        if (!string.IsNullOrWhiteSpace(OpcUaPkiRoot))
        {
            result.PkiRoot = OpcUaPkiRoot;
        }

        if (!string.IsNullOrWhiteSpace(OpcUaBindAddress))
        {
            result.BindAddress = OpcUaBindAddress!;
        }
        else if (BindSpecified)
        {
            // Web と同じインターフェースにしか待ち受けないようにする (#86)。
            result.BindAddress = Bind;
        }

        if (OpcUaAllowInsecure is not null)
        {
            result.AllowInsecure = OpcUaAllowInsecure.Value;
        }

        return result;
    }

    private static string RequireValue(string[] args, int index, string name) =>
        index + 1 < args.Length
            ? args[index + 1]
            : throw new ArgumentException($"{name} の値が指定されていません。");

    private static int RequireInt(string[] args, int index, string name)
    {
        var raw = RequireValue(args, index, name);
        return int.TryParse(raw, out var value)
            ? value
            : throw new ArgumentException($"{name} は数値で指定してください: {raw}");
    }
}
