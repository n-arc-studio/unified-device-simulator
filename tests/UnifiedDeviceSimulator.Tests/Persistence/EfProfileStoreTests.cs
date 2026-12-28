using FluentAssertions;
using UnifiedDeviceSimulator.Hosting;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Persistence;

/// <summary>
/// <see cref="EfProfileStore"/> のテスト (#70)。
/// ブラウザの localStorage からサーバー側へ移すシミュレータ構成の一覧置換 semantics を検証する。
/// </summary>
public class EfProfileStoreTests
{
    private static SimulatorProfile Profile(string id, string protocol = "mitsubishi", int? tcp = 5000) => new()
    {
        Id = id,
        Protocol = protocol,
        Series = "QJ71E71_Binary_Station1",
        Tcp = tcp,
    };

    [Fact]
    public void Get_WhenEmpty_ReturnsEmptyList()
    {
        using var db = SqliteTestDatabase.Create();

        db.Profiles.Get().Should().BeEmpty();
    }

    [Fact]
    public void Set_PersistsAndPreservesOrder()
    {
        using var db = SqliteTestDatabase.Create();

        var saved = db.Profiles.Set([Profile("c"), Profile("a"), Profile("b", "omron")]);

        saved.Select(p => p.Id).Should().Equal("c", "a", "b");
        saved.Select(p => p.Position).Should().Equal(0, 1, 2);

        using var reopened = db.Reopen();
        reopened.Profiles.Get().Select(p => p.Id).Should().Equal("c", "a", "b");
    }

    [Fact]
    public void Set_ReplacesTheWholeList()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("keep"), Profile("drop")]);

        var saved = db.Profiles.Set([Profile("new")]);

        saved.Select(p => p.Id).Should().Equal("new");
        db.Profiles.Get().Select(p => p.Id).Should().Equal("new");
    }

    [Fact]
    public void Set_WithEmptyList_Clears()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);

        db.Profiles.Set([]).Should().BeEmpty();
        db.Profiles.Get().Should().BeEmpty();
    }

    [Fact]
    public void Set_WithTheSameIdsTwice_UpdatesInPlace()
    {
        // 一覧ごと置換を「全削除 + 全追加」で実装すると、同一 ID の DELETE より先に
        // INSERT が走って主キー制約で失敗する。フロントは毎回一覧全体を PUT するため、
        // 変更の無い行を再送するこの経路が最も通る。
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a"), Profile("b", "omron")]);

        var saved = db.Profiles.Set([Profile("a", tcp: 5001), Profile("b", "omron")]);

        saved.Select(p => p.Id).Should().Equal("a", "b");
        saved.Single(p => p.Id == "a").Tcp.Should().Be(5001);
        db.Profiles.Get().Select(p => p.Id).Should().Equal("a", "b");
    }

    [Fact]
    public void Reset_RestoresTheDefaultProfiles()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a"), Profile("b")]);

        var saved = db.Profiles.Reset();

        saved.Select(p => p.Id).Should().Equal("p-mitsubishi", "p-omron");
        saved[0].Protocol.Should().Be("mitsubishi");
        saved[0].Series.Should().Be("QJ71E71_Binary_Station1");
        saved[0].Tcp.Should().Be(5000);
        saved[0].Udp.Should().BeNull();
        saved[1].Protocol.Should().Be("omron");
        saved[1].Tcp.Should().Be(9600);
        saved[1].Udp.Should().Be(9600);

        using var reopened = db.Reopen();
        reopened.Profiles.Get().Select(p => p.Id).Should().Equal("p-mitsubishi", "p-omron");
    }

    [Fact]
    public void Reset_OnEmptyStore_StillSeedsDefaults()
    {
        using var db = SqliteTestDatabase.Create();

        db.Profiles.Reset().Select(p => p.Id).Should().Equal("p-mitsubishi", "p-omron");
    }

    [Fact]
    public void Set_WithDuplicateId_ThrowsArgumentException()
    {
        using var db = SqliteTestDatabase.Create();

        var act = () => db.Profiles.Set([Profile("dup"), Profile("dup")]);

        act.Should().Throw<ArgumentException>().WithMessage("*重複*");
        db.Profiles.Get().Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Set_WithBlankId_ThrowsArgumentException(string id)
    {
        using var db = SqliteTestDatabase.Create();

        var act = () => db.Profiles.Set([Profile(id)]);

        act.Should().Throw<ArgumentException>().WithMessage("*ID*");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Set_TcpPortOutOfRange_ThrowsArgumentOutOfRange(int tcp)
    {
        using var db = SqliteTestDatabase.Create();

        var act = () => db.Profiles.Set([Profile("a", tcp: tcp)]);

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*TCP ポート*");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Set_UdpPortOutOfRange_ThrowsArgumentOutOfRange(int udp)
    {
        using var db = SqliteTestDatabase.Create();

        var act = () => db.Profiles.Set([new SimulatorProfile { Id = "a", Protocol = "modbus", Udp = udp }]);

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*UDP ポート*");
    }

    [Fact]
    public void Set_NullProfiles_Throws()
    {
        using var db = SqliteTestDatabase.Create();

        var act = () => db.Profiles.Set(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
