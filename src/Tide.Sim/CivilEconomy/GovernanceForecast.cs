namespace Tide.Sim;

/// <summary>Accumulate only settled days, using the same stock lines as the actual ledger.</summary>
public sealed record GovernanceStock(string Name, int Closing, int Plan, int Stored, int Overflow, int Unmet,
    DateOnly? FirstEmpty, DateOnly? FirstUnmet)
{
    public static GovernanceStock Add(CivilLedgerLine line, DateOnly date, GovernanceStock? last)
    {
        if (last != null && (last.Name != line.Resource || last.Closing != line.Opening))
            throw new InvalidOperationException("预演跨日库存不连续。");
        return new(line.Resource, line.Closing, (last?.Plan ?? 0) + line.Plan, (last?.Stored ?? 0) + line.Stored,
            (last?.Overflow ?? 0) + line.Overflow, (last?.Unmet ?? 0) + line.Unmet,
            last?.FirstEmpty ?? (line.Closing == 0 ? date : null),
            last?.FirstUnmet ?? (line.Unmet > 0 ? date : null));
    }

    public bool Reconciles(int opening) => opening + Stored == Closing && Plan - Overflow + Unmet == Stored;
}

public sealed record GovernanceMaterials(GovernanceStock Parts, GovernanceStock Oil, GovernanceStock Industry,
    GovernanceStock Food, int Progress, int Domestic, int Imports, int Demand)
{
    public int Control => Parts.Closing;
    public int Fuel => Oil.Closing;
    public int Goods => Industry.Closing;
    public int Grain => Food.Closing;
    public int Overflow => Parts.Overflow;
    public int Unmet => Parts.Unmet;
    public DateOnly? FirstEmpty => Parts.FirstEmpty;
    public DateOnly? FirstUnmet => Parts.FirstUnmet;

    public static GovernanceMaterials From(GrandCampaignState state, GovernanceMaterials? last)
    {
        var p = state.RecentCivilLedger?.LastOrDefault();
        if (p == null || p.Day != state.Day || p.Date != state.Date || !p.ControlPlanReconciles)
            throw new InvalidOperationException("预演缺少当日物资实账。");
        var lines = CivilLedgerDay.Read(p).Lines;
        GovernanceStock Add(int index, GovernanceStock? prior) => GovernanceStock.Add(lines[index], state.Date, prior);
        return new(Add(3, last?.Parts), Add(0, last?.Oil), Add(1, last?.Industry), Add(2, last?.Food),
            state.DomesticSubstitutionProgress, (last?.Domestic ?? 0) + p.LocalControlOutput,
            (last?.Imports ?? 0) + p.ControlImports, (last?.Demand ?? 0) + p.CombinedControlDemand);
    }

    public bool Reconciles(int opening) => Parts.Reconciles(opening) && Domestic + Imports - Demand == Parts.Plan;
    public bool Reconciles(GrandCampaignState opening) => Reconciles(opening.ControlUnits) &&
        Oil.Reconciles(opening.Fuel) && Industry.Reconciles(opening.Goods) && Food.Reconciles(opening.Grain);
}

/// <summary>Read the supply verdict from the weekly settlement, not from closing stocks.</summary>
public sealed record GovernanceWeek(WeeklyLivelihoodTargets Targets, bool ShortFuel, bool ShortControl, bool Urban)
{
    public static GovernanceWeek? Read(GrandCampaignState state, CityPolicy policy)
    {
        if (state.Day % 7 != 0) return null;
        var day = state.RecentScores?.LastOrDefault();
        if (day == null || day.Day != state.Day)
            throw new InvalidOperationException("缺少本次民生周结。");
        bool urban = state.HasProject("proj_urban_grid");
        return new(WeeklyLivelihoodTargets.For(policy, urban), day.ShortFuel, day.EmptyControl, urban);
    }
}

public sealed record GovernanceOutcome(int Treasury, int Coverage, int Employment, int Satisfaction,
    int PlannedAid, int PlannedTraining, int PlannedBank, int OtherNet, int LimitAdjustment, int EmploymentRevenue, GovernanceMaterials Materials)
{
    public GovernanceWeek? Week { get; init; }
    public static GovernanceOutcome From(GrandCampaignState s, int bankCost, GovernanceOutcome? previous = null)
    {
        var day = s.LastFlow.CivilDetails ?? throw new InvalidOperationException("日结缺少治理计划明细。");
        return new(s.Treasury, s.HouseholdCoveragePct, s.EmploymentPct, s.SatisfactionPermille,
            (previous?.PlannedAid ?? 0) + day.PurchaseAidPlannedExpense,
            (previous?.PlannedTraining ?? 0) + day.RetrainingPlannedExpense,
            (previous?.PlannedBank ?? 0) + bankCost,
            (previous?.OtherNet ?? 0) + s.LastFlow.TreasuryDelta + day.PurchaseAidPlannedExpense + day.RetrainingPlannedExpense + bankCost,
            (previous?.LimitAdjustment ?? 0) + s.LastFlow.StoredTreasuryDelta - s.LastFlow.TreasuryDelta,
            (previous?.EmploymentRevenue ?? 0) + (day.EmploymentRevenue ??
                throw new InvalidOperationException("当日结算缺少就业计税记录。")),
            GovernanceMaterials.From(s, previous?.Materials));
    }
}

