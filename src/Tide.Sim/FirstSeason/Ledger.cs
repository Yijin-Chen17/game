namespace Tide.Sim;

public enum Cargo { Grain, Fuel, Goods }
public enum Phase { Morning, Orders, Production, Consumption, Dispatch, Arrival, Summary }
public sealed record Entry(Phase Phase, string Site, string Reason, Cargo? Item = null, int Change = 0, string? Ref = null);
public sealed record Shipment(int Id, string Order, Cargo Cargo, int Amount, string From, string To,
    string Destination, int Departed, int Due, bool Imported = false, string? RouteId = null);
public sealed record Stock(string Id, int Grain, int Fuel, int Goods, int Held);
public sealed record FreightSnapshot(int Id, string Order, string Origin, string Target, Cargo Item,
    int Priority, bool Locked, int Created, int Left);
public sealed record DayPolicy(int? Power = null, bool FactoryFirst = false, string[]? Closed = null);
public sealed record DayReport(int Day, DateOnly Date, Stock[] Stocks, Shipment[] Transit, Entry[] Entries,
    int CivilGap, int GrainGap, int FuelGap, int TotalFuelGap, int? FirstFuelGap, int? FirstSupplyGap,
    int FuelDemand, int FuelOutput, int GoodsOutput, int PowerMargin, bool Electric, int Planted,
    int Trust, int Crisis, decimal Satisfaction, int Waiting)
{
    public int NetChange(Cargo item, string? site = null, string? reference = null) =>
        Entries.Where(e => e.Item == item && (site == null || e.Site == site) &&
            (reference == null || e.Ref == reference)).Sum(e => e.Change);

    public Stock At(string id) => Stocks.Single(n => n.Id == id);
    public int StoredGrain => Stocks.Sum(n => n.Grain);
    public int DomesticTransit(Cargo cargo) => Transit.Where(b => !b.Imported && b.Cargo==cargo).Sum(b=>b.Amount);
}

internal sealed class Warehouse(Site site, int capacity)
{
    private readonly int[] items = [site.Grain,site.Fuel,site.Goods];
    public int Held { get; private set; }
    public string Id => site.Id;
    public int Total(Cargo item) => items[(int)item];
    public int Available(Cargo item) => Total(item) - (item == Cargo.Fuel ? Held : 0);
    public int Space(Cargo item) => capacity - Total(item);
    public Stock Read() => new(Id,Total(Cargo.Grain),Total(Cargo.Fuel),Total(Cargo.Goods),Held);
    public void Move(Cargo item,int change)
    {
        if(change > Space(item) || -change > Available(item))
            throw new InvalidOperationException($"仓储越界 {Id} {item} {change}");
        items[(int)item] += change;
    }
    public void Hold(int amount)
    {
        if(amount < 0 || amount > Available(Cargo.Fuel)) throw new InvalidOperationException("可预留库存不足");
        Held += amount;
    }
    public void Release(int amount)
    {
        if(amount < 0 || amount > Held) throw new InvalidOperationException("释放量超过预留");
        Held -= amount;
    }
    internal void Restore(Stock stock)
    {
        if (stock.Id != Id) throw new InvalidDataException($"仓库编号不匹配 {stock.Id} != {Id}");
        if (stock.Grain < 0 || stock.Grain > capacity || stock.Fuel < 0 || stock.Fuel > capacity
            || stock.Goods < 0 || stock.Goods > capacity || stock.Held < 0 || stock.Held > stock.Fuel)
            throw new InvalidDataException($"仓库快照越界 {Id}");
        items[(int)Cargo.Grain] = stock.Grain;
        items[(int)Cargo.Fuel] = stock.Fuel;
        items[(int)Cargo.Goods] = stock.Goods;
        Held = stock.Held;
    }
}
