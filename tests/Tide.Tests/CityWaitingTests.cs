using Tide.Sim;

namespace Tide.Tests;

public class CityWaitingTests
{
    private static readonly CityPolicy Full = new GovernanceDirective().EffectiveCity;

    [Theory]
    [InlineData(30000, 723, 7395, 723, 7395, 726, 7440, 0)]
    [InlineData(12000, 191, 2075, 199, 2155, 190, 2080, 4)]
    public void TracksLastTenWithoutGivingThemTheWholeTreasury(int budget, int sold, int aid,
        int targeted, int cost, int wages, int costAfterWages, int lost)
    {
        var plan = Full with { Budget = budget };
        var city = IndustrySocietyEngine.ReviewCityAid(plan, 18);
        var rows = IndustrySocietyEngine.ReviewCityAid(plan, 18, true);
        Assert.Equal((sold, aid), (rows[0].Sold, rows[0].Aid));
        Assert.Equal((targeted, cost), (rows[1].Sold, rows[1].Aid));
        Assert.Equal((0, sold), (rows[2].Sold, rows[2].Lost));
        Assert.Equal((wages, costAfterWages, lost, 3), (rows[3].Sold, rows[3].Aid, rows[3].Lost, rows[3].Gained));
        foreach (var r in rows)
        {
            Assert.Equal(10, r.Households);
            Assert.Equal(730, r.Sold + r.Gap + r.Lack);
            Assert.Equal(r.Aid - aid, r.Movement.Net);
            Assert.Equal(city.Single(x => x.Scope == r.Scope).Remaining, r.Remaining);
            if (r.FirstLost is { } l) Assert.InRange(l.Household, 21, 30);
            if (r.FirstGained is { } g) Assert.InRange(g.Household, 21, 30);
        }
        if (budget == 12000) Assert.True(rows[1].FirstGained is { Day: 37, Household: 29 });
    }

    [Theory]
    [InlineData(7, true, 0)]
    [InlineData(8, true, 10)]
    [InlineData(18, false, 30)]
    [InlineData(90, true, 10)]
    public void CountsOnlyUnpaidNonTraineesOnTheReviewDate(int day, bool jobs, int waiting)
    {
        var rows = IndustrySocietyEngine.ReviewCityAid(Full with { JobRetraining = jobs }, day, true);
        foreach (var r in rows)
        {
            Assert.Equal(waiting, r.Households);
            Assert.Equal((91 - day) * waiting, r.Sold + r.Gap + r.Lack);
        }
    }
}
