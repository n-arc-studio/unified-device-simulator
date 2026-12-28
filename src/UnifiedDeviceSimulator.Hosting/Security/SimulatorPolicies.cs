using Microsoft.Extensions.DependencyInjection;

namespace UnifiedDeviceSimulator.Hosting.Security;

/// <summary>
/// 認可ポリシー名とその登録 (#72)。
/// 4 経路（REST / SignalR / OPC UA / CLI）で同じポリシー名を使うため、文字列はここで一元管理する。
/// </summary>
/// <remarks>
/// ポリシーは <see cref="SimulatorRoles"/> のロール名で判定する。
/// 1 つのエンドポイントに複数適用された場合は「すべて成立」が必要になるため、
/// <c>/api</c> グループ全体に <see cref="View"/> を課し、変更系エンドポイントで
/// <see cref="Operate"/> / <see cref="Configure"/> を上乗せする形にしている。
/// </remarks>
public static class SimulatorPolicies
{
    /// <summary>閲覧のみ。admin / operator / viewer が成立。</summary>
    public const string View = "uds.view";

    /// <summary>稼働中シミュレータへの操作。admin / operator が成立。</summary>
    public const string Operate = "uds.operate";

    /// <summary>設定・構成・ユーザー管理。admin のみ。</summary>
    public const string Configure = "uds.configure";

    /// <summary>CLI ブリッジ（任意コマンド実行）。admin のみ。</summary>
    public const string Cli = "uds.cli";

    /// <summary>ログバッファの消去。証跡を失わせる操作なので admin に限定した。</summary>
    public const string Purge = "uds.purge";

    /// <summary>
    /// <see cref="SimulatorRoles"/> に基づくポリシーを DI へ登録する。
    /// </summary>
    /// <param name="services">サービスコレクション</param>
    /// <returns>入力されたサービスコレクション（Fluent）</returns>
    public static IServiceCollection AddSimulatorAuthorization(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddAuthorizationBuilder()
            .AddPolicy(View, p => p.RequireRole(SimulatorRoles.Admin, SimulatorRoles.Operator, SimulatorRoles.Viewer))
            .AddPolicy(Operate, p => p.RequireRole(SimulatorRoles.Admin, SimulatorRoles.Operator))
            .AddPolicy(Configure, p => p.RequireRole(SimulatorRoles.Admin))
            .AddPolicy(Cli, p => p.RequireRole(SimulatorRoles.Admin))
            .AddPolicy(Purge, p => p.RequireRole(SimulatorRoles.Admin));

        return services;
    }
}
