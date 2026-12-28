using Tide.Sim;

namespace Tide.Tests;

public class CityPriceContrastTests
{
    [Theory]
    [InlineData(30000, true, 0, -3221, -1049, -4270, 4270, null)]
    [InlineData(12000, true, 105, -3221, 1, -3220, 4270, 37)]
    [InlineData(12000, false, 20, -2136, 0, -2136, 2946, 13)]
    public void EveryDayMatchesBothQueuesByActualHouseholdDebit(int budget, bool aid, int sales,
        int household, int subsidy, int revenue, int discount, int? first)
    {
        var plan = new GovernanceDirective().EffectiveCity with { Budget = budget, PurchaseAid = aid };
        var result = CityPriceContrast.Compare(plan);
        Assert.Equal(result.Days, CityPriceContrast.Compare(plan with { PriceCap = true }).Days);
        Assert.Equal(first, result.FirstSales);
        Assert.Equal(aid ? 13 : (int?)null, result.FirstAid);
        var t = result.Total;
        Assert.Equal((sales, household, subsidy, revenue, discount), (t.Sales, t.Household, t.Aid, t.Revenue, t.ReferenceDiscount));
        var free = IndustrySocietyEngine.TraceCity(plan);
        var cap = IndustrySocietyEngine.TraceCity(plan with { PriceCap = true });
        for (int i = 0; i < 90; i++)
        {
            var a = free.Receipts.AsSpan(i * 100, 100).ToArray();
            var b = cap.Receipts.AsSpan(i * 100, 100).ToArray();
            var row = result.Days[i];
            Assert.Equal(b.Sum(x => x.Paid) - a.Sum(x => x.Paid), row.Household);
            Assert.Equal(b.Sum(x => x.Aid) - a.Sum(x => x.Aid), row.Aid);
            Assert.Equal(row.Household + row.Aid, row.Revenue);
            Assert.Equal(0, row.Sales + row.Unaffordable + row.SoldOut);
        }
    }

    [Fact]
    public void EarlyElectricServiceWithNoShortageHasNoPriceEffect()
    {
        var p = new GovernanceDirective().EffectiveCity with { RailDay = 8 };
        var contrast = CityPriceContrast.Compare(p);
        Assert.Null(contrast.FirstSales);
        Assert.Null(contrast.FirstAid);
        Assert.All(contrast.Days, d => Assert.Equal(default(CityPriceEffect), d));
    }
}