public sealed record GovernanceDay(DateOnly Date, GovernanceOutcome Current, GovernanceOutcome Proposed)
{
    // OtherEffect remains the original subtotal. Only its directly recorded employment
    // component is attributed. Never add that component on top of the subtotal.
    public int TreasuryDifference => Proposed.Treasury - Current.Treasury;
    public int FeeEffect => Current.PlannedAid + Current.PlannedTraining - Proposed.PlannedAid - Proposed.PlannedTraining;
    public int BankEffect => Current.PlannedBank - Proposed.PlannedBank;
    public int OtherEffect => Proposed.OtherNet - Current.OtherNet;
    public int EmploymentRevenueEffect => Proposed.EmploymentRevenue - Current.EmploymentRevenue;
    public int ResidualEffect => OtherEffect - EmploymentRevenueEffect;
    public int LimitEffect => Proposed.LimitAdjustment - Current.LimitAdjustment;
    public bool Reconciles => FeeEffect + BankEffect + EmploymentRevenueEffect + ResidualEffect + LimitEffect == TreasuryDifference;
}

/// <summary>Daily change in the fiscal difference, not the accumulated difference.</summary>
public readonly record struct GovernanceDailyEffect(int Treasury, int Fees, int Bank, int Tax, int Other, int Limits)
{
    public bool Reconciles => Treasury == Fees + Bank + Tax + Other + Limits;
}

/// <summary>Count observed closes, independent of the tax record, which can lag a weekly change.</summary>
public readonly record struct EmploymentGap(int HigherDays, int LowerDays, int PeakPoints, DateOnly? PeakOn,
    DateOnly? FirstTieAfterGap)
{
    public static EmploymentGap Measure(IEnumerable<GovernanceDay> days)
    {
        int higher = 0, lower = 0, peak = 0;
        DateOnly? peakOn = null, tie = null;
        foreach (var d in days)
        {
            int points = d.Proposed.Employment - d.Current.Employment;
            if (points > 0) higher++;
            else if (points < 0) lower++;
            else if (peakOn != null) tie ??= d.Date;
            if (Math.Abs(points) <= Math.Abs(peak)) continue;
            peak = points;
            peakOn = d.Date;
        }
        return new(higher, lower, peak, peakOn, tie);
    }
}

public sealed record GovernanceComparison(GovernanceDay[] Days, string Status, DateOnly? DeferredOn = null)
{
    // A project can finish on the last observed day without a following day to test the order.
    public DateOnly? UrbanCompletedOn { get; init; }
    public GovernanceDay? End => Days.LastOrDefault();

    public GovernanceDailyEffect DailyEffect(int index)
    {
        if (index < 0 || index >= Days.Length) throw new ArgumentOutOfRangeException(nameof(index));
        var now = Days[index];
        var last = index > 0 ? Days[index - 1] : null;
        int Delta(Func<GovernanceDay, int> read) => read(now) - (last == null ? 0 : read(last));
        return new(Delta(d => d.TreasuryDifference),
            Delta(d => d.FeeEffect), Delta(d => d.BankEffect), Delta(d => d.EmploymentRevenueEffect),
            Delta(d => d.ResidualEffect), Delta(d => d.LimitEffect));
    }

    // A tie settles neither side's advantage. Only count a strictly opposite balance.
    public DateOnly? FirstTreasuryReversal
    {
        get
        {
            int initial = 0;
            foreach (var day in Days)
            {
                int sign = Math.Sign(day.TreasuryDifference);
                if (sign == 0) continue;
                if (initial != 0 && sign != initial) return day.Date;
                initial = sign;
            }
            return null;
        }
    }

    public EmploymentGap Employment => EmploymentGap.Measure(Days);
    public DateOnly? FirstRevenueGap => Days.FirstOrDefault(d => d.EmploymentRevenueEffect != 0)?.Date;
    public DateOnly? FirstCoverageGap => Days.FirstOrDefault(d => d.Current.Coverage != d.Proposed.Coverage)?.Date;
    public DateOnly? FirstEmploymentGap => Days.FirstOrDefault(d => d.Current.Employment != d.Proposed.Employment)?.Date;
}

public enum GovernanceBaseline { Original, WeeklyClose, UrbanCompletion }

/// <summary>Same continuation snapshot. The whole proposed directive, including any simultaneous
/// non-city changes, is signed immediately on the right. Optionally sign the same directive
/// on the left after a weekly settlement or actual urban project completion, if another day follows.</summary>
public static class GovernanceForecast
{
    public static GovernanceComparison Compare(Scenario scenario, SessionSnapshot snapshot, string[] packs,
        TheaterTopology theater, WorldAtlas atlas, GovernanceDirective proposal, int days, CancellationToken token = default,
        bool compareTiming = false) =>
        CompareAgainst(scenario, snapshot, packs, theater, atlas, proposal, days,
            compareTiming ? GovernanceBaseline.WeeklyClose : GovernanceBaseline.Original, token);

