namespace Tide.Sim;

public enum AidScope { Retain, Unpaid, End, AfterTwoWages }

public readonly record struct CityAidMovement(int Lost, int Gained, int Continuing)
{
    public int Net => Lost + Gained + Continuing;
}

public sealed record CityAidReview(AidScope Scope, int FromDay, int Today, int Sold, int Aid,
    int Gap, int Lack, int Remaining, int Lost, int Gained, CityReceipt? FirstLost, int? FirstExitDay = null, int ExitingHouseholds = 0,
    CityReceipt? FirstGained = null, CityAidMovement Movement = default, int Households = 100);

public static partial class IndustrySocietyEngine
{
    private static (bool[] Dates, int? First, int Count) TwoWageExits(
        CityPolicy plan, CityHouseholdTrace original, int fromDay)
    {
        // GDD 07 §5: R1 pays daily. Income is settled before checkout and independent
        // of purchases. Only former trainees with two completed, consecutive new payrolls
        // leave aid on their next paid day. An income interruption reopens eligibility.
        var trained = new bool[100];
        var paid = new int[100];
        var graduated = new bool[9000];
        var exited = new HashSet<int>();
        int? firstExit = null;
        foreach (var r in original.Receipts)
        {
            int id = r.Household - 1;
            if (r.InTraining) trained[id] = true;
            if (!trained[id] || r.Income == 0 || r.InTraining) { paid[id] = 0; continue; }
            if (paid[id] >= 2 && r.Day >= fromDay && plan.PurchaseAid)
            {
                graduated[(r.Day - 1) * 100 + id] = true;
                firstExit ??= r.Day;
                exited.Add(id);
            }
            paid[id]++;
        }
        return (graduated, firstExit, exited.Count);
    }

    // The alternative begins before checkout on the selected day. Wages, queue,
    // weekly repricing and inventory continue from the identical preceding days.
    public static CityAidReview[] ReviewCityAid(CityPolicy plan, int fromDay, bool waitingOnly = false)
    {
        if (fromDay is < 1 or > 90) throw new ArgumentOutOfRangeException(nameof(fromDay));
        var original = TraceCity(plan);
        int first = (fromDay - 1) * 100;
        // §10.3 tracks the original waiting list. All 100 households still compete
        // for goods and budget. Filtering only changes the reported receipts.
        var waiting = waitingOnly ? new CityEmployment(original).At(fromDay).Waiting.Members
            .Select(r => r.Household).ToHashSet() : null;
        bool Included(CityReceipt r) => waiting == null || waiting.Contains(r.Household);
        // A sale with zero aid differs from a failed attempt. Match by household and
        // day rather than queue position, which can change under a different policy.
        var priorAid = new int?[9000];
        foreach (var r in original.Receipts)
            if (r.Outcome == PurchaseOutcome.Purchased) priorAid[(r.Day - 1) * 100 + r.Household - 1] = r.Aid;
        int retained = original.Receipts.Where(r => r.Day >= fromDay && Included(r)).Sum(r => r.Aid);

        var (graduated, firstExit, exited) = TwoWageExits(plan, original, fromDay);

        CityAidReview Review(AidScope scope)
        {
            var receipts = scope == AidScope.Retain ? original.Receipts : new CityReceipt[9000];
            var history = scope == AidScope.Retain ? original.History : RunCity(plan, 90, receipts, fromDay, scope, graduated).History;
            CityReceipt? firstLost = null, firstGained = null;
            int lost = 0, gained = 0, removed = 0, added = 0, continuing = 0;
            int today = 0, sold = 0, aid = 0, gap = 0, lack = 0;
            foreach (var r in receipts.AsSpan(first))
            {
                if (!Included(r)) continue;
                switch (r.Outcome)
                {
                    case PurchaseOutcome.Purchased:
                        if (r.Day == fromDay) today++;
                        sold++;
                        aid += r.Aid;
                        break;
                    case PurchaseOutcome.Unaffordable: gap++; break;
                    case PurchaseOutcome.SoldOut: lack++; break;
                }
                int? prior = priorAid[(r.Day - 1) * 100 + r.Household - 1];
                bool now = r.Outcome == PurchaseOutcome.Purchased;
                if (prior is int paid)
                {
                    if (now) continuing += r.Aid - paid;
                    else { firstLost ??= r; lost++; removed -= paid; }
                }
                else if (now) { firstGained ??= r; gained++; added += r.Aid; }
            }
            var movement = new CityAidMovement(removed, added, continuing);
            if (retained + movement.Net != aid) throw new InvalidOperationException("复审补差与小票不符。");
            return new(scope, fromDay, today, sold, aid, gap, lack, history[^1].Cash, lost, gained, firstLost,
                scope == AidScope.AfterTwoWages ? firstExit : null, scope == AidScope.AfterTwoWages ? exited : 0,
                firstGained, movement, waiting?.Count ?? 100);
        }

        return [Review(AidScope.Retain), Review(AidScope.Unpaid), Review(AidScope.End), Review(AidScope.AfterTwoWages)];
    }
}
