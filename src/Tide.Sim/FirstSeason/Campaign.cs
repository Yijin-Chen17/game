namespace Tide.Sim;

/// <summary>One owner advances whole days. UI and console consume detached reports.</summary>
public sealed partial class Campaign
{
    public Scenario Scenario { get; }
    public Plan Plan { get; private set; }
    public int Day { get; private set; }
    public bool Complete => Day == Scenario.Duration;
    public bool Won => Complete && firstSupplyGap == null && planted == R.FarmDemand;
    public DayReport? Latest { get; private set; }
    public Stock[] Stocks => warehouses.Values.Select(w=>w.Read()).ToArray();
    public Shipment[] InTransit => transit.ToArray();
    public string? ActiveContract => signed?.Id;
    public TradeDelivery[] LastTradeDeliveries { get; private set; } = [];
    public int FleetBusyThrough { get; private set; }
    public FleetDuty? FleetAt(int day) => day > 0 && day <= FleetBusyThrough
        ? new FleetDuty(rescue ? "S2" : "S1", FleetBusyThrough) : null;
    public DateOnly? ExpectedArrival => signed?.Arrival;
    public int Trust => trust;
    public int Crisis => crisis;
    public int Planted => planted;
    public int TotalFuelGap => totalFuelGap;
    public int? FirstFuelGap => firstFuelGap;
    public int? FirstSupplyGap => firstSupplyGap;
    private bool legacyLowPeriod;
    public SupplyCouncil? Council { get; private set; }
    public SowingTrace? Sowing { get; private set; }
    public SeasonSupplyFailures? SupplyFailures { get; private set; }
    public decimal Satisfaction => satisfaction;
    private readonly Queue<SeasonSatisfaction> recentSatisfaction = new(7);
    public SeasonSatisfaction[] RecentSatisfaction() => recentSatisfaction.ToArray();
    public decimal? LastSatisfactionChange { get; private set; }
    // Read by the forecast branch immediately after Step. Not persisted or replayed.
    internal int LastPowerSupply { get; private set; }
    internal TrafficFuelCheck LastTrafficCheck { get; private set; }
    public bool Rescued => rescue;
    public DateOnly CurrentDate => Day == 0 ? Scenario.Start : Date;
    private Rules R => Scenario.Rules;
    private readonly Dictionary<string, Warehouse> warehouses;
    private readonly List<Entry> entries = [];
    private readonly List<Shipment> transit = [];
    private readonly int[] changes = new int[3];
    private Warehouse Port => warehouses["S"];
    private Warehouse Farm => warehouses["A"];
    private Warehouse Factory => warehouses["F"];
    private Contract? signed;
    private int trust = 50, crisis = 30, planted, totalFuelGap, nextBatch, nextOrder;
    private int? firstFuelGap, firstSupplyGap;
    private decimal satisfaction = 75m;
    private bool rescue;
    private DateOnly Date => Scenario.Start.AddDays(Day-1);

    public Campaign(Scenario scenario, Plan plan)
    {
        scenario.Validate();
        scenario.ValidatePlan(plan);
        Scenario = scenario;
        Plan = plan;
        warehouses = scenario.Nodes.Where(n => n.Id != "O")
            .ToDictionary(n=>n.Id, n=>new Warehouse(n,scenario.Capacity));
    }

    public WorldSupplyCost AvailableWorldSupply => new(Port.Available(Cargo.Fuel), Factory.Available(Cargo.Goods));

    internal bool SupplyOperation(ActiveWorldOperation operation, WorldSupplyCost cost)
    {
        var available = AvailableWorldSupply;
        if (available.Fuel < cost.Fuel || available.Goods < cost.Goods) return false;
        Move(Phase.Consumption, Port, Cargo.Fuel, -cost.Fuel, "战役补给", operation.Id);
        Move(Phase.Consumption, Factory, Cargo.Goods, -cost.Goods, "战役补给", operation.Id);
        return true;
    }

    internal bool SpendDevelopmentResources(int goods, int fuel)
    {
        if (goods < 0 || fuel < 0) return false;
        if (Factory.Available(Cargo.Goods) < goods || Port.Available(Cargo.Fuel) < fuel) return false;
        if (goods > 0) Factory.Move(Cargo.Goods, -goods);
        if (fuel > 0) Port.Move(Cargo.Fuel, -fuel);
        return true;
    }

