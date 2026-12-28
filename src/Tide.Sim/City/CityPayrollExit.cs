namespace Tide.Sim;

public sealed record CityPayrollExitOption(int? ExitDay, int Sales, int Aid, int CashGaps, int SoldOut,
    int PlacedSales, int WaitingSales)
{
    public int OtherSales => Sales - PlacedSales - WaitingSales;
}

public sealed record CityPayrollExit(CityPayrollExitOption Scheduled, CityPayrollExitOption Posted);

public static partial class IndustrySocietyEngine
{
    /// <summary>Same delayed payroll and queue rules in both trials. One follows the
    /// original calendar, the other counts actual paydays. A catch-up is one posting.</summary>
    public static CityPayrollExit? ComparePayrollExits(CityPolicy plan, int delay)
    {
        if (!plan.PurchaseAid || TrialFirstPayment(plan, delay) is not { } delayed ||
            delayed.FirstWorkDay > delayed.Trace.History.Length) return null;

        var onTime = delay == 0 ? delayed.Trace : TraceCity(plan);
        var opening = new CityEmployment(onTime).At(delayed.FirstWorkDay);
        var placed = opening.Paid.Members.Select(r => r.Household).ToHashSet();
        var waiting = opening.Waiting.Members.Select(r => r.Household).ToHashSet();
        CityPayrollExitOption Simulate(CityHouseholdTrace clock)
        {
            var (dates, exit, _) = TwoWageExits(plan, clock, delayed.FirstWorkDay);
            CityReceipt[] receipts = new CityReceipt[delayed.Trace.Receipts.Length];
            var (summary, rows) = RunCity(plan, delayed.Payroll.Length, receipts, delayed.FirstWorkDay,
                AidScope.AfterTwoWages, dates, delayed.Payroll);
            int Sales(HashSet<int> group) => receipts.Count(r =>
                group.Contains(r.Household) && r.Outcome == PurchaseOutcome.Purchased);
            return new(exit, summary.Sold, rows.Sum(r => r.DayAid), summary.Gap, summary.Lack,
                Sales(placed), Sales(waiting));
        }
        var original = Simulate(onTime);
        return new(original, delay == 0 ? original : Simulate(delayed.Trace));
    }
}
