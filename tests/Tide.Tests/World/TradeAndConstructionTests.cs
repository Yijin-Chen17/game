using Tide.Sim;
using Xunit;

namespace Tide.Tests;

public sealed class TradeAndConstructionTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    private static CampaignSession Start(Scenario? scenario = null)
    {
        var session = new CampaignSession(scenario ?? BaseScenario, BaseScenario.Select("port-escort"));
        session.EnsureWorldMap(Atlas);
        return session;
    }

    private static void Order(CampaignSession session, string action, string code)
    {
        var (_, result) = session.ApplyWorldMapAction(Atlas, action, code);
        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void ReplacementsKeepPriorityWithoutFarmingOpinionAndWarStopsImportsImmediately()
    {
        var s = Start();
        Order(s, "trade_oil", "USA");
        Order(s, "trade", "GBR");
        int trust = s.WorldMap!.NationOpinions["USA"];
        int threat = WorldMapEngine.GetNationThreat(s.WorldMap, "USA");
        foreach (string kind in new[] { "trade_grain", "trade", "trade_oil" })
        {
            Order(s, kind, "USA");
            Assert.Equal(trust, s.WorldMap!.NationOpinions["USA"]);
            Assert.Equal(threat, WorldMapEngine.GetNationThreat(s.WorldMap, "USA"));
            Assert.Equal(new[] { "USA", "GBR" }, s.WorldMap.ActiveTradeDeals!.Select(d => d.NationCode));
        }
        Order(s, "cancel_trade", "USA");
        Order(s, "trade_oil", "USA");
        Assert.Equal(trust - 4, s.WorldMap!.NationOpinions["USA"]);
        Order(s, "declare_war", "USA");
        Assert.Null(WorldMapEngine.FindTradeDeal(s.WorldMap, "USA"));
        Assert.Equal(0, s.Step().NetChange(Cargo.Fuel, reference: "TRD"));
    }

    [Fact]
    public void AllTradeTypesShareCapacityAndLawCannotStrandExistingRoutes()
    {
        var s = Start();
        foreach (var code in new[] { "USA", "GBR", "SOV", "JPN" }) Order(s, "trade", code);
        Assert.False(s.ApplyWorldMapAction(Atlas, "trade", "FRA").Result.Success);
        Assert.Equal(ReceiptStatus.Accepted, s.SetNationalLaw(Atlas, trade: TradeLawKind.OpenTrade).Status);
        Order(s, "trade", "FRA");
        s.StepTo(6);
        var power = NationalPolicyEngine.GetState(s.WorldMap).PoliticalPower;
        Assert.Equal(ReceiptStatus.Rejected, s.SetNationalLaw(Atlas, trade: TradeLawKind.Standard).Status);
        Assert.Equal(power, NationalPolicyEngine.GetState(s.WorldMap).PoliticalPower);
        Assert.Equal(5, WorldMapEngine.EvaluateDailyTradeFlow(Atlas, s.WorldMap).ActiveDealCount);
    }

    [Fact]
    public void SignedOffersRepriceOnPolicyChangeAndDailyLedgerBalances()
    {
        var s = Start();
        Order(s, "trade_oil", "USA");
        ActiveTradeDeal Oil() => WorldMapEngine.FindTradeDeal(s.WorldMap, "USA")!;
        var original = Oil();
        Assert.Equal(38, original.DailyFuelIn);
        Assert.Equal(ReceiptStatus.Accepted, s.SetNationalLaw(Atlas, trade: TradeLawKind.OpenTrade).Status);
        Assert.Equal(43, Oil().DailyFuelIn);
        Assert.Equal(ReceiptStatus.Accepted, s.EquipPolicyCard(Atlas, "card_dip_barter").Status);
        Assert.True(Oil().DailyGoodsOut < original.DailyGoodsOut);
        Assert.True(Oil().DailyFuelIn > 43);
        int before = s.World.Stocks.Single(n => n.Id == "S").Fuel;
        var day = s.Step();
        Assert.Equal(Oil().DailyFuelIn, day.NetChange(Cargo.Fuel, reference: "TRD"));
        Assert.Equal(-Oil().DailyGoodsOut, day.NetChange(Cargo.Goods, reference: "TRD"));
        Assert.Equal(day.At("S").Fuel - before, day.NetChange(Cargo.Fuel, "S"));
    }

    [Fact]
    public void SkippedShipmentNeverChargesOrStarvesCheaperAndFreeImports()
    {
        var s = Start();
        Order(s, "trade_oil", "USA");
        Order(s, "trade_grain", "GBR");
        Order(s, "trade", "JPN");
        var rows = new List<TradeDelivery>();
        var flow = WorldMapEngine.EvaluateDailyTradeFlow(Atlas, s.WorldMap, availableGoods: 8, deliveries: rows);
        Assert.Equal(2, flow.ActiveDealCount);
        Assert.Equal(1, flow.PausedCount);
        Assert.Equal("工业品不足", rows[0].PausedReason);
        Assert.Equal(0, flow.FuelIn);
        Assert.Equal(8, flow.GoodsOut);
        Assert.Equal(rows[1].Deal.DailyGrainIn + rows[2].Deal.DailyGrainIn, flow.GrainIn);
        var full = WorldMapEngine.EvaluateDailyTradeFlow(Atlas, s.WorldMap, grainSpace: 0, fuelSpace: 0);
        Assert.Equal(3, full.PausedCount);
        Assert.Equal(0, full.GoodsOut);
        Assert.Equal(0, full.TreasuryIn);
    }

    [Fact]
    public void OnlyDeliveredShipmentsEarnTrustAndProgressSurvivesLoadingAndRepricing()
    {
        var empty = BaseScenario with
        {
            Nodes = BaseScenario.Nodes.Select(n => n.Id == "F" ? n with { Goods = 0 } : n).ToArray(),
            Rules = BaseScenario.Rules with { Manufacturing = 1 }
        };
        var s = Start(empty);
        Order(s, "trade_oil", "USA");
        Order(s, "trade", "GBR");
        int usa = s.WorldMap!.NationOpinions["USA"], gbr = s.WorldMap.NationOpinions["GBR"];
        s.StepTo(8);
        var snapshot = s.CaptureSessionSnapshot();
        var oldDeals = snapshot.WorldMap!.ActiveTradeDeals!.Select(d => d.NationCode == "USA"
            ? d with { DailyFuelIn = 62 } : d).ToArray();
        var loaded = CampaignSession.FromSessionSnapshot(empty, snapshot with
        {
            WorldMap = snapshot.WorldMap with { ActiveTradeDeals = oldDeals }
        });
        Assert.Equal(38, WorldMapEngine.FindTradeDeal(loaded.WorldMap, "USA")!.DailyFuelIn);
        Assert.Equal(ReceiptStatus.Accepted, loaded.SetNationalLaw(Atlas, trade: TradeLawKind.OpenTrade).Status);
        loaded.StepTo(10);
        Assert.Equal(usa, loaded.WorldMap!.NationOpinions["USA"]);
        Assert.Equal(gbr + 1, loaded.WorldMap.NationOpinions["GBR"]);
        Assert.Equal(0, WorldMapEngine.FindTradeDeal(loaded.WorldMap, "USA")!.SettledDays);
        Assert.Equal(10, WorldMapEngine.FindTradeDeal(loaded.WorldMap, "GBR")!.SettledDays);
    }

    [Fact]
    public void FirstSeasonPreviewIsIsolatedAndAgreesWithRealDeliveriesAndClosingBalance()
    {
        var s = Start();
        var map = s.WorldMap!;
        var offer = WorldMapEngine.ApplyAction(Atlas, map, 0, "trade_oil", "USA");
        Assert.True(offer.Success);
        var outlook = ForecastEngine.ProjectEconomy(s, Atlas, offer.State);
        Assert.Same(map, s.WorldMap);
        Assert.Empty(s.CommandLog);
        Assert.Equal(0, s.World.Day);
        Order(s, "trade_oil", "USA");
        s.Step();
        Assert.Equal(outlook.Deliveries, s.World.LastTradeDeliveries);
        CheckClosingBalance(s, outlook);
    }

    [Fact]
    public void ConstructionPreviewShowsLostContractBeforePayingForTheBuild()
    {
        var scarce = BaseScenario with
        {
            Nodes = BaseScenario.Nodes.Select(n => n.Id == "F" ? n with { Goods = 600 } : n).ToArray()
        };
        var s = Start(scarce);
        s.StepTo(29);
        var stock = s.AvailableWorldSupply;
        var build = RegionDevelopmentEngine.TryStartBuild(Atlas, s.WorldMap!, 29, "CHN_WEST",
            RegionBuildingKind.OilProspecting, stock);
        Assert.True(build.Ok, build.Message);
        Assert.True(ForecastEngine.ProjectEconomy(s, Atlas, s.WorldMap!).ContractSigned);
        var outlook = ForecastEngine.ProjectEconomy(s, Atlas, build.NextState, build.Cost);
        Assert.False(outlook.ContractSigned);
        Assert.Equal(110, outlook.ContractGoodsShortfall);
        Assert.Equal(stock, s.AvailableWorldSupply);
        Assert.Empty(RegionDevelopmentEngine.GetActiveBuilds(s.WorldMap));
        Assert.Equal(ReceiptStatus.Accepted, s.StartRegionBuild(Atlas, "CHN_WEST", RegionBuildingKind.OilProspecting).Status);
        CheckClosingBalance(s, outlook);
    }

    private static void CheckClosingBalance(CampaignSession s, EconomicOutlook outlook)
    {
        s.StepTo(s.Scenario.Duration);
        Assert.Equal(outlook.Goods, s.World.AvailableWorldSupply.Goods);
        Assert.Equal(outlook.Fuel, s.World.Stocks.Single(n => n.Id == "S").Fuel);
        Assert.Equal(outlook.FuelGap, s.World.TotalFuelGap);
        Assert.Equal(outlook.Planted, s.World.Planted);
        Assert.Equal(outlook.ContractSigned, s.World.ActiveContract != null);
    }

    [Fact]
    public void CancelledRoutesNoLongerProvideExtraExportDemandAndSettledDaysPersistOnDisk()
    {
        var s = Start();
        var dip = DiplomacyEngine.EvaluateSession(s);
        Order(s, "trade", "AUS");
        s.StepTo(9);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(directory.FullName, "commercial.json");
            SaveStore.Save(path, s, "贸易进度");
            var loaded = SaveStore.Load(path, BaseScenario).Session;
            Assert.Equal(9, WorldMapEngine.FindTradeDeal(loaded.WorldMap, "AUS")!.SettledDays);
            loaded.Step();
            Assert.Equal(s.WorldMap!.NationOpinions["AUS"] + 1, loaded.WorldMap!.NationOpinions["AUS"]);
            Assert.Equal(dip.TradePartnersCount + 1, WorldMapEngine.CountTradePartners(loaded.WorldMap, dip));
            Order(loaded, "cancel_trade", "AUS");
            Assert.Equal(dip.TradePartnersCount, WorldMapEngine.CountTradePartners(loaded.WorldMap, dip));
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void FirstProjectGetsNationalSlotsAndDiscoveryBonusMatchesCompletion()
    {
        var map = WorldMapEngine.CreateInitial(Atlas) with
        {
            PolicyState = new NationalPolicyState(CompletedFocusIds: ["foc_ind_survey", "foc_ind_grid"])
        };
        var current = RegionDevelopmentEngine.EvaluateNationalBonus(Atlas, map);
        Assert.Equal(3, current.MaxBuildSlots);
        Assert.Equal(15, current.BuildSpeedBonusPct);
        const RegionBuildingKind kind = RegionBuildingKind.OilProspecting;
        var expected = RegionDevelopmentEngine.PreviewCompletedLevel(Atlas, map, "CHN_WEST", kind);
        Assert.Equal(25, expected.DailyFuel);
        var build = RegionDevelopmentEngine.TryStartBuild(Atlas, map, 0, "CHN_WEST", kind, new WorldSupplyCost(5000, 5000));
        Assert.True(build.Ok, build.Message);
        var actual = WorldMapEngine.AdvanceDay(Atlas, build.NextState, build.Cost.Days).State;
        Assert.Equal(expected, RegionDevelopmentEngine.EvaluateNationalBonus(Atlas, actual));
    }
}