    internal int RefundDevelopmentGoods(int goods)
    {
        if (goods <= 0) return 0;
        int actual = Math.Min(goods, Factory.Space(Cargo.Goods));
        if (actual > 0) Factory.Move(Cargo.Goods, actual);
        return actual;
    }

    public DayReport Step(DayPolicy? policy = null) => Step(policy, null);

    internal DayReport Step(DayPolicy? policy, Action? settleOperations, WorldMapState? map = null,
        WorldAtlas? atlas = null, bool seaBlockaded = false)
    {
        if (Complete) throw new InvalidOperationException("本期已封账");
        policy ??= new();
        if (policy.Power is <0 or >1000000 || policy.Closed?.Any(id=>!Scenario.Routes.Any(e=>e.Id==id))==true)
            throw new ArgumentException("供电量或封闭线路无效");
        var before = Totals();
        Array.Clear(changes);
        entries.Clear();
        Day++;
        entries.Add(new(Phase.Morning,"CN",$"第 {Day} 日"));
        Orders(map);
        var devBonus = map != null ? RegionDevelopmentEngine.EvaluateNationalBonus(atlas ?? WorldAtlas.Default, map) : default;
        var polMods = map != null ? NationalPolicyEngine.EvaluateModifiers(map) : default;
        var supply = Produce(policy, devBonus.PowerMwBonus + polMods.PowerMwBonus);
        if (devBonus.HasAny)
        {
            if (devBonus.DailyFuel > 0)
            {
                int addF = Math.Min(devBonus.DailyFuel, Port.Space(Cargo.Fuel));
                if (addF > 0) Move(Phase.Production, Port, Cargo.Fuel, addF, "本土能源开发", "DEV");
            }
            if (devBonus.DailyGoods > 0)
            {
                int addG = Math.Min(devBonus.DailyGoods, Factory.Space(Cargo.Goods));
                if (addG > 0) Move(Phase.Production, Factory, Cargo.Goods, addG, "本土工业园区", "DEV");
            }
            if (devBonus.DailyGrain > 0)
            {
                int addGr = Math.Min(devBonus.DailyGrain, Farm.Space(Cargo.Grain));
                if (addGr > 0) Move(Phase.Production, Farm, Cargo.Grain, addGr, "现代农垦增产", "DEV");
            }
        }
        if (polMods.HasAnyEffect)
        {
            if (polMods.DailyFuelBonus > 0)
            {
                int addF = Math.Min(polMods.DailyFuelBonus, Port.Space(Cargo.Fuel));
                if (addF > 0) Move(Phase.Production, Port, Cargo.Fuel, addF, "国策能源增益", "POL");
            }
            else if (polMods.DailyFuelBonus < 0)
            {
                Consume(Port, Cargo.Fuel, -polMods.DailyFuelBonus, "战备动员用油");
            }
            if (polMods.DailyGoodsDelta > 0)
            {
                int addG = Math.Min(polMods.DailyGoodsDelta, Factory.Space(Cargo.Goods));
                if (addG > 0) Move(Phase.Production, Factory, Cargo.Goods, addG, "国家法案增产", "POL");
            }
            else if (polMods.DailyGoodsDelta < 0)
            {
                Consume(Factory, Cargo.Goods, -polMods.DailyGoodsDelta, "动员军需留存");
            }
            if (polMods.DailyGrainBonus > 0)
            {
                int addGr = Math.Min(polMods.DailyGrainBonus, Farm.Space(Cargo.Grain));
                if (addGr > 0) Move(Phase.Production, Farm, Cargo.Grain, addGr, "保供政策增粮", "POL");
            }
        }
        LastTradeDeliveries = [];
        if (map?.ActiveTradeDeals is { Length: > 0 })
        {
            var deliveries = new List<TradeDelivery>();
            var tradeFlow = WorldMapEngine.EvaluateDailyTradeFlow(atlas ?? WorldAtlas.Default, map,
                seaBlockaded, Factory.Available(Cargo.Goods), Port.Space(Cargo.Fuel), Farm.Space(Cargo.Grain), deliveries);
            LastTradeDeliveries = deliveries.ToArray();
            if (tradeFlow.GoodsOut > 0)
                Move(Phase.Consumption, Factory, Cargo.Goods, -tradeFlow.GoodsOut, "对外易货出口", "TRD");
            if (tradeFlow.FuelIn > 0)
                Move(Phase.Arrival, Port, Cargo.Fuel, tradeFlow.FuelIn, "双边石油商路", "TRD");
            if (tradeFlow.GrainIn > 0)
                Move(Phase.Arrival, Farm, Cargo.Grain, tradeFlow.GrainIn, "双边粮贸进口", "TRD");
            if (tradeFlow.PausedCount > 0)
                entries.Add(new(Phase.Arrival, "CN", $"{tradeFlow.PausedCount} 条商路因库存或运力暂停，未扣工业品", Ref: "TRD"));
        }
        var demand = Math.Max(10, R.Refining + Scenario.NetBudget(Day,supply.Electric) - polMods.DailyFuelSaving);
        var grainGap = 0;
        foreach(var site in Scenario.Nodes.Where(n=>n.Ration>0))
            grainGap += Consume(warehouses[site.Id],Cargo.Grain,site.Ration,"居民口粮");
        LastTrafficCheck = new(Day, Port.Held, Port.Available(Cargo.Fuel), demand);
        var fuelGap = Consume(Port,Cargo.Fuel,demand,"基础交通");
        if (Day==R.SowDay)
        {
            // GDD 01 §5.5 expires reservations after morning consumption, never before it.
            if (Sowing is { } trace && Farm.Held > 0) Sowing = trace with { FarmHeldAtSowing = Farm.Held };
            planted = Math.Min(R.FarmDemand,Farm.Available(Cargo.Fuel));
            Move(Phase.Consumption,Farm,Cargo.Fuel,-planted,"春耕播种","AG-01");
            foreach(var warehouse in warehouses.Values) warehouse.Release(warehouse.Held);
            queue.RemoveAll(o=>o.Item==Cargo.Fuel);
        }
        settleOperations?.Invoke();
        Dispatch(policy);
        Unload();
        if (Day==R.RescueDay+2 && rescue) entries.Add(new(Phase.Arrival,"S","救援舰队返港"));
        if (Day==FleetBusyThrough && !rescue) entries.Add(new(Phase.Arrival,"S","护航舰队返港"));
        var actual = Totals();
        foreach(var item in Enum.GetValues<Cargo>())
        {
            int i = (int)item;
            if (before[i]+changes[i]!=actual[i]) throw new InvalidOperationException($"{Date} {item} 账目不平");
        }
        totalFuelGap+=fuelGap;
        if(fuelGap>0) firstFuelGap??=Day;
        bool supplied = grainGap==0 && fuelGap==0 && supply.CivilGap==0;
        if (!supplied)
        {
            // Old saves may know when the first failure happened without knowing the count.
            // Never turn their remaining partial history into a full-season total.
            if (firstSupplyGap == null) SupplyFailures = new(0, 0, 0, 0, grainGap, supply.CivilGap, fuelGap);
            firstSupplyGap ??= Day;
            if (SupplyFailures is { } known)
                SupplyFailures = known with
                {
                    Days = known.Days + 1,
                    GrainDays = known.GrainDays + (grainGap > 0 ? 1 : 0),
                    PowerDays = known.PowerDays + (supply.CivilGap > 0 ? 1 : 0),
                    FuelDays = known.FuelDays + (fuelGap > 0 ? 1 : 0)
                };
        }
        int foodDemand = Scenario.Nodes.Sum(n=>n.Ration);
        var factors = new SeasonSatisfaction(Day, satisfaction, satisfaction,
            supplied ? .05m : 0m, -4m * grainGap / Math.Max(1, foodDemand),
            -3m * supply.CivilGap / R.CivilPower, -2m * fuelGap / demand,
            Day == R.SowDay ? -R.SowingPenalty(planted) : 0,
            Day == R.RescueDay + 2 && rescue ? 2 : 0,
            Math.Max(0, devBonus.DailySatisfactionPermille) / 100m, polMods.DailySatisfactionPermille / 100m);
        satisfaction = SeasonSatisfaction.Close(satisfaction, factors.Raw);
        LastSatisfactionChange = satisfaction - factors.Before;
        if (recentSatisfaction.Count == 7) recentSatisfaction.Dequeue();
        var close = factors with { After = satisfaction };
        recentSatisfaction.Enqueue(close);
        if (legacyLowPeriod) legacyLowPeriod = satisfaction < 65m;
        else Council = SupplyCouncil.Observe(Council, close, grainGap, supply.CivilGap, fuelGap,
            Day == R.SowDay ? Math.Max(0, R.FarmDemand - planted) : 0);
        entries.Add(new(Phase.Summary,"CN",supplied?"基础供应足额":"基础供应短缺"));
        return Latest = new DayReport(Day,Date,Stocks,transit.ToArray(),entries.ToArray(),
            supply.CivilGap,grainGap,fuelGap,totalFuelGap,firstFuelGap,firstSupplyGap,demand,
            supply.Fuel,supply.Goods,supply.Margin,supply.Electric,planted,trust,crisis,satisfaction,queue.Sum(o=>o.Left));
    }

