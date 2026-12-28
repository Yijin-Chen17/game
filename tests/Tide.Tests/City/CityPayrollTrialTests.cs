using Tide.Sim;

namespace Tide.Tests;

public sealed class CityPayrollTrialTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Fact]
    public void ImmediatePostingIsExactlyTheOriginalTrial()
    {
        var baseline = IndustrySocietyEngine.TraceCity(Full);
        var trial = IndustrySocietyEngine.TrialFirstPayment(Full, 0)!;
        Assert.Equal(baseline.Receipts, trial.Trace.Receipts);
        Assert.All(trial.Payroll, day => Assert.Equal(0, day.ClosingDue));
    }

    [Fact]
    public void ArrearsRemainReceivableUntilOneCatchUpAndAreNotSpendable()
    {
        var x = IndustrySocietyEngine.TrialFirstPayment(Full, 7)!;
        Assert.Equal(new CityPayrollDay(18, 20, 0, 260, 0), x.Payroll[17]);
        Assert.Equal(1820, x.Payroll[23].ClosingDue);
        Assert.Equal(new CityPayrollDay(25, 20, 1820, 260, 2080), x.Payroll[24]);
        Assert.Equal(new CityPayrollDay(26, 20, 0, 260, 260), x.Payroll[25]);
        Assert.Equal(50, x.Trace.History[17].PaidJobs);
        Assert.Equal(70, x.Trace.History[24].PaidJobs);
        Assert.Equal(450, x.Trace.History[17].DayAid);
        Assert.Equal(0, x.Trace.For(18, 1).Income);
        Assert.False(x.Trace.For(18, 1).InTraining);
        Assert.Equal(104, x.Trace.For(25, 1).Income);
        Assert.Equal(13, x.Trace.For(26, 1).Income);
        Assert.Equal(0, x.Trace.For(25, 21).Income);
        Assert.Equal(14, x.Trace.For(25, 31).Income);
        Assert.Equal(11, x.Trace.For(25, 81).Income);
    }

    [Theory]
    [InlineData(30000, true, 1, 8832, 9339)]
    [InlineData(30000, true, 7, 8832, 10584)]
    [InlineData(12000, true, 1, 8278, 3799)]
    [InlineData(12000, true, 7, 8153, 3794)]
    [InlineData(12000, false, 7, 7938, 0)]
    public void RealQueueAndBudgetReactToActualPosting(int budget, bool aid, int delay, int sold, int subsidies)
    {
        var policy = Full with { Budget = budget, PurchaseAid = aid };
        var x = IndustrySocietyEngine.TrialFirstPayment(policy, delay)!;
        Assert.Equal(sold, x.Trace.Summary.Sold);
        Assert.Equal(subsidies, x.Trace.History.Sum(d => d.DayAid));
        int due = 0;
        foreach (var d in x.Payroll)
        {
            Assert.Equal(due, d.OpeningDue);
            Assert.Equal(d.Posted, Enumerable.Range(1, 20).Sum(h => d.Positions > 0 ? x.Trace.For(d.Day, h).Income : 0));
            due += d.Earned - d.Posted;
            Assert.Equal(due, d.ClosingDue);
        }
        Assert.Equal(0, due);
    }

    [Theory]
    [InlineData(12000, true, 1, 0, 22, 220, -220)]
    [InlineData(12000, true, 7, 9, 138, 1375, -1380)]
    [InlineData(30000, true, 7, 0, 0, 1465, 0)]
    [InlineData(12000, false, 7, 140, 0, 0, 0)]
    public void FrozenRosterSeparatesWaitingFamiliesFromUnpaidGraduates(int budget, bool aid,
        int delay, int placed, int waiting, int continuing, int lost)
    {
        var plan = Full with { Budget = budget, PurchaseAid = aid };
        var baseline = IndustrySocietyEngine.TraceCity(plan);
        var trial = IndustrySocietyEngine.TrialFirstPayment(plan, delay)!;
        var impact = CityPayrollImpact.Read(baseline, trial);
        Assert.Equal((placed, waiting), (impact.GraduatesLost, impact.WaitingLost));
        Assert.Empty(impact.Changes.Gained);
        Assert.Equal(placed + waiting, impact.Changes.Lost.Length);
        Assert.Equal(new CityAidMovement(lost, 0, continuing), impact.Changes.Movement);
        if (waiting == 0) Assert.Null(impact.FirstWaitingLoss);
        else
        {
            var r = impact.FirstWaitingLoss!.Value;
            Assert.Equal((delay == 7 ? 24 : 35, delay == 7 ? 21 : 27), (r.With.Day, r.With.Household));
            Assert.Equal(PurchaseOutcome.Unaffordable, r.With.Outcome);
            Assert.Equal(10, r.Without.Aid);
            Assert.Equal(0, r.With.Aid);
        }
    }

    [Fact]
    public void NoPhantomPaymentAtTrialBoundaryOrWhenTrainingIsDisabled()
    {
        Assert.Null(IndustrySocietyEngine.TrialFirstPayment(Full with { JobRetraining = false }, 7));
        var prefix = IndustrySocietyEngine.TrialFirstPayment(Full, 7, 24)!;
        Assert.Equal(1820, prefix.Payroll[^1].ClosingDue);
        var whole = IndustrySocietyEngine.TrialFirstPayment(Full, 7)!;
        Assert.Equal(prefix.Trace.Receipts, whole.Trace.Receipts[..2400]);
        Assert.Throws<ArgumentOutOfRangeException>(() => IndustrySocietyEngine.TrialFirstPayment(Full, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => IndustrySocietyEngine.TrialFirstPayment(Full, 91));
    }
}
