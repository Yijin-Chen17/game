namespace Tide.Sim;

/// <summary>External-trade households only. Include unsuccessful shoppers:
/// wages are credited before the shop queue, aid only after an actual sale.</summary>
public sealed record CityWorkGroup(CityReceipt[] Members)
{
    public int Wages => Members.Sum(x => x.Income);
    public int Aid => Members.Sum(x => x.Aid);
    public int Missed => Members.Count(x => x.Outcome != PurchaseOutcome.Purchased);
    public CityReceipt? Next(int household) => Members.Length == 0 ? null :
        Members.FirstOrDefault(x => x.Household > household, Members[0]);
}

public sealed record CityWorkDay(CityWorkGroup Paid, CityWorkGroup Training, CityWorkGroup Waiting, int OtherAid);

/// <summary>R1 has one training class. Follow its actual members after their last training
/// day, independently of when (or whether) they receive a first wage.</summary>
public sealed record CityWorkFollowUp(int Day, int Graduates, int PaidToday, int PaidThroughout,
    int Wages, int Aid, int Missed)
{
    public const int Window = 30;

    public static CityWorkFollowUp? Read(CityHouseholdTrace trace)
    {
        var last = trace.Receipts.LastOrDefault(r => r.InTraining && r.Household <= 30);
        int end = last.Day + Window;
        if (last.Day == 0 || end > trace.History.Length) return null;
        var cohort = trace.Receipts.Where(r => r.Day == last.Day && r.InTraining && r.Household <= 30)
            .Select(r => r.Household).ToHashSet();
        var rows = trace.Receipts.Where(r => r.Day > last.Day && r.Day <= end && cohort.Contains(r.Household)).ToArray();
        if (rows.Length != cohort.Count * Window) throw new InvalidOperationException("培训回访缺少逐户日账。");
        return new(end, cohort.Count, rows.Count(r => r.Day == end && r.Income > 0),
            rows.GroupBy(r => r.Household).Count(g => g.All(r => r.Income > 0)),
            rows.Sum(r => r.Income), rows.Sum(r => r.Aid), rows.Count(r => r.Outcome != PurchaseOutcome.Purchased));
    }
}

public sealed class CityEmployment
{
    private readonly CityHouseholdTrace trace;
    public CityWorkFollowUp? FollowUp { get; }
    public int? FirstUnpaid { get; }
    public int? FirstNewWage { get; }

    public CityEmployment(CityHouseholdTrace trace)
    {
        this.trace = trace;
        FollowUp = CityWorkFollowUp.Read(trace);
        var previouslyTraining = new HashSet<int>();
        foreach (var r in trace.Receipts)
        {
            if (r.Household > 30) continue;
            if (r.Income == 0) FirstUnpaid ??= r.Day;
            if (r.InTraining) previouslyTraining.Add(r.Household);
            else if (r.Income > 0 && previouslyTraining.Contains(r.Household)) FirstNewWage ??= r.Day;
        }
    }

    public CityWorkDay At(int day)
    {
        if (day < 1 || day > trace.History.Length) throw new ArgumentOutOfRangeException(nameof(day));
        var all = trace.Receipts.AsSpan((day - 1) * 100, 100).ToArray();
        var trade = all.Where(r => r.Household <= 30).OrderBy(r => r.Household).ToArray();
        return new(
            new(trade.Where(r => r.Income > 0).ToArray()),
            new(trade.Where(r => r.InTraining).ToArray()),
            new(trade.Where(r => !r.InTraining && r.Income == 0).ToArray()),
            all.Where(r => r.Household > 30).Sum(r => r.Aid));
    }
}
