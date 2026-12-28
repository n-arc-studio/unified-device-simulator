using FluentAssertions;
using UnifiedDeviceSimulator.Data;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Persistence;

/// <summary>
/// <see cref="SimulatorDatabase"/> とマイグレーションのテスト (#70)。
/// WAL・外部キー・busy_timeout は接続ごとに効くため、EF の接続インターセプタで適用している。
/// </summary>
public class SimulatorDatabaseTests
{
    [Fact]
    public void DefaultPath_PointsAtUserProfileDirectory()
    {
        var expected = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".unified-device-simulator",
            "device-simulator.db");

        SimulatorDatabase.DefaultPath.Should().Be(expected);
    }

    [Fact]
    public void GetConnectionString_UsesGivenPath()
    {
        using var db = SqliteTestDatabase.Create();

        SimulatorDatabase.GetConnectionString(db.DatabasePath).Should().Contain(db.DatabasePath);
    }

    [Fact]
    public void GetConnectionString_RejectsBlankPath()
    {
        var act = () => SimulatorDatabase.GetConnectionString("  ");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Migration_CreatesAllTables()
    {
        using var db = SqliteTestDatabase.Create();

        var tables = db.TableNames();

        tables.Should().Contain(["AppSettings", "SimulatorProfiles", "ImportMarkers"]);
        // 認証基盤を同じ DB に載せる (#70 → #72)。
        tables.Should().Contain(["AspNetUsers", "AspNetRoles", "AspNetUserRoles", "AspNetUserClaims"]);
    }

    [Fact]
    public void Connection_HasWalAndForeignKeysEnabled()
    {
        using var db = SqliteTestDatabase.Create();

        // journal_mode は DB 自体に永続化する設定なので、初回接続で WAL へ切り替わっている。
        db.Scalar("PRAGMA journal_mode;").Should().Be("wal");
        db.Scalar("PRAGMA foreign_keys;").Should().Be(1L);
        db.Scalar("PRAGMA busy_timeout;").Should().Be(5000L);
    }

    [Fact]
    public void Migration_IsIdempotent()
    {
        using var db = SqliteTestDatabase.Create();

        var act = () => db.Migrate();

        act.Should().NotThrow();
        db.Scalar("SELECT COUNT(*) FROM AppSettings;").Should().Be(0L);
    }
}
