using Tide.Sim;

namespace Tide.Tests;

public class CityEmploymentTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Fact]
    public void NewWagesExcludeTraineesAndDoNotEliminateAllAid()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full);
        var jobs = new CityEmployment(trace);
        Assert.Equal(8, jobs.FirstUnpaid);
        Assert.Equal(18, jobs.FirstNewWage);
        Assert.Equal(420, jobs.At(7).Paid.Wages);
        Assert.Equal(20, jobs.At(17).Training.Members.Length);
        Assert.Empty(jobs.At(17).Paid.Members);
        var d = jobs.At(18);
        Assert.Empty(d.Training.Members);
        Assert.Equal(260, d.Paid.Wages);
        Assert.Equal(20, d.Paid.Members.Length);
        Assert.Equal(10, d.Waiting.Members.Length);
        Assert.Equal(190, d.Paid.Aid + d.Waiting.Aid + d.OtherAid);
        Assert.Equal(100, jobs.At(22).Waiting.Aid);
        Assert.Equal(0, jobs.At(22).Paid.Aid);
        Assert.Equal(trace.For(18, 21), d.Waiting.Next(20));
        Assert.Equal(trace.For(18, 21), d.Waiting.Next(30));
        Assert.Null(d.Training.Next(1));
    }

    [Theory]
    [InlineData(false, true, 30000)]
    [InlineData(true, false, 30000)]
    [InlineData(true, true, 12000)]
    public void EveryDayBalancesAgainstActualHouseholds(bool training, bool aid, int budget)
    {
        var trace = IndustrySocietyEngine.TraceCity(Full with { JobRetraining = training, PurchaseAid = aid, Budget = budget, ShockDay = 11 });
        var jobs = new CityEmployment(trace);
        Assert.Equal(11, jobs.FirstUnpaid);
        Assert.Equal(training ? 21 : (int?)null, jobs.FirstNewWage);
        foreach (var day in trace.History)
        {
            var d = jobs.At(day.Day);
            CityWorkGroup[] groups = [d.Paid, d.Training, d.Waiting];
            Assert.Equal(Enumerable.Range(1, 30), groups.SelectMany(g => g.Members).Select(r => r.Household).Order());
            Assert.Equal(day.PaidJobs - 50, d.Paid.Members.Length);
            Assert.Equal(day.Trainees, d.Training.Members.Length);
            Assert.Equal(day.DayAid, groups.Sum(g => g.Aid) + d.OtherAid);
            Assert.Equal(day.MissedByGroup[0], groups.Sum(g => g.Missed));
        }
    }

    [Theory]
    [InlineData(8, 30000)]
    [InlineData(11, 12000)]
    [InlineData(51, 30000)]
    public void FollowUpUsesTheActualThirtyDaysAfterTraining(int shock, int budget)
    {
        var policy = Full with { ShockDay = shock, Budget = budget };
        int end = shock + 39;
        var complete = IndustrySocietyEngine.TraceCity(policy);
        var row = Assert.IsType<CityWorkFollowUp>(new CityEmployment(complete).FollowUp);
        Assert.Equal((end, 20, 20, 20, 7800), (row.Day, row.Graduates, row.PaidToday, row.PaidThroughout, row.Wages));
        var receipts = Enumerable.Range(shock + 10, 30)
            .SelectMany(day => Enumerable.Range(1, 20).Select(i => complete.For(day, i))).ToArray();
        Assert.Equal(receipts.Sum(r => r.Aid), row.Aid);
        Assert.Equal(receipts.Count(r => r.Outcome != PurchaseOutcome.Purchased), row.Missed);
        Assert.Null(CityWorkFollowUp.Read(IndustrySocietyEngine.TraceCity(policy, end - 1)));
        Assert.Equal(row, CityWorkFollowUp.Read(IndustrySocietyEngine.TraceCity(policy, end)));
    }

    [Fact]
    public void NoTrainingCannotProduceAnEmploymentFollowUp()
    {
        Assert.Null(CityWorkFollowUp.Read(IndustrySocietyEngine.TraceCity(Full with { JobRetraining = false })));
        Assert.Null(CityWorkFollowUp.Read(IndustrySocietyEngine.TraceCity(Full, 17)));
    }

    [Fact]
    public void PaidAtFollowUpDoesNotRequireThirtyConsecutiveWages()
    {
        var trace = IndustrySocietyEngine.TraceCity(Full);
        // Isolate wage classification from checkout. One missed first wage and one missed last wage.
        foreach (var pair in new[] { (18, 1), (47, 2), (48, 3) })
        {
            int i = Array.FindIndex(trace.Receipts, r => (r.Day, r.Household) == pair);
            trace.Receipts[i] = trace.Receipts[i] with { Income = 0 };
        }
        var row = Assert.IsType<CityWorkFollowUp>(CityWorkFollowUp.Read(trace));
        Assert.Equal((47, 20, 19, 18, 7774), (row.Day, row.Graduates, row.PaidToday, row.PaidThroughout, row.Wages));
    }

    [Fact]
    public void TruncatedObservationCannotPromiseAStartDate()
    {
        var jobs = new CityEmployment(IndustrySocietyEngine.TraceCity(Full, 17));
        Assert.Null(jobs.FirstNewWage);
        Assert.Throws<ArgumentOutOfRangeException>(() => jobs.At(18));
    }
}
