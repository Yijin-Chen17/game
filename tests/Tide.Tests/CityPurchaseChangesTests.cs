using Tide.Sim;

namespace Tide.Tests;

public class CityPurchaseChangesTests
{
    [Fact]
    public void MismatchedWindowsCannotBePaired()
    {
        Assert.Throws<ArgumentException>(() => CityPurchaseChanges.Match(
            IndustrySocietyEngine.TraceCity(new(), 7), IndustrySocietyEngine.TraceCity(new(), 8)));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(18)]
    [InlineData(90)]
    public void ExchangingPlansReversesDayHouseholdPairsAndAid(int days)
    {
        var plan = new GovernanceDirective().EffectiveCity with { Budget = 12000 };
        var a = IndustrySocietyEngine.TraceCity(plan, days);
        var b = IndustrySocietyEngine.TraceCity(plan with { PaymentDesk = false, PowerSaving = false }, days);
        var ab = CityPurchaseChanges.Match(a, b);
        var ba = CityPurchaseChanges.Match(b, a);
        Assert.Equal(ab.Gained, ba.Lost.Select(p => new CityPurchaseChange(p.With, p.Without)));
        Assert.Equal(ab.Lost, ba.Gained.Select(p => new CityPurchaseChange(p.With, p.Without)));
        Assert.Equal(ab.Movement.Lost, -ba.Movement.Gained);
        Assert.Equal(ab.Movement.Continuing, -ba.Movement.Continuing);
        Assert.Equal(ab.Movement.Net, -ba.Movement.Net);
    }
}
