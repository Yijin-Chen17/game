using Tide.Sim;

namespace Tide.Tests;

public class CityWorkAccessTests
{
    [Theory]
    [InlineData(false, 27308, 14819)]
    [InlineData(true, 29808, 17319)]
    public void EqualVolumeStillChangesWhoBuys(bool saving, int before, int after)
    {
        var x = CityWorkAccess.Compare(new(ElectricTransit: true, PurchaseAid: true, PowerSaving: saving))!;
        Assert.Equal((8832, 8832, 50, 70), (x.Without.Sold, x.With.Sold, x.Without.EndPaidJobs, x.With.EndPaidJobs));
        Assert.Equal((before, after), (x.Without.Spent, x.With.Spent));
        Assert.Equal((40, 0, 128, 168), (x.Without.Blocked, x.With.Blocked, x.Without.Lack, x.With.Lack));
        Assert.Equal((33, 33), (x.Gained.Length, x.Lost.Length));
        Assert.All(x.Gained, r => Assert.True(r.With.Household > 80));
        Assert.Equal(2, x.Lost.Count(r => r.With.Household <= 30));
        Assert.Equal(21, x.Lost.Count(r => r.With.Household is > 30 and <= 80));
        Assert.Equal((11, 81), (x.Gained[0].With.Day, x.Gained[0].With.Household));
        Assert.Equal((11, 57), (x.Lost[0].With.Day, x.Lost[0].With.Household));
    }

    [Theory]
    [InlineData(12000, true, true, 15)]
    [InlineData(30000, false, true, 22)]
    [InlineData(12000, true, false, 29)]
    public void PairsAgreeWithIndependentReceiptLookups(int budget, bool aid, bool cap, int railDay)
    {
        CityPolicy plan = new(true, true, false, aid, cap, true, budget, RailDay: railDay);
        var a = IndustrySocietyEngine.TraceCity(plan with { JobRetraining = false });
        var b = IndustrySocietyEngine.TraceCity(plan with { PaymentDesk = true });
        var x = CityWorkAccess.Compare(plan)!;
        var changes = x.Gained.Concat(x.Lost).ToDictionary(p => (p.With.Day, p.With.Household));
        foreach (var r in a.Receipts)
        {
            var trial = b.For(r.Day, r.Household);
            bool changed = (r.Outcome == PurchaseOutcome.Purchased) != (trial.Outcome == PurchaseOutcome.Purchased);
            Assert.Equal(changed, changes.TryGetValue((r.Day, r.Household), out var pair));
            if (changed) Assert.Equal(new CityPurchaseChange(r, trial), pair);
        }
    }

    [Fact]
    public void NoFalseOutcomeWhenBothCannotBeFunded()
    {
        Assert.Null(CityWorkAccess.Compare(new(Budget: 2199)));
        Assert.NotNull(CityWorkAccess.Compare(new(Budget: 2200)));
    }
}
