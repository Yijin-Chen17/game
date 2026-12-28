using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class CivilEconomyOverviewTests
{
    private static readonly Scenario Scenario = Tide.Sim.Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Tide.Sim.Scenario.FileName)));
    private static readonly TheaterTopology Theater = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));
    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    [Fact]
    public void ReadingOpeningCampaignDoesNotCreateMapOrInventControlTreasuryAndService()
    {
        var session = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        var before = JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Tide.Sim.Scenario.JsonOptions);
        var s = CivilEconomyOverviewReader.Read(session, Atlas);
        Assert.False(s.InContinuation);
        Assert.Equal(session.World.Stocks.Sum(w => w.Fuel), s.Stocks.Fuel);
        Assert.Null(s.Stocks.Control);
        Assert.Null(s.Stocks.Treasury);
        Assert.Null(s.CoveragePct);
        Assert.Null(s.EmploymentPct);
        Assert.Null(s.SeasonSettlement);
        Assert.Null(s.GrandSettlement);
        Assert.Empty(s.Regions);
        Assert.False(s.MaintenanceContract.CanIntegratePilot);
        Assert.Null(session.WorldMap);
        Assert.Equal(before, JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Tide.Sim.Scenario.JsonOptions));
    }

    [Fact]
    public void SharedRegionalContributionMatchesExistingNationInputAndNotActualService()
    {
        var session = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        var map = session.EnsureWorldMap(Atlas);
        var east = new RegionDevelopmentState(OilLevel: 1, IndustryLevel: 2, Prospected: true);
        var south = new RegionDevelopmentState(PowerLevel: 1, GranaryLevel: 1);
        Assert.Equal(new CivilRegionalContribution(17, 26, 0, 0, 24, 0),
            RegionDevelopmentEngine.EvaluateCivilRegionalContribution(Atlas.Region("CHN_EAST"), east));
        Assert.Equal(new CivilRegionalContribution(6, 0, 22, 12, 6, 2),
            RegionDevelopmentEngine.EvaluateCivilRegionalContribution(Atlas.Region("CHN_SOUTH"), south));
        var bonus = RegionDevelopmentEngine.EvaluateNationalBonus(Atlas, map with
        {
            RegionDevelopments = new() { ["CHN_EAST"] = east, ["CHN_SOUTH"] = south }
        });
        Assert.Equal((23, 26, 22, 12, 30, 2),
            (bonus.DailyFuel, bonus.DailyGoods, bonus.DailyGrain, bonus.PowerMwBonus, bonus.DailyTreasury, bonus.DailySatisfactionPermille));
    }

    [Fact]
    public void RealAuditDistinguishesConstructionProgressActualSeasonEntriesAndLongSettlement()
    {
        var audit = CivilEconomyAudit.Run(Scenario, Theater, Atlas, "port-escort");
        Assert.True(audit.Passed, string.Join("\n", audit.Errors));
        Assert.Equal(6, audit.Snapshots.Length);
        var opening = audit.Snapshots[0];
        var building = audit.Snapshots[1];
        var first = audit.Snapshots[2];
        var seeded = audit.Snapshots[3];
        var settled = audit.Snapshots[4];
        var afterCommand = audit.Snapshots[5];
        Assert.Equal(2, building.Regions.Sum(r => r.ActiveBuildings.Length));
        Assert.Equal(opening.NationalRuleInput, building.NationalRuleInput); // building is not completed
        Assert.Equal(6, first.SeasonSettlement!.DevFuelStored);
        Assert.Equal(13, first.SeasonSettlement.DevGoodsStored);
        Assert.NotNull(first.NationalRuleInput);
        Assert.True(seeded.InContinuation);
        Assert.Null(seeded.GrandSettlement);
        Assert.Null(seeded.SeasonSettlement);
        var flow = settled.GrandSettlement!;
        Assert.Equal(flow.LocalControlOutput + flow.Details!.ControlImports - flow.Details.CombinedControlDemand, flow.PlannedControlNet);
        Assert.Equal(settled.Stocks.Control - seeded.Stocks.Control, flow.StoredControlNet);
        Assert.Equal(6, flow.Details.RegionalFuelInput);
        Assert.Equal(13, flow.Details.RegionalGoodsInput);
        Assert.Equal(18, flow.Details.RegionalTreasuryInput);
        Assert.Equal(34, flow.Details.PurchaseAidPlannedExpense);
        Assert.Equal(14, flow.Details.RetrainingPlannedExpense);
        Assert.Equal(settled.Stocks.Control - 18, afterCommand.Stocks.Control);
        Assert.Equal(flow, afterCommand.GrandSettlement); // same last settled evidence, separate command
        Assert.True(settled.MaintenanceContract.CombinedControlLedgerPresent);
        Assert.All(audit.Snapshots, r => Assert.False(r.MaintenanceContract.CanIntegratePilot));
    }

    [Fact]
    public void DataContractRequiresAllSourcesAndNamesEachMissingItem()
    {
        var partial = new CivilMaintenanceDataContract(true, true, false, false, false, false, false);
        Assert.False(partial.CanIntegratePilot);
        Assert.Equal(5, partial.MissingRequirements.Length);
        Assert.Contains("已有民用控件耗用拆分", partial.MissingRequirements);
        var all = new CivilMaintenanceDataContract(true, true, true, true, true, true, true);
        Assert.True(all.CanIntegratePilot);
        Assert.Empty(all.MissingRequirements);
    }

    [Fact]
    public void OptionalRecordedDetailsSurviveSaveAndLegacyLacksActualEvidenceRatherThanFabricating()
    {
        var s = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        s.StepTo(90);
        s.EnterGrandCampaignMode(Theater, "test");
        s.AdvanceGrandCampaignDays(Theater, 1, false, "test");
        var current = CivilEconomyOverviewReader.Read(s, Atlas);
        Assert.NotNull(current.GrandSettlement!.Details);
        var oldShape = new GrandDayFlow(4, 2, 5, 8, 0, 0, 0);
        Assert.DoesNotContain("civilDetails", JsonSerializer.Serialize(oldShape, Tide.Sim.Scenario.JsonOptions),
            StringComparison.OrdinalIgnoreCase);
        string path = Path.Combine(Path.GetTempPath(), $"tide_civil_live_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(path, s, "实账兼容测试");
            var loaded = SaveStore.Load(path, Scenario).Session;
            Assert.Equal(current.GrandSettlement, CivilEconomyOverviewReader.Read(loaded, Atlas).GrandSettlement);
        }
        finally { if (File.Exists(path)) File.Delete(path); }

        var legacy = CampaignSession.FromSessionSnapshot(Scenario, s.CaptureSessionSnapshot() with
        {
            GrandCampaign = s.GrandCampaign! with { LastFlow = s.GrandCampaign!.LastFlow with { CivilDetails = null, Storage = null } }
        });
        var snapshot = CivilEconomyOverviewReader.Read(legacy, Atlas);
        Assert.NotNull(snapshot.GrandSettlement);
        Assert.Null(snapshot.GrandSettlement!.Details);
        Assert.Null(snapshot.GrandSettlement.StoredControlNet);
        Assert.False(snapshot.MaintenanceContract.CombinedControlLedgerPresent);
        Assert.False(snapshot.MaintenanceContract.CanIntegratePilot);
    }
}
