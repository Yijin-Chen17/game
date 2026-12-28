using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class GovernanceForecastTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private static readonly TheaterTopology Map = TheaterTopology.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));
    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    private static CampaignSession Start(bool tight = false)
    {
        var session = new CampaignSession(Sc, Sc.Select("port-escort"));
        session.EnsureWorldMap(Atlas);
        if (tight) Sign(session, new(City: session.GovernanceDirective.EffectiveCity with { Budget = 12000 }));
        session.StepTo(Sc.Duration);
        Assert.Equal(ReceiptStatus.Accepted, session.EnterGrandCampaignMode(Map).Status);
        return session;
    }

    private static void Sign(CampaignSession s, GovernanceDirective d) =>
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(CommandEnvelope.GovernanceOrder(s.NextRequestId("test"), d), s.CurrentRevision).Status);

    private static GovernanceComparison Compare(CampaignSession s, GovernanceDirective d, int days = 30) =>
        GovernanceForecast.Compare(Sc, s.CaptureSessionSnapshot(), s.PackOrder, Map, Atlas, d, days);

    [Fact]
    public void EveryDayMatchesTwoPlaythroughsIncludingBudgetAndBankChanges()
    {
        var s = Start(true);
        var before = JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var proposal = new GovernanceDirective(City: new CityPolicy(JobRetraining: true), BankRecap: 0, PressCapacity: 12);
        var result = Compare(s, proposal);
        Assert.Equal(30, result.Days.Length);
        var a = Start(true);
        var b = Start(true);
        Sign(b, proposal);
        foreach (var day in result.Days)
        {
            foreach (var branch in new[] { a, b })
            {
                Assert.Equal(ReceiptStatus.Accepted, branch.AdvanceGrandCampaignDays(Map, 1, pauseForDecision: true).Status);
                var g = branch.GrandCampaign!;
                var expected = branch == a ? day.Current : day.Proposed;
                Assert.Equal(g.Date, day.Date);
                Assert.Equal((g.Treasury, g.HouseholdCoveragePct, g.EmploymentPct, g.SatisfactionPermille),
                    (expected.Treasury, expected.Coverage, expected.Employment, expected.Satisfaction));
            }
        }
        Assert.Equal(1020, result.End!.Current.PlannedAid);
        Assert.Equal(0, result.End.Proposed.PlannedAid);
        Assert.Equal(420, result.End.Proposed.PlannedTraining);
        Assert.Equal(before, JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions));
    }

    [Theory]
    [InlineData(7, 86)]
    [InlineData(30, 270)]
    [InlineData(90, 308)]
    public void DailyChangeSeparatesWeeklyJobsFromNextDayRevenue(int days, int expected)
    {
        var s = Start(true);
        var draft = new GovernanceDirective(City: s.GovernanceDirective.EffectiveCity with { JobRetraining = false });
        var r = Compare(s, draft, days);
        Assert.Equal(new GovernanceDailyEffect(14, 14, 0, 0, 0, 0), r.DailyEffect(0));
        Assert.Equal(new GovernanceDailyEffect(12, 14, 0, -2, 0, 0), r.DailyEffect(1));
        int sum = 0;
        for (int i = 0; i < r.Days.Length; i++)
        {
            var change = r.DailyEffect(i);
            Assert.True(change.Reconciles);
            sum += change.Treasury;
            Assert.Equal(r.Days[i].Proposed.Treasury - r.Days[i].Current.Treasury, sum);
        }
        Assert.Equal(expected, sum);
        Assert.Throws<ArgumentOutOfRangeException>(() => r.DailyEffect(r.Days.Length));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.DailyEffect(-1));
    }

    [Fact]
    public void RemovingTrainingSavesFeesButChangesFutureTaxAndJobs()
    {
        var s = Start(true);
        var r = Compare(s, new(City: s.GovernanceDirective.EffectiveCity with { JobRetraining = false }), 90);
        Assert.Equal(s.GrandCampaign!.Date.AddDays(1), r.FirstEmploymentGap);
        Assert.Equal(r.FirstEmploymentGap, r.FirstCoverageGap);
        Assert.Equal(87, r.End!.Proposed.Employment);
        Assert.Equal(94, r.End.Current.Employment);
        Assert.All(r.Days, d => Assert.True(d.Reconciles));
        Assert.Equal((1260, -952, 0), (r.End.FeeEffect, r.End.OtherEffect, r.End.LimitEffect));
        Assert.Equal(308, r.End.Proposed.Treasury - r.End.Current.Treasury);
    }

    [Theory]
    [InlineData(7, -12, 86)]
    [InlineData(30, -150, 270)]
    [InlineData(90, -952, 308)]
    public void EmploymentRevenueChangesOnlyAfterTheWeeklyUpdate(int days, int effect, int treasury)
    {
        var s = Start(true);
        var draft = new GovernanceDirective(City: s.GovernanceDirective.EffectiveCity with { JobRetraining = false });
        var r = Compare(s, draft, days);
        Assert.Equal(r.FirstEmploymentGap!.Value.AddDays(1), r.FirstRevenueGap);
        Assert.Equal(effect, r.End!.EmploymentRevenueEffect);
        Assert.Equal(treasury, r.End.Proposed.Treasury - r.End.Current.Treasury);
        int expected = 0;
        foreach (var row in r.Days)
        {
            Assert.Equal(expected, row.EmploymentRevenueEffect);
            Assert.Equal(0, row.ResidualEffect);
            expected += 2 * (row.Proposed.Employment - row.Current.Employment);
        }
    }

    [Theory]
    [InlineData(true, true, 98, 94, 93, 88)]
    [InlineData(false, true, 84, 94, 92, 88)]
    [InlineData(true, false, 84, null, 92, 87)]
    [InlineData(false, false, 84, null, 92, 87)]
    public void WeeklyTargetsExplainActualGrowthWithoutClippingHigherCoverage(bool aid, bool jobs,
        int coverage, int? employment, int closingCoverage, int closingJobs)
    {
        var s = Start(true);
        var plan = s.GovernanceDirective.EffectiveCity with { PurchaseAid = aid, JobRetraining = jobs };
        var result = Compare(s, new(City: plan), 7);
        var first = result.Days[0].Proposed;
        Assert.Equal(new GovernanceWeek(new(coverage, employment), false, false, false), first.Week);
        Assert.Equal((closingCoverage, closingJobs), (first.Coverage, first.Employment));
        Assert.All(result.Days.Skip(1), d => Assert.Null(d.Proposed.Week));
    }

    [Fact]
    public void WeeklyTargetsUseTheDirectiveInEffectOnEachClose()
    {
        var s = Start(true);
        var draft = new GovernanceDirective(City: s.GovernanceDirective.EffectiveCity with { JobRetraining = false });
        var result = GovernanceForecast.Compare(Sc, s.CaptureSessionSnapshot(), s.PackOrder, Map, Atlas,
            draft, 30, compareTiming: true);
        var weeks = result.Days.Where(d => d.Current.Week != null).ToArray();
        Assert.Equal(5, weeks.Length);
        Assert.Equal(new WeeklyLivelihoodTargets(98, 94), weeks[0].Current.Week!.Targets);
        Assert.All(weeks, d => Assert.Equal(new WeeklyLivelihoodTargets(84, null), d.Proposed.Week!.Targets));
        Assert.All(weeks.Skip(1), d => Assert.Equal(d.Proposed.Week, d.Current.Week));
    }

    [Fact]
    public void SameDayUrbanCompletionCountsBeforeWeeklyJobs()
    {
        var s = Start(true);
        var g = s.GrandCampaign!;
        var snapshot = s.CaptureSessionSnapshot() with
        {
            GrandCampaign = g with { ActiveProjects = [new("proj_urban_grid", "城区", g.Day, 30, 29)] }
        };
        var result = GovernanceForecast.Compare(Sc, snapshot, s.PackOrder, Map, Atlas, new(), 7);
        var row = result.Days[0].Current;
        Assert.Equal(new GovernanceWeek(new(100, 98), false, false, true), row.Week);
        Assert.Equal(g.EmploymentPct + 5, row.Employment);
        Assert.Equal((g.EmploymentPct + 4 - 50) * 2, row.EmploymentRevenue);
    }

    [Fact]
    public void OldCivilDetailsStayUnknownUntilANewDaySettles()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Map, 1);
        var g = s.GrandCampaign!;
        var oldDay = g.LastFlow with { CivilDetails = g.LastFlow.CivilDetails! with { EmploymentRevenue = null } };
        var snap = s.CaptureSessionSnapshot() with { GrandCampaign = g with { LastFlow = oldDay, RecentCivilLedger = null } };
        var json = JsonSerializer.Serialize(snap, Scenario.JsonOptions);
        Assert.DoesNotContain("employmentRevenue", json);
        var decoded = JsonSerializer.Deserialize<SessionSnapshot>(json, Scenario.JsonOptions)!;
        Assert.Equal(json, JsonSerializer.Serialize(decoded, Scenario.JsonOptions));
        var branch = CampaignSession.FromSessionSnapshot(Sc, decoded, s.PackOrder);
        branch.AttachWorldAtlas(Atlas);
        Assert.Null(branch.GrandCampaign!.LastFlow.CivilDetails!.EmploymentRevenue);
        branch.AdvanceGrandCampaignDays(Map, 1);
        Assert.Equal((g.EmploymentPct - 50) * 2, branch.GrandCampaign.LastFlow.CivilDetails!.EmploymentRevenue);
    }

    [Fact]
    public void WithdrawingCapitalSupportReconcilesExactlyWithActualNationalSettlement()
    {
        var session = Start();
        var initial = session.GrandCampaign!.Treasury;
        var draft = session.GovernanceDirective with { BankRecap = 0 };
        var compare = Compare(session, draft);
        Assert.Equal(-360, compare.End!.BankEffect);
        Assert.Equal(0, compare.End.OtherEffect);
        Assert.Equal(0, compare.End.FeeEffect);
        Sign(session, draft);
        Assert.Equal(initial, session.GrandCampaign.Treasury);
        foreach (var day in compare.Days)
        {
            session.AdvanceGrandCampaignDays(Map, 1, pauseForDecision: true);
            Assert.True(day.Reconciles);
            Assert.Equal(day.Proposed.Treasury, session.GrandCampaign.Treasury);
        }
    }

    [Fact]
    public void TreasuryCeilingIsNotReportedAsSavings()
    {
        var s = Start();
        var snapshot = s.CaptureSessionSnapshot() with
        {
            GrandCampaign = s.GrandCampaign! with { Treasury = GrandStockLimits.Treasury }
        };
        var r = GovernanceForecast.Compare(Sc, snapshot, s.PackOrder, Map, Atlas,
            new(City: s.GovernanceDirective.EffectiveCity with { PurchaseAid = false }), 7);
        Assert.All(r.Days, d => Assert.True(d.Reconciles));
        Assert.Equal((238, 0, -238), (r.End!.FeeEffect, r.End.OtherEffect, r.End.LimitEffect));
        Assert.Equal(r.End.Proposed.Treasury, r.End.Current.Treasury);
    }

    [Fact]
    public void BudgetAndSavingAloneDoNotReinitializeAContinuation()
    {
        var s = Start();
        var r = Compare(s, new(City: s.GovernanceDirective.EffectiveCity with { Budget = 12000, PowerSaving = false }), 7);
        Assert.Equal(7, r.Days.Length);
        Assert.All(r.Days, d => Assert.Equal(d.Current, d.Proposed));
        Assert.Null(r.FirstEmploymentGap);
        Assert.Null(r.FirstCoverageGap);
    }

    [Fact]
    public void ReadingLegacyAndCurrentSnapshotsLeavesSavedHistoryUnchanged()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Map, 4);
        foreach (bool legacy in new[] { true, false })
        {
            var snapshot = s.CaptureSessionSnapshot();
            if (legacy) snapshot = snapshot with { GrandCampaign = snapshot.GrandCampaign! with { RecentCivilLedger = null } };
            string json = JsonSerializer.Serialize(snapshot, Scenario.JsonOptions);
            var restored = JsonSerializer.Deserialize<SessionSnapshot>(json, Scenario.JsonOptions)!;
            var result = GovernanceForecast.Compare(Sc, restored, s.PackOrder, Map, Atlas, new(City: new()), 7);
            Assert.Equal(7, result.Days.Length);
            Assert.Equal(json, JsonSerializer.Serialize(restored, Scenario.JsonOptions));
            Assert.Equal(legacy ? null : (int?)4, restored.GrandCampaign!.RecentCivilLedger?.Length);
        }
    }

    [Theory]
    [InlineData(7, 2)]
    [InlineData(30, -44)]
    [InlineData(90, -164)]
    public void WaitingForOneWeeklyUpdateMatchesTwoIndependentRuns(int days, int difference)
    {
        var source = Start(true);
        var before = JsonSerializer.Serialize(source.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var draft = source.GovernanceDirective with { City = source.GovernanceDirective.EffectiveCity with { JobRetraining = false } };
        var result = GovernanceForecast.Compare(Sc, source.CaptureSessionSnapshot(), source.PackOrder,
            Map, Atlas, draft, days, compareTiming: true);
        var late = Start(true);
        var early = Start(true);
        Sign(early, draft);
        Assert.Equal(new DateOnly(1936, 3, 31), result.DeferredOn);
        Assert.Equal(days == 7 ? (DateOnly?)null : new DateOnly(1936, 4, 8), result.FirstTreasuryReversal);
        if (days >= 9)
        {
            Assert.Equal(new[] { 2, 0, -2 }, result.Days.Skip(6).Take(3).Select(d => d.TreasuryDifference));
            Assert.Equal(-2, result.DailyEffect(8).Tax);
        }
        Assert.Equal(days, result.Days.Length);
        foreach (var d in result.Days)
        {
            if (late.GrandCampaign!.Day == 91) Sign(late, draft);
            late.AdvanceGrandCampaignDays(Map, 1, pauseForDecision: true);
            early.AdvanceGrandCampaignDays(Map, 1, pauseForDecision: true);
            Assert.Equal((late.GrandCampaign.Treasury, late.GrandCampaign.EmploymentPct), (d.Current.Treasury, d.Current.Employment));
            Assert.Equal((early.GrandCampaign!.Treasury, early.GrandCampaign.EmploymentPct), (d.Proposed.Treasury, d.Proposed.Employment));
            Assert.True(d.Reconciles);
            Assert.Equal(14, d.FeeEffect);
        }
        Assert.Equal(difference, result.End!.Proposed.Treasury - result.End.Current.Treasury);
        Assert.Equal(before, JsonSerializer.Serialize(source.CaptureSessionSnapshot(), Scenario.JsonOptions));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void FiscalReversalSkipsTiesAndIgnoresLaterCrossings(int direction)
    {
        var s = Start();
        var data = Compare(s, new(BankRecap: 0), 7);
        int[] differences = [0, 4, 0, 1, 0, -1, 4];
        var days = data.Days.Select((day, i) => day with
        {
            Proposed = day.Current with { Treasury = day.Current.Treasury + direction * differences[i] }
        }).ToArray();
        Assert.Null((data with { Days = [] }).FirstTreasuryReversal);
        Assert.Null((data with { Days = days[..5] }).FirstTreasuryReversal);
        Assert.Equal(days[5].Date, (data with { Days = days }).FirstTreasuryReversal);
        Assert.Equal(days[6].Date, (data with { Days = days[5..] }).FirstTreasuryReversal);
    }

    [Fact]
    public void UrbanHandoverWaitsForRealCompletionAndMatchesSeparateSignedSessions()
    {
        CampaignSession Build()
        {
            var s = Start(true);
            Assert.Equal(ReceiptStatus.Accepted, s.StartNationalProject("proj_urban_grid").Status);
            s.AdvanceGrandCampaignDays(Map, 30);
            return s;
        }
        var source = Build();
        var draft = source.GovernanceDirective with { City = source.GovernanceDirective.EffectiveCity with { JobRetraining = false } };
        var snapshot = source.CaptureSessionSnapshot();
        string before = JsonSerializer.Serialize(snapshot, Scenario.JsonOptions);
        GovernanceComparison Read(int days) => GovernanceForecast.CompareAgainst(Sc, snapshot, source.PackOrder,
            Map, Atlas, draft, days, GovernanceBaseline.UrbanCompletion);
        var partial = Read(30);
        Assert.Null(partial.DeferredOn);
        Assert.Null(partial.UrbanCompletedOn);
        var projection = Read(90);
        var early = Build();
        var late = Build();
        Sign(early, draft);
        Assert.Equal(90, projection.Days.Length);
        Assert.Equal(new DateOnly(1936, 6, 28), projection.DeferredOn);
        Assert.Equal(projection.DeferredOn, projection.UrbanCompletedOn);
        var played = new List<(DateOnly Date, int Gap)>();
        for (int i = 0; i < projection.Days.Length; i++)
        {
            if (late.StrategicDay == 180) Sign(late, draft);
            early.AdvanceGrandCampaignDays(Map, 1, pauseForDecision: true);
            late.AdvanceGrandCampaignDays(Map, 1, pauseForDecision: true);
            played.Add((late.GrandCampaign!.Date, early.GrandCampaign!.EmploymentPct - late.GrandCampaign.EmploymentPct));
            var d = projection.Days[i];
            Assert.Equal(Math.Min(i + 1, 60) * 14, d.FeeEffect);
            Assert.True(d.Reconciles);
            Assert.Equal((late.GrandCampaign!.Treasury, late.GrandCampaign.EmploymentPct, late.GrandCampaign.HouseholdCoveragePct),
                (d.Current.Treasury, d.Current.Employment, d.Current.Coverage));
            Assert.Equal((early.GrandCampaign!.Treasury, early.GrandCampaign.EmploymentPct, early.GrandCampaign.HouseholdCoveragePct),
                (d.Proposed.Treasury, d.Proposed.Employment, d.Proposed.Coverage));
        }
        var peak = played.OrderByDescending(x => Math.Abs(x.Gap)).First();
        var tie = played.SkipWhile(x => x.Gap == 0).First(x => x.Gap == 0);
        Assert.Equal(new EmploymentGap(played.Count(x => x.Gap > 0), played.Count(x => x.Gap < 0),
            peak.Gap, peak.Date, tie.Date), projection.Employment);
        Assert.Equal(before, JsonSerializer.Serialize(source.CaptureSessionSnapshot(), Scenario.JsonOptions));
    }

    [Fact]
    public void NoGapNeverShowsARecoveryOrPeak()
    {
        var s = Start(true);
        Assert.Equal(default(EmploymentGap), Compare(s, s.GovernanceDirective, 7).Employment);
        Assert.Equal(default(EmploymentGap), EmploymentGap.Measure([]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void GapCountsBothDirectionsButNeverTreatsAReversalAsATie(int direction)
    {
        var s = Start(true);
        int[] gaps = [0, 1, -3, 3, 0, 0, 1];
        var days = Compare(s, s.GovernanceDirective, 7).Days.Select((d,i) =>
            d with { Proposed = d.Current with { Employment = d.Current.Employment + direction * gaps[i] } }).ToArray();
        var measured = EmploymentGap.Measure(days);
        Assert.Equal(direction == 1 ? 3 : 1, measured.HigherDays);
        Assert.Equal(direction == 1 ? 1 : 3, measured.LowerDays);
        Assert.Equal(-3 * direction, measured.PeakPoints);
        Assert.Equal(days[2].Date, measured.PeakOn);
        Assert.Equal(days[4].Date, measured.FirstTieAfterGap);
        Assert.Null(EmploymentGap.Measure(days[..4]).FirstTieAfterGap);
    }

    [Fact]
    public void UrbanTimingRequiresAnActiveProjectAndAnObservableDayAfterCompletion()
    {
        var s = Start(true);
        GovernanceComparison Read() => GovernanceForecast.CompareAgainst(Sc, s.CaptureSessionSnapshot(), s.PackOrder,
            Map, Atlas, new(City: new()), 7, GovernanceBaseline.UrbanCompletion);
        Assert.Empty(Read().Days);
        s.StartNationalProject("proj_urban_grid");
        s.AdvanceGrandCampaignDays(Map, 83);
        var shortWindow = Read();
        Assert.Equal(7, shortWindow.Days.Length);
        Assert.Null(shortWindow.DeferredOn);
        Assert.Equal(shortWindow.End!.Date, shortWindow.UrbanCompletedOn);
        s.AdvanceGrandCampaignDays(Map, 7);
        Assert.Empty(Read().Days);
    }

    [Fact]
    public void OpeningDayShowsCompletionButDoesNotIssueOrChargeForAnUnobservedDay()
    {
        var s = Start(true);
        var draft = s.GovernanceDirective;
        Sign(s, draft with { City = draft.EffectiveCity with { JobRetraining = false } });
        Assert.Equal(ReceiptStatus.Accepted, s.StartNationalProject("proj_urban_grid").Status);
        var result = GovernanceForecast.CompareAgainst(Sc, s.CaptureSessionSnapshot(), s.PackOrder,
            Map, Atlas, draft, 90, GovernanceBaseline.UrbanCompletion);
        Assert.Equal(90, result.Days.Length);
        Assert.Equal(new DateOnly(1936, 6, 28), result.UrbanCompletedOn);
        Assert.Null(result.DeferredOn);
        Assert.Equal(0, result.End!.Current.PlannedTraining);
        Assert.Equal(90 * 14, result.End.Proposed.PlannedTraining);
        Assert.False(s.GovernanceDirective.EffectiveCity.JobRetraining);
        Assert.Equal(90, s.StrategicDay);
        s.AdvanceGrandCampaignDays(Map, 90, pauseForDecision: true);
        Assert.True(s.GrandCampaign!.HasProject("proj_urban_grid"));
        Assert.Equal(result.UrbanCompletedOn, s.GrandCampaign.Date);
        Assert.Equal(result.End.Current.Treasury, s.GrandCampaign.Treasury);
        Assert.Null(Compare(s, draft, 7).UrbanCompletedOn);
    }

    [Fact]
    public void StartingOnWeeklyCloseWaitsForNextWeekAndDoesNotBackdateBankCosts()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Map, 1);
        var draft = s.GovernanceDirective with { BankRecap = 0 };
        GovernanceComparison Read(int days) => GovernanceForecast.Compare(Sc, s.CaptureSessionSnapshot(), s.PackOrder,
            Map, Atlas, draft, days, compareTiming: true);
        Assert.Null(Read(7).DeferredOn);
        var result = Read(30);
        Assert.Equal(s.GrandCampaign!.Date.AddDays(7), result.DeferredOn);
        Assert.Equal(-84, result.End!.BankEffect);
        Assert.Equal(0, result.DailyEffect(7).Bank);
    }

    [Fact]
    public void StopsTogetherAtProposalAndRefusesToDecide()
    {
        var s = Start();
        s.AdvanceGrandCampaignDays(Map, new DateOnly(1936, 9, 14).DayNumber - s.GrandCampaign!.Date.DayNumber, pauseForDecision: true);
        var result = Compare(s, new(City: new()));
        Assert.Single(result.Days);
        Assert.Contains("待批复", result.Status);
        var timing = GovernanceForecast.Compare(Sc, s.CaptureSessionSnapshot(), s.PackOrder, Map, Atlas,
            new(City: new()), 30, compareTiming: true);
        Assert.Single(timing.Days);
        Assert.Null(timing.DeferredOn);
        Assert.Null(timing.FirstTreasuryReversal);
        s.AdvanceGrandCampaignDays(Map, 1, pauseForDecision: true);
        Assert.Null(Compare(s, new()).End);
    }

    [Fact]
    public void EmptyFuelCanHideDifferentShortagesOnTheSameDate()
    {
        var s = Start();
        var snap = s.CaptureSessionSnapshot() with { TheaterDirective = s.TheaterDirective with { BlockedZones = ["SS"] } };
        var draft = s.GovernanceDirective with { City = s.GovernanceDirective.EffectiveCity with { ElectricTransit = false } };
        GovernanceComparison Read(SessionSnapshot init) => GovernanceForecast.Compare(Sc, init, s.PackOrder, Map, Atlas, draft, 7);
        int required = -Read(snap).Days[0].Current.Materials.Oil.Plan;
        Assert.True(required > 0);
        var open = snap.GrandCampaign! with { Fuel = required, Grain = GrandStockLimits.Grain };
        var result = Read(snap with { GrandCampaign = open });
        var day = result.Days[0];
        Assert.Equal((0, 0), (day.Current.Materials.Fuel, day.Proposed.Materials.Fuel));
        Assert.Equal((0, 20), (day.Current.Materials.Oil.Unmet, day.Proposed.Materials.Oil.Unmet));
        Assert.False(day.Current.Week!.ShortFuel);
        Assert.True(day.Proposed.Week!.ShortFuel);
        Assert.Equal(open.HouseholdCoveragePct - 3, day.Proposed.Coverage);
        Assert.Null(day.Current.Materials.Oil.FirstUnmet);
        Assert.Equal(day.Date, day.Proposed.Materials.Oil.FirstUnmet);
        Assert.Equal(day.Date.AddDays(1), result.End!.Current.Materials.Oil.FirstUnmet);
        Assert.True(day.Current.Materials.Food.Overflow > 0);
        Assert.All(result.Days, row =>
        {
            Assert.True(row.Current.Materials.Reconciles(open));
            Assert.True(row.Proposed.Materials.Reconciles(open));
        });
    }

    [Fact]
    public void NoOutcomeForFirstSeasonInvalidBudgetCancelledOrEnded()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        Assert.Empty(Compare(s, new()).Days);
        s = Start();
        Assert.Empty(Compare(s, new(City: new CityPolicy(JobRetraining: true, Budget: 100))).Days);
        Assert.Throws<ArgumentOutOfRangeException>(() => Compare(s, new(), 21));
        Assert.Throws<OperationCanceledException>(() => GovernanceForecast.Compare(Sc, s.CaptureSessionSnapshot(), s.PackOrder,
            Map, Atlas, new(), 7, new CancellationToken(true)));
        var ended = s.CaptureSessionSnapshot() with { GrandCampaign = s.GrandCampaign! with { Date = GrandCampaignEngine.GrandEndDate } };
        Assert.Null(GovernanceForecast.Compare(Sc, ended, s.PackOrder, Map, Atlas, new(), 30).End);
    }
}
