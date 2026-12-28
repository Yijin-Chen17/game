using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class SeasonSupplyTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology Map = TheaterTopology.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    [Fact]
    public void ThirtyDaysAreNotCollapsedToTheSingleClassicPenalty()
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-escort"));
        s.StepTo(90);
        Assert.Equal(30, s.History.Count(d => d.FuelGap > 0));
        s.EnterGrandCampaignMode(Map);
        Assert.Equal(1, s.GrandCampaign!.TotalShortageDays);
        Assert.Equal(new GrandSupplyRecord(30, 0), GrandSupplyRecord.Read(s.World, s.GrandCampaign));
        var ep = NarrativeLore.BuildGrandEpilogue(s);
        Assert.Equal(30, ep.ShortageDays);
        Assert.Contains("基础交通 30 日", ep.Chapters[0]);
        Assert.Contains("续局缺油 0 日", ep.Chapters[1]);
    }

    [Fact]
    public void ContinuationCountsOnlyNewFuelFailuresAfterReload()
    {
        var s = Interrupted();
        s.StepTo(90);
        s.EnterGrandCampaignMode(Map);
        var snap = s.CaptureSessionSnapshot();
        s = CampaignSession.FromSessionSnapshot(Sc, snap with
        {
            GrandCampaign = snap.GrandCampaign! with { Fuel = 0 },
            TheaterDirective = s.TheaterDirective with { BlockedZones = ["SS"] }
        });
        s.AdvanceGrandCampaignDays(Map, 7);
        var gc = s.GrandCampaign!;
        int actual = gc.RecentCivilLedger!.Count(p => p.StoredFuel > p.PlannedFuel);
        Assert.Equal(7, actual);
        Assert.Equal(new GrandSupplyRecord(1, actual), GrandSupplyRecord.Read(s.World, gc));
        var ep = NarrativeLore.BuildGrandEpilogue(s);
        Assert.Equal(8, ep.ShortageDays);
        Assert.Contains("民电 1 日、基础交通 0 日", ep.Chapters[0]);
        Assert.Contains("续局缺油 7 日", ep.Chapters[1]);
    }

    [Fact]
    public void LegacyFirstGapCannotBePresentedAsOneDayOrPerfectSupply()
    {
        var s = Interrupted();
        s.StepTo(90);
        s.EnterGrandCampaignMode(Map);
        var snap = s.CaptureSessionSnapshot();
        var old = CampaignSession.FromSessionSnapshot(Sc, snap with { World = snap.World with { SupplyFailures = null } });
        var ep = NarrativeLore.BuildGrandEpilogue(old);
        Assert.Null(ep.ShortageDays);
        Assert.Contains("旧档", ep.Chapters[0]);
        Assert.Contains("记录不全", ep.Chapters[1]);
        Assert.DoesNotContain("零断供", ep.Headline);
    }

    private static CampaignSession Interrupted()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(9);
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(CommandEnvelope.Policy(s.NextRequestId(), new(Power: 0)), s.CurrentRevision).Status);
        s.Step();
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(CommandEnvelope.Policy(s.NextRequestId(), new()), s.CurrentRevision).Status);
        s.StepTo(38);
        return s;
    }

    [Fact]
    public void ActualSaveAndReloadKeepsRecoveredPowerOutageAsOneDay()
    {
        var s = Interrupted();
        string path = Path.Combine(Path.GetTempPath(), $"tide_season_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(path, s, "首季保供间断");
            var loaded = SaveStore.Load(path, Sc).Session;
            loaded.StepTo(90);
            s.StepTo(90);
            var e = ScenarioEvents.BuildEpilogue(loaded);
            Assert.Equal(89, e.SuppliedDays);
            Assert.Equal(10, e.FirstSupplyGapDay);
            Assert.Equal(0, e.TotalFuelGap);
            Assert.Contains("民电", e.Headline);
            Assert.Equal(6, e.RecommendedRetryDay);
            Assert.Equal(ScenarioEvents.BuildEpilogue(s).SuppliedDays, e.SuppliedDays);
            Assert.Equal(s.History.Count(d => d.CivilGap == 0 && d.FuelGap == 0 && d.GrainGap == 0), e.SuppliedDays);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void CheckpointKeepsOnlyFailuresThatHappenedBeforeTheFork()
    {
        var s = Interrupted();
        var past = s.ForkBranch(2, "before", 6);
        var later = s.ForkBranch(3, "after", 29);
        past.StepTo(90);
        later.StepTo(90);
        Assert.Equal(90, ScenarioEvents.BuildEpilogue(past).SuppliedDays);
        Assert.Equal(89, ScenarioEvents.BuildEpilogue(later).SuppliedDays);
    }

    [Fact]
    public void OverlappingOutagesCountOnce()
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-escort"));
        s.StepTo(60);
        s.Submit(CommandEnvelope.Policy(s.NextRequestId(), new(Power: 0)), s.CurrentRevision);
        var report = s.Step();
        Assert.True(report.CivilGap > 0 && report.FuelGap > 0);
        Assert.Equal(1, s.World.SupplyFailures!.Days);
        Assert.Equal(1, s.World.SupplyFailures.PowerDays);
        Assert.Equal(1, s.World.SupplyFailures.FuelDays);
        Assert.Equal(60, ScenarioEvents.BuildEpilogue(s).SuppliedDays);
    }

    [Fact]
    public void OldShapeWithKnownFirstFailureDoesNotInventTheRemainingDays()
    {
        var s = Interrupted();
        var snap = s.CaptureSessionSnapshot();
        var old = snap with
        {
            World = snap.World with { SupplyFailures = null },
            Checkpoints = snap.Checkpoints.Select(c => c with { World = c.World with { SupplyFailures = null } }).ToArray()
        };
        var json = JsonSerializer.Serialize(old, Scenario.JsonOptions);
        Assert.DoesNotContain("supplyFailures", json);
        var restored = CampaignSession.FromSessionSnapshot(Sc, JsonSerializer.Deserialize<SessionSnapshot>(json, Scenario.JsonOptions)!);
        restored.StepTo(90);
        var e = ScenarioEvents.BuildEpilogue(restored);
        Assert.Null(e.SuppliedDays);
        Assert.Equal(10, e.FirstSupplyGapDay);
        Assert.Contains("旧档", e.CausalFindings[0]);
    }
}