    // Imports transfer title on unloading. In-transit domestic freight is already ours.
    private int[] Totals() => Enum.GetValues<Cargo>().Select(item =>
        warehouses.Values.Sum(w=>w.Total(item)) +
        transit.Where(b=>b.Cargo==item && !b.Imported).Sum(b=>b.Amount)).ToArray();

    private void Move(Phase phase, Warehouse w, Cargo item, int delta, string reason,
        string? reference = null, bool internalTransfer = false)
    {
        w.Move(item,delta);
        if(!internalTransfer) changes[(int)item]+=delta;
        entries.Add(new(phase,w.Id,reason,item,delta,reference));
    }

    private void Orders(WorldMapState? map)
    {
        void Log(string note) => entries.Add(new(Phase.Orders,"CN",note));
        if (Day==1)
        {
            if(Plan.Interview){trust+=10;crisis+=5;}
            Log(Plan.Interview?"接回旅客并接受采访":"外港接驳");
        }
        if(Day==7)
        {
            switch(Plan.Visit)
            {
                case Visit.Observers: trust+=5; crisis-=5; Log("开放观察团");break;
                case Visit.Talks: crisis-=10;Log("互不侵犯谈判");break;
                case Visit.Demonstration: crisis+=Plan.Interview?20:25;Log("公开演示");break;
            }
        }
        if(Day==R.ContractDay)
        {
            var offer=Scenario.Deal(Plan.Contract);
            if(offer.Id=="small" && trust<R.SmallTrust) Log("信任不足，小单未签");
            else if(Factory.Total(Cargo.Goods)<offer.Price) Log("设备不足，合同未签");
            else
            {
                signed=offer;
                Move(Phase.Orders,Factory,Cargo.Goods,-offer.Price,"支付项目设备",offer.Id);
            }
        }
        if(Day==R.SailDay && signed!=null)
        {
            int fee=crisis>=R.CrisisThreshold?R.CrisisFee:R.EscortFee;
            bool ready = WorldMapEngine.CanDispatchFleet(map, "S1", Day);
            bool escort=Plan.Escort && ready && Port.Available(Cargo.Fuel)>=fee;
            int due=signed.Arrival.DayNumber-Scenario.Start.DayNumber+1;
            if(escort)
            {
                Move(Phase.Orders,Port,Cargo.Fuel,-fee,"预付护航","SEA-01");
                FleetBusyThrough=due;
            }
            else if (Plan.Escort && !ready) Log("S1 正执行任务或尚未整备，油船改按常规货量启航，未扣护航费");
            else Log(Plan.Escort?"护航燃油不足，舰队留港":"舰队留港");
            transit.Add(new(++nextBatch,"SEA-01",Cargo.Fuel,escort?R.EscortCargo:R.RegularCargo,
                "O","S","S",Day,due,true));
        }
        if(Day==R.RescueDay)
        {
            rescue=Plan.Rescue && Day>FleetBusyThrough && WorldMapEngine.CanDispatchFleet(map, "S2", Day);
            if(rescue) FleetBusyThrough=Day+2;
            Log(rescue?"舰队近海救援":"民船接力");
        }
        if(Day==R.ReserveDay)
        {
            int sowingTarget=Math.Min(Plan.Reserve??R.FarmDemand,Port.Available(Cargo.Fuel));
            Port.Hold(sowingTarget);
            Sowing = new(sowingTarget);
            if(sowingTarget>0) Enqueue("AG-01","S","A",Cargo.Fuel,sowingTarget,Plan.ViaFactory?0:2,true);
            if(Plan.ExtraGrain>0) Enqueue("EXTRA","A","S",Cargo.Grain,Plan.ExtraGrain,0,false);
            entries.Add(new(Phase.Orders,"S",$"春耕预留 {sowingTarget}",Cargo.Fuel,0,"AG-01"));
        }
    }

