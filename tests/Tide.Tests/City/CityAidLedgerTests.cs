using Tide.Sim;

namespace Tide.Tests;

public class CityAidLedgerTests
{
    private static readonly CityPolicy Full = new GovernanceDirective().EffectiveCity;

    [Theory]
    [InlineData(15, 24, 360, 8, 24)]
    [InlineData(18, 30, 190, 1, 30)]
    [InlineData(22, 10, 100, 27, 26)]
    [InlineData(37, 10, 100, 21, 30)]
    public void OpensActualReceiptsInSettlementOrder(int day, int count, int total, int first, int last)
    {
        var trace = IndustrySocietyEngine.TraceCity(Full, day);
        var ledger = CityAidLedger.Read(trace, day);
        Assert.Equal((count, total), (ledger.Entries.Length, ledger.Total));
        Assert.Equal(first, ledger.Next(100)?.Household);
        Assert.Equal(last, ledger.Entries[^1].Household);
        int household = last;
        for (int i = 1; i <= count; i++)
        {
            var r = ledger.Next(household)!.Value;
            household = r.Household;
            Assert.Equal(i, ledger.Position(household));
            Assert.Equal(trace.For(day, household), r);
            Assert.Equal(PurchaseOutcome.Purchased, r.Outcome);
            Assert.True(r.Aid > 0);
        }
        Assert.Equal(last, household);
    }

    [Fact]
    public void ExcludesFailedPurchasesAndDoesNotBorrowLaterAid()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full with { Budget = 12000 });
        Assert.Null(CityAidLedger.Read(trace, 10).Next(1));
        Assert.Null(CityAidLedger.Read(trace, 62).Next(1));
        var ledger = CityAidLedger.Read(trace, 37);
        Assert.Equal(80, ledger.Total);
        Assert.Equal(8, ledger.Entries.Length);
        Assert.Equal(PurchaseOutcome.Unaffordable, trace.For(37, 29).Outcome);
        Assert.Equal(0, ledger.Position(29));
        Assert.Throws<ArgumentOutOfRangeException>(() => CityAidLedger.Read(trace, 91));
    }
}
