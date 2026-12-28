using Tide.Sim;

namespace Tide.Tests;

public sealed class BalanceCheckpointTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    [Fact]
    public void CheckpointObservationPreservesRouteOutcomeAndRecordsTimeOrderedStates()
    {
        var spec = BalanceAuditor.StandardRoutes.Single(r => r.Id == "peace_community");
        var baseline = BalanceAuditor.SimulateRoute(BaseScenario, EastAsia, spec);
        var checkpoints = new List<BalanceRouteCheckpoint>();
        var withObserver = BalanceAuditor.SimulateRoute(BaseScenario, EastAsia, spec, checkpoints.Add);
        Assert.Equal(baseline, withObserver);
        Assert.True(checkpoints.Count >= 14);
        Assert.All(checkpoints, c => Assert.Equal(spec.Id, c.RouteId));
        Assert.Equal(checkpoints.Select(c => c.Date).OrderBy(d => d), checkpoints.Select(c => c.Date));
        var final = checkpoints[^1];
        Assert.Equal(baseline.EndDate, final.Date);
        Assert.Equal(baseline.EndFuel, final.Fuel);
        Assert.Equal(baseline.EndControlUnits, final.ControlUnits);
        Assert.Equal(baseline.EndTreasury, final.Treasury);
        Assert.Equal(baseline.ShortageDays, final.ShortageDays);
    }

    [Fact]
    public void RouteReportIncludesObservedCeilingRatherThanInventedDailyDuration()
    {
        var audit = BalanceAuditor.RunAudit(BaseScenario, EastAsia);
        Assert.True(audit.Passed);
        foreach (var o in audit.Outcomes)
        {
            var trace = audit.Checkpoints.Where(c => c.RouteId == o.Spec.Id).ToArray();
            Assert.NotEmpty(trace);
            Assert.Equal(o.EndDate, trace[^1].Date);
        }
        var markdown = BalanceAuditor.FormatMarkdown(audit);
        Assert.Contains("路径采样", markdown);
        Assert.Contains("不代表持续时间", markdown);
        Assert.Contains("peace_community", markdown);
    }
}
