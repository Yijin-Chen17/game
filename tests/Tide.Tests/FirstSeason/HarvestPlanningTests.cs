using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class HarvestPlanningTests
{
    private static readonly Scenario Scenario = Tide.Sim.Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Tide.Sim.Scenario.FileName)));

    [Theory]
    [InlineData("grain-first", 1000)]
    [InlineData("port-escort", 2000)]
    public void IsolatedSowForecastMatchesPhysicalDebitAndPreservesSnapshot(string plan, int expected)
    {
        var session = new CampaignSession(Scenario, Scenario.Select(plan));
        session.EnsureWorldMap(WorldAtlas.Default);
        session.StepTo(60);
        string State() => JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Tide.Sim.Scenario.JsonOptions);
        var before = State();
        var forecast = HarvestFuelBasis.Read(session, WorldAtlas.Default);
        Assert.Equal(expected, forecast.Fuel);
        Assert.False(forecast.Settled);
        Assert.Equal(before, State());
        var d = session.GovernanceDirective with { GrainFirst = false, BeanPlots = 30 };
        Assert.Equal(ReceiptStatus.Accepted, session.Submit(CommandEnvelope.GovernanceOrder(
            session.NextRequestId("test"), d), session.CurrentRevision).Status);
        var restored = CampaignSession.FromSessionSnapshot(Scenario,
            JsonSerializer.Deserialize<SessionSnapshot>(State(), Tide.Sim.Scenario.JsonOptions)!);
        restored.AttachWorldAtlas(WorldAtlas.Default);
        restored.StepTo(Scenario.Rules.SowDay);
        Assert.Equal(d, restored.GovernanceDirective);
        Assert.Equal(expected, restored.World.Planted);
        Assert.Equal(forecast.Evaluate(d), restored.EvaluateGovernance().Harvest);
        Assert.Equal(forecast with { Settled = true }, HarvestFuelBasis.Read(restored, WorldAtlas.Default));
    }

    [Fact]
    public void SameFuelDifferentPriorityMatchesGdd()
    {
        var budget = new HarvestFuelBasis(65, 2000, 1600, false);
        var grain = budget.Evaluate(new(GrainFirst: true));
        var beans = budget.Evaluate(new(GrainFirst: false));
        Assert.Equal((675, 13, 39), (grain.GrainFood, grain.OilBatches, grain.FeedMeal));
        Assert.Equal((595, 25, 75), (beans.GrainFood, beans.OilBatches, beans.FeedMeal));
        Assert.Equal((75, 5), (grain.PoweredGrainPlots, grain.PoweredBeanPlots));
        Assert.Equal((55, 25), (beans.PoweredGrainPlots, beans.PoweredBeanPlots));
    }

    [Fact]
    public void All2424GddCasesConserveSeedHarvestProcessingAndFuel()
    {
        int count = 0;
        for (int beans = 0; beans <= 100; beans++)
        foreach (var fuel in new[] { 0, 1600, 2000, 2222 })
        foreach (var cap in new[] { 0, 12, 40 })
        foreach (var first in new[] { true, false })
        {
            var h = IndustrySocietyEngine.SimulateHarvestProcessing(beans, fuel, cap, first);
            int plots = Math.Min(100, fuel / 20);
            int poweredBeans = first ? Math.Max(0, plots - (100 - beans)) : Math.Min(beans, plots);
            int grossBeans = beans * 3 + poweredBeans * 3;
            int grossGrain = (100 - beans) * 6 + (plots - poweredBeans) * 4;
            Assert.Equal(poweredBeans, h.PoweredBeanPlots);
            Assert.Equal(plots - poweredBeans, h.PoweredGrainPlots);
            Assert.Equal(grossGrain + grossBeans, 100 + h.GrainFood + h.OilBatches + h.FeedMeal + h.PressLoss + h.UnpressedBeans);
            Assert.Equal(fuel, 20 * (h.PoweredGrainPlots + h.PoweredBeanPlots) + h.LeftFuel);
            Assert.Equal((grossBeans - beans) / 5 > cap, h.PressLimited);
            count++;
        }
        Assert.Equal(2424, count);
    }

    [Fact]
    public void InvalidPlotsAndCapacityCannotEnterTheDirective()
    {
        var session = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        var before = session.CurrentRevision;
        foreach (var d in new[] { new GovernanceDirective(BeanPlots: -1), new(BeanPlots: 101), new(PressCapacity: -1) })
        {
            var rc = session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId("test"), d), before);
            Assert.Equal(ReceiptStatus.Rejected, rc.Status);
            Assert.Equal(before, session.CurrentRevision);
        }
    }
}
