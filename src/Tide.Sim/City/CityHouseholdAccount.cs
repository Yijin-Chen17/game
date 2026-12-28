namespace Tide.Sim;

/// <summary>One R1 household's actual cash through the selected close. Aid goes to the
/// retailer only on sale. Zero wage does not imply an unpaid employer liability.</summary>
public sealed record CityHouseholdAccount(int Opening, int Wages, int Transfers, int Paid, int Aid,
    int Closing, int Bought, int Blocked, int ShortOfCash, int SoldOut, int? LastWage, int? FirstUnpaid,
    int? FirstAid, int? FirstGap)
{
    public static CityHouseholdAccount Read(CityHouseholdTrace trace, int household, int through)
    {
        if (through < 1 || through > trace.History.Length) throw new ArgumentOutOfRangeException(nameof(through));
        var first = trace.For(1, household);
        int opening = first.AvailableFunds - first.Income, cash = opening;
        int wages = 0, transfers = 0, paid = 0, aid = 0, bought = 0, blocked = 0, gap = 0, empty = 0;
        int? lastWage = null, stop = null, firstAid = null, firstGap = null;
        for (int d = 1; d <= through; d++)
        {
            var r = trace.For(d, household);
            if (cash + r.Income != r.AvailableFunds) throw new InvalidOperationException("本户昨日余额与今晨到账未对平。");
            if (household > 80) transfers += r.Income;
            else if (r.Income > 0) { wages += r.Income; lastWage = d; }
            else stop ??= d;
            if (r.Aid > 0) firstAid ??= d;
            paid += r.Paid;
            aid += r.Aid;
            cash = r.Remaining;
            switch (r.Outcome)
            {
                case PurchaseOutcome.Purchased: bought++; break;
                case PurchaseOutcome.PaymentBlocked: blocked++; break;
                case PurchaseOutcome.Unaffordable: gap++; firstGap ??= d; break;
                case PurchaseOutcome.SoldOut: empty++; break;
            }
        }
        return new(opening, wages, transfers, paid, aid, cash, bought, blocked, gap, empty, lastWage, stop, firstAid, firstGap);
    }
}
