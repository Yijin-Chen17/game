namespace Tide.Sim;

// Only the first handover uses the 100-household model to seed national balances.
public readonly record struct CityHandover(int Treasury, int Coverage, int Employment)
{
    public static CityHandover From(CitySummary city) => new(
        Math.Max(8000, city.RemainingCash + 15000),
        Math.Clamp(city.Sold * 100 / 9000, 60, 100),
        Math.Clamp(city.EndPaidJobs * 100 / 80, 50, 100));
}

/// <summary>GDD 07 §11.3. Rates use household-days, not each group's share of all failures.</summary>
public readonly record struct CityMissRate(int Missed, int Attempts)
{
    public decimal Percent => Math.Round(100m * Missed / Attempts, 2, MidpointRounding.AwayFromZero);
}

/// <summary>National weekly growth targets. A lower target never cuts current coverage.
/// Null employment means that neither training nor the completed grid enables growth.</summary>
public readonly record struct WeeklyLivelihoodTargets(int Coverage, int? Employment)
{
    public static WeeklyLivelihoodTargets For(CityPolicy policy, bool urban)
    {
        int coverage = policy.JobRetraining && policy.PurchaseAid ? 98 : 84;
        return new(Math.Min(100, coverage + (urban ? 6 : 0)), urban ? 98 : policy.JobRetraining ? 94 : null);
    }
}

public sealed record CityOption(string Name, CityPolicy Policy, int Setup, CitySummary? Summary,
    int? AidPaid, int? FirstGapDay, int? ReturnToWorkDay)
{
    public CityMissRate[] Rates => Summary is { } s
        ? [new(s.MissedByGroup[0], 30 * 90), new(s.MissedByGroup[1], 50 * 90), new(s.MissedByGroup[2], 20 * 90)]
        : [];
    public CityHandover? Handover => Summary == null ? null : CityHandover.From(Summary);
}

/// <summary>GDD 07 §11.2. Keep the draft's delivery, payment and price assumptions fixed.
/// The fifth row changes only energy saving. Unaffordable alternatives have no outcome.</summary>
public static class CityPolicyComparison
{
    public static int SetupCost(CityPolicy plan) =>
        (plan.ElectricTransit ? 3500 : 0) + (plan.JobRetraining ? 1800 : 0)
        + (plan.PaymentDesk ? 400 : 0) + (plan.PowerSaving ? 2500 : 0);

    public static (int Aid, int Training) DailyPlan(CityPolicy plan) =>
        (plan.PurchaseAid ? 34 : 0, plan.JobRetraining ? 14 : 0);

    public static CityOption[] Compare(CityPolicy draft)
    {
        CityOption Run(string name, CityPolicy policy)
        {
            int setup = SetupCost(policy);
            if (setup > policy.Budget) return new(name, policy, setup, null, null, null, null);
            var (summary, days) = IndustrySocietyEngine.SimulateCityLivelihood(policy);
            return new(name, policy, setup, summary, days.Sum(d => d.DayAid),
                days.FirstOrDefault(d => d.Gap > 0)?.Day,
                days.Zip(days.Skip(1)).FirstOrDefault(pair =>
                    pair.First.Trainees > 0 && pair.Second.PaidJobs > pair.First.PaidJobs).Second?.Day);
        }
        return [
            Run("两项关闭", draft with { PurchaseAid = false, JobRetraining = false }),
            Run("只开补差", draft with { PurchaseAid = true, JobRetraining = false }),
            Run("只开转岗", draft with { PurchaseAid = false, JobRetraining = true }),
            Run("两项并用", draft with { PurchaseAid = true, JobRetraining = true }),
            Run(draft.PowerSaving ? "缓建节能" : "增建节能", draft with { PowerSaving = !draft.PowerSaving })
        ];
    }
}
