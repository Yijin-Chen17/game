namespace Tide.Sim;

/// <summary>One opening only. Keep today's queue, stock, quote and payment access.
/// Cover every affordable-to-serve shortfall up to the last physical unit. Compare
/// actual buyers by identity, including anyone displaced later in the line.</summary>
public sealed record CityAidCoverage(int Sales, int Aid, int ExtraBudget, CityReceipt[] Gained, CityReceipt[] Displaced)
{
    public static CityAidCoverage Read(CityHouseholdTrace trace, int day)
    {
        if (day < 1 || day > trace.History.Length) throw new ArgumentOutOfRangeException(nameof(day));
        var row = trace.History[day - 1];
        var gained = new List<CityReceipt>();
        var displaced = new List<CityReceipt>();
        int sold = 0, aid = 0;
        foreach (var r in trace.Receipts.AsSpan((day - 1) * 100, 100))
        {
            if (r.Outcome == PurchaseOutcome.PaymentBlocked) continue;
            if (sold < row.Available)
            {
                sold++;
                aid += r.Need;
                if (r.Outcome != PurchaseOutcome.Purchased) gained.Add(r);
            }
            else if (r.Outcome == PurchaseOutcome.Purchased) displaced.Add(r);
        }
        if (sold != row.Sold + gained.Count - displaced.Count || sold != Math.Min(row.Available, 100 - row.Blocked))
            throw new InvalidDataException("补差试算与当日队列或库存不符。");
        return new(sold, aid, Math.Max(0, aid - row.Cash - row.DayAid), gained.ToArray(), displaced.ToArray());
    }
}
