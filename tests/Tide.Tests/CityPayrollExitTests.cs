using Tide.Sim;

namespace Tide.Tests;

public class CityPayrollExitTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Fact]
    public void AWeekOfArrearsCountsAsOnePosting()
    {
        var trial = IndustrySocietyEngine.ComparePayrollExits(Full with { Budget = 12000 }, 7)!;
        Assert.Equal(new CityPayrollExitOption(20, 8174, 3794, 686, 140, 1677, 307), trial.Scheduled);
        Assert.Equal(new CityPayrollExitOption(27, 8153, 3794, 679, 168, 1757, 216), trial.Posted);
        Assert.Equal(-10, trial.Posted.OtherSales - trial.Scheduled.OtherSales);
    }

    [Fact]
    public void IncreasingBudgetReversesTheVolumeTradeoff()
    {
        var trial = IndustrySocietyEngine.ComparePayrollExits(Full, 7)!;
        Assert.Equal(new CityPayrollExitOption(20, 8760, 9654, 100, 140, 1677, 893), trial.Scheduled);
        Assert.Equal(new CityPayrollExitOption(27, 8832, 10584, 0, 168, 1766, 886), trial.Posted);
    }

    [Theory]
    [InlineData(12000)]
    [InlineData(30000)]
    public void NoDelayMatchesExistingTwoWageReview(int budget)
    {
        var p = Full with { Budget = budget };
        var existing = IndustrySocietyEngine.ReviewCityAid(p, 1).Single(r => r.Scope == AidScope.AfterTwoWages);
        var trial = IndustrySocietyEngine.ComparePayrollExits(p, 0)!;
        Assert.Equal(trial.Scheduled, trial.Posted);
        Assert.Equal((existing.FirstExitDay, existing.Sold, existing.Aid),
            (trial.Posted.ExitDay, trial.Posted.Sales, trial.Posted.Aid));
    }

    [Fact]
    public void NoPostedExitIsInventedWhenPaymentFallsOutsideTrial()
    {
        var x = IndustrySocietyEngine.ComparePayrollExits(Full, 90)!;
        Assert.Null(x.Posted.ExitDay);
        Assert.Equal(20, x.Scheduled.ExitDay);
        Assert.Null(IndustrySocietyEngine.ComparePayrollExits(Full with { JobRetraining = false }, 7));
        Assert.Null(IndustrySocietyEngine.ComparePayrollExits(Full with { PurchaseAid = false }, 7));
        Assert.Null(IndustrySocietyEngine.ComparePayrollExits(Full with { Budget = 1 }, 7));
        var later = IndustrySocietyEngine.ComparePayrollExits(Full with { ShockDay = 13 }, 1)!;
        Assert.Equal(25, later.Scheduled.ExitDay);
        Assert.Equal(26, later.Posted.ExitDay);
    }
}
