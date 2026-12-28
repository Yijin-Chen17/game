namespace Tide.Sim;

/// <summary>R1 posted-price ceiling minus uncapped. A reference discount is not a subsidy.
/// Re-run both queues from day one because prices change balances and future priority.</summary>
public readonly record struct CityPriceEffect(int Sales, int Household, int Aid, int Revenue,
    int ReferenceDiscount, int Unaffordable, int SoldOut)
{
    public static CityPriceEffect Between(CityDayRow free, CityDayRow capped)
    {
        int receipts = capped.Sold * capped.AskPrice - free.Sold * free.AskPrice;
        int aid = capped.DayAid - free.DayAid;
        return new(capped.Sold - free.Sold, receipts - aid, aid, receipts, capped.Discount - free.Discount,
            capped.Gap - free.Gap, capped.Lack - free.Lack);
    }
}

public sealed record CityPriceContrast(CityPriceEffect[] Days, CityPriceEffect Total)
{
    public int? FirstSales => First(d => d.Sales != 0);
    public int? FirstAid => First(d => d.Aid != 0);
    private int? First(Predicate<CityPriceEffect> changed)
    {
        int index = Array.FindIndex(Days, changed);
        return index >= 0 ? index + 1 : null;
    }

    public static CityPriceContrast Compare(CityPolicy policy)
    {
        CityDayRow[] Run(bool capped) =>
            IndustrySocietyEngine.SimulateCityLivelihood(policy with { PriceCap = capped }).History;
        var days = Run(false).Zip(Run(true), CityPriceEffect.Between).ToArray();
        return new(days, new(days.Sum(d => d.Sales), days.Sum(d => d.Household), days.Sum(d => d.Aid),
            days.Sum(d => d.Revenue), days.Sum(d => d.ReferenceDiscount),
            days.Sum(d => d.Unaffordable), days.Sum(d => d.SoldOut)));
    }
}
