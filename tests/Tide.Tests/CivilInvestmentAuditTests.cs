using Tide.Sim;

namespace Tide.Tests;

public sealed class CivilInvestmentAuditTests
{
    [Fact]
    public void RoutesUseSameOpeningAndValidReceiptAmounts()
    {
        var scenario = Scenario.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
        var map = TheaterTopology.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));
        var report = CivilInvestmentAuditor.RunAudit(scenario, map, "port-escort");
        Assert.True(report.Passed);
        Assert.Equal(4, report.Routes.Length);
        Assert.Contains(report.Routes, r => r.StartAccepted);
        foreach (var route in report.Routes)
        {
            Assert.Equal(new[] {0,30,120,365}, route.Points.Select(p => p.ElapsedDays));
            Assert.All(route.Points, p => { Assert.Equal(report.OpeningDay + p.ElapsedDays, p.ActualDay); Assert.InRange(p.SatisfactionPermille, 0, 10000); });
            Assert.Equal(report.OpeningControl - route.DebitedControl, route.Points[0].ControlUnits);
            Assert.Equal(report.OpeningGoods - route.DebitedGoods, route.Points[0].Goods);
            Assert.Equal(report.OpeningTreasury - route.DebitedTreasury, route.Points[0].Treasury);
            if (route.StartAccepted)
                Assert.True(route.Points[^1].Completed);
        }
    }
}
