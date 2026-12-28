namespace Tide.Sim;

/// <summary>Current inventory can differ from the last close after immediate orders.
/// Never infer a daily movement from stale or absent records.</summary>
public sealed record GrandStockReading(string Resource, int Current, int Capacity, CivilLedgerLine? Settlement)
{
    public int? SinceClose => Current - Settlement?.Closing;

    public static GrandStockReading[] Read(GrandCampaignState g)
    {
        var point = g.RecentCivilLedger?.LastOrDefault(p => p.Day == g.Day && p.Date == g.Date);
        var lines = point == null ? null : GrandCivilDailyLedger.Inspect([point], g.Day, 1)[0].Lines;
        return [
            new("主粮", g.Grain, GrandStockLimits.Grain, lines?[2]),
            new("燃油", g.Fuel, GrandStockLimits.Fuel, lines?[0]),
            new("控制件", g.ControlUnits, GrandStockLimits.Control, lines?[3]),
            new("工业品", g.Goods, GrandStockLimits.Goods, lines?[1])
        ];
    }
}
