namespace Tide.Sim;

public readonly record struct CityPurchaseChange(CityReceipt Without, CityReceipt With);

/// <summary>Join receipts by household-day even when the queue changes order.</summary>
public sealed record CityPurchaseChanges(CityPurchaseChange[] Gained, CityPurchaseChange[] Lost, CityAidMovement Movement)
{
    public static CityPurchaseChanges Match(CityHouseholdTrace a, CityHouseholdTrace b)
    {
        if (a.History.Length != b.History.Length) throw new ArgumentException("两案需要相同的试算期。");
        int removed = 0, added = 0, continuing = 0;
        var gained = new List<CityPurchaseChange>();
        var lost = new List<CityPurchaseChange>();
        var ordered = new CityReceipt[100];
        foreach (var day in a.History)
        {
            var offset = (day.Day - 1) * 100;
            foreach (var r in a.Receipts.AsSpan(offset, 100)) ordered[r.Household - 1] = r;
            foreach (var r in b.Receipts.AsSpan(offset, 100))
            {
                var before = ordered[r.Household - 1];
                bool sold = r.Outcome == PurchaseOutcome.Purchased;
                if (sold == (before.Outcome == PurchaseOutcome.Purchased))
                {
                    continuing += r.Aid - before.Aid;
                    continue;
                }
                if (sold) { gained.Add(new(before, r)); added += r.Aid; }
                else { lost.Add(new(before, r)); removed -= before.Aid; }
            }
        }
        var movement = new CityAidMovement(removed, added, continuing);
        if (gained.Count - lost.Count != b.Summary.Sold - a.Summary.Sold ||
            movement.Net != b.History.Sum(d => d.DayAid) - a.History.Sum(d => d.DayAid))
            throw new InvalidOperationException("两案逐户成交或实付补差差异未对平。");
        static CityPurchaseChange[] Sort(List<CityPurchaseChange> values) =>
            values.OrderBy(x => x.With.Day).ThenBy(x => x.With.Household).ToArray();
        return new(Sort(gained), Sort(lost), movement);
    }
}
