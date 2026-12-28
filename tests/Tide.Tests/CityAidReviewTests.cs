using Tide.Sim;

namespace Tide.Tests;

public class CityAidReviewTests
{
    private static readonly CityPolicy Full = new GovernanceDirective().EffectiveCity;

    [Theory]
    [InlineData(30000, 18, 80, 7244, 7395, 20, 36, 12761)]
    [InlineData(12000, 18, 80, 6720, 2155, 544, 36, 1)]
    [InlineData(12000, 15, 86, 6978, 3415, 544, 78, 1)]
    [InlineData(30000, 22, 100, 6900, 6900, 0, 0, 12681)]
    [InlineData(12000, 37, 98, 4868, 80, 532, 0, 1)]
    public void MatchesIndependentReview(int budget, int day, int today, int sold, int aid, int gap, int lack, int cash)
    {
        var policy = Full with { Budget = budget };
        var rows = IndustrySocietyEngine.ReviewCityAid(policy, day);
        var r = rows[1];
        Assert.Equal((today, sold, aid, gap, lack, cash), (r.Today, r.Sold, r.Aid, r.Gap, r.Lack, r.Remaining));
        int opening = day == 1 ? budget - CityPolicyComparison.SetupCost(policy)
            : IndustrySocietyEngine.SimulateCityLivelihood(policy, day - 1).Summary.RemainingCash;
        foreach (var a in rows)
        {
            Assert.Equal(opening, a.Aid + a.Remaining);
            Assert.Equal(rows[0].Sold - a.Lost + a.Gained, a.Sold);
            Assert.Equal((91 - day) * 100, a.Sold + a.Gap + a.Lack);
        }
        if (day == 18) Assert.True(r.Lost > 0 && r.Gained > 0);
    }

    [Theory]
    [InlineData(30000, 18, 20, 86, 7244, 7508, 14, 12648)]
    [InlineData(12000, 18, 20, 86, 6708, 2148, 550, 8)]
    [InlineData(30000, 22, 22, 100, 6900, 6900, 0, 12681)]
    [InlineData(12000, 22, 22, 100, 6368, 1580, 532, 1)]
    public void ExitDependsOnTwoRealPaydaysAndTheReviewWindow(int budget, int day, int first,
        int today, int sold, int aid, int gap, int cash)
    {
        var rows = IndustrySocietyEngine.ReviewCityAid(Full with { Budget = budget }, day);
        var row = rows.Single(r => r.Scope == AidScope.AfterTwoWages);
        Assert.Equal((first, 20), (row.FirstExitDay, row.ExitingHouseholds));
        Assert.Equal((today, sold, aid, gap, cash), (row.Today, row.Sold, row.Aid, row.Gap, row.Remaining));
        if (day == 18) Assert.True(row.FirstLost is { Day: 20, Household: <= 20 });
        Assert.Equal(rows[0].Sold - row.Lost + row.Gained, row.Sold);
    }

    [Fact]
    public void OldWagesAndFixedBenefitsAreNotNewJobWages()
    {
        var rows = IndustrySocietyEngine.ReviewCityAid(Full with { JobRetraining = false }, 1);
        Assert.Equal(rows[0], rows[3] with { Scope = AidScope.Retain });
        var delayed = IndustrySocietyEngine.ReviewCityAid(Full with { ShockDay = 11 }, 1)[3];
        Assert.Equal((23, 20), (delayed.FirstExitDay, delayed.ExitingHouseholds));
    }

    [Theory]
    [InlineData(30000, 1, 20, 20, -40, 0, -40)]
    [InlineData(30000, 2, 743, 49, -7435, 0, -40)]
    [InlineData(30000, 3, 3, 3, -6, 45, -6)]
    [InlineData(12000, 3, 7, 3, -46, 45, -6)]
    public void DecomposeChangedPaymentsByHouseholdNotQueueIndex(int budget, int pick, int lost,
        int gained, int removed, int added, int continuing)
    {
        var rows = IndustrySocietyEngine.ReviewCityAid(Full with { Budget = budget }, 18);
        var r = rows[pick];
        Assert.Equal((lost, gained), (r.Lost, r.Gained));
        Assert.Equal(new CityAidMovement(removed, added, continuing), r.Movement);
        Assert.Equal(rows[0].Aid + r.Movement.Net, r.Aid);
        Assert.NotNull(r.FirstGained);
        if (pick != 3) return;
        Assert.True(r.FirstGained is { Day: 20, Household: 21, Aid: 15 });
        var before = IndustrySocietyEngine.TraceCity(Full with { Budget = budget });
        Assert.Equal(PurchaseOutcome.SoldOut, before.For(20, 21).Outcome);
        Assert.Equal(2, before.For(20, 7).Aid);
    }

    [Fact]
    public void EndingAtReopeningDoesNotEraseEarlierPayments()
    {
        var rows = IndustrySocietyEngine.ReviewCityAid(Full, 22);
        var end = rows[2];
        Assert.Equal((90, 6210, 0, 690, 19581), (end.Today, end.Sold, end.Aid, end.Lost, end.Remaining));
        Assert.Equal(0, rows[1].Lost);
        Assert.True(end.FirstLost is { Day: 22, Household: >= 21 and <= 30, Outcome: PurchaseOutcome.Unaffordable });
        var prior = IndustrySocietyEngine.TraceCity(Full).For(22, end.FirstLost.Value.Household);
        Assert.Equal(10, prior.Aid);
    }

    [Fact]
    public void BoundariesPreserveThePriorDaysAndDisabledAidCannotBeCreated()
    {
        var off = Full with { PurchaseAid = false };
        var end = IndustrySocietyEngine.ReviewCityAid(Full, 1)[2];
        Assert.Equal(IndustrySocietyEngine.TraceCity(off).Summary.Sold, end.Sold);
        Assert.All(IndustrySocietyEngine.ReviewCityAid(off, 22), r => Assert.Equal((0, 0, 0), (r.Aid, r.Lost, r.Gained)));
        var last = IndustrySocietyEngine.ReviewCityAid(Full, 90)[2];
        Assert.Equal((90, 90, 10), (last.Today, last.Sold, last.Lost));
        Assert.Throws<ArgumentOutOfRangeException>(() => IndustrySocietyEngine.ReviewCityAid(Full, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => IndustrySocietyEngine.ReviewCityAid(Full, 91));
    }
}
