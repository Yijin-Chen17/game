namespace Tide.Sim;

/// <summary>GDD 07 R1. Minimum opening budget preserving a fully funded queue:
/// the desk checks funds before stock, but a failed purchase never spends aid.</summary>
public sealed record CityAidBudget(int Setup, int Aid, int VerificationBalance, int Sold, int SoldOut, int Blocked)
{
    public int Required => Setup + Aid + VerificationBalance;
    public int Shortfall(int budget) => Math.Max(0, Required - budget);

    public static CityAidBudget? Measure(CityPolicy policy, int days = 90)
    {
        if (!policy.PurchaseAid) return null;
        // Unconstrained comparison only. Never submit this budget or use it for the campaign.
        var trial = IndustrySocietyEngine.TraceCity(policy with { Budget = int.MaxValue }, days);
        int paid = 0, required = 0;
        foreach (var r in trial.Receipts)
        {
            if (r.Outcome == PurchaseOutcome.PaymentBlocked) continue;
            required = Math.Max(required, paid + r.Need);
            paid += r.Aid;
        }
        var s = trial.Summary;
        return new(CityPolicyComparison.SetupCost(policy), paid, required - paid, s.Sold, s.Lack, s.Blocked);
    }
}
