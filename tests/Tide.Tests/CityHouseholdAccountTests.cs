using Tide.Sim;

namespace Tide.Tests;

public class CityHouseholdAccountTests
{
    private static CityPolicy Tight => new GovernanceDirective().EffectiveCity with { Budget = 12000 };

    [Fact]
    public void WaitingFamilyHasNoWagesAfterDaySevenAndAidDoesNotIncreaseCash()
    {
        var x = CityHouseholdAccount.Read(IndustrySocietyEngine.TraceCity(Tight), 29, 37);
        Assert.Equal((36, 98, 0, 134, 245, 0), (x.Opening, x.Wages, x.Transfers, x.Paid, x.Aid, x.Closing));
        Assert.Equal((34, 1, 2), (x.Bought, x.ShortOfCash, x.SoldOut));
        Assert.Equal(7, x.LastWage);
        Assert.Equal(8, x.FirstUnpaid);
        Assert.Equal(13, x.FirstAid);
        Assert.Equal(37, x.FirstGap);
    }

    [Fact]
    public void FixedTransferIsNotEmploymentAndBlockedPaymentsCostNothing()
    {
        var x = CityHouseholdAccount.Read(IndustrySocietyEngine.TraceCity(Tight with { PaymentDesk = false }), 88, 12);
        Assert.Null(x.LastWage);
        Assert.Null(x.FirstUnpaid);
        Assert.Equal((0, 132, 106, 56, 2), (x.Wages, x.Transfers, x.Paid, x.Closing, x.Blocked));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(18)]
    [InlineData(37)]
    [InlineData(90)]
    public void AggregateMatchesPublicAndHouseholdRecordsWithoutLaterDays(int day)
    {
        var trial = IndustrySocietyEngine.TraceCity(Tight);
        var prefix = IndustrySocietyEngine.TraceCity(Tight, day);
        int sales = 0, aid = 0, receipts = 0;
        for (int h = 1; h <= 100; h++)
        {
            var x = CityHouseholdAccount.Read(trial, h, day);
            Assert.Equal(CityHouseholdAccount.Read(prefix, h, day), x);
            Assert.Equal(x.Opening + x.Wages + x.Transfers - x.Paid, x.Closing);
            Assert.Equal(day, x.Bought + x.Blocked + x.ShortOfCash + x.SoldOut);
            sales += x.Bought;
            aid += x.Aid;
            receipts += x.Paid + x.Aid;
        }
        Assert.Equal(prefix.Summary.Sold, sales);
        Assert.Equal(prefix.History.Sum(d => d.DayAid), aid);
        Assert.Equal(prefix.History.Sum(d => d.AskPrice * d.Sold), receipts);
    }
}
