using Tide.Sim;

namespace Tide.Tests;

public class CityAidCoverageTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Theory]
    [InlineData(true, 86)]
    [InlineData(false, 75)]
    [InlineData(false, 86)]
    [InlineData(false, 100)]
    public void FirstShortfallMatchesASeparateRunFromOpening(bool rail, int capacity)
    {
        var plan = Full with { Budget = 12000, ElectricTransit = rail, Capacity = capacity, JobRetraining = rail };
        var baseCase = IndustrySocietyEngine.TraceCity(plan);
        int day = baseCase.First(PurchaseOutcome.Unaffordable)!.Value.Day;
        var trial = CityAidCoverage.Read(baseCase, day);
        // Up to the first funding failure the higher budget cannot affect sales.
        var replay = IndustrySocietyEngine.TraceCity(plan with { Budget = plan.Budget + trial.ExtraBudget }, day);
        var after = replay.History[^1];
        Assert.Equal(after.Sold, trial.Sales);
        Assert.Equal(after.DayAid, trial.Aid);
        Assert.Equal(0, after.Cash);
        foreach (var r in baseCase.Receipts.Where(r => r.Day == day))
        {
            var change = replay.For(day, r.Household);
            Assert.Equal(r.QueuePosition, change.QueuePosition);
            bool now = change.Outcome == PurchaseOutcome.Purchased;
            bool before = r.Outcome == PurchaseOutcome.Purchased;
            Assert.Equal(now && !before, trial.Gained.Contains(r));
            Assert.Equal(before && !now, trial.Displaced.Contains(r));
        }
        Assert.Equal(trial.Gained, CityAidCoverage.Read(IndustrySocietyEngine.TraceCity(plan, day), day).Gained);
    }

    [Fact]
    public void DisabledAidAndScarceStockCanDisplaceOtherBuyersWithoutNewMoney()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full with { PurchaseAid = false });
        var later = CityAidCoverage.Read(trace, 15);
        Assert.Equal((100, 240, 30, 0), (later.Sales, later.Aid, later.Gained.Length, later.Displaced.Length));
        var trial = CityAidCoverage.Read(trace, 13);
        Assert.Equal((86, 208, 26, 10), (trial.Sales, trial.Aid, trial.Gained.Length, trial.Displaced.Length));
        Assert.Equal(0, trial.ExtraBudget);
        Assert.True(trial.Aid > 0);
        Assert.NotEmpty(trial.Displaced);
        Assert.Equal(trial.Sales, trace.History[12].Sold + trial.Gained.Length - trial.Displaced.Length);
        Assert.All(trial.Displaced, r => Assert.Equal(PurchaseOutcome.Purchased, r.Outcome));
        Assert.All(trial.Gained, r => Assert.Equal(PurchaseOutcome.Unaffordable, r.Outcome));
    }

    [Fact]
    public void BlockedPaymentsStayBlockedAndTruncatedDaysStayUnknown()
    {
        var trace = IndustrySocietyEngine.TraceCity(new(), 11);
        var trial = CityAidCoverage.Read(trace, 11);
        Assert.Equal(80, trial.Sales);
        Assert.DoesNotContain(trial.Gained, r => r.Household > 80);
        Assert.Throws<ArgumentOutOfRangeException>(() => CityAidCoverage.Read(trace, 12));
        Assert.Throws<ArgumentOutOfRangeException>(() => CityAidCoverage.Read(trace, 0));
    }
}
