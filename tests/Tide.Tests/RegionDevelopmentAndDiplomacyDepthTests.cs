using Tide.Sim;
using Xunit;

namespace Tide.Tests;

public sealed class RegionDevelopmentAndDiplomacyDepthTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    [Fact]
    public void RegionalBuildQueue_ProspectingAndPowerGrid_BoostsRealFirstSeasonYieldsAndGarrison()
    {
        var scenario = BaseScenario;
        var baseline = new CampaignSession(scenario, scenario.Plans[0]);
        baseline.EnsureWorldMap(Atlas);
        baseline.StepTo(20);

        var session = new CampaignSession(scenario, scenario.Plans[0]);
        session.EnsureWorldMap(Atlas);
        int goodsBefore = session.AvailableWorldSupply.Goods;

        // Queue OilProspecting in CHN_WEST (+50% affinity) and PowerGrid in CHN_EAST
        var rc1 = session.StartRegionBuild(Atlas, "CHN_WEST", RegionBuildingKind.OilProspecting);
        Assert.Equal(ReceiptStatus.Accepted, rc1.Status);
        var rc2 = session.StartRegionBuild(Atlas, "CHN_EAST", RegionBuildingKind.PowerGrid);
        Assert.Equal(ReceiptStatus.Accepted, rc2.Status);

        // Queue full at 2/2 slots before IndustrialPark expansion
        var rc3 = session.StartRegionBuild(Atlas, "CHN_NORTH", RegionBuildingKind.Fortification);
        Assert.Equal(ReceiptStatus.Rejected, rc3.Status);
        Assert.True(session.AvailableWorldSupply.Goods < goodsBefore);

        // Step 10 days so both complete (8d and 7d)
        session.StepTo(10);
        var devWest = RegionDevelopmentEngine.GetRegionDev(session.WorldMap, "CHN_WEST");
        var devEast = RegionDevelopmentEngine.GetRegionDev(session.WorldMap, "CHN_EAST");
        Assert.Equal(1, devWest.OilLevel);
        Assert.True(devWest.Prospected);
        Assert.Equal(1, devEast.PowerLevel);
        Assert.Empty(RegionDevelopmentEngine.GetActiveBuilds(session.WorldMap));

        // Now queue Fortification in CHN_EAST and verify garrison boost on completion
        int garrisonBeforeFort = WorldMapEngine.GarrisonPower(Atlas, session.WorldMap!, "CHN_EAST");
        Assert.Equal(ReceiptStatus.Accepted, session.StartRegionBuild(Atlas, "CHN_EAST", RegionBuildingKind.Fortification).Status);
        session.StepTo(20);

        int garrisonAfterFort = WorldMapEngine.GarrisonPower(Atlas, session.WorldMap!, "CHN_EAST");
        Assert.True(garrisonAfterFort > garrisonBeforeFort,
            $"Fortification should boost CHN_EAST garrison ({garrisonBeforeFort} -> {garrisonAfterFort}).");

        // Verify real First Season resource gains vs unbuilt baseline
        int baseFuel = baseline.World.Stocks.Single(s => s.Id == "S").Fuel;
        int devFuel = session.World.Stocks.Single(s => s.Id == "S").Fuel;
        Assert.True(devFuel > baseFuel, $"Oil prospecting + PowerGrid should increase Port fuel ({devFuel} > {baseFuel}).");
        Assert.True(session.World.Latest!.PowerMargin > baseline.World.Latest!.PowerMargin,
            "PowerGrid should expand First Season power grid margin.");
    }

    [Fact]
    public void CancelRegionBuild_RefundsHalfGoodsAndFreesQueueSlot()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Plans[0]);
        session.EnsureWorldMap(Atlas);
        int goodsStart = session.AvailableWorldSupply.Goods;

        Assert.Equal(ReceiptStatus.Accepted, session.StartRegionBuild(Atlas, "CHN_EAST", RegionBuildingKind.IndustrialPark).Status);
        int goodsAfterStart = session.AvailableWorldSupply.Goods;
        int spent = goodsStart - goodsAfterStart;
        Assert.True(spent > 0);

        string buildId = RegionDevelopmentEngine.GetActiveBuilds(session.WorldMap)[0].Id;
        Assert.Equal(ReceiptStatus.Accepted, session.CancelRegionBuild(Atlas, buildId).Status);

        Assert.Empty(RegionDevelopmentEngine.GetActiveBuilds(session.WorldMap));
        Assert.Equal(goodsAfterStart + spent / 2, session.AvailableWorldSupply.Goods);
    }

    [Fact]
    public void ActiveTradeRoutes_OilBarterAllianceAndCancel_FlowsIntoSeasonEconomy()
    {
        var scenario = BaseScenario;
        var baseline = new CampaignSession(scenario, scenario.Plans[0]);
        baseline.EnsureWorldMap(Atlas);
        baseline.StepTo(15);

        var session = new CampaignSession(scenario, scenario.Plans[0]);
        session.EnsureWorldMap(Atlas);

        // Sign OilBarter with USA (oil-rich nation)
        var (rc, act) = session.ApplyWorldMapAction(Atlas, "trade_oil", "USA", "USA_EAST");
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);
        Assert.True(act.Success);
        var dealBefore = WorldMapEngine.FindTradeDeal(session.WorldMap, "USA");
        Assert.NotNull(dealBefore);
        Assert.Equal(TradeDealKind.OilBarter, dealBefore!.Kind);
        Assert.True(dealBefore.DailyFuelIn > 0 && dealBefore.DailyGoodsOut > 0);

        // Diplomatic charm boosts opinion to unlock Alliance
        var (charmRc, _) = session.ApplyWorldMapAction(Atlas, "diplomatic_charm", "USA", "USA_EAST");
        Assert.Equal(ReceiptStatus.Accepted, charmRc.Status);
        // Step 6 days to clear 5-day charm cooldown & verify daily fuel inflow
        session.StepTo(6);
        session.ApplyWorldMapAction(Atlas, "diplomatic_charm", "USA", "USA_EAST");

        // Form Alliance once opinion >= 55 & threat < 25
        var (allyRc, allyRes) = session.ApplyWorldMapAction(Atlas, "form_alliance", "USA", "USA_EAST");
        Assert.Equal(ReceiptStatus.Accepted, allyRc.Status);
        Assert.True(allyRes.Success);
        Assert.Equal(WorldDiplomaticStatus.Allied, session.WorldMap!.NationRelations["USA"]);
        var dealAfterAlly = WorldMapEngine.FindTradeDeal(session.WorldMap, "USA");
        Assert.True(dealAfterAlly!.DailyFuelIn > dealBefore.DailyFuelIn,
            "Strategic Alliance should boost bilateral trade route yield by +25%.");

        session.StepTo(15);
        int baseFuel = baseline.World.Stocks.Single(s => s.Id == "S").Fuel;
        int tradeFuel = session.World.Stocks.Single(s => s.Id == "S").Fuel;
        Assert.True(tradeFuel > baseFuel + 200,
            $"Active oil barter should deliver substantial real fuel in First Season ({tradeFuel} vs {baseFuel}).");

        // Cancel trade route frees slot cleanly
        var (cancelRc, _) = session.ApplyWorldMapAction(Atlas, "cancel_trade", "USA", "USA_EAST");
        Assert.Equal(ReceiptStatus.Accepted, cancelRc.Status);
        Assert.Null(WorldMapEngine.FindTradeDeal(session.WorldMap, "USA"));
    }

    [Fact]
    public void DeterrenceAndUltimatums_SuppressesInterventionAndForcesEmbargoLiftOrOilConcession()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);

        // 1. Deterrence cancels pending intervention warning and suppresses for 10 days
        var threatened = state with
        {
            NationRelations = new Dictionary<string, WorldDiplomaticStatus>(state.NationRelations, StringComparer.Ordinal)
            {
                ["HOL"] = WorldDiplomaticStatus.Embargoed
            },
            CoalitionMembers = ["HOL"],
            InterventionDays = new Dictionary<string, int>(StringComparer.Ordinal) { ["HOL"] = 6 }
        };

        var detRes = WorldMapEngine.ApplyAction(Atlas, threatened, day: 2, "deter", "HOL", "DEI_OIL");
        Assert.True(detRes.Success);
        Assert.True(WorldMapEngine.IsNationDeterred(detRes.State, "HOL", 5));
        Assert.False(detRes.State.InterventionDays!.ContainsKey("HOL"));

        // 2. Coercive Embargo Ultimatum against deterred HOL succeeds & forces embargo lift + coalition exit
        var evalEmb = WorldMapEngine.EvaluateUltimatum(Atlas, detRes.State, "HOL", "ultimatum_embargo");
        Assert.True(evalEmb.CanIssue);
        Assert.True(evalEmb.WillYield);

        var embRes = WorldMapEngine.ApplyAction(Atlas, detRes.State, day: 2, "ultimatum_embargo", "HOL", "DEI_OIL");
        Assert.True(embRes.Success);
        Assert.Equal(WorldDiplomaticStatus.Neutral, embRes.State.NationRelations["HOL"]);
        Assert.False(WorldMapEngine.IsInCoalition(embRes.State, "HOL"));

        // 3. Oil Concession Ultimatum against deterred IRN (high ratio, oil-rich PER_GULF) yields 20-day free fuel
        var detIrn = WorldMapEngine.ApplyAction(Atlas, embRes.State, day: 3, "deter", "IRN", "PER_GULF");
        Assert.True(detIrn.Success);
        var oilUlt = WorldMapEngine.ApplyAction(Atlas, detIrn.State, day: 3, "ultimatum_oil", "IRN", "PER_GULF");
        Assert.True(oilUlt.Success);
        var concession = WorldMapEngine.FindTradeDeal(oilUlt.State, "IRN");
        Assert.NotNull(concession);
        Assert.Equal(TradeDealKind.ForcedOilConcession, concession!.Kind);
        Assert.Equal(0, concession.DailyGoodsOut);
        Assert.True(concession.DailyFuelIn >= 28);
        Assert.Equal(3 + WorldMapEngine.ForcedConcessionDays, concession.ExpiresDay);

        // Expires cleanly at day 23
        var afterExpiry = WorldMapEngine.AdvanceDay(Atlas, oilUlt.State, 24).State;
        Assert.Null(WorldMapEngine.FindTradeDeal(afterExpiry, "IRN"));
    }

    [Fact]
    public void GrandCampaign_CouplesRegionalBuildsAndTradeDealsIntoDailyLedger()
    {
        var baseSess = new CampaignSession(BaseScenario, BaseScenario.Plans[0]);
        baseSess.EnsureWorldMap(Atlas);
        baseSess.StepTo(90);
        baseSess.EnterGrandCampaignMode(EastAsia);
        baseSess.AdvanceGrandCampaignDays(EastAsia, 30);

        var devSess = new CampaignSession(BaseScenario, BaseScenario.Plans[0]);
        devSess.EnsureWorldMap(Atlas);
        devSess.StepTo(90);
        devSess.EnterGrandCampaignMode(EastAsia);
        Assert.Equal(ReceiptStatus.Accepted, devSess.StartRegionBuild(Atlas, "CHN_WEST", RegionBuildingKind.OilProspecting).Status);
        Assert.Equal(ReceiptStatus.Accepted, devSess.ApplyWorldMapAction(Atlas, "trade_oil", "USA", "USA_EAST").Receipt.Status);
        devSess.AdvanceGrandCampaignDays(EastAsia, 30);

        Assert.True(devSess.GrandCampaign!.Fuel > baseSess.GrandCampaign!.Fuel,
            $"Regional OilProspecting + USA OilBarter should boost Grand Campaign fuel ({devSess.GrandCampaign.Fuel} > {baseSess.GrandCampaign.Fuel}).");
        Assert.Equal(1, RegionDevelopmentEngine.GetRegionDev(devSess.WorldMap, "CHN_WEST").OilLevel);
    }

    [Fact]
    public void SaveLoad_PreservesRegionalBuildsTradeDealsAndDeterrenceState()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Plans[0]);
        session.EnsureWorldMap(Atlas);
        Assert.Equal(ReceiptStatus.Accepted, session.StartRegionBuild(Atlas, "CHN_WEST", RegionBuildingKind.OilProspecting).Status);
        Assert.Equal(ReceiptStatus.Accepted, session.ApplyWorldMapAction(Atlas, "trade_oil", "USA", "USA_EAST").Receipt.Status);
        Assert.Equal(ReceiptStatus.Accepted, session.ApplyWorldMapAction(Atlas, "deter", "JPN", "JPN_HOME").Receipt.Status);
        session.StepTo(3);

        string tempFile = Path.Combine(Path.GetTempPath(), $"tide_dev_test_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tempFile, session, "DevDepthSave", new UiBookmark("S", 1));
            var loaded = SaveStore.Load(tempFile, BaseScenario);

            Assert.Single(RegionDevelopmentEngine.GetActiveBuilds(loaded.Session.WorldMap));
            Assert.Equal(3, RegionDevelopmentEngine.GetActiveBuilds(loaded.Session.WorldMap)[0].DaysElapsed);
            Assert.NotNull(WorldMapEngine.FindTradeDeal(loaded.Session.WorldMap, "USA"));
            Assert.True(WorldMapEngine.IsNationDeterred(loaded.Session.WorldMap, "JPN", 3));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
            string bak = tempFile + ".bak";
            if (File.Exists(bak)) File.Delete(bak);
        }
    }
}
