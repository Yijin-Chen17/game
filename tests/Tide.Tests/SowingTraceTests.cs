using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class SowingTraceTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Theory]
    [InlineData(0, 1000, 2000, 0, 64)]
    [InlineData(500, 500, 1500, 500, 65)]
    [InlineData(1000, 0, 1000, 1000, 65)]
    public void TraceMatchesLedgerIncludingPartialLoads(int extra, int sent, int ready, int late, int arrival)
    {
        var s = new CampaignSession(Sc, Sc.Select("grain-first") with { ExtraGrain = extra });
        s.StepTo(90);
        var t = s.World.Sowing!;
        Assert.Equal(2000, t.Reserved);
        Assert.Equal(60 + extra, t.OpposingGrain);
        Assert.Equal(sent, t.PortSent);
        Assert.Equal(1060, t.TrackUsed);
        Assert.Equal(ready, t.ReadyBySowing);
        Assert.Equal(late, t.Late);
        Assert.Equal(arrival, t.LastArrival);
        int Received(DayReport d) => d.Entries.Where(e => e.Phase == Phase.Arrival && e.Site == "A" && e.Item == Cargo.Fuel).Sum(e => e.Change);
        Assert.Equal(t.ReadyBySowing, s.History.Where(d => d.Day < 65).Sum(Received));
        Assert.Equal(t.Late, s.History.Where(d => d.Day >= 65).Sum(Received));
        var e = ScenarioEvents.BuildEpilogue(s);
        Assert.Equal(ready, e.PlantedFuel);
        Assert.Equal(late > 0, e.Headline.Contains("晚了一天"));
        if (late > 0) Assert.Contains($"−{Sc.Rules.SowingPenalty(ready):F2}", e.CausalFindings[1]);
    }

    [Fact]
    public void ClosedTrackDoesNotClaimAFullTrainOrLateDelivery()
    {
        var s = new CampaignSession(Sc, Sc.Select("grain-first"));
        s.StepTo(60);
        s.Submit(CommandEnvelope.Policy(s.NextRequestId(), new(Closed: ["SA"])), s.CurrentRevision);
        s.StepTo(65);
        s.Submit(CommandEnvelope.Policy(s.NextRequestId(), new()), s.CurrentRevision);
        s.StepTo(90);
        Assert.Equal(new SowingTrace(2000), s.World.Sowing);
        var e = ScenarioEvents.BuildEpilogue(s);
        Assert.DoesNotContain("晚了一天", e.Headline);
        Assert.Contains("主干停运", e.CausalFindings[1]);
        Assert.Contains("主干停运", e.BaizeAdvice);
    }

    [Fact]
    public void SnapshotBetweenDeliveriesRetainsEvidenceButEarlierForkDoesNot()
    {
        var s = new CampaignSession(Sc, Sc.Select("grain-first"));
        s.StepTo(64);
        var json = JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var loaded = CampaignSession.FromSessionSnapshot(Sc, JsonSerializer.Deserialize<SessionSnapshot>(json, Scenario.JsonOptions)!);
        loaded.StepTo(90);
        s.StepTo(90);
        Assert.Equal(s.World.Sowing, loaded.World.Sowing);
        var branch = loaded.ForkBranch(2, "春播优先", 60);
        Assert.Null(branch.World.Sowing);
        branch.Submit(CommandEnvelope.Sowing(branch.NextRequestId(), null, false, 0), branch.CurrentRevision);
        branch.StepTo(90);
        Assert.Equal(0, branch.World.Sowing!.Late);
        Assert.Equal(1000, loaded.World.Sowing!.Late);
    }

    [Fact]
    public void LegacyGameDoesNotRecreateMissingArrivalsFromOrders()
    {
        var s = new CampaignSession(Sc, Sc.Select("grain-first"));
        s.StepTo(64);
        var snap = s.CaptureSessionSnapshot();
        var loaded = CampaignSession.FromSessionSnapshot(Sc, snap with { World = snap.World with { Sowing = null } });
        loaded.StepTo(90);
        var e = ScenarioEvents.BuildEpilogue(loaded);
        Assert.Null(loaded.World.Sowing);
        Assert.Contains("旧档", e.CausalFindings[1]);
        Assert.DoesNotContain("晚了一天", e.Headline);
        Assert.Equal(50, e.SowingPercent);
    }
}
