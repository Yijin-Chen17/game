namespace Tide.Sim;

/// <summary>R1 reprices only at opening on quote days. Today's realized volume
/// determines the reference-price difference, independent of who paid.</summary>
public sealed record CityPriceLedger(int QuoteDay, int? NextQuote, int QuotedStock, int Base, int Scarcity,
    int HouseholdPaid, int Aid, int Sales, int Revenue, int Difference)
{
    internal static bool Reprice(CityPolicy policy, int day) =>
        day == 1 || day >= policy.ShockDay && (day - policy.ShockDay) % 7 == 0;

    internal static (int Base, int Scarcity) Components(CityPolicy policy, int day, int available)
    {
        bool rail = policy.ElectricTransit && day >= policy.RailDay;
        return (day >= policy.ShockDay && !rail ? 12 : 10, (Math.Max(0, 100 - available) + 4) / 5);
    }

    public static CityPriceLedger Read(CityPolicy policy, CityHouseholdTrace trace, int day)
    {
        if (day < 1 || day > trace.History.Length) throw new ArgumentOutOfRangeException(nameof(day));
        var row = trace.History[day - 1];
        int quote = day;
        while (!Reprice(policy, quote)) quote--;
        int next = day + 1;
        while (next <= trace.History.Length && !Reprice(policy, next)) next++;
        int stock = trace.History[quote - 1].Available;
        var (cost, scarcity) = Components(policy, quote, stock);
        int paid = 0, aid = 0, sold = 0;
        foreach (var r in trace.Receipts.AsSpan((day - 1) * 100, 100))
        {
            paid += r.Paid;
            aid += r.Aid;
            if (r.Outcome == PurchaseOutcome.Purchased) sold++;
        }
        int revenue = paid + aid;
        int difference = row.ReferencePrice * sold - revenue;
        if (cost + scarcity != row.ReferencePrice || (policy.PriceCap ? Math.Min(10, row.ReferencePrice) : row.ReferencePrice) != row.AskPrice ||
            aid != row.DayAid || sold != row.Sold || revenue != row.AskPrice * sold || difference != row.Discount)
            throw new InvalidDataException($"第 {day} 日家庭、补差和门店收款未平。");
        return new(quote, next <= trace.History.Length ? next : null, stock, cost, scarcity, paid, aid, sold, revenue, difference);
    }
}
