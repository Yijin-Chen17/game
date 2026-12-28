using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class FarmReserveTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static CampaignSession Held(int amount, string plan = "port-escort", bool freight = false)
    {
        var s = new CampaignSession(Sc, Sc.Select(plan));
        s.StepTo(64);
        var cmd = freight ? CommandEnvelope.Freight(s.NextRequestId(), "OUT", "A", "S", Cargo.Fuel, amount)
            : CommandEnvelope.Reserve(s.NextRequestId(), "A", amount);
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(cmd, s.CurrentRevision).Status);
        return s;
    }

    [Theory]
    [InlineData(500, false)]
    [InlineData(500, true)]
    [InlineData(2000, true)]
    public void OnlyFreeStockCanBePlantedBeforeRelease(int held, bool freight)
    {
        var s = Held(held, freight: freight);
        var report = s.Step();
        Assert.Equal(2000 - held, report.Planted);
        Assert.Equal(held, report.At("A").Fuel);
        Assert.Equal(0, report.At("A").Held);
        Assert.Equal(-report.Planted, report.NetChange(Cargo.Fuel, "A"));
        Assert.Empty(s.PendingManualFreight);
        Assert.DoesNotContain("晚到", ScenarioEvents.GetPendingDecision(s)!.Body);
    }

    [Fact]
    public void FreeStockSurvivesReloadAndIsNotConfusedWithLateArrival()
    {
        var s = Held(500, "grain-first");
        var body = JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var loaded = CampaignSession.FromSessionSnapshot(Sc, JsonSerializer.Deserialize<SessionSnapshot>(body, Scenario.JsonOptions)!);
        var goal = SituationDirector.Evaluate(loaded).Goals.Single(g => g.Id == "goal_sowing");
        Assert.Equal(25, goal.ProgressPercent);
        Assert.True(goal.AtRisk);
        Assert.Contains("预留 500", goal.ProgressText);
        var report = loaded.Step();
        Assert.Equal((500, 1500), (report.Planted, report.At("A").Fuel));
        var evt = ScenarioEvents.GetPendingDecision(loaded)!;
        Assert.Contains("预留 500", evt.Body);
        Assert.Contains("1,000 份油晚到", evt.Body);
        loaded.StepTo(90);
        Assert.Contains("预留 500", ScenarioEvents.BuildEpilogue(loaded).CausalFindings[1]);
        Assert.Equal(64, s.World.Day);
    }

    [Fact]
    public void ReleasingBeforeSowingRestoresCoverageWithoutAddingFuel()
    {
        var s = Held(500);
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(CommandEnvelope.Reserve(s.NextRequestId(), "A", -500), s.CurrentRevision).Status);
        Assert.Equal(100, SituationDirector.Evaluate(s).Goals.Single(g => g.Id == "goal_sowing").ProgressPercent);
        Assert.Equal(2000, s.Step().Planted);
    }
}
