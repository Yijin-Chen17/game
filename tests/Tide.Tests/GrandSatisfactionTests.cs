using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class GrandSatisfactionTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private static readonly TheaterTopology Map = TheaterTopology.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    private static CampaignSession Begin()
    {
        var session = new CampaignSession(Sc, Sc.Select("port-escort"));
        session.StepTo(90);
        session.EnterGrandCampaignMode(Map);
        return session;
    }

    [Fact]
    public void UrbanCompletionAndWeeklyReviewReconcileWithDailyClosings()
    {
        var s = Begin();
        Assert.Equal(ReceiptStatus.Accepted, s.StartNationalProject("proj_urban_grid").Status);
        s.AdvanceGrandCampaignDays(Map, 90);
        var g = s.GrandCampaign!;
        var score = GrandSatisfaction.Read(g)!;
        Assert.Equal(174, score.StartDay);
        Assert.Equal(175, score.Review!.Day);
        Assert.Equal(300, score.Construction);
        Assert.Equal(300, score.LatestNet);
        Assert.Equal(0, score.BetweenDays);
        Assert.Equal(g.SatisfactionPermille, score.Opening + score.Weekly + score.Construction);
        Assert.Equal(g.RecentCivilLedger!.TakeLast(7).Select(d => d.SatisfactionPermille), g.RecentScores!.Select(d => d.Closing));
        string json = JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var loaded = CampaignSession.FromSessionSnapshot(Sc, JsonSerializer.Deserialize<SessionSnapshot>(json, Scenario.JsonOptions)!);
        Assert.Equal(score, GrandSatisfaction.Read(loaded.GrandCampaign!));
    }

    [Fact]
    public void ImmediateProjectDoesNotOverwriteYesterdayOrApplyTwice()
    {
        var s = Begin();
        var g = GrandCampaignEngine.AdvanceDays(s.GrandCampaign!, s, Map, 3);
        var ready = g with { Treasury = 20000, Goods = 3000 };
        var (built, _) = GrandCampaignEngine.ApplyProject(ready, "proj_uhv_grid");
        Assert.Equal(200, GrandSatisfaction.Read(built)!.BetweenDays);
        Assert.Equal(g.RecentScores, built.RecentScores);
        var tomorrow = GrandCampaignEngine.AdvanceDays(built, s, Map, 1);
        Assert.Equal(200, GrandSatisfaction.Read(tomorrow)!.BetweenDays);
        Assert.Equal(0, GrandSatisfaction.Read(tomorrow)!.LatestNet);
        var later = GrandCampaignEngine.AdvanceDays(tomorrow, s, Map, 7);
        Assert.Equal(0, GrandSatisfaction.Read(later)!.BetweenDays);
    }

    [Fact]
    public void WeeklyLimitUsesClippedActualChangeAndNeverInventsATarget()
    {
        // An active line supplies all four units even at zero opening stock.
        // Before the late project starts, two units are genuinely unavailable.
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(CommandEnvelope.GovernanceOrder(s.NextRequestId(),
            new(SupplyPresetId: "domestic_late")), s.CurrentRevision).Status);
        s.StepTo(90);
        s.EnterGrandCampaignMode(Map);
        var g = s.GrandCampaign! with { SatisfactionPermille = 1510, ControlUnits = 0 };
        var next = GrandCampaignEngine.AdvanceDays(g, s, Map, 1);
        var score = GrandSatisfaction.Read(next)!;
        Assert.Null(score.Review!.Target);
        Assert.Equal(0, next.ControlUnits);
        Assert.Equal(2, GrandStorageMovement.Unmet(next.LastFlow.ControlDelta, next.LastFlow.StoredControlDelta));
        Assert.True(score.Review.EmptyControl);
        Assert.Equal(-10, score.Weekly);
        Assert.Equal(1500, next.SatisfactionPermille);
    }

    [Fact]
    public void TruncatedOrMissingSeriesNeverInfersChangesFromStock()
    {
        var s = Begin();
        var g = GrandCampaignEngine.AdvanceDays(s.GrandCampaign!, s, Map, 10);
        Assert.Null(GrandSatisfaction.Read(g with { RecentScores = null }));
        var bad = g with { RecentScores = g.RecentScores![..^1] };
        Assert.Null(GrandSatisfaction.Read(bad));
        Assert.Equal(1, GrandSatisfaction.Read(GrandCampaignEngine.AdvanceDays(bad, s, Map, 1))!.Count);
    }
}
