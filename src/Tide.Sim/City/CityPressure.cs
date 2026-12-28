namespace Tide.Sim;

/// <summary>GDD 07 §9.3, R1 shop only. A missed bundle does not imply a national ration deficit.
/// Count households once per trailing week. A delivery needs one more successful visit to close.</summary>
public sealed record CityPressure(int StartDay, int Consecutive, int Recheck, int Cleared, CityReceipt? Priority)
{
    public int Longest => Priority is { Outcome: not PurchaseOutcome.Purchased } r ? r.PreviousMisses + 1 : 0;

    public static CityPressure Read(CityHouseholdTrace trace, int day)
    {
        if (day < 1 || day > trace.History.Length) throw new ArgumentOutOfRangeException(nameof(day));
        int start = Math.Max(1, day - 6);
        var successes = new int?[101];
        int active = 0, pending = 0, cleared = 0;
        CityReceipt? urgent = null, follow = null;
        foreach (var r in trace.Receipts.AsSpan((start - 1) * 100, (day - start + 1) * 100))
        {
            ref int? streak = ref successes[r.Household];
            bool bought = r.Outcome == PurchaseOutcome.Purchased;
            // PreviousMisses includes a run already in progress on the first day of the window.
            if (!bought && r.PreviousMisses > 0) streak = 0;
            else if (streak is < 2) streak = bought ? streak + 1 : 0;
            if (r.Day != day || streak is null) continue;
            if (streak >= 2) cleared++;
            else if (!bought && r.PreviousMisses > 0)
            {
                active++;
                if (urgent == null || r.PreviousMisses > urgent.Value.PreviousMisses) urgent = r;
            }
            else
            {
                pending++;
                if (follow == null || (!bought && follow.Value.Outcome == PurchaseOutcome.Purchased)) follow = r;
            }
        }
        return new(start, active, pending, cleared, urgent ?? follow);
    }
}
