namespace Tide.Sim;

/// <summary>R1 sensitivity only. The first converted cohort keeps its positions and
/// accrues wages each day. An opening delay affects only this employer's payments.</summary>
public readonly record struct CityPayrollDay(int Day, int Positions, int OpeningDue, int Earned, int Posted)
{
    public int ClosingDue => OpeningDue + Earned - Posted;
    public int PaidJobs => Posted > 0 ? Positions : 0;
}

public sealed record CityPayrollTrial(int FirstWorkDay, int FirstPaymentDue, CityPayrollDay[] Payroll,
    CityHouseholdTrace Trace);

/// <summary>Freeze the original roster at the start of work. Delayed earnings must
/// not turn a graduate into a member of the unplaced group.</summary>
public sealed record CityPayrollImpact(CityPurchaseChanges Changes, int GraduatesLost, int WaitingLost,
    CityPurchaseChange? FirstWaitingLoss)
{
    public static CityPayrollImpact Read(CityHouseholdTrace original, CityPayrollTrial trial)
    {
        var changes = CityPurchaseChanges.Match(original, trial.Trace);
        if (trial.FirstWorkDay > original.History.Length) return new(changes, 0, 0, null);
        var roster = new CityEmployment(original).At(trial.FirstWorkDay);
        var placed = roster.Paid.Members.Select(x => x.Household).ToHashSet();
        var waiting = roster.Waiting.Members.Select(x => x.Household).ToHashSet();
        var losses = changes.Lost.Where(p => waiting.Contains(p.With.Household)).ToArray();
        return new(changes, changes.Lost.Count(p => placed.Contains(p.With.Household)),
            losses.Length, losses.Length > 0 ? losses[0] : null);
    }
}

public static partial class IndustrySocietyEngine
{
    private const int TrainingDays = 10, ConvertedWage = 13, ConvertedJobs = 20;

    public static CityPayrollTrial? TrialFirstPayment(CityPolicy plan, int delay, int days = 90)
    {
        if (delay is < 0 or > 90) throw new ArgumentOutOfRangeException(nameof(delay));
        if (days is < 1 or > 90) throw new ArgumentOutOfRangeException(nameof(days));
        if (!plan.JobRetraining || CityPolicyComparison.SetupCost(plan) > plan.Budget) return null;
        int start = plan.ShockDay + TrainingDays;
        int release = start + delay;
        var ledger = new CityPayrollDay[days];
        int due = 0;
        for (int day = 1; day <= days; day++)
        {
            int jobs = day >= start ? ConvertedJobs : 0;
            int earned = jobs * ConvertedWage;
            int posted = day >= release ? due + earned : 0;
            var row = new CityPayrollDay(day, jobs, due, earned, posted);
            ledger[day - 1] = row;
            due = row.ClosingDue;
        }
        CityReceipt[] receipts = new CityReceipt[days * 100];
        var (summary, history) = RunCity(plan, days, receipts, payroll: ledger);
        return new(start, release, ledger, new(summary, history, receipts));
    }
}
