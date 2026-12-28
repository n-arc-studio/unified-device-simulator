using FluentAssertions;
using UnifiedDeviceSimulator.Data;
using UnifiedDeviceSimulator.Hosting;
using Xunit;
using IoFile = System.IO.File;
using IoPath = System.IO.Path;

namespace UnifiedDeviceSimulator.Tests.Persistence;

/// <summary>
/// <see cref="SettingsJsonImporter"/> のテスト (#70)。
/// 旧 <c>settings.json</c> を一度だけ SQLite へ取り込み、元ファイルは削除せず残すことを検証する。
/// </summary>
public class SettingsJsonImporterTests : IDisposable
{
    private readonly string _directory;

    public SettingsJsonImporterTests()
    {
        _directory = IoPath.Combine(IoPath.GetTempPath(), "uds-importer", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    private string SettingsPath => IoPath.Combine(_directory, "settings.json");

    [Fact]
    public async Task Import_WhenFileMissing_DoesNothing()
    {
        using var db = SqliteTestDatabase.Create();
        await using var context = db.CreateContext();

        var imported = await SettingsJsonImporter.ImportIfNeededAsync(context, SettingsPath);

        imported.Should().BeFalse();
        db.Settings.Get().RefreshIntervalMs.Should().Be(2000);
    }

    [Fact]
    public async Task Import_MovesLegacySettingsIntoDatabase()
    {
        IoFile.WriteAllText(SettingsPath, """
            {
              "autoRefresh": false,
              "refreshIntervalMs": 1234,
              "logBufferLimit": 4321,
              "restoreOnStartup": false,
              "restApiBaseUrl": "/api",
              "hubUrl": "/hubs/live",
              "logLevel": "Warning",
              "enabledProtocols": ["keyence"],
              "opcua": { "enabled": true, "port": 4841, "range": 77 }
            }
            """);
        using var db = SqliteTestDatabase.Create();
        await using var context = db.CreateContext();

        var imported = await SettingsJsonImporter.ImportIfNeededAsync(context, SettingsPath);

        imported.Should().BeTrue();

        var settings = db.Settings.Get();
        settings.AutoRefresh.Should().BeFalse();
        settings.RefreshIntervalMs.Should().Be(1234);
        settings.LogBufferLimit.Should().Be(4321);
        settings.RestoreOnStartup.Should().BeFalse();
        settings.LogLevel.Should().Be("Warning");
        settings.EnabledProtocols.Should().Equal("keyence");
        settings.OpcUa.Enabled.Should().BeTrue();
        settings.OpcUa.Port.Should().Be(4841);
        settings.OpcUa.Range.Should().Be(77);
    }

    [Fact]
    public async Task Import_RenamesSourceToMigrated()
    {
        IoFile.WriteAllText(SettingsPath, """{ "refreshIntervalMs": 1234 }""");
        using var db = SqliteTestDatabase.Create();
        await using var context = db.CreateContext();

        await SettingsJsonImporter.ImportIfNeededAsync(context, SettingsPath);

        IoFile.Exists(SettingsPath).Should().BeFalse();
        IoFile.Exists(SettingsPath + ".migrated").Should().BeTrue();
    }

    [Fact]
    public async Task Import_RunsOnlyOnce()
    {
        IoFile.WriteAllText(SettingsPath, """{ "refreshIntervalMs": 1234 }""");
        using var db = SqliteTestDatabase.Create();

        await using (var context = db.CreateContext())
        {
            (await SettingsJsonImporter.ImportIfNeededAsync(context, SettingsPath)).Should().BeTrue();
        }

        // 元ファイルを戻しても、マーカーがあるので二度目は走らない。
        IoFile.WriteAllText(SettingsPath, """{ "refreshIntervalMs": 9999 }""");
        await using var second = db.CreateContext();

        (await SettingsJsonImporter.ImportIfNeededAsync(second, SettingsPath)).Should().BeFalse();
        db.Settings.Get().RefreshIntervalMs.Should().Be(1234);
    }

    [Fact]
    public async Task Import_SkippedWhenSettingsRowAlreadyExists()
    {
        IoFile.WriteAllText(SettingsPath, """{ "refreshIntervalMs": 1234 }""");
        using var db = SqliteTestDatabase.Create();
        db.Settings.Set(new UiSettings { RefreshIntervalMs = 777 });
        await using var context = db.CreateContext();

        var imported = await SettingsJsonImporter.ImportIfNeededAsync(context, SettingsPath);

        imported.Should().BeFalse();
        db.Settings.Get().RefreshIntervalMs.Should().Be(777);
    }

    [Fact]
    public async Task Import_CorruptJson_KeepsDefaultsAndDoesNotThrow()
    {
        IoFile.WriteAllText(SettingsPath, "{ this is not json");
        using var db = SqliteTestDatabase.Create();
        await using var context = db.CreateContext();

        var imported = await SettingsJsonImporter.ImportIfNeededAsync(context, SettingsPath);

        // 破損 JSON で起動を止めない（旧ストアの方針を踏襲）。
        imported.Should().BeFalse();
        db.Settings.Get().RefreshIntervalMs.Should().Be(2000);
    }

    [Fact]
    public async Task Import_PartialJson_FillsMissingFieldsWithDefaults()
    {
        IoFile.WriteAllText(SettingsPath, """{ "refreshIntervalMs": 1234 }""");
        using var db = SqliteTestDatabase.Create();
        await using var context = db.CreateContext();

        (await SettingsJsonImporter.ImportIfNeededAsync(context, SettingsPath)).Should().BeTrue();

        var settings = db.Settings.Get();
        settings.RefreshIntervalMs.Should().Be(1234);
        settings.LogBufferLimit.Should().Be(5000);
        settings.AutoRefresh.Should().BeTrue();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // 一時ディレクトリの残骸は無視する。
        }
    }
}
