using Tide.Sim;

namespace Tide.Tests;

public class GrandSupplyBoundaryTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private static readonly TheaterTopology Map = TheaterTopology.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    private static CampaignSession Start()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.Submit(CommandEnvelope.GovernanceOrder(s.NextRequestId(), new(SupplyPresetId: "domestic_late")), s.CurrentRevision);
        s.StepTo(90);
        s.EnterGrandCampaignMode(Map);
        var snap = s.CaptureSessionSnapshot();
        return CampaignSession.FromSessionSnapshot(Sc, snap with
        {
            TheaterDirective = s.TheaterDirective with { BlockedZones = ["SS"] }
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    public void OnlyUnfilledDemandCountsAsFailedSupply(int surplus)
    {
        var s = Start();
        var g = s.GrandCampaign!;
        var probe = GrandCampaignEngine.AdvanceDays(g, s, Map, 1);
        int need = -probe.LastFlow.FuelDelta;
        Assert.True(need > 0);
        var result = GrandCampaignEngine.AdvanceDays(g with { Fuel = need + surplus }, s, Map, 1);
        Assert.Equal(Math.Max(0, surplus), result.Fuel);
        var d = Assert.Single(result.RecentCivilLedger!);
        Assert.Equal(Math.Max(0, -surplus), GrandStorageMovement.Unmet(d.PlannedFuel, d.StoredFuel));
        Assert.Equal(g.TotalShortageDays + (surplus < 0 ? 1 : 0), result.TotalShortageDays);
        Assert.Equal(surplus < 0, GrandSatisfaction.Read(result)!.Review!.ShortFuel);
        Assert.Equal(surplus >= 0, result.HouseholdCoveragePct >= g.HouseholdCoveragePct);
        var tomorrow = GrandCampaignEngine.AdvanceDays(result, s, Map, 1);
        Assert.Equal(result.TotalShortageDays + 1, tomorrow.TotalShortageDays);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    public void AllDeliveredPartsCanBeUsedEvenIfNoneRemain(int surplus)
    {
        var s = Start();
        var g = s.GrandCampaign! with { Fuel = 8000 };
        var probe = GrandCampaignEngine.AdvanceDays(g, s, Map, 1);
        int need = -probe.LastFlow.ControlDelta;
        Assert.True(need > 0);
        var result = GrandCampaignEngine.AdvanceDays(g with { ControlUnits = need + surplus }, s, Map, 1);
        var d = Assert.Single(result.RecentCivilLedger!);
        Assert.Equal(Math.Max(0, -surplus), GrandStorageMovement.Unmet(d.PlannedControl, d.StoredControl));
        Assert.Equal(surplus >= 0, GrandSatisfaction.Read(result)!.Review!.Target.HasValue);
        Assert.Equal(surplus >= 0, result.LastFlow.GoodsDelta == probe.LastFlow.GoodsDelta);
    }
}
