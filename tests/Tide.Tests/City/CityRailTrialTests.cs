using Tide.Sim;

namespace Tide.Tests;

public class CityRailTrialTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Fact]
    public void OrdinaryBudgetMatchesPublishedOpeningDateExperiments()
    {
        var rows = CityRailTrial.Compare(Full);
        Assert.Equal(new[] { 15, 22, 29 }, rows.Select(r => r.Opening));
        Assert.Equal(new[] { 8930, 8832, 8734 }, rows.Select(r => r.Summary.Sold));
        Assert.Equal(new[] { 8584, 9119, 9421 }, rows.Select(r => r.Aid));
        Assert.Equal(new[] { 1302, 1904, 2506 }, rows.Select(r => r.Summary.FuelUsed));
        Assert.Equal(new[] { 100, 86, 86 }, rows.Select(r => r.Days[14].Sold));
        Assert.All(rows, r => Assert.Null(r.FirstGap));
    }

    [Fact]
    public void EarlierDeliveriesDoNotSolveAffordabilityWhenAidIsOff()
    {
        var rows = CityRailTrial.Compare(Full with { PurchaseAid = false });
        Assert.All(rows, r =>
        {
            Assert.Equal(8078, r.Summary.Sold);
            Assert.Equal(880, r.Summary.Gap);
            Assert.Equal(13, r.FirstGap);
        });
        Assert.Equal(100, rows[0].Days[14].Received);
        Assert.Equal(70, rows[0].Days[14].Sold);
    }

    [Theory]
    [InlineData(true, 8451, 8300, 8171, 43, 37, 34)]
    [InlineData(false, 8701, 8550, 8421, 68, 62, 59)]
    public void TightBudgetUsesPaymentHistoryAndDatesInsteadOfFixedBenefit(bool saving, int early, int middle,
        int late, int a, int b, int c)
    {
        var rows = CityRailTrial.Compare(Full with { Budget = 12000, PowerSaving = saving });
        Assert.Equal(new[] { early, middle, late }, rows.Select(r => r.Summary.Sold));
        Assert.Equal(new int?[] { a, b, c }, rows.Select(r => r.FirstGap));
        Assert.Equal(saving ? new[] { 0, 0, 0 } : new[] { 608, 552, 496 }, rows.Select(r => r.Summary.PowerLoss));
    }

    [Fact]
    public void NoRailAndNonstandardDatesArePreserved()
    {
        Assert.Empty(CityRailTrial.Compare(Full with { ElectricTransit = false }));
        var policy = Full with { Capacity = 75, RailDay = 25, ShockDay = 12 };
        var rows = CityRailTrial.Compare(policy);
        Assert.Equal(25, policy.RailDay);
        Assert.All(rows, r => Assert.Equal(75, r.Days[13].Received));
    }
}
