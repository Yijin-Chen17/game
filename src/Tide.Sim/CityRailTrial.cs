namespace Tide.Sim;

/// <summary>GDD 07 §11.2 S05. Opening dates are sensitivity assumptions in the
/// independent city trial. They are not a free acceleration of a campaign project.</summary>
public sealed record CityRailTrial(int Opening, CitySummary Summary, CityDayRow[] Days, int Aid, int? FirstGap)
{
    public static CityRailTrial[] Compare(CityPolicy policy)
    {
        if (!policy.ElectricTransit) return [];
        return new[] { 15, 22, 29 }.Select(day =>
        {
            var (summary, history) = IndustrySocietyEngine.SimulateCityLivelihood(policy with { RailDay = day });
            return new CityRailTrial(day, summary, history, history.Sum(r => r.DayAid),
                history.FirstOrDefault(r => r.Gap > 0)?.Day);
        }).ToArray();
    }
}
