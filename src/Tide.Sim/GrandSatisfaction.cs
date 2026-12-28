namespace Tide.Sim;

/// <summary>Measured hundredths. Intervening player choices can change the next opening
/// without rewriting the previous settlement. Thresholds come from the actual weekly tick.</summary>
public sealed record GrandScoreDay(int Day, int Opening, int AfterWorks, int Closing, int? Target,
    bool ShortFuel, bool EmptyControl);

public sealed record GrandSatisfaction(int StartDay, int Count, int Opening, int Construction,
    int Weekly, int BetweenDays, int LatestNet, GrandScoreDay? Review)
{
    public static GrandSatisfaction? Read(GrandCampaignState state)
    {
        if (state.RecentScores is not { Length: > 0 and <= 7 } days) return null;
        int projects = 0, weekly = 0, between = 0;
        GrandScoreDay? review = null;
        int previous = days[0]?.Opening ?? 0;
        for (int i = 0; i < days.Length; i++)
        {
            var d = days[i];
            if (d is null || d.Day != state.Day - days.Length + i + 1 ||
                d.Opening is < 0 or > 10000 || d.AfterWorks is < 0 or > 10000 || d.Closing is < 0 or > 10000 ||
                (d.Day % 7 == 0) != (d.ShortFuel || d.EmptyControl || d.Target != null) ||
                (d.Target != null && (d.ShortFuel || d.EmptyControl)) ||
                (d.Day % 7 != 0 && d.AfterWorks != d.Closing)) return null;
            between += d.Opening - previous;
            projects += d.AfterWorks - d.Opening;
            weekly += d.Closing - d.AfterWorks;
            previous = d.Closing;
            if (d.Day % 7 == 0) review = d;
        }
        between += state.SatisfactionPermille - previous;
        return new(days[0].Day, days.Length, days[0].Opening, projects, weekly, between,
            days[^1].Closing - days[^1].Opening, review);
    }
}
