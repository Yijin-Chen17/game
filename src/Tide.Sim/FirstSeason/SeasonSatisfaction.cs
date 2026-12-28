namespace Tide.Sim;

/// <summary>Inputs actually settled on each evening, before clipping and rounding.
/// Persist at most seven days. Old snapshots begin a new, explicitly shorter series.</summary>
public sealed record SeasonSatisfaction(int Day, decimal Before, decimal After, decimal Supply, decimal Grain,
    decimal CivilPower, decimal Traffic, decimal Sowing, decimal Rescue, decimal Development, decimal Policy)
{
    internal decimal Raw => Supply + Grain + CivilPower + Traffic + Sowing + Rescue + Development + Policy;

    internal static decimal Close(decimal before, decimal raw) =>
        Math.Round(Math.Clamp(before + raw, 0m, 100m), 2, MidpointRounding.AwayFromZero);

    internal static void Validate(SeasonSatisfaction[] days, int endDay, decimal score)
    {
        if (days.Length is 0 or > 7 || days.Length > endDay)
            throw new InvalidDataException("最近民生记录的天数无效。");
        for (int i = days.Length - 1; i >= 0; i--)
        {
            var d = days[i];
            if (d == null || d.Day != endDay-- || d.After != score || d.Before is < 0 or > 100 ||
                Close(d.Before, d.Raw) != d.After) throw new InvalidDataException("民生记录与实际日结不符。");
            score = d.Before;
        }
    }
}
