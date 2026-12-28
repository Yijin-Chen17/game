using Tide.Sim;

namespace Tide.Tests;

public class CityPriceLedgerTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Theory]
    [InlineData(false, 930, 360, 1290, 0, 17319, 0)]
    [InlineData(true, 692, 168, 860, 430, 16270, 4270)]
    public void RetailPriceDifferenceIsSeparateFromPaidAid(bool cap, int family, int aid, int revenue,
        int difference, int spend, int total)
    {
        var policy = Full with { PriceCap = cap };
        var trace = IndustrySocietyEngine.TraceCity(policy);
        var row = CityPriceLedger.Read(policy, trace, 15);
        Assert.Equal(new CityPriceLedger(15, 22, 86, 12, 3, family, aid, 86, revenue, difference), row);
        Assert.Equal(total, trace.Summary.Discount);
        Assert.Equal(spend, trace.Summary.Spent);
        Assert.Equal(spend, CityPolicyComparison.SetupCost(policy) + trace.History.Sum(d => d.DayAid));
    }

    [Fact]
    public void PriceUsesQuoteDayStockAndDoesNotResetWhenStockFalls()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full);
        var row = CityPriceLedger.Read(Full, trace, 10);
        Assert.Equal(8, row.QuoteDay);
        Assert.Equal(114, row.QuotedStock);
        Assert.Equal(86, trace.History[9].Available);
        Assert.Equal(0, row.Scarcity);
        Assert.Equal(15, row.NextQuote);
        Assert.Null(CityPriceLedger.Read(Full, trace, 90).NextQuote);
    }

    [Fact]
    public void MidweekRailAndShiftedShockDoNotForceUnscheduledQuotes()
    {
        var p = Full with { ShockDay = 11, RailDay = 14 };
        var trace = IndustrySocietyEngine.TraceCity(p, 17);
        var row = CityPriceLedger.Read(p, trace, 16);
        Assert.Equal(11, row.QuoteDay);
        Assert.Equal(12, row.Base);
        Assert.Null(row.NextQuote);
        Assert.Throws<ArgumentOutOfRangeException>(() => CityPriceLedger.Read(p, trace, 18));
    }

    [Fact]
    public void MismatchedIncomeAndMissingPurchasesFailReconciliation()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full);
        trace.History[14] = trace.History[14] with { Discount = 5 };
        Assert.Throws<InvalidDataException>(() => CityPriceLedger.Read(Full, trace, 15));
    }
}
