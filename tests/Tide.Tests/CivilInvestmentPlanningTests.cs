using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class CivilInvestmentPlanningTests
{
    private static readonly Scenario Scenario = Tide.Sim.Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Tide.Sim.Scenario.FileName)));
    private static readonly TheaterTopology Theater = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));
    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    [Fact]
    public void OpeningQuoteUsesAvailableSpecificWarehouseAndNoFabricatedHistoryOrNationalBalance()
    {
        var s = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        s.EnsureWorldMap(Atlas);
        var before = JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Tide.Sim.Scenario.JsonOptions);
        var p = CivilInvestmentPlanningReader.Read(s, Atlas);
        Assert.Equal(0, p.RetainedCount);
        Assert.Empty(p.RetainedHistory);
        Assert.Equal(s.World.Stocks.Length * Scenario.Capacity, p.Headroom[0].Capacity);
        Assert.Null(p.Headroom[3].Stored);
        Assert.Null(p.Headroom[3].Capacity);
        Assert.All(p.NationalProjects, q => { Assert.False(q.CanStart); Assert.Null(q.After); });
        Assert.Equal(s.AvailableWorldSupply, p.AvailableConstructionSupply);
        var regionQuote = p.Regions.Single(r => r.RegionId == "CHN_EAST").Quotes.Single(q => q.Kind == RegionBuildingKind.IndustrialPark);
        var actual = RegionDevelopmentEngine.TryStartBuild(Atlas, s.WorldMap!, s.StrategicDay, "CHN_EAST", RegionBuildingKind.IndustrialPark, s.AvailableWorldSupply);
        Assert.Equal(actual.Ok, regionQuote.CanStart);
        Assert.Equal(actual.Cost, regionQuote.Cost);
        Assert.Equal(Scenario.Start.AddDays(actual.Cost.Days - 1), regionQuote.ExpectedCompletionDate);
        Assert.Equal(before, JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Tide.Sim.Scenario.JsonOptions));
        Assert.Equal(ReceiptStatus.Accepted, s.StartRegionBuild(Atlas, "CHN_EAST", RegionBuildingKind.IndustrialPark).Status);
        Assert.Equal(regionQuote.After, s.AvailableWorldSupply);
        var queued = CivilInvestmentPlanningReader.Read(s, Atlas).Regions.Single(r => r.RegionId == "CHN_EAST").Quotes.Single(q => q.Kind == RegionBuildingKind.IndustrialPark);
        Assert.False(queued.CanStart);
        Assert.Null(queued.After);
        Assert.Contains("已付", queued.Status);
        Assert.Equal(actual.Cost, queued.Cost);
    }

    [Fact]
    public void RetainedDailyAndYearlyPointsDoNotFillMissingHistoryOnLoadOrOrdinaryLongDay()
    {
        var s = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        s.StepTo(10);
        var history = CivilInvestmentPlanningReader.Read(s, Atlas);
        Assert.Equal(10, history.RetainedCount);
        Assert.Equal(new[] {6,7,8,9,10}, history.RetainedHistory.Select(p => p.Day));
        var saved = CampaignSession.FromSessionSnapshot(Scenario, s.CaptureSessionSnapshot());
        var loaded = CivilInvestmentPlanningReader.Read(saved, Atlas);
        Assert.Equal(1, loaded.RetainedCount);
        Assert.Equal(10, Assert.Single(loaded.RetainedHistory).Day);

        s.StepTo(90);
        s.EnterGrandCampaignMode(Theater);
        var seeded = CivilInvestmentPlanningReader.Read(s, Atlas);
        s.AdvanceGrandCampaignDays(Theater, 1);
        var later = CivilInvestmentPlanningReader.Read(s, Atlas);
        Assert.Equal(seeded.RetainedCount, later.RetainedCount);
        var point = Assert.Single(later.RetainedHistory);
        Assert.Equal(90, point.Day); // not a made-up D91 history value
        Assert.Null(point.Goods);
        Assert.Null(point.Grain);
        Assert.Equal(s.GrandCampaign!.YearlyHistory[0].ControlUnits, point.Control);
    }

    [Fact]
    public void LongHeadroomAndNationalQuotesUseActualCapsAndSharedAtomicAvailability()
    {
        var s = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        s.StepTo(90);
        s.EnterGrandCampaignMode(Theater);
        var p = CivilInvestmentPlanningReader.Read(s, Atlas);
        Assert.Equal(GrandStockLimits.Control, p.Headroom[3].Capacity);
        Assert.Equal(GrandStockLimits.Control - s.GrandCampaign!.ControlUnits, p.Headroom[3].Headroom);
        Assert.Equal(GrandStockLimits.Treasury, p.Headroom[4].Capacity);
        var q = p.NationalProjects.Single(x => x.Id == "proj_urban_grid");
        Assert.True(q.CanStart);
        Assert.Equal(ReceiptStatus.Accepted, s.StartNationalProject(q.Id).Status);
        Assert.Equal(q.After, NationalProjectBalances.From(s.GrandCampaign!));
        var active = CivilInvestmentPlanningReader.Read(s, Atlas).NationalProjects.Single(x => x.Id == q.Id);
        Assert.False(active.CanStart);
        Assert.Null(active.After);
        Assert.Contains("在建", active.Status);
    }

    [Fact]
    public void ActualCivilianRuleInputOnlyMentionsPhaseApplicableFields()
    {
        var s = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        var map = s.EnsureWorldMap(Atlas);
        string seasonPower = CivilInvestmentPlanningReader.FormatPhaseRuleInput(Atlas, map, "CHN_SOUTH", RegionBuildingKind.PowerGrid, false);
        string longPower = CivilInvestmentPlanningReader.FormatPhaseRuleInput(Atlas, map, "CHN_SOUTH", RegionBuildingKind.PowerGrid, true);
        Assert.Contains("电+12", seasonPower);
        Assert.DoesNotContain("财", seasonPower);
        Assert.Contains("财+6", longPower);
        Assert.DoesNotContain("电", longPower);
        Assert.Contains("首季M", CivilInvestmentPlanningReader.FormatPhaseRuleInput(Atlas, map, "CHN_SOUTH", RegionBuildingKind.GranaryFarm, false));
        Assert.DoesNotContain("M", CivilInvestmentPlanningReader.FormatPhaseRuleInput(Atlas, map, "CHN_SOUTH", RegionBuildingKind.GranaryFarm, true));
    }

    [Fact]
    public void ActualPlanningAuditReconcilesReadOnlyQuoteAndRealActions()
    {
        var report = CivilInvestmentPlanningAudit.Run(Scenario, Theater, Atlas, "port-escort");
        Assert.True(report.Passed, report.Markdown);
        Assert.Contains("门禁：**PASS**", report.Markdown);
    }
}
