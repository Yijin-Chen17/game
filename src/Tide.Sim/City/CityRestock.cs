namespace Tide.Sim;

/// <summary>GDD 09 U15. Compare full histories because aid changes prior purchases and
/// carry-over. Shipment, on-shelf supply and completed sales need not recover together.</summary>
public sealed record CityRestockDay(CityDayRow WithoutAid, CityDayRow WithAid, CityDayRow? NextShipment,
    int? FullShipmentDay, int? FullShelfDay, int? FullSalesDay);

/// <summary>R1 records the previous night's delivery against the opening day.
/// Distinguish unused route capacity from a full store and a constrained route.</summary>
public readonly record struct CityDelivery(int Origin, int RouteLimit, int ShelfRoom)
{
    public int Delivered => Math.Min(Origin, Math.Min(RouteLimit, ShelfRoom));
    public static CityDelivery Plan(CityPolicy policy, int day, int supply, int carry) =>
        new(supply, day < policy.ShockDay || (policy.ElectricTransit && day >= policy.RailDay)
            ? 100 : policy.Capacity, 300 - carry);
}

public sealed class CityRestock
{
    public CityHouseholdTrace Trace { get; }
    public int? FirstShortDelivery { get; }
    public int? FirstEmptyClose { get; }
    public int? FirstTurnedAway { get; }
    private readonly CityPolicy policy;

    public CityDelivery Delivery(int day)
    {
        if (day < 1 || day > Trace.History.Length) throw new ArgumentOutOfRangeException(nameof(day));
        var row = Trace.History[day - 1];
        int origin = (day == 1 ? 0 : Trace.History[day - 2].FarmStock) + 100;
        int carry = day == 1 ? 28 : Trace.History[day - 2].StoreStock;
        var result = CityDelivery.Plan(policy, day, origin, carry);
        if (result.Delivered != row.Received || origin - row.Received != row.FarmStock ||
            carry + row.Received != row.Available || row.Available - row.Sold != row.StoreStock)
            throw new InvalidOperationException("江海市到货和门店库存无法对平。");
        return result;
    }
    private readonly CityDayRow[] withoutAid;
    private readonly CityDayRow[] withAid;

    public CityRestock(CityPolicy policy, int days = 90)
    {
        this.policy = policy;
        Trace = IndustrySocietyEngine.TraceCity(policy, days);
        FirstShortDelivery = Trace.History.FirstOrDefault(r => r.Received < 100)?.Day;
        FirstEmptyClose = Trace.History.FirstOrDefault(r => r.StoreStock == 0)?.Day;
        FirstTurnedAway = Trace.History.FirstOrDefault(r => r.Lack > 0)?.Day;
        var alternative = IndustrySocietyEngine.SimulateCityLivelihood(
            policy with { PurchaseAid = !policy.PurchaseAid }, days).History;
        withoutAid = policy.PurchaseAid ? alternative : Trace.History;
        withAid = policy.PurchaseAid ? Trace.History : alternative;
    }

    public CityRestockDay After(int day)
    {
        if (day < 1 || day > Trace.History.Length) throw new ArgumentOutOfRangeException(nameof(day));
        var future = Trace.History.Skip(day);
        return new(withoutAid[day - 1], withAid[day - 1],
            future.FirstOrDefault(d => d.Received > 0),
            future.FirstOrDefault(d => d.Received >= 100)?.Day,
            future.FirstOrDefault(d => d.Available >= 100)?.Day,
            future.FirstOrDefault(d => d.Sold == 100)?.Day);
    }
}
