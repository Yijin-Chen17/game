using Tide.Sim;

namespace Tide.Tests;

public sealed class CityAidBudgetTests
{
    [Theory]
    [InlineData(true, 90, 17319, 9119, 0)]
    [InlineData(false, 90, 14819, 9119, 0)]
    [InlineData(true, 15, 8959, 744, 15)]
    public void ThresholdPreservesTheActualQueueAndOneLessFails(bool saving, int days, int required, int aid, int balance)
    {
        var p = new GovernanceDirective().EffectiveCity with { PowerSaving = saving, Budget = 12000 };
        var x = CityAidBudget.Measure(p, days)!;
        Assert.Equal((required, aid, balance), (x.Required, x.Aid, x.VerificationBalance));
        Assert.Equal(Math.Max(0, required - 12000), x.Shortfall(p.Budget));
        var funded = IndustrySocietyEngine.TraceCity(p with { Budget = x.Required }, days);
        Assert.Equal(balance, funded.Summary.RemainingCash);
        Assert.Equal(0, funded.Summary.Gap);
        Assert.Equal((x.Sold, x.SoldOut, x.Blocked), (funded.Summary.Sold, funded.Summary.Lack, funded.Summary.Blocked));
        var reference = IndustrySocietyEngine.TraceCity(p with { Budget = 30000 }, days);
        Assert.Equal(reference.Receipts.Select(r => r with { BudgetBefore = 0 }),
            funded.Receipts.Select(r => r with { BudgetBefore = 0 }));
        Assert.True(IndustrySocietyEngine.SimulateCityLivelihood(p with { Budget = required - 1 }, days).Summary.Gap > 0);
    }

    [Fact]
    public void DeskFailuresAndUnsoldStockRemainDistinctEvenAboveTheOrdinaryBudget()
    {
        var p = new CityPolicy(PurchaseAid: true);
        var x = CityAidBudget.Measure(p)!;
        Assert.Equal(new CityAidBudget(0, 31797, 15, 7866, 1094, 40), x);
        Assert.Equal(1812, x.Shortfall(p.Budget));
        Assert.Equal(0, IndustrySocietyEngine.SimulateCityLivelihood(p with { Budget = x.Required }).Summary.Gap);
        Assert.True(IndustrySocietyEngine.SimulateCityLivelihood(p with { Budget = x.Required - 1 }).Summary.Gap > 0);
        Assert.Null(CityAidBudget.Measure(p with { PurchaseAid = false }));
    }
}
