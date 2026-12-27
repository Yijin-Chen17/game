using Tide.Sim;

namespace Tide.Tests;

public sealed class FrontlineTests
{
    private static readonly Scenario ScenarioData = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));
    private static readonly WorldAtlas Atlas = WorldAtlas.Default;
    private static CampaignSession Start() => new(ScenarioData, ScenarioData.Select("port-escort"));
    private static WorldFormation Unit(WorldMapState state, string id) =>
        WorldMapEngine.GetFormations(state).Single(f => f.Id == id);

    [Fact]
    public void ReinforcingTheSameCounterattackChangesWhoHoldsKorea()
    {
        var initial = WorldMapEngine.CreateInitial(Atlas);
        initial.NationRelations["JPN"] = WorldDiplomaticStatus.AtWar;
        initial.RegionControllers["JPN_KOR"] = "CHN";
        initial.NationStrength["JPN"] = 66;
        var attack = WorldMapEngine.AdvanceDay(Atlas, initial, 4).State;
        var op = WorldMapEngine.FindActiveOperationForRegion(attack, "JPN_KOR");
        Assert.NotNull(op);
        Assert.False(op.IsPlayerAttack);
        var move = WorldMapEngine.RedeployFormation(Atlas, attack, "G3", "JPN_KOR");
        Assert.True(move.Success, move.Message);
        var defended = move.State;
        Assert.Equal(op.Id, Unit(defended, "G3").AssignedOpId);
        Assert.True(WorldMapEngine.GarrisonPower(Atlas, defended, "CHN_WEST") <
            WorldMapEngine.GarrisonPower(Atlas, attack, "CHN_WEST"));
        Assert.False(WorldMapEngine.RedeployFormation(Atlas, defended, "G3", "CHN_NORTH").Success);
        var without = WorldMapEngine.AdvanceDay(Atlas, attack, 9).State;
        var withSupport = WorldMapEngine.AdvanceDay(Atlas, defended, 9).State;
        Assert.Equal("JPN", without.RegionControllers["JPN_KOR"]);
        Assert.Equal("CHN", withSupport.RegionControllers["JPN_KOR"]);
        var withdrawn = WorldMapEngine.ApplyAction(Atlas, withSupport, 9, "peace_withdraw", "JPN");
        Assert.True(withdrawn.Success, withdrawn.Message);
        Assert.Null(Unit(withdrawn.State, "G3").AssignedOpId);
        Assert.NotEqual("JPN_KOR", Unit(withdrawn.State, "G3").RegionId);
    }

    [Fact]
    public void PreviewCommitsTheListedUnitsAndPeaceReleasesThemImmediately()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);
        state.NationRelations["JPN"] = WorldDiplomaticStatus.AtWar;
        var preview = WorldMapEngine.EstimateOperationPlan(Atlas, state, "JPN_KOR");
        Assert.Equal("G2", preview.GroundId);
        var launch = WorldMapEngine.ApplyAction(Atlas, state, 0, "strike_region", "JPN", "JPN_KOR");
        Assert.True(launch.Success, launch.Message);
        Assert.Equal((preview.AttackPower, preview.DefensePower),
            WorldMapEngine.FrontlineBalance(Atlas, launch.State, launch.StartedOperation!));
        Assert.Equal(launch.StartedOperation!.Id, Unit(launch.State, preview.GroundId!).AssignedOpId);
        Assert.Equal(launch.StartedOperation.Id, Unit(launch.State, preview.SupportId!).AssignedOpId);
        Assert.False(WorldMapEngine.RedeployFormation(Atlas, launch.State, "G2", "CHN_EAST").Success);
        var peace = WorldMapEngine.ApplyAction(Atlas, launch.State, 0, "peace", "JPN");
        Assert.True(peace.Success, peace.Message);
        Assert.All(WorldMapEngine.GetFormations(peace.State), f => Assert.Null(f.AssignedOpId));
    }

    [Fact]
    public void DepletedFleetPreventsALandingButNotALandOffensive()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);
        state.NationRelations["JPN"] = WorldDiplomaticStatus.AtWar;
        state = state with { Formations = WorldMapEngine.GetFormations(state)
            .Select(f => f.Domain == MilitaryDomain.Sea ? f with { Org = 0, Condition = 10 } : f).ToArray() };
        Assert.Contains("海军", WorldMapEngine.EstimateOperationPlan(Atlas, state, "JPN_HOME").BlockedReason);
        Assert.False(WorldMapEngine.ApplyAction(Atlas, state, 0, "strike_region", "JPN", "JPN_HOME").Success);
        Assert.True(WorldMapEngine.ApplyAction(Atlas, state, 0, "strike_region", "JPN", "JPN_KOR").Success);
    }

    [Fact]
    public void TransferLimitsAndCostSurviveSaving()
    {
        var s = Start();
        Assert.Equal(ReceiptStatus.Rejected, s.RedeployFormation(Atlas, "S1", "CHN_WEST").Status);
        Assert.Equal(ReceiptStatus.Rejected, s.RedeployFormation(Atlas, "G3", "CHN_WEST").Status);
        Assert.Equal(ReceiptStatus.Accepted, s.RedeployFormation(Atlas, "G3", "CHN_NORTH").Status);
        Assert.Equal(80, Unit(s.WorldMap!, "G3").Org);
        string file = Path.Combine(Path.GetTempPath(), $"tide-transfer-{Guid.NewGuid():N}.json");
        try
        {
            SaveStore.Save(file, s, "调防中");
            var loaded = SaveStore.Load(file, ScenarioData).Session;
            loaded.Step();
            Assert.Equal(86, Unit(loaded.WorldMap!, "G3").Org);
            Assert.Equal(ReceiptStatus.Rejected, loaded.RedeployFormation(Atlas, "G3", "CHN_EAST").Status);
            loaded.Step();
            Assert.Equal(ReceiptStatus.Accepted, loaded.RedeployFormation(Atlas, "G3", "CHN_EAST").Status);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void EarlyConstructionCannotBeResetByAnOpeningSeasonTick()
    {
        var s = Start();
        s.EnterGrandCampaignMode(EastAsia);
        Assert.Equal(ReceiptStatus.Accepted, s.StartNationalProject("proj_urban_grid").Status);
        Assert.True(s.InContinuation);
        Assert.Throws<InvalidOperationException>(() => s.Step());
        s.AdvanceGrandCampaignDays(EastAsia, 1);
        Assert.Equal(1, Assert.Single(s.GrandCampaign!.ActiveProjects!).DaysElapsed);
        s.AdvanceGrandCampaignDays(EastAsia, 5200, pauseForDecision: true);
        Assert.NotNull(s.GrandCampaign.PendingDecision);
        int day = s.StrategicDay;
        var revision = s.CurrentRevision;
        var blocked = s.AdvanceGrandCampaignDays(EastAsia, 365, pauseForDecision: true);
        Assert.Equal(ReceiptStatus.Rejected, blocked.Status);
        Assert.Equal(revision, s.CurrentRevision);
        Assert.Equal(day, s.StrategicDay);
    }

    [Fact]
    public void ConstructionAndImmediateOrderCannotChargeForTheSameOilProjectTwice()
    {
        var s = Start();
        s.StepTo(90);
        s.EnterGrandCampaignMode(EastAsia);
        Assert.Equal(ReceiptStatus.Accepted, s.StartNationalProject("proj_nw_oil").Status);
        int funds = s.GrandCampaign!.Treasury;
        Assert.Equal(ReceiptStatus.Rejected, s.LaunchGrandProject("proj_nw_oil").Status);
        Assert.Equal(funds, s.GrandCampaign.Treasury);
        s.AdvanceGrandCampaignDays(EastAsia, 150);
        Assert.Equal(ReceiptStatus.Rejected, s.LaunchGrandProject("proj_nw_oil").Status);
        Assert.Contains("西北与东北能源基地扩产", NarrativeLore.BuildGrandEpilogue(s).Chapters[1]);
    }

    [Fact]
    public void CompletedDockDoublesIdleRecoveryAndSavesUseTheStrategicDay()
    {
        var s = Start();
        s.StepTo(90);
        s.EnterGrandCampaignMode(EastAsia);
        Assert.Equal(ReceiptStatus.Accepted, s.StartNationalProject("proj_fleet_dock").Status);
        s.AdvanceGrandCampaignDays(EastAsia, 110);
        Assert.Equal(ReceiptStatus.Accepted, s.RedeployFormation(Atlas, "G3", "CHN_NORTH").Status);
        s.AdvanceGrandCampaignDays(EastAsia, 1);
        Assert.Equal(92, Unit(s.WorldMap!, "G3").Org);
        string file = Path.Combine(Path.GetTempPath(), $"tide-grand-{Guid.NewGuid():N}.json");
        try
        {
            SaveStore.Save(file, s, "续局");
            var loaded = SaveStore.Load(file, ScenarioData);
            Assert.Equal(201, loaded.Header.Day);
            Assert.Equal(201, loaded.Session.StrategicDay);
            Assert.Equal(201, loaded.Session.WorldMap!.CurrentDay);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void ActiveEscortBlocksSeaOrdersAndExpiresAfterReturning()
    {
        var s = Start();
        s.StepTo(35);
        var map = s.EnsureWorldMap(Atlas);
        Assert.Equal("S2", WorldMapEngine.EstimateOperationPlan(Atlas, map, "JPN_HOME").SupportId);
        var denied = s.RedeployFormation(Atlas, "S1", "CHN_SOUTH");
        Assert.Equal(ReceiptStatus.Rejected, denied.Status);
        Assert.Contains("护航", denied.Message);
        Assert.Equal("远洋护航", Assert.Single(s.EvaluateMilitary().Schedule.UnitAssignments["S1"]));
        s.StepTo(61);
        Assert.Null(s.WorldMap!.Fleet);
        Assert.Equal(ReceiptStatus.Accepted, s.RedeployFormation(Atlas, "S1", "CHN_SOUTH").Status);
    }

    [Fact]
    public void UnavailableEscortHasAnExplanationAndDoesNotChargeThePlayer()
    {
        var s = Start();
        s.StepTo(31);
        Assert.Equal(ReceiptStatus.Accepted, s.RedeployFormation(Atlas, "S1", "CHN_SOUTH").Status);
        var option = ScenarioEvents.BuildDecisionEvent(s, 32)!.Options.Single(o => o.Id == "escort");
        Assert.False(option.Enabled);
        Assert.Contains("S1", option.DisabledReason);
        var day = s.Step();
        Assert.DoesNotContain(day.Entries, e => e.Reason == "预付护航");
        Assert.Equal(0, s.World.FleetBusyThrough);
        var stay = new CampaignSession(ScenarioData, ScenarioData.Select("port-stay"));
        stay.StepTo(32);
        Assert.Equal(stay.World.AvailableWorldSupply, s.World.AvailableWorldSupply);
        Assert.Equal(stay.World.InTransit, s.World.InTransit);
    }

    [Fact]
    public void RescueUsesTheDestroyerOnlyAndReleasesItOnReturn()
    {
        var s = new CampaignSession(ScenarioData, ScenarioData.Select("port-stay") with { Rescue = true });
        s.EnsureWorldMap(Atlas);
        s.StepTo(41);
        Assert.True(s.World.Rescued);
        Assert.Equal("S2", s.WorldMap!.Fleet?.UnitId);
        Assert.Equal(ReceiptStatus.Rejected, s.RedeployFormation(Atlas, "S2", "CHN_EAST").Status);
        Assert.Equal("S1", WorldMapEngine.EstimateOperationPlan(Atlas, s.WorldMap, "JPN_HOME").SupportId);
        s.StepTo(44);
        Assert.Null(s.WorldMap!.Fleet);
        Assert.Equal(ReceiptStatus.Accepted, s.RedeployFormation(Atlas, "S2", "CHN_EAST").Status);
    }
}
