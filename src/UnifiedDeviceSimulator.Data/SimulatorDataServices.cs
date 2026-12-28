using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UnifiedDeviceSimulator.Hosting;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// 永続化層を DI コンテナへ登録するヘルパー (#70)。
/// EF 依存はこのメソッドを呼ぶ Web ホストと Data に閉じる。
/// </summary>
public static class SimulatorDataServices
{
    /// <summary>
    /// <see cref="SimulatorDbContext"/> のファクトリと、設定・構成ストアを登録する。
    /// </summary>
    /// <param name="services">サービスコレクション</param>
    /// <param name="databasePath">SQLite データベースファイルのパス</param>
    /// <returns>入力されたサービスコレクション（Fluent）</returns>
    public static IServiceCollection AddSimulatorData(this IServiceCollection services, string databasePath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        services.AddDbContextFactory<SimulatorDbContext>(options => SimulatorDatabase.Configure(options, databasePath));
        services.AddSingleton<IAppSettingsStore, EfAppSettingsStore>();
        services.AddSingleton<IProfileStore, EfProfileStore>();
        return services;
    }
}
