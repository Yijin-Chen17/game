namespace Tide.Sim;

/// <summary>GDD 07 §9.3. Only a real daily close below 60 opens a meeting.
/// The same low period cannot open another one until an actual close reaches 65.</summary>
public sealed record SupplyCouncil(int Day, decimal Before, decimal Score, int GrainGap,
    int CivilGap, int FuelGap, int SowingGap, int? RecoveredDay = null)
{
    public const string Prefix = "evt_supply_council_";
    public string Id() => Prefix + Day;

    public static SupplyCouncil? Observe(SupplyCouncil? prior, SeasonSatisfaction close,
        int grain, int power, int fuel, int sowing)
    {
        if (prior is { RecoveredDay: null })
            return close.After >= 65m ? prior with { RecoveredDay = close.Day } : prior;
        return close.Before >= 60m && close.After < 60m
            ? new(close.Day, close.Before, close.After, grain, power, fuel, sowing) : prior;
    }

    public string Evidence()
    {
        List<string> facts = [];
        if (GrainGap > 0) facts.Add($"口粮缺 {GrainGap:N0} 份");
        if (CivilGap > 0) facts.Add($"民用缺 {CivilGap:N0} 电");
        if (FuelGap > 0) facts.Add($"交通缺油 {FuelGap:N0} 份");
        if (SowingGap > 0) facts.Add($"春播少用油 {SowingGap:N0} 份");
        return facts.Count == 0 ? "请核对政策和其他评分来源" : string.Join("、", facts);
    }

    internal bool Valid(int day) => Day > 0 && Day <= day && Before is >= 60 and <= 100 &&
        Score is >= 0 and < 60 && GrainGap >= 0 && CivilGap >= 0 && FuelGap >= 0 && SowingGap >= 0 &&
        (RecoveredDay == null || RecoveredDay > Day && RecoveredDay <= day);
}
