namespace Tide.Sim;

/// <summary>GDD 07 §11. Compare the training and payment desk package, holding all
/// other choices fixed.</summary>
public sealed record CityWorkAccess(CitySummary Without, CitySummary With,
    CityPurchaseChange[] Gained, CityPurchaseChange[] Lost)
{
    public static CityWorkAccess? Compare(CityPolicy policy)
    {
        var both = policy with { JobRetraining = true, PaymentDesk = true };
        if (CityPolicyComparison.SetupCost(both) > both.Budget) return null;
        var a = IndustrySocietyEngine.TraceCity(policy with { JobRetraining = false, PaymentDesk = false });
        var b = IndustrySocietyEngine.TraceCity(both);
        var changes = CityPurchaseChanges.Match(a, b);
        return new(a.Summary, b.Summary, changes.Gained, changes.Lost);
    }
}
