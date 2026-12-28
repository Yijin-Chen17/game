using Tide.Sim;

namespace Tide.Tests;

public class SupplyDeadlineTests
{
    // checks/industry.py, nine independent 180-day series (GDD 04 §7.3).
    [Theory]
    [InlineData("export_first", 20, 20, 40, 63, null)]
    [InlineData("on_demand", 19, 19, 41, 60, null)]
    [InlineData("reserve_18", 15, 15, 45, 48, null)]
    [InlineData("keep_running", 0, 0, 60, 3, null)]
    [InlineData("domestic_early", 11, 27, 0, 36, 69)]
    [InlineData("domestic_late", 15, 15, 45, 48, null)]
    [InlineData("emergency_salvage", 15, 15, 22, 48, 137)]
    [InlineData("barter_trade", 20, 23, 19, 72, 73)]
    [InlineData("barter_blackout", 20, 23, 34, 72, 73)]
    public void CompletedAndUnfilledOrdersStayDistinct(string id, int early, int onTime, int unfilled,
        int firstMiss, int? firstLate)
    {
        var plan = IndustrySocietyEngine.ResolveSupplyPreset(id);
        var (s, days) = IndustrySocietyEngine.SimulateSupplyChain(plan);
        Assert.Equal(early, s.DeliveredByDay60);
        Assert.Equal(firstMiss, s.FirstMissedDeadline);
        Assert.Equal(firstLate, s.FirstLateShipment);
        Assert.Equal(onTime, s.OnTimeOrders);
        Assert.Equal(unfilled, s.Backlog);
        Assert.Equal(60, s.OnTimeOrders + s.LateOrders + s.Backlog);
        if (id == "domestic_early")
        {
            Assert.Equal(131, s.FirstBacklogClearance);
            Assert.Equal(new[] { 0, 1, 0 }, days[130..133].Select(d => d.Backlog));
            Assert.Equal(133, s.FinalBacklogClearance);
        }
        else Assert.Null(s.FinalBacklogClearance);
        int shipped = 0;
        foreach (var day in days)
        {
            shipped += day.Shipped;
            Assert.Equal(day.Day / 3, shipped + day.Backlog);
            if (day.Shipped > 0) Assert.Equal(day.Day > 3 * shipped ? 1 : 0, day.Late);
        }
    }

    [Fact]
    public void TruncatedSeriesDoesNotPredictARecoveryOrAFutureDeadline()
    {
        var plan = IndustrySocietyEngine.ResolveSupplyPreset("domestic_early");
        var (s, _) = IndustrySocietyEngine.SimulateSupplyChain(plan, 59);
        Assert.Null(s.DeliveredByDay60);
        Assert.Equal(36, s.FirstMissedDeadline);
        Assert.Null(s.FirstLateShipment);
        Assert.Null(s.FirstBacklogClearance);
    }
}
