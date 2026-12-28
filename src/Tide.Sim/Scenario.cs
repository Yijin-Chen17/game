using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tide.Sim;

public sealed record Site(string Id, string Name, double X, double Y, int Grain, int Fuel, int Goods, int Ration);
public sealed record Route(string Id, string From, string To, string Name, int Days, int Capacity, bool Sea,
    Cargo? CargoFilter = null, bool OneWay = false, bool Relief = false, string? SourcePack = null)
{
    public bool Connects(string a, string b) => (From == a && To == b) || (!Sea && !OneWay && From == b && To == a);
}
public sealed record Contract(string Id, int Price, DateOnly Arrival);
public enum Visit { Observers, Talks, Demonstration }
public sealed record Plan(string Id, string Name, string Contract, bool Escort, int ExtraGrain = 0,
    bool Interview = true, Visit Visit = Visit.Observers, int? Reserve = null, bool Rescue = true,
    bool ViaFactory = false, bool AllowRelief = false);
public sealed record Rules(int Power, int CivilPower, int RailPower, int Refining, int Manufacturing,
    int Harvest, int RoadBudget, int RailBudget, int FarmDemand, int TrainSize, int EscortFee, int CrisisFee,
    int CrisisThreshold, int SmallTrust, int RegularCargo, int EscortCargo, int ContractDay, int SailDay,
    int RescueDay, int ReserveDay, int SowDay)
{
    // The uncapped sowing component, before other daily effects and satisfaction bounds.
    public decimal SowingPenalty(int planted) => 8m * (FarmDemand - planted) / FarmDemand;
}

