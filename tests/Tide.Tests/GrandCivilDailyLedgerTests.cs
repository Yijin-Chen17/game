using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class GrandCivilDailyLedgerTests
{
    private static readonly Scenario Scenario = Tide.Sim.Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Tide.Sim.Scenario.FileName)));
    private static readonly TheaterTopology Theater = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    private static CampaignSession Start()
    {
        var s = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        s.StepTo(90);
        s.EnterGrandCampaignMode(Theater);
        return s;
    }

    [Fact]
    public void CurrentInventorySeparatesPostCloseOrdersAndMatchesResourceRows()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Theater, 4);
        var g = s.GrandCampaign!;
        var readings = GrandStockReading.Read(g with { Goods = g.Goods - 20, ControlUnits = g.ControlUnits - 3 });
        Assert.Equal(new[] { g.Grain, g.Fuel, g.ControlUnits - 3, g.Goods - 20 }, readings.Select(r => r.Current));
        Assert.Equal(new int?[] { 0, 0, -3, -20 }, readings.Select(r => r.SinceClose));
        foreach (var r in readings)
        {
            Assert.Equal(r.Resource, r.Settlement!.Resource);
            Assert.Equal(r.Current, r.Settlement.Opening + r.Settlement.Stored + r.SinceClose);
        }
    }

    [Fact]
    public void NeverUsesPriorDayOrMismatchedDateForTodaysDelta()
    {
        var s = Start();
        Assert.All(GrandStockReading.Read(s.GrandCampaign!), r => Assert.Null(r.Settlement));
        s.AdvanceGrandCampaignDays(Theater, 2);
        var g = s.GrandCampaign!;
        foreach (var data in new[] { g with { RecentCivilLedger = null }, g with { Day = g.Day + 1 },
                     g with { Date = g.Date.AddDays(1) } })
            Assert.All(GrandStockReading.Read(data), r => Assert.Null(r.SinceClose));
    }

    [Fact]
    public void ActualFinishedDayRecordsExactFlowAndNeverCreatesInitializationPoint()
    {
        var s = Start();
        var opening = s.GrandCampaign!;
        Assert.Null(opening.RecentCivilLedger);
        Assert.DoesNotContain("recentCivilLedger", JsonSerializer.Serialize(opening, Tide.Sim.Scenario.JsonOptions));
        s.AdvanceGrandCampaignDays(Theater, 1);
        var end = s.GrandCampaign!;
        var p = Assert.Single(end.RecentCivilLedger!);
        Assert.Equal((end.Day, end.Date), (p.Day, p.Date));
        Assert.Equal((end.Fuel, end.Goods, end.Grain, end.ControlUnits, end.Treasury, end.SatisfactionPermille),
            (p.Fuel, p.Goods, p.Grain, p.Control, p.Treasury, p.SatisfactionPermille));
        Assert.Equal((end.Fuel-opening.Fuel, end.Goods-opening.Goods, end.Grain-opening.Grain,
                end.ControlUnits-opening.ControlUnits, end.Treasury-opening.Treasury),
            (p.StoredFuel, p.StoredGoods, p.StoredGrain, p.StoredControl, p.StoredTreasury));
        Assert.Equal(opening.ControlUnits, p.OpeningControl);
        Assert.Equal(end.LastFlow.ControlDelta, p.PlannedControl);
        Assert.True(p.ControlPlanReconciles);
    }

    [Fact]
    public void SameControlledOpeningBatchedAndDailySettlementProducesIdenticalBoundedRecords()
    {
        var batch = Start();
        var daily = Start();
        batch.AdvanceGrandCampaignDays(Theater, 120, false, "test", false);
        for (int i=0;i<120;i++) daily.AdvanceGrandCampaignDays(Theater, 1, false, "test", false);
        var a = batch.GrandCampaign!.RecentCivilLedger!;
        var b = daily.GrandCampaign!.RecentCivilLedger!;
        Assert.Equal(90, a.Length);
        Assert.Equal(a, b);
        Assert.Equal(batch.GrandCampaign.Day - 89, a[0].Day);
        Assert.Equal(batch.GrandCampaign.Date.AddDays(-89), a[0].Date);
        Assert.All(a, p => Assert.True(p.ControlPlanReconciles));
    }

    [Fact]
    public void WeeklyChangeAndLaterInstructionDoNotRewritePriorJobReceipts()
    {
        var s = Start();
        int opening = s.GrandCampaign!.EmploymentPct;
        s.AdvanceGrandCampaignDays(Theater, 1);
        var d = s.GrandCampaign!;
        var first = Assert.Single(d.RecentCivilLedger!);
        Assert.Equal(new CivilJobSettlement(d.HouseholdCoveragePct, opening, opening + 1,
            (opening - 50) * 2, 34, 14), first.Jobs);
        var directive = s.GovernanceDirective with { City = s.GovernanceDirective.EffectiveCity with { JobRetraining = false } };
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(CommandEnvelope.GovernanceOrder(s.NextRequestId(), directive), s.CurrentRevision).Status);
        s.AdvanceGrandCampaignDays(Theater, 1);
        var ledger = s.GrandCampaign!.RecentCivilLedger!;
        Assert.Equal(first, ledger[0]);
        Assert.Equal(0, ledger[1].Jobs!.PlannedTraining);
        Assert.Equal(opening + 1, ledger[1].Jobs!.TaxableEmployment);
        Assert.Equal(first.Jobs!.EmploymentRevenue + 2, ledger[1].Jobs!.EmploymentRevenue);
    }

    [Fact]
    public void WeeklyReviewAndTaxFollowupDoNotRequireAStockShortage()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Theater, 7);
        var days = GrandCivilDailyLedger.Inspect(s.GrandCampaign!.RecentCivilLedger!, 97, 7);
        Assert.Equal(new[] { 91, 92 }, days.Where(d => d.HasJobChange).Select(d => d.Point.Day));
        Assert.Null(days[0].PriorJobs);
        Assert.Equal(days[0].Point.Jobs, days[1].PriorJobs);
        var one = Assert.Single(GrandCivilDailyLedger.Inspect(days.Select(d => d.Point), 92, 1));
        Assert.True(one.HasJobChange);
        Assert.Equal(days[0].Point.Jobs, one.PriorJobs);
    }

    [Fact]
    public void MissingOrOldDaysCannotInventAPolicyChange()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Theater, 4);
        var p = s.GrandCampaign!.RecentCivilLedger!;
        var changed = p[3] with { Jobs = p[3].Jobs! with { PlannedAid = 0 } };
        Assert.True(GrandCivilDailyLedger.Inspect([p[2], changed], 94, 7)[^1].HasJobChange);
        Assert.False(GrandCivilDailyLedger.Inspect([p[1], changed], 94, 7)[^1].HasJobChange);
        Assert.False(GrandCivilDailyLedger.Inspect([p[2] with { Jobs = null }, changed], 94, 7)[^1].HasJobChange);
        Assert.False(GrandCivilDailyLedger.Inspect([p[2], changed with { Jobs = null }], 94, 7)[^1].HasJobChange);
    }

    [Fact]
    public void OriginalLedgerEncodingStaysUnknownAndRoundTripsExactly()
    {
        const string original = "[91,\"1936-03-31\",200,300,400,20,900,7800,1,1,2,2,3,3,4,4,5,5,6,0,2]";
        var options = Tide.Sim.Scenario.JsonOptions;
        var p = JsonSerializer.Deserialize<GrandCivilDailyLedgerPoint>(original, options)!;
        Assert.Null(p.Jobs);
        Assert.Equal(original, JsonSerializer.Serialize(p, options));
        foreach (var tail in new[] { "1", "[]", "[1,2,3]", "[101,10,20,30,40,50]", "[1,2,3,4,-1,6]", "[1,2,3,4,5,6],0" })
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GrandCivilDailyLedgerPoint>(original[..^1] + "," + tail + "]", options));
    }

    [Fact]
    public void CompactWireValidatesExactFieldCountAndDateAndRoundTrips()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Theater, 1);
        var point = Assert.Single(s.GrandCampaign!.RecentCivilLedger!);
        var encoded = JsonSerializer.Serialize(point, new JsonSerializerOptions(Tide.Sim.Scenario.JsonOptions) { WriteIndented = true });
        Assert.StartsWith("[", encoded);
        Assert.DoesNotContain("\n", encoded);
        Assert.Equal(point, JsonSerializer.Deserialize<GrandCivilDailyLedgerPoint>(encoded, Tide.Sim.Scenario.JsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GrandCivilDailyLedgerPoint>("[1,\"1936-01-01\",0]",
            Tide.Sim.Scenario.JsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GrandCivilDailyLedgerPoint>(encoded.Replace("1936-03-31", "bad-date"),
            Tide.Sim.Scenario.JsonOptions));
    }

    [Fact]
    public void CoverageAndNetShortageCountsUseOnlyRealPointsWithoutFillingGaps()
    {
        GrandCivilDailyLedgerPoint P(int d, int ctrl, int plan, int actual, int local, int demand) =>
            new(d, new DateOnly(1936,1,d), 10,10,10,ctrl,10,7500,
                0,0,0,0,0,0,plan,actual,0,0,local,0,demand);
        // Synthetic accounting fixture deliberately omits dates 2/4/5/6.
        GrandCivilDailyLedgerPoint[] observed = [P(1, 2000, 3, 0, 7, 4), P(3, 0, -3, -1, 1, 4), P(7,10,4,4,8,4)];
        var partial = GrandCivilDailyLedger.Summarize(observed, 7, 7);
        Assert.False(partial.Complete);
        Assert.Equal(3, partial.RecordedDays);
        Assert.Equal(observed, partial.Samples);
        var control = partial.Resources[3];
        Assert.Equal(1, control.FullClosingDays);
        Assert.Equal(1, control.OverflowDays);
        Assert.Equal(3, control.OverflowUnits);
        Assert.Equal(1, control.UnmetDays);
        Assert.Equal(2, control.UnmetUnits);
        Assert.Empty(GrandCivilDailyLedger.Summarize([], 7, 7).Samples);
        Assert.Throws<InvalidOperationException>(() => GrandCivilDailyLedger.Summarize([observed[0],observed[0]], 7, 7));
    }

    [Fact]
    public void DetailUsesAllObservedDaysIncludingNonSampleDays()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Theater, 45);
        var gc = s.GrandCampaign!;
        var points = gc.RecentCivilLedger!;
        var detail = GrandCivilDailyLedger.Inspect(points.Reverse(), gc.Day, 30);
        var summary = GrandCivilDailyLedger.Summarize(points, gc.Day, 30);
        Assert.Equal(30, detail.Length);
        Assert.Equal(5, summary.Samples.Length);
        Assert.Equal(points[^31].Control, detail[0].Lines[3].PriorClose);
        Assert.All(detail, d => Assert.All(d.Lines, l => Assert.Equal(l.Closing, l.Opening + l.Stored)));
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(summary.Resources[i].OverflowUnits, detail.Sum(d => d.Lines[i].Overflow));
            Assert.Equal(summary.Resources[i].UnmetUnits, detail.Sum(d => d.Lines[i].Unmet));
        }
    }

    [Fact]
    public void GapsAndLegacyArchivesDoNotInventOvernightAdjustments()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Theater, 3);
        var points = s.GrandCampaign!.RecentCivilLedger!;
        var partial = GrandCivilDailyLedger.Inspect([points[0], points[2]], 93, 7);
        Assert.Equal(2, partial.Length);
        Assert.All(partial, day => Assert.All(day.Lines, l => Assert.Null(l.BetweenDays)));
        Assert.Empty(GrandCivilDailyLedger.Inspect([], 93, 7));
        Assert.Throws<ArgumentOutOfRangeException>(() => GrandCivilDailyLedger.Inspect(points, 93, 91));
        Assert.Throws<InvalidOperationException>(() => GrandCivilDailyLedger.Inspect([points[0], points[0]], 93, 7));
    }

    [Fact]
    public void OneDayCanShowOverflowAndUnmetInDifferentBooks()
    {
        var p = new GrandCivilDailyLedgerPoint(1, new DateOnly(1936, 1, 1), 0, 40, 50, 2000, 100, 7500,
            -11, -1, 4, 4, 1, 1, 3, 0, 10, 10, 7, 0, 4);
        var day = Assert.Single(GrandCivilDailyLedger.Inspect([p], 1, 7));
        Assert.True(day.HasOverflow && day.HasUnmet);
        Assert.Equal(10, day.Lines[0].Unmet);
        Assert.Equal(3, day.Lines[3].Overflow);
        Assert.False(day.HasInterveningChange);
    }

    [Fact]
    public void ActualNewOldSaveAccountingAndFootprintAuditPasses()
    {
        var report = CivilRecentLedgerAudit.Run(Scenario, Theater, "port-escort");
        Assert.True(report.Passed, report.Markdown);
        Assert.Contains("35/90", report.Markdown);
        Assert.Contains("90/90", report.Markdown);
        Assert.Contains("门禁：**PASS**", report.Markdown);
    }
}
