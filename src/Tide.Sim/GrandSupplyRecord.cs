namespace Tide.Sim;

/// <summary>The classic scoring counter starts at one if the first season ever
/// failed. That marker is not a measurement of how many days failed.</summary>
public sealed record GrandSupplyRecord(int? SeasonDays, int? ContinuationFuelDays)
{
    public int? Days => SeasonDays + ContinuationFuelDays;
    public string Count => Name(Days);
    public string Breakdown => $"首季基础供应缺口 {Name(SeasonDays)}，续局缺油 {Name(ContinuationFuelDays)}";
    public static string Name(int? days) => days is int n ? $"{n:N0} 日" : "记录不全";

    public static GrandSupplyRecord Read(Campaign world, GrandCampaignState state)
    {
        bool interrupted = world.FirstSupplyGap.HasValue;
        int? first = interrupted ? world.SupplyFailures?.Days : 0;
        int later = state.TotalShortageDays - (interrupted ? 1 : 0);
        return new(first, later >= 0 && later <= state.Day - world.Day ? later : null);
    }

    public static string SeasonSummary(Campaign w)
    {
        if (w.FirstSupplyGap is not int first)
            return $"首季已结算 {w.Day} 日，口粮、民电和基础交通均足额供应。";
        if (w.SupplyFailures is not { } f)
            return $"第 {first} 日首次出现基础供应缺口，旧档缺少完整天数。";
        return $"第 {first} 日首次短缺。首季共 {f.Days} 日供应不足，口粮 {f.GrainDays} 日、民电 {f.PowerDays} 日、基础交通 {f.FuelDays} 日，同日多项缺口只计一天。";
    }
}
