using Tide.Sim;

namespace Tide.Tests;

public sealed class CityHouseholdTraceTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Fact]
    public void SaleShortfallFollowsTwoDaysOfInventoryDrawdown()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full);
        Assert.Equal(new[] { 14, 0, 0 }, trace.History[7..10].Select(d => d.StoreStock));
        var first = trace.First(PurchaseOutcome.SoldOut)!.Value;
        Assert.Equal((10, 87, 0, 0, 0), (first.Day, first.QueuePosition, first.AvailableGoods, first.Paid, first.Aid));
        Assert.Equal(14, trace.Receipts.Count(r => r.Day == 10 && r.Outcome == PurchaseOutcome.SoldOut));
        var next = trace.For(11, first.Household);
        Assert.Equal(1, next.PreviousMisses);
        Assert.InRange(next.QueuePosition, 1, 14);
        Assert.Equal(PurchaseOutcome.Purchased, next.Outcome);
    }

    [Fact]
    public void TrainingIncomeArrivesForTwentyOnlyAndActualAidFalls()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full);
        Assert.True(trace.For(17, 20).InTraining);
        Assert.False(trace.For(17, 21).InTraining);
        Assert.Equal(0, trace.For(17, 20).Income);
        Assert.Equal(13, trace.For(18, 20).Income);
        Assert.Equal(0, trace.For(18, 21).Income);
        Assert.Equal((450, 190), (trace.History[16].DayAid, trace.History[17].DayAid));
        Assert.Equal(100, trace.History[21].Sold);
        Assert.Equal(100, trace.History[21].DayAid);
    }

    [Fact]
    public void SameHouseholdCanRecoverWhenPaymentDeskOpens()
    {
        var closed = IndustrySocietyEngine.TraceCity(Full with { PaymentDesk = false });
        var blocked = closed.First(PurchaseOutcome.PaymentBlocked)!.Value;
        Assert.Equal(11, blocked.Day);
        Assert.Equal(0, blocked.Aid + blocked.Paid);
        Assert.Equal(blocked.AvailableFunds, blocked.Remaining);
        var opened = IndustrySocietyEngine.TraceCity(Full);
        Assert.Null(opened.First(PurchaseOutcome.PaymentBlocked));
        Assert.NotEqual(PurchaseOutcome.PaymentBlocked, opened.For(11, blocked.Household).Outcome);
    }

    [Fact]
    public void NoPartialAidWhenBudgetRunsOutAndPriceExceedsFunds()
    {
        var tight = IndustrySocietyEngine.TraceCity(Full with { Budget = 12000 });
        var gap = tight.First(PurchaseOutcome.Unaffordable)!.Value;
        Assert.Equal(37, gap.Day);
        Assert.True(gap.Need > gap.BudgetBefore);
        Assert.Equal(0, gap.Paid + gap.Aid);
        var deferred = IndustrySocietyEngine.TraceCity(Full with { Budget = 12000, PowerSaving = false });
        Assert.Equal(62, deferred.First(PurchaseOutcome.Unaffordable)!.Value.Day);
        Assert.Equal(PurchaseOutcome.Purchased, deferred.For(gap.Day, gap.Household).Outcome);
    }

    [Theory]
    [InlineData(15, 8930)]
    [InlineData(22, 8832)]
    [InlineData(29, 8734)]
    public void TracingNeverChangesOutcomes(int railDay, int total)
    {
        var policy = Full with { RailDay = railDay };
        var trace = IndustrySocietyEngine.TraceCity(policy);
        var normal = IndustrySocietyEngine.SimulateCityLivelihood(policy);
        Assert.Equal(total, trace.Summary.Sold);
        Assert.Equal(normal.Summary.Sold, trace.Summary.Sold);
        Assert.Equal(normal.History.Select(d => d.Cash), trace.History.Select(d => d.Cash));
        Assert.Equal(total, trace.Receipts.Count(r => r.Outcome == PurchaseOutcome.Purchased));
        Assert.Equal(trace.Summary.Spent, CityPolicyComparison.SetupCost(policy) + trace.Receipts.Sum(r => r.Aid));
        Assert.Throws<ArgumentOutOfRangeException>(() => trace.For(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => trace.For(1, 101));
    }
}
