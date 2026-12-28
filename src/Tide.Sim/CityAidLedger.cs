namespace Tide.Sim;

/// <summary>GDD 07 §10.1. Use settlement order. A shortfall without a sale never enters this ledger.</summary>
public sealed record CityAidLedger(CityReceipt[] Entries)
{
    public int Total => Entries.Sum(x => x.Aid);
    public int Position(int household) => Array.FindIndex(Entries, x => x.Household == household) + 1;
    public CityReceipt? Next(int household) => Entries.Length == 0 ? null :
        Entries[Position(household) % Entries.Length];

    public static CityAidLedger Read(CityHouseholdTrace trace, int day)
    {
        if (day < 1 || day > trace.History.Length) throw new ArgumentOutOfRangeException(nameof(day));
        var entries = new List<CityReceipt>();
        foreach (var r in trace.Receipts.AsSpan((day - 1) * 100, 100))
            if (r.Aid > 0) entries.Add(r);
        return new(entries.ToArray());
    }
}