    private record Supply(int CivilGap,int Margin,int Fuel,int Goods,bool Electric);
    private Supply Produce(DayPolicy policy, int powerBonus = 0)
    {
        int power=(policy.Power??R.Power)+powerBonus, remaining=power;
        LastPowerSupply = power;
        int Draw(int requested)
        {
            var used=Math.Min(remaining,requested);
            remaining-=used;
            return used;
        }
        int civilGap=R.CivilPower-Draw(R.CivilPower);
        int refinery=Math.Min(R.Refining,Port.Space(Cargo.Fuel));
        int manufacturing=Math.Min(R.Manufacturing,Factory.Space(Cargo.Goods));
        int rail=signed?.Id=="rail" && Day>=R.SailDay?R.RailPower:0;
        int fuel=Draw(refinery);
        int goods=policy.FactoryFirst?Draw(manufacturing):0;
        bool electric=rail>0 && remaining>=rail;
        if(electric) Draw(rail);
        if(!policy.FactoryFirst) goods=Draw(manufacturing);
        Move(Phase.Production,Port,Cargo.Fuel,fuel,"炼化");
        Move(Phase.Production,Factory,Cargo.Goods,goods,"制造");
        Move(Phase.Production,Farm,Cargo.Grain,Math.Min(R.Harvest,Farm.Space(Cargo.Grain)),"农业生产");
        return new(civilGap,power-R.CivilPower-refinery-manufacturing-rail,fuel,goods,electric);
    }

