using Tide.Sim;

namespace Tide.Tests;

public sealed class CitySavingTradeoffTests
{
    private static readonly CityPolicy Tight = new GovernanceDirective().EffectiveCity with { Budget = 12000 };

    [Fact]
    public void FirstAndLastAdditionalSalesBelongToTenWaitingHouseholdsInEitherDirection()
    {
        var build = IndustrySocietyEngine.TraceCity(Tight);
        var deferred = Tight with { PowerSaving = false };
        var other = IndustrySocietyEngine.TraceCity(deferred);
        var x = CitySavingTradeoff.Compare(Tight, build)!;
        Assert.Equal(x, CitySavingTradeoff.Compare(deferred, other));
        Assert.Equal((250, 0, 10, 2500, 552), (x.Gained, x.Lost, x.Beneficiaries, x.ExtraAid, x.DivertedPower));
        Assert.Equal(other.For(37, 29), x.First);
        Assert.Equal(other.For(62, 28), x.Last);
        var sold = other.Receipts.Where(r => r.Outcome == PurchaseOutcome.Purchased &&
            build.For(r.Day, r.Household).Outcome != PurchaseOutcome.Purchased).ToArray();
        Assert.Equal(Enumerable.Range(21, 10), sold.Select(r => r.Household).Distinct().Order());
        Assert.Equal(x.ExtraAid, sold.Sum(r => r.Aid));
        Assert.All(sold, r => Assert.Equal(0, r.Income));
    }

    [Theory]
    [InlineData(30000, 90, true, 552)]
    [InlineData(12000, 36, true, 120)]
    [InlineData(30000, 90, false, 0)]
    public void NoHouseholdDifferenceDoesNotInventReceipts(int budget, int days, bool rail, int power)
    {
        var p = Tight with { Budget = budget, ElectricTransit = rail };
        Assert.Equal(new CitySavingTradeoff(0, 0, 0, 0, power, null, null),
            CitySavingTradeoff.Compare(p, IndustrySocietyEngine.TraceCity(p, days)));
    }

    [Fact]
    public void CannotSimulateUnaffordableConstruction()
    {
        var p = Tight with { PowerSaving = false, Budget = 6000 };
        Assert.Null(CitySavingTradeoff.Compare(p, IndustrySocietyEngine.TraceCity(p)));
    }
}
