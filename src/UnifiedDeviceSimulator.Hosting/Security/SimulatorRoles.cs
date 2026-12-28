namespace UnifiedDeviceSimulator.Hosting.Security;

/// <summary>
/// 組み込みロール名 (#72)。
/// ロール名は DB に文字列として保存されるため、後から変更するにはデータの書き換えが要る。
/// </summary>
public static class SimulatorRoles
{
    /// <summary>全操作。設定変更・シミュレータ構成の変更・ユーザー管理・CLI ブリッジはこのロールのみ。</summary>
    public const string Admin = "admin";

    /// <summary>運用者。シミュレータの起動・停止、デバイス値の書き込み、ダイナミクス編集。</summary>
    public const string Operator = "operator";

    /// <summary>閲覧者。一覧・ログ・統計・デバイス値の読み取りのみ。</summary>
    public const string Viewer = "viewer";

    /// <summary>起動時に存在を保証するロールの一覧。</summary>
    public static readonly IReadOnlyList<string> BuiltIn = [Admin, Operator, Viewer];
}