    private int Consume(Warehouse site,Cargo item,int demand,string reason)
    {
        int used=Math.Min(demand,site.Available(item));
        Move(Phase.Consumption,site,item,-used,reason);
        return demand-used;
    }

    public CampaignSnapshot CaptureSnapshot() => new(
        Plan, Day, FleetBusyThrough, signed?.Id, trust, crisis, planted, totalFuelGap,
        nextBatch, nextOrder, firstFuelGap, firstSupplyGap, satisfaction, rescue,
        Stocks, transit.ToArray(), PendingFreight, Latest, SupplyFailures, Sowing,
        recentSatisfaction.Count == 0 ? null : RecentSatisfaction(), Council, legacyLowPeriod);

    public static Campaign FromSnapshot(Scenario scenario, CampaignSnapshot snapshot)
    {
        var campaign = new Campaign(scenario, snapshot.Plan);
        if (snapshot.Day < 0 || snapshot.Day > scenario.Duration)
            throw new InvalidDataException($"快照日期越界 {snapshot.Day}");
        if (snapshot.Stocks.Length != campaign.warehouses.Count)
            throw new InvalidDataException("仓库数量与剧本不符");
        foreach (var stock in snapshot.Stocks)
        {
            if (!campaign.warehouses.TryGetValue(stock.Id, out var w))
                throw new InvalidDataException($"未知仓库 {stock.Id}");
            w.Restore(stock);
        }
        campaign.Day = snapshot.Day;
        campaign.FleetBusyThrough = snapshot.FleetBusyThrough;
        campaign.signed = snapshot.ActiveContract == null ? null : scenario.Deal(snapshot.ActiveContract);
        campaign.trust = snapshot.Trust;
        campaign.crisis = snapshot.Crisis;
        campaign.planted = snapshot.Planted;
        campaign.totalFuelGap = snapshot.TotalFuelGap;
        campaign.nextBatch = snapshot.NextBatch;
        campaign.nextOrder = snapshot.NextOrder;
        campaign.firstFuelGap = snapshot.FirstFuelGap;
        campaign.firstSupplyGap = snapshot.FirstSupplyGap;
        if (snapshot.SupplyFailures is { } failures)
        {
            if (snapshot.FirstSupplyGap is not int first || first < 1 || first > snapshot.Day ||
                failures.Days < 1 || failures.Days > snapshot.Day - first + 1 ||
                !failures.Valid) throw new InvalidDataException("首季供应缺口统计与日期不符。");
            campaign.SupplyFailures = failures;
        }
        if (snapshot.Sowing is { } sowing)
        {
            if (!sowing.Valid(snapshot.Day, scenario.Rules)) throw new InvalidDataException("春耕运输记录与日期不符。");
            campaign.Sowing = sowing;
        }
        if (snapshot.Council is { } council)
        {
            if (!council.Valid(snapshot.Day)) throw new InvalidDataException("保供会与日结记录不符。");
            campaign.Council = council;
        }
        if (snapshot.RecentSatisfaction is { } recent)
        {
            SeasonSatisfaction.Validate(recent, snapshot.Day, snapshot.Satisfaction);
            foreach (var entry in recent) campaign.recentSatisfaction.Enqueue(entry);
            campaign.LastSatisfactionChange = recent[^1].After - recent[^1].Before;
        }
        // A low-scoring old save cannot tell us when its alert first fired.
        // Wait for recovery instead of inventing a meeting or duplicating it at 60.
        campaign.legacyLowPeriod = snapshot.Council == null &&
            (snapshot.Satisfaction < 60m || snapshot.LegacyLowPeriod && snapshot.Satisfaction < 65m);
        campaign.satisfaction = snapshot.Satisfaction;
        campaign.rescue = snapshot.Rescue;
        campaign.transit.Clear();
        campaign.transit.AddRange(snapshot.Transit);
        campaign.RestoreFreight(snapshot.Queue);
        if (snapshot.Queue.Any(j => j.Item == Cargo.Fuel))
            foreach (var source in campaign.warehouses.Values)
                campaign.ReconcileFuelOrders(source);
        campaign.Latest = snapshot.Latest;
        return campaign;
    }

