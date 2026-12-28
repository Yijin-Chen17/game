namespace Tide.Sim;

public enum PurchaseOutcome { Purchased, PaymentBlocked, Unaffordable, SoldOut }

/// <summary>One attempt in queue order, balances immediately before settlement.
/// Each household attempts once each day. No aid, debit or delivery on failure.</summary>
public readonly record struct CityReceipt(int Day, int Household, int QueuePosition, int Income,
    int AvailableFunds, int Price, int AvailableGoods, int BudgetBefore, int PreviousMisses,
    PurchaseOutcome Outcome, bool InTraining)
{
    public int Need => Math.Max(0, Price - AvailableFunds);
    public int Aid => Outcome == PurchaseOutcome.Purchased ? Need : 0;
    public int Paid => Outcome == PurchaseOutcome.Purchased ? Price - Aid : 0;
    public int Remaining => AvailableFunds - Paid;
    public string Group => Household <= 30 ? "外贸" : Household <= 80 ? "在岗" : "固定给付";
}

public sealed record CityMissRun(CityReceipt First, CityReceipt Last)
{
    public int Days => Last.Day - First.Day + 1;
}

public sealed record CityHouseholdTrace(CitySummary Summary, CityDayRow[] History, CityReceipt[] Receipts)
{
    public CityReceipt For(int day, int household)
    {
        if (day < 1 || day > History.Length) throw new ArgumentOutOfRangeException(nameof(day));
        if (household is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(household));
        foreach (var receipt in Receipts.AsSpan((day - 1) * 100, 100))
            if (receipt.Household == household) return receipt;
        throw new InvalidOperationException("缺少本户当日采购记录。");
    }

    // Whole-trial comparison only. The daily pressure indicator must not see later receipts.
    public CityMissRun? LongestRun()
    {
        int length = Summary.LongestUnserved;
        if (length == 0) return null;
        foreach (var r in Receipts)
            if (r.Outcome != PurchaseOutcome.Purchased && r.PreviousMisses + 1 == length)
                return new(For(r.Day - length + 1, r.Household), r);
        throw new InvalidOperationException("最长未购日数与小票不符。");
    }

    public CityReceipt? First(PurchaseOutcome outcome)
    {
        foreach (var receipt in Receipts)
            if (receipt.Outcome == outcome) return receipt;
        return null;
    }

    public CityReceipt? NextMiss(CityReceipt from)
    {
        int start = (from.Day - 1) * 100 + from.QueuePosition;
        for (int offset = 0; offset < Receipts.Length - 1; offset++)
        {
            var r = Receipts[(start + offset) % Receipts.Length];
            if (r.Outcome != PurchaseOutcome.Purchased) return r;
        }
        return null;
    }
}
