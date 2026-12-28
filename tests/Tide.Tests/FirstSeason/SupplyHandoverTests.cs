using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class SupplyHandoverTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private static readonly TheaterTopology Map = TheaterTopology.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    private static CampaignSession Start(string id)
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.EnsureWorldMap(WorldAtlas.Default);
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(CommandEnvelope.GovernanceOrder(s.NextRequestId("test"),
            new(SupplyPresetId: id)), s.CurrentRevision).Status);
        s.StepTo(Sc.Duration);
        Assert.Equal(ReceiptStatus.Accepted, s.EnterGrandCampaignMode(Map).Status);
        return s;
    }

    [Theory]
    [InlineData("domestic_early", 100, 7)]
    [InlineData("domestic_late", 20, 2)]
    [InlineData("emergency_salvage", 65, 4)]
    [InlineData("barter_trade", 20, 2)]
    [InlineData("on_demand", 20, 2)]
    public void ProgressAndFirstContinuationOutputUseFundedSupplyOnly(string id, int progress, int output)
    {
        var s = Start(id);
        var g = s.GrandCampaign!;
        Assert.Equal(progress, g.DomesticSubstitutionProgress);
        Assert.Equal(progress == 100, g.SubstitutionComplete);
        Assert.Equal(ReceiptStatus.Accepted, s.AdvanceGrandCampaignDays(Map, 1).Status);
        Assert.Equal(output, s.GrandCampaign!.LastFlow.DomesticControlOutput);
    }

    [Fact]
    public void ActualFirstProductionMattersEvenIfItsFirstScheduledDayWasLost()
    {
        var plan = IndustrySocietyEngine.ResolveSupplyPreset("emergency_salvage");
        var (result, _) = IndustrySocietyEngine.SimulateSupplyChain(plan, downtime: [121]);
        Assert.Equal(61, result.ProjectStartDay);
        Assert.Equal(122, result.FirstExtraOutputDay);
        Assert.Equal(20, SupplyHandover.At(plan, result, 60).Progress);
        Assert.Equal(65, SupplyHandover.At(plan, result, 121).Progress);
        Assert.Equal(100, SupplyHandover.At(plan, result, 122).Progress);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(30)]
    [InlineData(90)]
    public void MaterialForecastMatchesEveryDayOfTwoSignedRuns(int days)
    {
        var s = Start("domestic_late");
        var original = s.GrandCampaign!;
        var draft = new GovernanceDirective(SupplyPresetId: "domestic_early");
        var forecast = GovernanceForecast.Compare(Sc, s.CaptureSessionSnapshot(), s.PackOrder, Map,
            WorldAtlas.Default, draft, days);
        var alternate = Start("domestic_late");
        Assert.Equal(ReceiptStatus.Accepted, alternate.Submit(CommandEnvelope.GovernanceOrder(
            alternate.NextRequestId("test"), draft), alternate.CurrentRevision).Status);
        Assert.Equal(days, forecast.Days.Length);
        foreach (var row in forecast.Days)
        foreach (var run in new[] { s, alternate })
        {
            var expected = run == s ? row.Current.Materials : row.Proposed.Materials;
            Assert.Equal(ReceiptStatus.Accepted, run.AdvanceGrandCampaignDays(Map, 1, pauseForDecision: true).Status);
            var actual = run.GrandCampaign!;
            Assert.Equal((actual.ControlUnits, actual.Goods, actual.Grain, actual.Fuel, actual.DomesticSubstitutionProgress),
                (expected.Control, expected.Goods, expected.Grain, expected.Fuel, expected.Progress));
            Assert.True(expected.Reconciles(original.ControlUnits));
        }
        if (days == 30)
        {
            var reference = forecast.End!.Current.Materials;
            Assert.Equal(original.Date.AddDays(25), reference.FirstEmpty);
            Assert.Equal(original.Date.AddDays(26), reference.FirstUnmet);
            Assert.Equal(10, reference.Unmet);
            Assert.Null(forecast.End.Proposed.Materials.FirstEmpty);
        }
    }

    [Fact]
    public void FullStorageCannotTurnExcessProductionIntoExtraHoldings()
    {
        var s = Start("domestic_early");
        var snap = s.CaptureSessionSnapshot() with { GrandCampaign = s.GrandCampaign! with { ControlUnits = GrandStockLimits.Control } };
        var draft = new GovernanceDirective(SupplyPresetId: "barter_trade");
        var r = GovernanceForecast.Compare(Sc, snap, s.PackOrder, Map, WorldAtlas.Default, draft, 7);
        Assert.Equal(GrandStockLimits.Control, r.End!.Current.Materials.Control);
        Assert.Equal(GrandStockLimits.Control, r.End.Proposed.Materials.Control);
        Assert.True(r.End.Proposed.Materials.Overflow > r.End.Current.Materials.Overflow);
        Assert.Equal(0, r.End.Proposed.Materials.Unmet);
    }

    [Fact]
    public void ExistingCompletedSaveDoesNotReinitializeOnLoadOrPolicyChange()
    {
        var s = Start("domestic_late");
        var old = s.CaptureSessionSnapshot() with
        {
            GrandCampaign = s.GrandCampaign! with { DomesticSubstitutionProgress = 100, SubstitutionComplete = true }
        };
        var json = JsonSerializer.Serialize(old, Scenario.JsonOptions);
        var loaded = CampaignSession.FromSessionSnapshot(Sc, JsonSerializer.Deserialize<SessionSnapshot>(json, Scenario.JsonOptions)!, s.PackOrder);
        loaded.AttachWorldAtlas(WorldAtlas.Default);
        Assert.True(loaded.GrandCampaign!.SubstitutionComplete);
        Assert.Equal(ReceiptStatus.Accepted, loaded.Submit(CommandEnvelope.GovernanceOrder(loaded.NextRequestId("test"),
            new(SupplyPresetId: "emergency_salvage")), loaded.CurrentRevision).Status);
        Assert.Equal(ReceiptStatus.Accepted, loaded.AdvanceGrandCampaignDays(Map, 1).Status);
        Assert.Equal(100, loaded.GrandCampaign!.DomesticSubstitutionProgress);
        Assert.Equal(7, loaded.GrandCampaign.LastFlow.DomesticControlOutput);
    }
}