    internal void ApplyPlan(Plan updated)
    {
        Scenario.ValidatePlan(updated);
        Plan = updated;
    }

    internal (int Trust, int Crisis) AdjustDiplomacy(int trustDelta, int crisisDelta)
    {
        if (trustDelta is < -25 or > 25 || crisisDelta is < -25 or > 25)
            throw new ArgumentOutOfRangeException(nameof(trustDelta), "单次外交修正超出合理范围");
        trust = Math.Clamp(trust + trustDelta, 0, 100);
        crisis = Math.Clamp(crisis + crisisDelta, 0, 100);
        return (trust, crisis);
    }

    internal (int Held, string Affected) AdjustFuelReserve(string siteId, int delta)
    {
        if (!warehouses.TryGetValue(siteId, out var w))
            throw new ArgumentException($"未知国内仓库 {siteId}");
        if (delta > 0)
        {
            if (w.Available(Cargo.Fuel) < delta) throw new InvalidOperationException("可预留燃油不足");
            w.Hold(delta);
        }
        else if (delta < 0)
        {
            if (delta < -w.Held) throw new InvalidOperationException("已预留燃油不足");
            w.Release(-delta);
            return (w.Held, ReconcileFuelOrders(w));
        }
        return (w.Held, "");
    }
}

public sealed record CampaignSnapshot(
    Plan Plan, int Day, int FleetBusyThrough, string? ActiveContract,
    int Trust, int Crisis, int Planted, int TotalFuelGap,
    int NextBatch, int NextOrder, int? FirstFuelGap, int? FirstSupplyGap,
    decimal Satisfaction, bool Rescue, Stock[] Stocks, Shipment[] Transit,
    FreightSnapshot[] Queue, DayReport? Latest,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    SeasonSupplyFailures? SupplyFailures = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    SowingTrace? Sowing = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    SeasonSatisfaction[]? RecentSatisfaction = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    SupplyCouncil? Council = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool LegacyLowPeriod = false);

/// <summary>Count each failed day once even if multiple services were short.</summary>
public sealed record SeasonSupplyFailures(int Days, int GrainDays, int PowerDays, int FuelDays,
    int FirstGrain, int FirstPower, int FirstFuel)
{
    internal bool Valid => GrainDays >= 0 && PowerDays >= 0 && FuelDays >= 0 &&
        GrainDays <= Days && PowerDays <= Days && FuelDays <= Days && (long)GrainDays + PowerDays + FuelDays >= Days &&
        FirstGrain >= 0 && FirstPower >= 0 && FirstFuel >= 0 &&
        (FirstGrain > 0 || FirstPower > 0 || FirstFuel > 0) &&
        (FirstGrain == 0 || GrainDays > 0) && (FirstPower == 0 || PowerDays > 0) && (FirstFuel == 0 || FuelDays > 0);

    internal string FirstCause => string.Join("、", new[] { FirstGrain > 0 ? "口粮" : null,
        FirstPower > 0 ? "民电" : null, FirstFuel > 0 ? "基础交通" : null }.OfType<string>());
}