    public static bool BuildingUrbanGrid(GrandCampaignState state) =>
        !state.HasProject("proj_urban_grid") && state.IsProjectActive("proj_urban_grid");

    public static GovernanceComparison CompareAgainst(Scenario scenario, SessionSnapshot snapshot, string[] packs,
        TheaterTopology theater, WorldAtlas atlas, GovernanceDirective proposal, int days, GovernanceBaseline baseline,
        CancellationToken token = default)
    {
        if (!Enum.IsDefined(baseline)) throw new ArgumentOutOfRangeException(nameof(baseline));
        if (days is not (7 or 30 or 90)) throw new ArgumentOutOfRangeException(nameof(days));
        token.ThrowIfCancellationRequested();
        CampaignSession Fork()
        {
            var branch = CampaignSession.FromSessionSnapshot(scenario, snapshot, packs);
            branch.AttachWorldAtlas(atlas);
            return branch;
        }
        var current = Fork();
        if (!current.InContinuation) return new([], "进入正式续局后可比较");
        bool sandbox = current.StrategyDirective.Mode == VictoryMode.Sandbox;
        var origin = current.GrandCampaign!;
        if (origin.PendingDecision != null) return new([], "请先处理当前待批复提案");
        if (!sandbox && origin.Reached1949End) return new([], "已到 1949 年正式终点");
        if (baseline == GovernanceBaseline.UrbanCompletion && !BuildingUrbanGrid(origin))
            return new([], "当前没有在建的百城电网与民生转岗工程");
        var proposed = Fork();
        var receipt = proposed.Submit(CommandEnvelope.GovernanceOrder(proposed.NextRequestId("gov-proposal"), proposal),
            proposed.CurrentRevision);
        if (receipt.Status != ReceiptStatus.Accepted) return new([], receipt.Message);

        DateOnly? deferredOn = null;
        DateOnly? urbanCompletedOn = null;
        bool building = BuildingUrbanGrid(origin);
        int wait = 7 - origin.Day % 7;
        // Both fiscal rates follow the directive actually active on each branch.
        int bankA = BankClearingTrial.DailyFiscalCost(current.EvaluateGovernance().Bank);
        int bankB = BankClearingTrial.DailyFiscalCost(proposed.EvaluateGovernance().Bank);

        GrandCampaignState Next(CampaignSession branch)
        {
            token.ThrowIfCancellationRequested();
            int before = branch.GrandCampaign!.Day;
            var rc = branch.AdvanceGrandCampaignDays(theater, 1, issuer: "gov-projection", pauseForDecision: true);
            if (rc.Status != ReceiptStatus.Accepted || branch.GrandCampaign!.Day != before + 1)
                throw new InvalidOperationException("治理预演分支未能完成日结。");
            return branch.GrandCampaign;
        }

        string reason = "窗口结束";
        var results = new List<GovernanceDay>(days);
        for (int i = 0; i < days; i++)
        {
            bool due = baseline switch
            {
                GovernanceBaseline.WeeklyClose => i == wait,
                GovernanceBaseline.UrbanCompletion => urbanCompletedOn != null,
                _ => false
            };
            if (deferredOn == null && due)
            {
                token.ThrowIfCancellationRequested();
                var delayed = current.Submit(CommandEnvelope.GovernanceOrder(current.NextRequestId("gov-deferred"), proposal),
                    current.CurrentRevision);
                if (delayed.Status != ReceiptStatus.Accepted) return new([], delayed.Message);
                deferredOn = current.GrandCampaign!.Date;
                bankA = BankClearingTrial.DailyFiscalCost(current.EvaluateGovernance().Bank);
            }
            var a = Next(current);
            var b = Next(proposed);
            if (a.Day != b.Day || a.Date != b.Date) throw new InvalidOperationException("治理预演日期不一致。");
            if (building && urbanCompletedOn == null && a.HasProject("proj_urban_grid") && b.HasProject("proj_urban_grid"))
                urbanCompletedOn = a.Date;
            var last = results.LastOrDefault();
            var left = GovernanceOutcome.From(a, bankA, last?.Current) with
                { Week = GovernanceWeek.Read(a, current.GovernanceDirective.EffectiveCity) };
            var right = GovernanceOutcome.From(b, bankB, last?.Proposed) with
                { Week = GovernanceWeek.Read(b, proposed.GovernanceDirective.EffectiveCity) };
            results.Add(new(a.Date, left, right));
            if (!results[^1].Current.Materials.Reconciles(origin)
                || !results[^1].Proposed.Materials.Reconciles(origin))
                throw new InvalidOperationException("预演物资收发与存量不符。");
            if (a.PendingDecision != null || b.PendingDecision != null)
            {
                reason = "待批复提案，双方停算";
                break;
            }
            if (!sandbox && a.Reached1949End)
            {
                reason = "已到 1949 年正式终点";
                break;
            }
        }
        token.ThrowIfCancellationRequested();
        return new(results.ToArray(), reason, deferredOn) { UrbanCompletedOn = urbanCompletedOn };
    }
}
