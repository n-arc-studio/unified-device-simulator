using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Data;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Persistence;

/// <summary>
/// 旧 %USERPROFILE% 配下データベースからインストール構成の既定 (ProgramData) への
/// 初回コピーを検証する (#95)。既存データの上書き拒否と冪等性が要点。
/// </summary>
public sealed class UserProfileDatabaseMigrationTests : IDisposable
{
    private readonly string dir;

    public UserProfileDatabaseMigrationTests()
    {
        dir = Path.Combine(Path.GetTempPath(), "uds-mig-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(dir);
    }

    private string PathIn(string name) => Path.Combine(dir, name);

    [Fact]
    public void Copies_Legacy_Db_When_Target_Missing()
    {
        var source = PathIn("legacy.db");
        var target = PathIn("new\\device-simulator.db");
        File.WriteAllText(source, "DATA");
        File.WriteAllText(source + "-wal", "WAL");

        var copied = UserProfileDatabaseMigration.TryMigrate(target, NullLogger.Instance, source);

        copied.Should().BeTrue();
        File.ReadAllText(target).Should().Be("DATA");
        File.ReadAllText(target + "-wal").Should().Be("WAL");
    }

    [Fact]
    public void Does_Not_Overwrite_Existing_Target()
    {
        var source = PathIn("legacy.db");
        var target = PathIn("device-simulator.db");
        File.WriteAllText(source, "OLD");
        File.WriteAllText(target, "KEEP");

        var copied = UserProfileDatabaseMigration.TryMigrate(target, NullLogger.Instance, source);

        copied.Should().BeFalse();
        File.ReadAllText(target).Should().Be("KEEP");
    }

    [Fact]
    public void Noop_When_Source_Missing()
    {
        var target = PathIn("device-simulator.db");

        var copied = UserProfileDatabaseMigration.TryMigrate(target, NullLogger.Instance, PathIn("absent.db"));

        copied.Should().BeFalse();
        File.Exists(target).Should().BeFalse();
    }

    [Fact]
    public void Noop_When_Source_And_Target_Are_Same()
    {
        var path = PathIn("same.db");
        File.WriteAllText(path, "SELF");

        var copied = UserProfileDatabaseMigration.TryMigrate(path, NullLogger.Instance, path);

        copied.Should().BeFalse();
        File.ReadAllText(path).Should().Be("SELF");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (IOException)
        {
            // テンポラリ削除に失敗してもテスト結果には影響しない。
        }
    }
}