public sealed record Scenario(string Id, string Name, DateOnly Start, int[] Periods, int Capacity,
    Site[] Nodes, Route[] Routes, Rules Rules, Contract[] Contracts, Plan[] Plans)
{
    public const string FileName = "first_telegram.json";
    public int Duration => Periods.Sum();
    public Site Site(string id) => Nodes.Single(n => n.Id == id);
    public Route Edge(string from, string to) => Routes.Single(r => !r.Relief && r.Connects(from, to));
    public Route RouteById(string id) => Routes.Single(r => r.Id == id);
    public Route[] ReliefEdges(string from, string to, Cargo item) => Routes
        .Where(r => r.Relief && r.Connects(from, to) && (r.CargoFilter == null || r.CargoFilter == item))
        .OrderBy(r => r.Id, StringComparer.Ordinal)
        .ToArray();
    public bool HasReliefRoutes => Routes.Any(r => r.Relief);
    public Contract Deal(string id) => Contracts.Single(c => c.Id == id);
    public Plan Select(string id) => Plans.SingleOrDefault(p => p.Id == id)
        ?? throw new ArgumentException($"不存在的计划 {id}");

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter<Visit>(), new JsonStringEnumConverter<Cargo>(),
            new JsonStringEnumConverter<Phase>(), new JsonStringEnumConverter<CommandKind>(),
            new JsonStringEnumConverter<ReceiptStatus>(), new JsonStringEnumConverter<RejectReason>(),
            new JsonStringEnumConverter<DisclosureContent>(), new JsonStringEnumConverter<DiplomaticStance>(),
            new JsonStringEnumConverter<CoalitionStage>(), new JsonStringEnumConverter<DisclosurePolicyPreset>(),
            new JsonStringEnumConverter<MilitaryDomain>(), new JsonStringEnumConverter<ForceEra>(),
            new JsonStringEnumConverter<AdvantageTier>(), new JsonStringEnumConverter<SupplyProjectKind>(),
            new JsonStringEnumConverter<ArchiveValidity>(), new JsonStringEnumConverter<VictoryMode>(),
            new JsonStringEnumConverter<VisionAxis>(), new JsonStringEnumConverter<CombineOp>(),
            new JsonStringEnumConverter<GrandProposalKind>() }
    };

    public static Scenario Load(string json)
    {
        var s = JsonSerializer.Deserialize<Scenario>(json, JsonOptions) ?? throw new InvalidDataException("剧本为空");
        s.Validate();
        return s;
    }

    public string Fingerprint()
    {
        var canonical = JsonSerializer.Serialize(this, JsonOptions);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    // M1 supports the four named economic roles. Reject incompatible maps before running.
    public void Validate()
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }
        Require(Periods.Length > 0 && Periods.All(v => v is > 0 and <= 366), "预算期无效");
        Require(Capacity is > 0 and <= 1000000, "库容无效");
        Require(Nodes.Select(n => n.Id).Order().SequenceEqual(["A","F","O","S"]), "节点需为 A/F/O/S 各一个");
        foreach (var n in Nodes)
            Require(n.X is >= 0 and <= 1 && n.Y is >= 0 and <= 1 &&
                new[]{n.Grain,n.Fuel,n.Goods,n.Ration}.All(v => v >= 0 && v <= Capacity), $"节点无效 {n.Id}");
        Require(Site("O") is { Grain:0, Fuel:0, Goods:0, Ration:0 }, "海外库存不计入国内资产");
        Require(Routes.Length >= 4 && Routes.Select(r=>r.Id).Distinct().Count() == Routes.Length, "线路编号重复或缺失");
        foreach (var (a,b) in new[]{("S","A"),("A","F"),("F","S"),("O","S")})
            Require(Routes.Count(r => !r.Relief && r.Connects(a,b) && r.Sea == (a=="O")
                && r.Capacity is >0 and <=1000000 && (r.Sea ? r.Days==0 : r.Days is >0 and <=365))==1,
                $"线路配置错误 {a} → {b}");
        var domestic = new HashSet<string>(["A","F","S"]);
        foreach (var rExtra in Routes.Where(r => r.Relief))
            Require(!rExtra.Sea && domestic.Contains(rExtra.From) && domestic.Contains(rExtra.To)
                && rExtra.From != rExtra.To && rExtra.Capacity is >0 and <=1000000 && rExtra.Days is >0 and <=365,
                $"扩展线路配置错误 {rExtra.Id}");
        var r = Rules;
        Require(r.ContractDay > 7 && r.ContractDay < r.SailDay && r.SailDay <= r.RescueDay
            && r.RescueDay < r.ReserveDay && r.ReserveDay < r.SowDay && r.SowDay <= Duration, "事件日期错误");
        Require(new[]{r.Power,r.CivilPower,r.RailPower,r.Refining,r.Manufacturing,r.Harvest,r.RoadBudget,
            r.RailBudget,r.FarmDemand,r.TrainSize,r.EscortFee,r.CrisisFee,r.RegularCargo,r.EscortCargo}
            .All(x=>x is >0 and <=1000000) && r.SmallTrust is >=0 and <=100 && r.CrisisThreshold is >=0 and <=100,
            "经济参数越界");
        Require(Contracts.Select(c=>c.Id).Order().SequenceEqual(["port","rail","small"])
            && Contracts.All(c=>c.Price>=0 && c.Arrival >= Start.AddDays(r.SailDay-1)), "合同或到货日无效");
        Require(Plans.Length>0 && Plans.Select(p=>p.Id).Distinct().Count()==Plans.Length,"计划缺失或重复");
        foreach(var p in Plans) ValidatePlan(p);
    }

    public void ValidatePlan(Plan plan)
    {
        if (string.IsNullOrEmpty(plan.Id) || plan.Id.Length>64 || plan.Id.Any(c=>!char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_')
            || !Contracts.Any(c=>c.Id==plan.Contract) || (plan.Contract=="small" && plan.Escort)
            || plan.Reserve < 0 || plan.Reserve > Rules.FarmDemand || plan.ExtraGrain < 0 || plan.ExtraGrain > Capacity)
            throw new InvalidDataException($"计划参数冲突 {plan.Id}");
    }

    public int NetBudget(int day, bool electric)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(day, 1);
        int quota = electric ? Rules.RailBudget : Rules.RoadBudget;
        foreach (int length in Periods)
        {
            if (day <= length) return quota*day/length - quota*(day-1)/length;
            day -= length;
        }
        throw new ArgumentOutOfRangeException(nameof(day));
    }
}
