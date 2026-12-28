using Tide.Sim;

namespace Tide.Tests;

public sealed class CivilRenewalSensitivityTests
{
    private static CivilStockTrace Trace(int opening, params (int Net, int Debit)[] changes)
    {
        var date = new DateOnly(1936, 3, 30);
        var rows = new List<CivilStockDay> { new(0, date, 0, 0, 0, opening, 0, opening) };
        int stock = opening;
        for (int i = 0; i < changes.Length; i++)
        {
            var (net, debit) = changes[i];
            int settled = Math.Clamp(stock + net, 0, CivilRenewalSensitivityAuditor.AuditedStockCapacity);
            rows.Add(new(i + 1, date.AddDays(i + 1), 0, net, settled - stock,
                settled, debit, settled - debit));
            stock = settled - debit;
        }
        return new("synthetic accounting fixture", opening, rows.ToArray());
    }

    [Fact]
    public void ShadowSpendsOnOptionalRequestsBeforeOverflowAndConservesStock()
    {
        var trace = Trace(1998, (5, 0), (5, 0));
        var noProgram = CivilRenewalSensitivityAuditor.ReplayShadow(trace, new(0, 0));
        Assert.True(noProgram.Conserved);
        Assert.Equal(8, noProgram.OverflowUnits);
        Assert.Equal(2000, noProgram.EndingStock);
        var shadow = CivilRenewalSensitivityAuditor.ReplayShadow(trace, new(3, 18));
        Assert.True(shadow.Conserved);
        Assert.Null(shadow.Conflict);
        Assert.Equal(6, shadow.Serviced);
        Assert.Equal(0, shadow.Backlog);
        Assert.Equal(2, shadow.OverflowUnits);
        Assert.Equal(2000, shadow.EndingStock);
    }

    [Fact]
    public void OptionalGrantNeverConsumesReserveOrInventsUnfundedServices()
    {
        var trace = Trace(20, (0, 0), (0, 0));
        var shadow = CivilRenewalSensitivityAuditor.ReplayShadow(trace, new(3, 18));
        Assert.True(shadow.Conserved);
        Assert.Equal(6, shadow.Requested);
        Assert.Equal(2, shadow.Serviced);
        Assert.Equal(4, shadow.Backlog);
        Assert.Equal(18, shadow.MinimumStock);
        Assert.Equal(18, shadow.EndingStock);
        Assert.Equal(2, shadow.ServiceShortDays);
        Assert.Equal(1, shadow.FirstServiceShortDay);

        var mandatory = CivilRenewalSensitivityAuditor.ReplayShadow(Trace(20, (-5, 0)), new(3, 18));
        Assert.True(mandatory.Conserved);
        Assert.Equal(0, mandatory.Serviced);
        Assert.Equal(1, mandatory.BelowReserveAfterMandatoryDays);
        Assert.Equal(15, mandatory.EndingStock); // reserve constrains optional services, not existing demand
    }

    [Theory]
    [InlineData(20, 18, 5, "固定工程付款")]
    [InlineData(2, 0, 3, "正库存/零库存")]
    public void ShadowStopsBeforeFirstIncompatibleDayWithoutInventingProjectOrCoupledResults(
        int opening, int debit, int rate, string reason)
    {
        var trace = Trace(opening, (0, debit), (3, 0));
        var result = CivilRenewalSensitivityAuditor.ReplayShadow(trace, new(rate, 0));
        Assert.True(result.Conserved);
        Assert.Equal(0, result.LastObservedDay);
        Assert.Equal(1, result.ConflictDay);
        Assert.Contains(reason, result.Conflict!);
        Assert.Equal(0, result.Requested);
        Assert.Equal(0, result.ProjectDebits);
        Assert.Equal(opening, result.EndingStock);
    }

    [Fact]
    public void EarmarkSeparatesKnownProjectBudgetFromRoutineOptionalReserve()
    {
        var trace = Trace(40, (0, 0), (0, 18));
        var fixedReserve = CivilRenewalSensitivityAuditor.ReplayShadow(trace, new(5, 18));
        var earmarked = CivilRenewalSensitivityAuditor.ReplayShadow(trace, new(5, 18, EarmarkScheduledProjects: true));
        Assert.True(fixedReserve.Conserved && earmarked.Conserved);
        Assert.Equal(10, fixedReserve.Serviced);
        Assert.Equal(12, fixedReserve.EndingStock);
        Assert.Equal(1, fixedReserve.ClosingBelowBaseReserveDays);
        Assert.Equal(4, earmarked.Serviced);
        Assert.Equal(18, earmarked.EndingStock);
        Assert.Equal(0, earmarked.ClosingBelowBaseReserveDays);
        Assert.Equal(18, earmarked.ProjectDebits);

        // Known project is booked after our observation window; do not erase its reservation.
        var truncated = Trace(40, (0, 0)) with { ScheduledDebitAfterObservation = 18 };
        var shortResult = CivilRenewalSensitivityAuditor.ReplayShadow(truncated, new(5, 18, EarmarkScheduledProjects: true));
        Assert.True(shortResult.Conserved);
        Assert.Equal(4, shortResult.Serviced);
        Assert.Equal(36, shortResult.EndingStock);
        Assert.Equal(0, shortResult.ProjectDebits);
    }

    [Fact]
    public void LedgerTamperingFailsConservationGate()
    {
        var trace = Trace(100, (3, 0));
        trace.Days[1] = trace.Days[1] with { StoredDelta = 4 };
        Assert.False(CivilRenewalSensitivityAuditor.ReplayShadow(trace, new(0, 0)).Conserved);
    }

    [Fact]
    public void ActualDailyLedgerReconstructsRecordedStockAndBuildingDebits()
    {
        var scenario = Scenario.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
        var map = TheaterTopology.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));
        var report = CivilRenewalSensitivityAuditor.RunAudit(scenario, map, "port-escort", 120);
        Assert.True(report.Passed, string.Join("\n", report.Errors));
        Assert.Equal(2, report.Routes.Length);
        Assert.Equal(report.Routes[0].Observed.OpeningStock, report.Routes[1].Observed.OpeningStock);
        foreach (var r in report.Routes)
        {
            Assert.Equal(121, r.Observed.Days.Length);
            Assert.Equal(r.Observed.Days[0].ProjectDebit == 0 ? 10 : 14, r.Outcomes.Length);
            var baseline = r.Outcomes.Single(o => o.Option.RequestsPerDay == 0);
            Assert.Equal(120, baseline.LastObservedDay);
            Assert.Equal(r.Observed.Days[^1].ClosingStock, baseline.EndingStock);
            Assert.Equal(r.Observed.Days.Sum(d => d.ProjectDebit), baseline.ProjectDebits);
            Assert.All(r.Outcomes, o => Assert.True(o.Conserved));
        }
        Assert.Equal(0, report.Routes[0].Observed.Days.Sum(d => d.ProjectDebit));
        Assert.Equal(42, report.Routes[1].Observed.Days[0].ProjectDebit);
        Assert.Equal(18, report.Routes[1].Observed.Days[90].ProjectDebit);
        Assert.Equal(60, report.Routes[1].Observed.Days.Sum(d => d.ProjectDebit));
        Assert.Contains("影子审计", CivilRenewalSensitivityAuditor.FormatMarkdown(report));
    }
}
