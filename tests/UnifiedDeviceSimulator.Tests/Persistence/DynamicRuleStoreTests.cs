using FluentAssertions;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Hosting;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Persistence;

/// <summary>
/// 構成に保存する値の自動変化ルール (<see cref="IProfileStore.GetDynamics"/> ほか) のテスト (#76)。
/// GUI で組んだ挙動設定はシミュレータを止めても残り、再起動・別端末をまたいで同じになるべきなので、
/// 「保存される」「停止中でも読める」「構成を消せば一緒に消える」をここで押さえる。
/// </summary>
public class DynamicRuleStoreTests
{
    private static SimulatorProfile Profile(string id, string protocol = "mitsubishi", int? tcp = 5000) => new()
    {
        Id = id,
        Protocol = protocol,
        Series = "QJ71E71_Binary_Station1",
        Tcp = tcp,
    };

    private static DynamicValueRule Rule(
        string id,
        string type = "D",
        int address = 100,
        string mode = DynamicValueModes.Increment) => new()
        {
            Id = id,
            Type = type,
            Address = address,
            Mode = mode,
            IntervalMs = 250,
            Step = 3,
            Min = 10,
            Max = 90,
            Wrap = false,
        };

    [Fact]
    public void GetDynamics_WhenProfileMissing_ReturnsNull()
    {
        using var db = SqliteTestDatabase.Create();

        db.Profiles.GetDynamics("nope").Should().BeNull();
    }

