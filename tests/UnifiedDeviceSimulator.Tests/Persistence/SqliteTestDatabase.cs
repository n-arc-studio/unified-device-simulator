using Microsoft.EntityFrameworkCore;
using UnifiedDeviceSimulator.Data;
using IoPath = System.IO.Path;

namespace UnifiedDeviceSimulator.Tests.Persistence;

/// <summary>
/// テスト専用の一時 SQLite データベース (#70)。
/// インメモリプロバイダは SQLite 固有の PRAGMA・型・制約を再現しないため、
/// 実ファイルを使った方が本番と同じ挙動（WAL、TEXT 保存、制約違反）を検証できる。
/// </summary>
internal sealed class SqliteTestDatabase : IDisposable, IAsyncDisposable
{
    private readonly DbContextOptions<SimulatorDbContext> _options;
    private readonly IDbContextFactory<SimulatorDbContext> _factory;

    private SqliteTestDatabase(string databasePath)
    {
        DatabasePath = databasePath;
        _options = SimulatorDatabase.CreateOptions(databasePath);
        _factory = new SingleOptionsFactory(_options);
        Settings = new EfAppSettingsStore(_factory);
        Profiles = new EfProfileStore(_factory);
    }

    /// <summary>データベースファイルのパス。</summary>
    public string DatabasePath { get; }

    /// <summary>コンテキストファクトリ。</summary>
    public IDbContextFactory<SimulatorDbContext> Factory => _factory;

    /// <summary>設定ストア。</summary>
    public EfAppSettingsStore Settings { get; }

    /// <summary>シミュレータ構成ストア。</summary>
    public EfProfileStore Profiles { get; }

    /// <summary>
    /// 一時ファイルへ新しいデータベースを作り、マイグレーションを適用する。
    /// </summary>
    /// <param name="migrate">マイグレーションを適用するかどうか。false で未初期化のまま作れる。</param>
    public static SqliteTestDatabase Create(bool migrate = true)
    {
        var path = IoPath.Combine(
            IoPath.GetTempPath(),
            "uds-tests",
            $"device-simulator-{Guid.NewGuid():N}.db");

        var db = new SqliteTestDatabase(path);
        if (migrate)
        {
            db.Migrate();
        }

        return db;
    }

    /// <summary>
    /// 同じファイルを開く別のストア群を返す。プロセスを跨いだ読み直し（＝保存の持続性）の検証に使う。
    /// </summary>
    public SqliteTestDatabase Reopen() => new(DatabasePath);

    /// <summary>マイグレーションを適用する。</summary>
    public void Migrate()
    {
        using var db = _factory.CreateDbContext();
        db.Database.Migrate();
    }

    /// <summary>新しいコンテキストを生成する。</summary>
    public SimulatorDbContext CreateContext() => _factory.CreateDbContext();

    /// <summary>テーブルを直接作成する（マイグレーション非依存の低レベル検証用）。</summary>
    public void EnsureCreated()
    {
        using var db = _factory.CreateDbContext();
        db.Database.EnsureCreated();
    }

    /// <summary>
    /// 生 SQL のスカラー結果を取得する。PRAGMA 適用や制約の検証に使う。
    /// </summary>
    /// <param name="sql">SQL</param>
    /// <returns>最初の行・最初の列の値（無ければ null）</returns>
    public object? Scalar(string sql)
    {
        using var db = _factory.CreateDbContext();
        var connection = db.Database.GetDbConnection();
        db.Database.OpenConnection();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            var value = command.ExecuteScalar();
            return value is DBNull ? null : value;
        }
        finally
        {
            db.Database.CloseConnection();
        }
    }

    /// <summary>作成済みテーブル名の集合。</summary>
    public IReadOnlyCollection<string> TableNames()
    {
        var names = new List<string>();
        using var db = _factory.CreateDbContext();
        var connection = db.Database.GetDbConnection();
        db.Database.OpenConnection();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type='table';";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                names.Add(reader.GetString(0));
            }
        }
        finally
        {
            db.Database.CloseConnection();
        }

        return names;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            try
            {
                var file = DatabasePath + suffix;
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch (IOException)
            {
                // テスト実行後の残骸は一時ディレクトリなので放置する。
            }
        }
    }

    private sealed class SingleOptionsFactory(DbContextOptions<SimulatorDbContext> options)
        : IDbContextFactory<SimulatorDbContext>
    {
        public SimulatorDbContext CreateDbContext() => new(options);

        public Task<SimulatorDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new SimulatorDbContext(options));

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
