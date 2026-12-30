using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// SQLite 接続の既定値と、接続時に必ず効かせる PRAGMA をまとめる (#70)。
/// </summary>
public static class SimulatorDatabase
{
    /// <summary>データベースファイルの既定の保存先（<c>~/.unified-device-simulator/device-simulator.db</c>）。対話実行向け (#70)。</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".unified-device-simulator",
        "device-simulator.db");

    /// <summary>
    /// Windows が推奨するプログラムデータ保存先配下のアプリディレクトリ
    /// （<c>%ProgramData%\Unified Device Simulator</c>）(#95)。
    /// </summary>
    public static string ProgramDataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Unified Device Simulator");

    /// <summary>
    /// サービス自動起動構成でのデータベース既定パス（<c>%ProgramData%\Unified Device Simulator\device-simulator.db</c>）(#95)。
    /// <c>NT AUTHORITY\SYSTEM</c> 等は <c>%USERPROFILE%</c> にアクセスできないため、
    /// サービスとして動かす構成ではこちらを既定にする。インストール時はサービス起動引数に <c>--db</c> として埋め込む。
    /// </summary>
    public static string DefaultServicePath { get; } = Path.Combine(
        ProgramDataDirectory,
        "device-simulator.db");

    /// <summary>
    /// データベースファイルへの接続文字列を組み立てる。
    /// </summary>
    /// <param name="path">データベースファイルのパス</param>
    /// <returns>接続文字列</returns>
    public static string GetConnectionString(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        return new SqliteConnectionStringBuilder
        {
            DataSource = full,
            // 同一ファイルへの多重オープンが既定で許可されるよう、共有モードで開く。
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
        }.ToString();
    }

    /// <summary>
    /// <see cref="SimulatorDbContext"/> 用のオプションを構築する。
    /// </summary>
    /// <param name="path">データベースファイルのパス</param>
    /// <returns>EF Core のオプション</returns>
    public static DbContextOptions<SimulatorDbContext> CreateOptions(string path)
    {
        var builder = new DbContextOptionsBuilder<SimulatorDbContext>();
        Configure(builder, path);
        return builder.Options;
    }

    /// <summary>
    /// ビルダーへ SQLite プロバイダと必須 PRAGMA を適用する。
    /// </summary>
    /// <param name="builder">EF Core のオプションビルダー</param>
    /// <param name="path">データベースファイルのパス</param>
    public static void Configure(DbContextOptionsBuilder builder, string path)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        builder.UseSqlite(GetConnectionString(path)).AddInterceptors(new SqlitePragmaInterceptor());
    }
}

/// <summary>
/// 接続が開いた直後に PRAGMA を流すインターセプタ (#70)。
/// WAL は複数クライアントの共有読み取りに、busy_timeout は同時書き込み時の即失敗に必要。
/// </summary>
public sealed class SqlitePragmaInterceptor : DbConnectionInterceptor
{
    private static readonly string[] Pragmas =
    [
        "PRAGMA journal_mode=WAL;",
        "PRAGMA foreign_keys=ON;",
        "PRAGMA busy_timeout=5000;",
    ];

    /// <inheritdoc />
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        foreach (var pragma in Pragmas)
        {
            using var command = connection.CreateCommand();
            command.CommandText = pragma;
            command.ExecuteNonQuery();
        }
    }

    /// <inheritdoc />
    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        foreach (var pragma in Pragmas)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = pragma;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