    [Fact]
    public void GetDynamics_WhenProfileHasNoRules_ReturnsEmptyList()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);

        db.Profiles.GetDynamics("a").Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void ReplaceDynamics_RoundTripsEverySetting()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);

        var saved = db.Profiles.ReplaceDynamics("a", new[]
        {
            new DynamicValueRule
            {
                Id = "flow",
                Type = "D",
                Address = 120,
                Mode = DynamicValueModes.Sine,
                IntervalMs = 500,
                Step = 0.5,
                Min = -20,
                Max = 120.5,
                Wrap = false,
                Format = DynamicValueFormats.Float,
                Size = 2,
                ByteOrder = DynamicValueByteOrders.BigEndian,
                Values = [1.5, 2.5],
                PeriodMs = 8_000,
                Initial = 7.25,
                Enabled = false,
            },
        });

        saved.Should().NotBeNull();
        var rule = saved!.Single();
        rule.Id.Should().Be("flow");
        rule.Type.Should().Be("D");
        rule.Address.Should().Be(120);
        rule.Mode.Should().Be(DynamicValueModes.Sine);
        rule.IntervalMs.Should().Be(500);
        rule.Step.Should().Be(0.5);
        rule.Min.Should().Be(-20);
        rule.Max.Should().Be(120.5);
        rule.Wrap.Should().BeFalse();
        rule.Format.Should().Be(DynamicValueFormats.Float);
        rule.Size.Should().Be(2);
        rule.ByteOrder.Should().Be(DynamicValueByteOrders.BigEndian);
        rule.Values.Should().Equal(1.5, 2.5);
        rule.PeriodMs.Should().Be(8_000);
        rule.Initial.Should().Be(7.25);
        rule.Enabled.Should().BeFalse();

        using var reopened = db.Reopen();
        var again = reopened.Profiles.GetDynamics("a")!.Single();
        again.ByteOrder.Should().Be(DynamicValueByteOrders.BigEndian);
        again.Initial.Should().Be(7.25);
        again.Values.Should().Equal(1.5, 2.5);
    }

    [Fact]
    public void ReplaceDynamics_PreservesTheGivenOrder()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);

        db.Profiles.ReplaceDynamics("a", [Rule("z"), Rule("m"), Rule("b")]);

        db.Profiles.GetDynamics("a")!.Select(r => r.Id).Should().Equal("z", "m", "b");
    }

    [Fact]
    public void ReplaceDynamics_WithTheSameIdsTwice_UpdatesInPlace()
    {
        // 画面は 1 件編集するたびに一覧全体を PUT する。既存 ID を再送する経路が
        // 主キー制約で落ちないことを押さえる (#70 の構成一覧と同じ事情)。
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);
        db.Profiles.ReplaceDynamics("a", [Rule("keep"), Rule("drop")]);

        var saved = db.Profiles.ReplaceDynamics("a", [Rule("keep", address: 777)])!;

        saved.Select(r => r.Id).Should().Equal("keep");
        saved.Single(r => r.Id == "keep").Address.Should().Be(777);
        db.Profiles.GetDynamics("a")!.Select(r => r.Id).Should().Equal("keep");
    }

    [Fact]
    public void ReplaceDynamics_WhenProfileMissing_ReturnsNull()
    {
        using var db = SqliteTestDatabase.Create();

        db.Profiles.ReplaceDynamics("nope", [Rule("x")]).Should().BeNull();
        db.Profiles.GetDynamics("nope").Should().BeNull();
    }

    [Fact]
    public void ReplaceDynamics_DuplicateRuleId_ThrowsArgumentException()
    {
        // 同一 ID を並べて保存できると、起動時にどちらが勝つ決定的でない。
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);

        var act = () => db.Profiles.ReplaceDynamics("a", [Rule("dup"), Rule("dup", address: 200)]);

        act.Should().Throw<ArgumentException>().WithMessage("*重複*");
        db.Profiles.GetDynamics("a").Should().BeEmpty();
    }

    [Fact]
    public void ReplaceDynamics_RulesWithoutId_UseTypeAndAddressAsKey()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);

        var saved = db.Profiles.ReplaceDynamics("a", [new DynamicValueRule { Type = "d", Address = 321 }]);

        saved!.Single().Id.Should().Be("D321");
        db.Profiles.GetDynamics("a")!.Single().Id.Should().Be("D321");
    }

    [Fact]
    public void SetDynamicEnabled_TogglesThePersistedRow()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);
        db.Profiles.ReplaceDynamics("a", [Rule("on"), Rule("off")]);

        db.Profiles.SetDynamicEnabled("a", "on", false).Should().Be(DynamicRuleOutcome.Updated);

        using var reopened = db.Reopen();
        reopened.Profiles.GetDynamics("a")!.Single(r => r.Id == "on").Enabled.Should().BeFalse();
        reopened.Profiles.GetDynamics("a")!.Single(r => r.Id == "off").Enabled.Should().BeTrue();
    }

    [Fact]
    public void SetDynamicEnabled_UnknownProfileOrRule_IsReportedApart()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);
        db.Profiles.ReplaceDynamics("a", [Rule("known")]);

        db.Profiles.SetDynamicEnabled("nope", "known", false).Should().Be(DynamicRuleOutcome.ProfileNotFound);
        db.Profiles.SetDynamicEnabled("a", "ghost", false).Should().Be(DynamicRuleOutcome.RuleNotFound);
    }

    [Fact]
    public void RemoveDynamic_RemovesOnlyTheRequestedRule()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);
        db.Profiles.ReplaceDynamics("a", [Rule("one"), Rule("two")]);

        db.Profiles.RemoveDynamic("a", "one").Should().Be(DynamicRuleOutcome.Updated);

        using var reopened = db.Reopen();
        reopened.Profiles.GetDynamics("a")!.Select(r => r.Id).Should().Equal("two");
    }

    [Fact]
    public void RemoveDynamic_UnknownProfileOrRule_IsReportedApart()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a")]);
        db.Profiles.ReplaceDynamics("a", [Rule("known")]);

        db.Profiles.RemoveDynamic("nope", "known").Should().Be(DynamicRuleOutcome.ProfileNotFound);
        db.Profiles.RemoveDynamic("a", "ghost").Should().Be(DynamicRuleOutcome.RuleNotFound);
    }

    [Fact]
    public void RemovingProfile_CascadesItsRules()
    {
        // 孤児ルールは画面に出ないまま走り得るため、構成を消したら挙動設定も残さない。
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("gone"), Profile("stays")]);
        db.Profiles.ReplaceDynamics("gone", [Rule("x")]);
        db.Profiles.ReplaceDynamics("stays", [Rule("y")]);

        db.Profiles.Set([Profile("stays")]);

        db.Profiles.GetDynamics("gone").Should().BeNull();
        db.Profiles.GetDynamics("stays")!.Select(r => r.Id).Should().Equal("y");
    }

    [Fact]
    public void Rules_AreScopedToTheirOwnProfile()
    {
        using var db = SqliteTestDatabase.Create();
        db.Profiles.Set([Profile("a"), Profile("b")]);
        db.Profiles.ReplaceDynamics("a", [Rule("only-a")]);

        db.Profiles.GetDynamics("b").Should().BeEmpty();
        db.Profiles.ReplaceDynamics("b", [Rule("only-a", address: 500)]);

        db.Profiles.GetDynamics("a")!.Single().Address.Should().Be(100);
        db.Profiles.GetDynamics("b")!.Single().Address.Should().Be(500);
    }
}
