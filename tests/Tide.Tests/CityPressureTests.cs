using Tide.Sim;

namespace Tide.Tests;

public class CityPressureTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Fact]
    public void AClosedDeskAffectsTheSameTwentyFamiliesThenRequiresAnotherVisit()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full with { PaymentDesk = false });
        Assert.Null(CityPressure.Read(trace, 11).Priority);
        var alert = CityPressure.Read(trace, 12);
        Assert.Equal((6, 20, 0, 0, 2), (alert.StartDay, alert.Consecutive, alert.Recheck, alert.Cleared, alert.Longest));
        Assert.Equal(trace.For(12, 88), alert.Priority);
        Assert.Equal(PurchaseOutcome.PaymentBlocked, alert.Priority!.Value.Outcome);
        var next = CityPressure.Read(trace, 13);
        Assert.Equal((0, 20, 0), (next.Consecutive, next.Recheck, next.Cleared));
        Assert.Equal(PurchaseOutcome.Purchased, next.Priority!.Value.Outcome);
        Assert.Equal(20, CityPressure.Read(trace, 14).Cleared);
        Assert.Equal(20, CityPressure.Read(trace, 18).Cleared);
        Assert.Equal(0, CityPressure.Read(trace, 19).Cleared);
    }

    [Fact]
    public void AChangingQueueOfSoldOutFamiliesIsNotAConsecutiveShortfall()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full);
        Assert.Equal(14, trace.History[11].Lack);
        for (int day = 1; day <= 90; day++) Assert.Null(CityPressure.Read(trace, day).Priority);
    }

    [Fact]
    public void PrioritizeLongestRealRunEvenWhenItBeganBeforeThisWeek()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full with { Budget = 12000 });
        Assert.Equal(2, CityPressure.Read(trace, 38).Consecutive);
        var end = CityPressure.Read(trace, 90);
        Assert.Equal((84, 10, 54), (end.StartDay, end.Consecutive, end.Longest));
        Assert.Equal(PurchaseOutcome.Unaffordable, end.Priority!.Value.Outcome);
        Assert.Equal("外贸", end.Priority.Value.Group);
    }

    [Fact]
    public void PrefixAgreesWithLongerTraceAndBoundsAreStrict()
    {
        var plan = Full with { PaymentDesk = false, Capacity = 36, Budget = 12000 };
        var full = IndustrySocietyEngine.TraceCity(plan);
        foreach (int day in new[] { 1, 11, 12, 13, 14, 37, 60 })
            Assert.Equal(CityPressure.Read(IndustrySocietyEngine.TraceCity(plan, day), day), CityPressure.Read(full, day));
        Assert.Throws<ArgumentOutOfRangeException>(() => CityPressure.Read(full, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CityPressure.Read(full, 91));
    }
}
