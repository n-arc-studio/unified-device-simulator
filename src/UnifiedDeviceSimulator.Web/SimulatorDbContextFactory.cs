using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using UnifiedDeviceSimulator.Data;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// 設計時（<c>dotnet ef</c>）に <see cref="SimulatorDbContext"/> を生成するファクトリ (#70)。
/// Web ホストのエントリポイントは独自引数 parser を持つため、設計時ツールが渡す
/// <c>--applicationName</c> などを解析できず起動に失敗する。そのためホストを起動せず、
/// マイグレーション生成専用の捨て用データベースへ接続するコンテキストを直接組み立てる。
/// <see cref="Microsoft.EntityFrameworkCore.Design"/> は exe 側にのみ置いているので、
/// この型は Data ではなく Web に置く。
/// </summary>
public sealed class SimulatorDbContextFactory : IDesignTimeDbContextFactory<SimulatorDbContext>
{
    /// <summary>マイグレーション生成時に使うデータベースパスを上書きする環境変数名。</summary>
    public const string DatabasePathEnvironmentVariable = "UDS_DB_PATH";

    /// <summary>
    /// 設計時コンテキストを生成する。
    /// </summary>
    /// <param name="args">設計時引数（未使用）</param>
    /// <returns>SQLite を指す <see cref="SimulatorDbContext"/></returns>
    public SimulatorDbContext CreateDbContext(string[] args)
    {
        var path = Environment.GetEnvironmentVariable(DatabasePathEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(path))
        {
            // マイグレーション生成に実データは不要。リポジトリを汚さないよう一時ファイルへ向ける。
            path = Path.Combine(Path.GetTempPath(), "unified-device-simulator-design-time.db");
        }

        var options = new DbContextOptionsBuilder<SimulatorDbContext>();
        SimulatorDatabase.Configure(options, path);
        return new SimulatorDbContext(options.Options);
    }
}
