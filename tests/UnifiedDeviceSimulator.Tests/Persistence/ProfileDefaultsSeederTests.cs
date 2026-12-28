using FluentAssertions;
using UnifiedDeviceSimulator.Data;
using UnifiedDeviceSimulator.Hosting;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Persistence;

/// <summary>
/// <see cref="ProfileDefaultsSeeder"/> のテスト (#71)。
/// 「DB が空」と「意図的に空」を区別しないと、全削除するたびに既定構成が復活してしまう。
/// </summary>
public class ProfileDefaultsSeederTests
{
    [Fact]
    public async Task SeedIfNeeded_EmptyDatabase_InsertsDefaultsOnce()
    {
        await using var db = SqliteTestDatabase.Create();

        await using (var context = db.CreateContext())
        {
            (await ProfileDefaultsSeeder.SeedIfNeededAsync(context)).Should().BeTrue();
        }

        db.Profiles.Get().Select(p => p.Id).Should().Equal("p-mitsubishi", "p-omron");

        await using (var context = db.CreateContext())
        {
            (await ProfileDefaultsSeeder.SeedIfNeededAsync(context)).Should().BeFalse();
        }

        db.Profiles.Get().Should().HaveCount(2);
    }

    [Fact]
    public async Task SeedIfNeeded_DatabaseAlreadyHoldingProfiles_DoesNothing()
    {
        await using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([new SimulatorProfile { Id = "only", Protocol = "modbus", Tcp = 502 }]);

        await using var context = db.CreateContext();

        (await ProfileDefaultsSeeder.SeedIfNeededAsync(context)).Should().BeFalse();
        db.Profiles.Get().Select(p => p.Id).Should().Equal("only");
    }

    [Fact]
    public async Task SeedIfNeeded_AfterTheUserDeletedEverything_DoesNotBringDefaultsBack()
    {
        // 初回投入後にユーザーが全削除した場合、再起動でも既定構成を戻さない。
        await using var db = SqliteTestDatabase.Create();
        await using (var context = db.CreateContext())
        {
            await ProfileDefaultsSeeder.SeedIfNeededAsync(context);
        }

        db.Profiles.Set([]);

        await using (var context = db.CreateContext())
        {
            (await ProfileDefaultsSeeder.SeedIfNeededAsync(context)).Should().BeFalse();
        }

        db.Profiles.Get().Should().BeEmpty();
    }
}
