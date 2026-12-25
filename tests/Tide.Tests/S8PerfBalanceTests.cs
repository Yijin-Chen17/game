using Tide.Sim;

namespace Tide.Tests;

public sealed class S8PerfBalanceTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    [Fact]
    public void BenchmarkP0AndW1W2_MeetGdd10TimeAndHeapBudgets()
    {
        var p0 = BenchmarkEngine.RunP0(BaseScenario, runs: 2);
        Assert.True(p0.PassedDayBudget, $"P0 day p95={p0.DayStep.P95Ms:F3}ms exceeded {BenchmarkEngine.P0DayBudgetP95Ms}ms");
        Assert.True(p0.PassedForecastBudget, $"P0 forecast p95={p0.Forecast90Day.P95Ms:F2}ms exceeded {BenchmarkEngine.P0ForecastBudgetP95Ms}ms");

        var w1 = BenchmarkEngine.RunW1(seed: 1936, days: 15, scale: 0.5);
        Assert.True(w1.Passed, $"W1 failed: p95={w1.DayStats.P95Ms:F2}ms, dps={w1.DayStats.DaysPerSec:F1}, heap={w1.ManagedHeapMiB:F1}MiB");
        Assert.True(w1.DayStats.DaysPerSec >= BenchmarkEngine.W1MinDaysPerSec);

        var w2 = BenchmarkEngine.RunW2(seed: 1936, days: 10, scale: 0.5);
        Assert.True(w2.Passed, $"W2 failed: p95={w2.DayStats.P95Ms:F2}ms, heap={w2.ManagedHeapMiB:F1}MiB");
        Assert.True(w2.ReroutedBatchesPerDay > 0);
    }

    [Fact]
    public void BenchmarkW3_NineteenYearLongCampaignAndSandbox_ZeroDuplicatesAndCompactSaveGrowth()
    {
        var w3 = BenchmarkEngine.RunW3(BaseScenario, EastAsia, sandboxExtraYears: 5);
        Assert.True(w3.Passed, $"W3 failed: monotonic={w3.MonotonicDates}, dups={w3.DuplicateEvents}, crises={w3.CrisesResolved}, growth={w3.AnnualSaveGrowthKiB:F2}KiB/yr");
        Assert.Equal(0, w3.DuplicateEvents);
        Assert.True(w3.MonotonicDates);
        Assert.True(w3.CrisesResolved >= 6);
        Assert.True(w3.EndDate >= new DateOnly(1954, 12, 31));
        Assert.True(w3.AnnualSaveGrowthKiB < 10.0, $"Expected coalesced W3 save growth < 10 KiB/yr, got {w3.AnnualSaveGrowthKiB:F2}");
    }

    [Fact]
    public void A08_OrderIndependence_ProducesBitIdenticalChecksumsAndDiplomacy()
    {
        var a08 = BenchmarkEngine.VerifyA08OrderIndependence(BaseScenario, seed: 1936);
        Assert.True(a08.SyntheticActorsOrderIndependent);
        Assert.True(a08.DiplomacyOrderIndependent);
        Assert.Equal(a08.ForwardChecksum, a08.ReversedChecksum);
        Assert.True(a08.Passed);
    }

    [Fact]
    public void FourteenYearBalanceAudit_ShowsDistinctWorldOrdersAndMeaningfulStrategicTradeoffs()
    {
        var report = BalanceAuditor.RunAudit(BaseScenario, EastAsia);
        Assert.True(report.Passed, $"Balance audit failed: orders={report.DistinctWorldOrders}, satSpread={report.SatisfactionSpread:F2}, coalSpread={report.CoalitionSpread}");
        Assert.False(report.AnyHardDeadlock);
        Assert.False(report.AllSaturatedAtCeiling);
        Assert.True(report.DistinctWorldOrders >= 3);

        var peace = report.Outcomes.Single(o => o.Spec.Id == "peace_community");
        var austerity = report.Outcomes.Single(o => o.Spec.Id == "austerity_peace");
        var hardlineBlockade = report.Outcomes.Single(o => o.Spec.Id == "hardline_blockade");
        var electricHardline = report.Outcomes.Single(o => o.Spec.Id == "austerity_hardline");
        var nonElectricRupture = report.Outcomes.Single(o => o.Spec.Id == "hardline_rupture");
        var sandbox1954 = report.Outcomes.Single(o => o.Spec.Id == "sandbox_1954");

        // Full livelihood aid yields higher satisfaction than austerity (no flat 98.00 ceiling!)
        Assert.True(peace.EndSatisfaction > austerity.EndSatisfaction + 5.0);
        // Hardline East Sea blockade pays real fuel/satisfaction cost yet breaks through via domestic oilfields
        Assert.True(hardlineBlockade.ShortageDays > 0 && hardlineBlockade.EndFuel > 0 && hardlineBlockade.EndReadinessPct >= 90);
        // Domestic railway electrification dramatically outperforms port-reliant rupture under 7-nation blockade
        Assert.True(electricHardline.EndFuel > nonElectricRupture.EndFuel + 20_000);
        Assert.True(electricHardline.EndSatisfaction > nonElectricRupture.EndSatisfaction + 30.0);
        // 1945 player Charter order persists unchanged into 1954 sandbox!
        Assert.Equal(peace.WorldOrderTitle, sandbox1954.WorldOrderTitle);
    }

    [Fact]
    public void BenchmarkAndBalanceFormatters_GenerateValidMarkdownReports()
    {
        var perf = BenchmarkEngine.RunAll(BaseScenario, EastAsia, seed: 1936, p0Runs: 1, worldScale: 0.25);
        var perfMd = BenchmarkEngine.FormatMarkdown(perf);
        Assert.Contains("W1 世界日常", perfMd);
        Assert.Contains("W2 多国危机", perfMd);
        Assert.Contains("W3 十九年长局+沙盒", perfMd);
        Assert.Contains("A08 顺序无关确定性", perfMd);

        var bal = BalanceAuditor.RunAudit(BaseScenario, EastAsia);
        var balMd = BalanceAuditor.FormatMarkdown(bal);
        Assert.Contains("和平工业共同体", balMd);
        Assert.Contains("强硬东海戒备", balMd);
    }
}
