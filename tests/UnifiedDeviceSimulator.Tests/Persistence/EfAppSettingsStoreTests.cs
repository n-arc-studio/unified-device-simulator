using FluentAssertions;
using UnifiedDeviceSimulator.Data;
using UnifiedDeviceSimulator.Hosting;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Persistence;

/// <summary>
/// <see cref="EfAppSettingsStore"/> のテスト (#70)。
/// JSON ファイル時代の「読み込み → 全置換」を、1 行ドキュメント + 楽観同時実行トークンへ置き換えたことを検証する。
/// </summary>
public class EfAppSettingsStoreTests
{
    [Fact]
    public void Get_WhenNoRow_ReturnsDefaults()
    {
        using var db = SqliteTestDatabase.Create();

        var settings = db.Settings.Get();

        settings.AutoRefresh.Should().BeTrue();
        settings.RefreshIntervalMs.Should().Be(2000);
        settings.LogBufferLimit.Should().Be(5000);
        settings.EnabledProtocols.Should().Equal("mitsubishi", "omron");
        settings.Revision.Should().BeNull();
    }

    [Fact]
    public void Set_RoundTripsEveryField()
    {
        using var db = SqliteTestDatabase.Create();

        var saved = db.Settings.Set(new UiSettings
        {
            AutoRefresh = false,
            RefreshIntervalMs = 750,
            LogBufferLimit = 1200,
            RestoreOnStartup = false,
            RestApiBaseUrl = "http://localhost:5080/api",
            HubUrl = "/hubs/custom",
            LogLevel = "Debug",
            EnabledProtocols = ["keyence", "modbus"],
            OpcUa = new OpcUaSettings { Enabled = true, Port = 4841, Range = 42 },
        });

        saved.Revision.Should().NotBeNullOrWhiteSpace();

        var fetched = db.Settings.Get();
        fetched.AutoRefresh.Should().BeFalse();
        fetched.RefreshIntervalMs.Should().Be(750);
        fetched.LogBufferLimit.Should().Be(1200);
        fetched.RestoreOnStartup.Should().BeFalse();
        fetched.RestApiBaseUrl.Should().Be("http://localhost:5080/api");
        fetched.HubUrl.Should().Be("/hubs/custom");
        fetched.LogLevel.Should().Be("Debug");
        fetched.EnabledProtocols.Should().Equal("keyence", "modbus");
        fetched.OpcUa.Enabled.Should().BeTrue();
        fetched.OpcUa.Port.Should().Be(4841);
        fetched.OpcUa.Range.Should().Be(42);
    }

    [Fact]
    public void Set_PersistsAcrossStoreInstances()
    {
        using var db = SqliteTestDatabase.Create();
        db.Settings.Set(new UiSettings { RefreshIntervalMs = 333 });

        using var reopened = db.Reopen();

        reopened.Settings.Get().RefreshIntervalMs.Should().Be(333);
    }

    [Fact]
    public void Set_WithStaleRevision_ThrowsConcurrentUpdate()
    {
        using var db = SqliteTestDatabase.Create();
        var first = db.Settings.Set(new UiSettings { RefreshIntervalMs = 100 });

        // 別クライアントが先に保存する。
        using var other = db.Reopen();
        other.Settings.Set(new UiSettings { RefreshIntervalMs = 200 });

        // 古い revision を持ったまま保存しようとして、黙って上書きされないこと。
        var act = () => db.Settings.Set(new UiSettings
        {
            Revision = first.Revision,
            RefreshIntervalMs = 300,
        });

        act.Should().Throw<ConcurrentUpdateException>();
        db.Settings.Get().RefreshIntervalMs.Should().Be(200);
    }

    [Fact]
    public void Set_WithCurrentRevision_Succeeds()
    {
        using var db = SqliteTestDatabase.Create();
        var first = db.Settings.Set(new UiSettings { RefreshIntervalMs = 100 });

        var second = db.Settings.Set(new UiSettings
        {
            Revision = first.Revision,
            RefreshIntervalMs = 200,
        });

        second.RefreshIntervalMs.Should().Be(200);
        second.Revision.Should().NotBe(first.Revision);
    }

    [Fact]
    public void Set_WithoutRevision_Overwrites()
    {
        using var db = SqliteTestDatabase.Create();
        db.Settings.Set(new UiSettings { RefreshIntervalMs = 100 });

        // revision を送らないクライアント（旧 GUI・curl）は従来どおり上書きできる。
        using var other = db.Reopen();
        other.Settings.Set(new UiSettings { RefreshIntervalMs = 200 });

        db.Settings.Get().RefreshIntervalMs.Should().Be(200);
    }

    [Fact]
    public void Set_AcceptsQuotedAndWeakPrefixedRevision()
    {
        using var db = SqliteTestDatabase.Create();
        var first = db.Settings.Set(new UiSettings { RefreshIntervalMs = 100 });

        var quoted = db.Settings.Set(new UiSettings
        {
            Revision = $"\"{first.Revision}\"",
            RefreshIntervalMs = 200,
        });

        var weak = db.Settings.Set(new UiSettings
        {
            Revision = $"W/{quoted.Revision}",
            RefreshIntervalMs = 300,
        });

        weak.RefreshIntervalMs.Should().Be(300);
    }

    [Theory]
    [InlineData(0, 5000, "更新間隔")]
    [InlineData(1000, 0, "ログバッファ上限")]
    public void Set_OutOfRangeValues_ThrowsArgumentOutOfRange(int refreshIntervalMs, int logBufferLimit, string keyword)
    {
        using var db = SqliteTestDatabase.Create();

        var act = () => db.Settings.Set(new UiSettings
        {
            RefreshIntervalMs = refreshIntervalMs,
            LogBufferLimit = logBufferLimit,
        });

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage($"*{keyword}*");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Set_OpcUaPortOutOfRange_ThrowsArgumentOutOfRange(int port)
    {
        using var db = SqliteTestDatabase.Create();

        var act = () => db.Settings.Set(new UiSettings { OpcUa = new OpcUaSettings { Port = port } });

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*OPC UA ポート*");
    }

    [Fact]
    public void Set_OpcUaRangeBelowOne_ThrowsArgumentOutOfRange()
    {
        using var db = SqliteTestDatabase.Create();

        var act = () => db.Settings.Set(new UiSettings { OpcUa = new OpcUaSettings { Range = 0 } });

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*公開アドレス数*");
    }

    [Fact]
    public void Reset_RestoresDefaults()
    {
        using var db = SqliteTestDatabase.Create();
        db.Settings.Set(new UiSettings { AutoRefresh = false, RefreshIntervalMs = 300, EnabledProtocols = ["modbus"] });

        var reset = db.Settings.Reset();

        reset.AutoRefresh.Should().BeTrue();
        reset.RefreshIntervalMs.Should().Be(2000);
        reset.LogBufferLimit.Should().Be(5000);
        reset.EnabledProtocols.Should().Equal("mitsubishi", "omron");
    }
}
