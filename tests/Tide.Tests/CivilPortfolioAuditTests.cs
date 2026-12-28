using Tide.Sim;

namespace Tide.Tests;

public sealed class CivilPortfolioAuditTests
{
    [Fact]
    public void AllPriorityOrdersCompareSameActualCalendarAndTrackPolicyWait()
    {
        var scenario = Scenario.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
        var map = TheaterTopology.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));
        // 300 days suffice for all three serial projects; actual overnight entry additionally runs to D730.
        var report = CivilPortfolioAuditor.RunAudit(scenario, map, "port-escort", 300);
        Assert.True(report.Passed, string.Join("\n", report.Errors));
        Assert.Equal(13, report.Routes.Length);
        Assert.Equal(6, report.Routes.Count(r => r.PolicySlots == 1));
        Assert.Equal(6, report.Routes.Count(r => r.PolicySlots == 2));
        Assert.Equal(6, report.Routes.Where(r => r.PolicySlots == 2)
            .Select(r => string.Join("/", r.PriorityOrder)).Distinct().Count());

        var zero = new NationalProjectBalances(0, 0, 0);
        var total = new NationalProjectBalances(3100, 14500, 60);
        foreach (var route in report.Routes)
        {
            Assert.Equal(new[] {0, 30, 90, 120, 180, 240, 300}, route.Points.Select(p => p.ElapsedDay));
            Assert.All(route.Points, p =>
            {
                Assert.Equal(report.Opening.ActualDay + p.ElapsedDay, p.ActualDay);
                Assert.Equal(report.Opening.Date.AddDays(p.ElapsedDay), p.Date);
                Assert.InRange(p.ActiveCount, 0, route.PolicySlots);
                Assert.Equal(p.ActiveCount, p.StartedCount - p.CompletedCount);
                Assert.True(p.Reserve.Goods >= 0 && p.Reserve.Treasury >= 0 && p.Reserve.ControlUnits >= 0);
            });
            if (route.PolicySlots == 0)
            {
                Assert.Empty(route.Projects);
                Assert.All(route.Points, p => Assert.Equal(zero, p.Invested));
                continue;
            }
            Assert.Equal(0, route.Projects[0].StartElapsedDay);
            Assert.Equal(3, route.Points[^1].CompletedCount);
            Assert.Equal(total, route.Points[^1].Invested);
            Assert.All(route.Projects, t =>
            {
                var def = NationalProjectCatalog.Find(t.ProjectId)!;
                Assert.Equal(0, t.FirstLegalMorning);
                Assert.Equal(t.StartElapsedDay, t.WaitingDays);
                Assert.Equal(t.StartElapsedDay + def.DurationDays, t.CompletionElapsedDay);
                Assert.Equal(0, t.ShortageDays);
                Assert.Equal(zero, t.MaxObservedDeficit);
            });
        }

        string[] order = ["proj_control_line", "proj_elec_rail", "proj_urban_grid"];
        var serial = report.Routes.Single(r => r.PolicySlots == 1 && r.PriorityOrder.SequenceEqual(order));
        var parallel = report.Routes.Single(r => r.PolicySlots == 2 && r.PriorityOrder.SequenceEqual(order));
        Assert.Equal(new int?[] {0, 90, 210}, serial.Projects.Select(p => p.StartElapsedDay));
        Assert.Equal(new int?[] {90, 210, 300}, serial.Projects.Select(p => p.CompletionElapsedDay));
        Assert.Equal(new[] {0, 90, 210}, serial.Projects.Select(p => p.SerialPolicyDays));
        Assert.All(serial.Projects, t => Assert.Equal(0, t.SlotFullDays));
        Assert.Equal(new int?[] {0, 0, 90}, parallel.Projects.Select(p => p.StartElapsedDay));
        Assert.Equal(new int?[] {90, 120, 180}, parallel.Projects.Select(p => p.CompletionElapsedDay));
        Assert.Equal(new[] {0, 0, 90}, parallel.Projects.Select(p => p.SlotFullDays));
        Assert.All(parallel.Projects, t => Assert.Equal(0, t.SerialPolicyDays));
        Assert.Equal(0, serial.Points[0].CompletedCount);
        Assert.Equal(2, parallel.Points[0].ActiveCount);
        Assert.Equal(1, serial.Points[0].ActiveCount);
    }

    [Fact]
    public void TruncatedObservationDoesNotClaimUnstartedOrUnfinishedProjectsCompleted()
    {
        var scenario = Scenario.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
        var map = TheaterTopology.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));
        var report = CivilPortfolioAuditor.RunAudit(scenario, map, "port-escort", 15);
        Assert.True(report.Passed, string.Join("\n", report.Errors));
        var parallel = report.Routes.First(r => r.PolicySlots == 2);
        Assert.Equal(2, parallel.Points[^1].StartedCount);
        Assert.Equal(0, parallel.Points[^1].CompletedCount);
        Assert.Null(parallel.Projects[2].StartElapsedDay);
        Assert.Equal(15, parallel.Projects[2].WaitingDays);
        Assert.Equal(15, parallel.Projects[2].SlotFullDays);
        Assert.All(parallel.Projects, t => Assert.Null(t.CompletionElapsedDay));
        Assert.Equal(15, parallel.Points[^1].ElapsedDay);
        Assert.Contains("未观测到", CivilPortfolioAuditor.FormatMarkdown(report));
    }
}
