using Tide.Sim;

namespace Tide.Tests;

public sealed class S6CIndustrySocietyTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Fact]
    public void NineSupplyChainPlans_AndLineDelaySensitivities_MatchIndustryPy()
    {
        (string Id, int? FirstGap, int Jobs, int Repairs, int Shipped, int Late, int EndStock)[] expected =
        [
            ("export_first", 66, 201, 30, 20, 0, 0),
            ("on_demand", 72, 219, 33, 19, 0, 0),
            ("reserve_18", 96, 291, 45, 15, 0, 0),
            ("keep_running", null, 540, 90, 0, 0, 0),
            ("domestic_early", null, 540, 91, 60, 33, 41),
            ("domestic_late", 96, 291, 45, 15, 0, 0),
            ("emergency_salvage", 72, 393, 66, 38, 23, 18),
            ("barter_trade", null, 540, 91, 41, 18, 20),
            ("barter_blackout", null, 540, 91, 26, 3, 20)
        ];

        foreach (var e in expected)
        {
            var plan = IndustrySocietyEngine.ResolveSupplyPreset(e.Id);
            var (s, h) = IndustrySocietyEngine.SimulateSupplyChain(plan);
            Assert.Equal(e.FirstGap, s.FirstJobGapDay);
            Assert.Equal(360, s.TotalCivil);
            Assert.Equal(e.Jobs, s.TotalJobs);
            Assert.Equal(e.Repairs, s.TotalRepairs);
            Assert.Equal(e.Shipped, s.DeliveredOrders);
            Assert.Equal(e.Late, s.LateOrders);
            Assert.Equal(e.EndStock, s.EndStock);
            Assert.Equal(60, s.Backlog + s.DeliveredOrders);
            Assert.All(h, r => Assert.InRange(r.ActiveJobs, 0, 3));
        }

        // Line delay sensitivity on domestic_early
        var earlyPlan = IndustrySocietyEngine.ResolveSupplyPreset("domestic_early");
        foreach (var (delay, jobs, shipped, late, stock) in new[]
        {
            (30, 540, 60, 0, 101),
            (45, 540, 60, 13, 71),
            (60, 540, 60, 33, 41),
            (75, 540, 57, 46, 20),
            (90, 519, 49, 38, 18),
            (120, 429, 34, 23, 18)
        })
        {
            var (s, _) = IndustrySocietyEngine.SimulateSupplyChain(earlyPlan, lineDelay: delay);
            Assert.Equal((jobs, shipped, late, stock), (s.TotalJobs, s.DeliveredOrders, s.LateOrders, s.EndStock));
        }
    }

    [Fact]
    public void DepotMaintenanceTurnaround_MatchesIndustryPy()
    {
        foreach (var (arrival, ready, full) in new (int, int?, int?)[]
        {
            (0, null, null),
            (2, 4, 9),
            (6, 8, 13),
            (12, 14, 19)
        })
        {
            var d = IndustrySocietyEngine.SimulateDepotMaintenance(arrivalDay: arrival);
            Assert.Equal(ready, d.EarliestReadyMorning);
            Assert.Equal(full, d.FullRepairEvening);
            Assert.Equal(32, d.TotalRepairCost);
        }
    }

    [Fact]
    public void CityLivelihood_BankClearing_AndHarvestCrushing_MatchSocietyPy()
    {
        // R1: City 100-household 90-day livelihood policies
        Assert.Equal(6566, IndustrySocietyEngine.SimulateCityLivelihood(new CityPolicy()).Summary.Sold);
        Assert.Equal(6636, IndustrySocietyEngine.SimulateCityLivelihood(new CityPolicy(PriceCap: true)).Summary.Sold);
        Assert.Equal(7765, IndustrySocietyEngine.SimulateCityLivelihood(new CityPolicy(PurchaseAid: true)).Summary.Sold);
        Assert.Equal(7827, IndustrySocietyEngine.SimulateCityLivelihood(new CityPolicy(JobRetraining: true)).Summary.Sold);
        Assert.Equal(6606, IndustrySocietyEngine.SimulateCityLivelihood(new CityPolicy(ElectricTransit: true)).Summary.Sold);

        var (joint, hist) = IndustrySocietyEngine.SimulateCityLivelihood(
            new CityPolicy(ElectricTransit: true, JobRetraining: true, PaymentDesk: true, PurchaseAid: true, PowerSaving: true));
        Assert.Equal(8832, joint.Sold);
        Assert.Equal(12681, joint.RemainingCash);
        Assert.Equal(70, joint.EndPaidJobs);
        Assert.Equal(0, joint.PowerLoss);
        Assert.Equal([48, 86, 34], joint.MissedByGroup);
        Assert.Equal((50, 20), (hist[16].PaidJobs, hist[16].Trainees));
        Assert.Equal((70, 0), (hist[17].PaidJobs, hist[17].Trainees));

        // Tight budget trade-off: immediate power-saving crowds out household aid (8300 vs 8550)
        Assert.Equal(8300, IndustrySocietyEngine.SimulateCityLivelihood(
            new CityPolicy(true, true, true, true, false, true, Budget: 12000)).Summary.Sold);
        Assert.Equal(8550, IndustrySocietyEngine.SimulateCityLivelihood(
            new CityPolicy(true, true, true, true, false, false, Budget: 12000)).Summary.Sold);

        // R2: Bank liquidity clearing vs capital solvency
        var b0 = IndustrySocietyEngine.SimulateBankClearing();
        Assert.Equal(15, b0.PendingSettlement);
        var bBad = IndustrySocietyEngine.SimulateBankClearing(bridge: 15, writeoff: 18, recap: 0);
        Assert.Equal(0, bBad.PendingSettlement);
        Assert.Equal(-8, bBad.FinalState.Capital);
        var bFixed = IndustrySocietyEngine.SimulateBankClearing(bridge: 15, writeoff: 18, recap: 8);
        Assert.Equal(0, bFixed.FinalState.Capital);

        // R3: Harvest and oilseed crushing bottleneck
        var hFull = IndustrySocietyEngine.SimulateHarvestProcessing(25, 2000, 40, true);
        Assert.Equal((675, 25, 75, 0, 0), (hFull.GrainFood, hFull.OilBatches, hFull.FeedMeal, hFull.UnpressedBeans, hFull.LeftFuel));
        var hBottleneck = IndustrySocietyEngine.SimulateHarvestProcessing(25, 2000, 12, true);
        Assert.Equal((675, 12, 36, 65, 0), (hBottleneck.GrainFood, hBottleneck.OilBatches, hBottleneck.FeedMeal, hBottleneck.UnpressedBeans, hBottleneck.LeftFuel));
    }

    [Fact]
    public void SessionIntegration_GovernanceOrderPersistence_AndSowingFuelCoupling()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("grain-first"));
        session.StepTo(66); // grain-first sows only 1,000 fuel -> harvest oil drops dynamically!

        var dir = new GovernanceDirective(
            SupplyPresetId: "barter_trade",
            City: new CityPolicy(true, true, true, true, false, false, Budget: 12000),
            PressCapacity: 12);
        var rc = session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId("test"), dir), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);

        var snap = session.EvaluateGovernance();
        Assert.Equal(1000, snap.Harvest.FarmFuel);
        Assert.Equal(8550, snap.City.Sold);
        Assert.Equal(41, snap.Supply.DeliveredOrders);

        string tmpSave = Path.Combine(Path.GetTempPath(), $"tide_s6c_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tmpSave, session, "S6C工民存档");
            var loaded = SaveStore.Load(tmpSave, BaseScenario);
            Assert.Equal("barter_trade", loaded.Session.GovernanceDirective.SupplyPresetId);
            Assert.Equal(12, loaded.Session.GovernanceDirective.PressCapacity);
        }
        finally
        {
            if (File.Exists(tmpSave)) File.Delete(tmpSave);
            if (File.Exists(tmpSave + ".bak")) File.Delete(tmpSave + ".bak");
        }
    }
}
