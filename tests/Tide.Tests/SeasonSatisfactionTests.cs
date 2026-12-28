using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class SeasonSatisfactionTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Fact]
    public void SevenDayNetIncludesRegularSupplyAndSowingOnSameDay()
    {
        var s = new CampaignSession(Sc, Sc.Select("grain-first"));
        s.StepTo(65);
        var days = s.World.RecentSatisfaction();
        Assert.Equal(Enumerable.Range(59, 7), days.Select(x => x.Day));
        Assert.Equal(.35m, days.Sum(x => x.Supply));
        Assert.Equal(-4m, days[^1].Sowing);
        Assert.Equal(-3.95m, s.World.LastSatisfactionChange);
        Assert.Equal(-3.65m, days[^1].After - days[0].Before);
        Assert.Equal(s.History.Single(r => r.Day == 58).Satisfaction, days[0].Before);
        days[0] = days[^1];
        Assert.Equal(59, s.World.RecentSatisfaction()[0].Day);
    }

    [Fact]
    public void PowerAndTrafficAreBothChargedOnlyOnFailureDay()
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-escort"));
        s.StepTo(60);
        s.Submit(CommandEnvelope.Policy(s.NextRequestId(), new(Power: 0)), s.CurrentRevision);
        var report = s.Step();
        var d = s.World.RecentSatisfaction()[^1];
        Assert.Equal(0, d.Supply);
        Assert.Equal(-3m, d.CivilPower);
        Assert.Equal(-2m * report.FuelGap / report.FuelDemand, d.Traffic);
        Assert.Equal(d.After, report.Satisfaction);
    }

    [Fact]
    public void RecoveryAndReloadKeepExactlyOneReturnBonus()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-stay"));
        s.StepTo(45);
        var json = JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var copy = CampaignSession.FromSessionSnapshot(Sc, JsonSerializer.Deserialize<SessionSnapshot>(json, Scenario.JsonOptions)!);
        Assert.Equal(s.World.RecentSatisfaction(), copy.World.RecentSatisfaction());
        Assert.Equal(s.World.LastSatisfactionChange, copy.World.LastSatisfactionChange);
        Assert.Equal(2m, copy.World.RecentSatisfaction().Single(x => x.Day == 43).Rescue);
        copy.StepTo(50);
        Assert.Equal(0m, copy.World.RecentSatisfaction().Sum(x => x.Rescue));
    }

    [Fact]
    public void LegacyScoresStartNewHistoryAndInconsistentSnapshotsFail()
    {
        var s = new CampaignSession(Sc, Sc.Select("grain-first"));
        s.StepTo(65);
        var snap = s.CaptureSessionSnapshot();
        var old = snap with { World = snap.World with { RecentSatisfaction = null } };
        var copy = CampaignSession.FromSessionSnapshot(Sc, old);
        Assert.Empty(copy.World.RecentSatisfaction());
        copy.Step();
        Assert.Equal(66, Assert.Single(copy.World.RecentSatisfaction()).Day);
        var days = snap.World.RecentSatisfaction!;
        days[^1] = days[^1] with { Sowing = 0 };
        Assert.Throws<InvalidDataException>(() => CampaignSession.FromSessionSnapshot(Sc, snap));
    }
}
