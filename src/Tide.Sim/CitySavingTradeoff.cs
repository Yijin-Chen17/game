namespace Tide.Sim;

/// <summary>GDD 07 S06. Compare deferral against construction over the entire R1 trial.
/// Daily queue positions can change, so join by household and day, never by row number.</summary>
public sealed record CitySavingTradeoff(int Gained, int Lost, int Beneficiaries, int ExtraAid, int DivertedPower,
    CityReceipt? First, CityReceipt? Last)
{
    public static CitySavingTradeoff? Compare(CityPolicy policy, CityHouseholdTrace draft)
    {
        var alternate = policy with { PowerSaving = !policy.PowerSaving };
        if (CityPolicyComparison.SetupCost(alternate) > policy.Budget) return null;
        var other = IndustrySocietyEngine.TraceCity(alternate, draft.History.Length);
        var build = policy.PowerSaving ? draft : other;
        var defer = policy.PowerSaving ? other : draft;
        var changes = CityPurchaseChanges.Match(build, defer);
        var gains = changes.Gained;
        return new(gains.Length, changes.Lost.Length, gains.Select(r => r.With.Household).Distinct().Count(),
            changes.Movement.Net, defer.Summary.PowerLoss - build.Summary.PowerLoss,
            gains.Length == 0 ? null : gains[0].With, gains.Length == 0 ? null : gains[^1].With);
    }
}
