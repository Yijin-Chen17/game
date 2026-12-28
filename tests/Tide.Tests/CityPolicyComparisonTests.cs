using Tide.Sim;

namespace Tide.Tests;

public sealed class CityPolicyComparisonTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Fact]
    public void GddJointProgramTracksMoneyFailureGroupsAndReturnToWork()
    {
        var r = CityPolicyComparison.Compare(Full)[3];
        Assert.Equal((8200, 9119, 12681), (r.Setup, r.AidPaid!.Value, r.Summary!.RemainingCash));
        Assert.Equal(18, r.ReturnToWorkDay);
        Assert.Null(r.FirstGapDay);
        Assert.Equal(new[] { 48, 86, 34 }, r.Summary.MissedByGroup);
        Assert.Equal(new CityHandover(27681, 98, 87), r.Handover);
    }

    [Fact]
    public void TightBudgetSavingTrades250PurchasesFor552Power()
    {
        var rows = CityPolicyComparison.Compare(Full with { Budget = 12000 });
        var a = rows[3].Summary!;
        var b = rows[4].Summary!;
        Assert.Equal((8300, 532, 168, 1, 0), (a.Sold, a.Gap, a.Lack, a.RemainingCash, a.PowerLoss));
        Assert.Equal((8550, 282, 168, 1, 552), (b.Sold, b.Gap, b.Lack, b.RemainingCash, b.PowerLoss));
        Assert.True(rows[3].FirstGapDay < rows[4].FirstGapDay);
        Assert.Equal(new CityHandover(15001, 95, 87), rows[4].Handover);
    }

    [Theory]
    [InlineData(12000, true, 37, 90, 54, 580, 2148)]
    [InlineData(12000, false, 62, 90, 29, 330, 1222)]
    [InlineData(30000, true, 10, 10, 1, 48, 178)]
    public void WholeTrialJumpsToFirstAttemptOfOneHousehold(int budget, bool saving,
        int start, int end, int days, int count, int hundredths)
    {
        var option = CityPolicyComparison.Compare(Full with { Budget = budget, PowerSaving = saving })[3];
        var rates = option.Rates;
        Assert.Equal((count, 2700, hundredths / 100m), (rates[0].Missed, rates[0].Attempts, rates[0].Percent));
        Assert.Equal((1.91m, 1.89m), (rates[1].Percent, rates[2].Percent));
        var trace = IndustrySocietyEngine.TraceCity(option.Policy);
        var run = trace.LongestRun()!;
        Assert.Equal((start, end, days), (run.First.Day, run.Last.Day, run.Days));
        Assert.Equal(0, run.First.PreviousMisses);
        Assert.Equal(run.First.Household, run.Last.Household);
        for (int day = start; day <= end; day++)
            Assert.NotEqual(PurchaseOutcome.Purchased, trace.For(day, run.First.Household).Outcome);
    }

    [Fact]
    public void NoFailureOrUnaffordableOptionHasNoMisleadingComparison()
    {
        Assert.Null(IndustrySocietyEngine.TraceCity(Full with { Capacity = 100 }).LongestRun());
        Assert.Empty(CityPolicyComparison.Compare(new CityPolicy(Budget: 1000))[3].Rates);
    }

    [Fact]
    public void TwoSwitchesPreserveDeliveryAndPaymentAssumptions()
    {
        var policy = new CityPolicy(Capacity: 75, ShockDay: 12, RailDay: 29, PriceCap: true, PaymentDesk: true);
        var rows = CityPolicyComparison.Compare(policy);
        Assert.Equal(4, rows.Take(4).Select(r => r.Policy).Distinct().Count());
        foreach (var row in rows.Take(4))
        {
            Assert.Equal(policy, row.Policy with { PurchaseAid = false, JobRetraining = false });
            Assert.Equal(row.Policy.JobRetraining ? 22 : (int?)null, row.ReturnToWorkDay);
            Assert.Equal(0, row.Summary!.Blocked);
        }
        Assert.Equal(policy with { PowerSaving = true }, rows[4].Policy);
    }

    [Fact]
    public void UnaffordableAlternativesNeverInventOutcomes()
    {
        var rows = CityPolicyComparison.Compare(new CityPolicy(Budget: 1000));
        Assert.NotNull(rows[1].Summary);
        foreach (var row in rows.Skip(2))
        {
            Assert.Null(row.Summary);
            Assert.Null(row.AidPaid);
            Assert.Null(row.Handover);
        }
    }

    [Fact]
    public void TwoBudgetsAndFiveChoicesMatchRealHandoverAndNextDay()
    {
        var sc = Scenario.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
        var map = TheaterTopology.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));
        var result = CityPolicyAudit.Run(sc, map, WorldAtlas.Default, "port-escort");
        Assert.True(result.Passed, result.Markdown);
    }
}
