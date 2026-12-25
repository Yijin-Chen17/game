namespace Tide.Sim;

public enum SupplyProjectKind { None, Domestic, Trade }

public sealed record SupplyPlan(
    string Name,
    int Reserve = 0,
    SupplyProjectKind Project = SupplyProjectKind.None,
    int StartDay = 1,
    bool ExportFirst = false,
    int EmergencyRecoverDay = 0,
    int BlackoutStart = 0,
    int BlackoutDays = 0);

public sealed record SupplyDayRow(
    int Day,
    int Opening,
    int Stock,
    int? ProjectStartDay,
    int Invested,
    int Recovered,
    int LocalProduced,
    int ExtraProduced,
    int CivilUsed,
    int RepairUsed,
    int ActiveJobs,
    int WaitingFleets,
    int Shipped,
    int Late,
    int Backlog);

public sealed record SupplySummary(
    string PlanName,
    int? FirstCivilGapDay,
    int? FirstJobGapDay,
    int TotalCivil,
    int TotalJobs,
    int TotalRepairs,
    int DeliveredOrders,
    int LateOrders,
    int EndStock,
    int EndWaiting,
    int? ProjectStartDay,
    int Backlog,
    int MinStock,
    int MaxBacklog);

public sealed record DepotDayRow(
    int Day,
    int Org,
    int Wear,
    int RepairCost,
    int Installed,
    bool ReadyNextMorning);

public sealed record DepotSummary(
    int ArrivalDay,
    int? EarliestReadyMorning,
    int? FullRepairEvening,
    int TotalRepairCost,
    DepotDayRow[] Days);

public sealed record EquipmentCapability(
    string Name,
    string Domain,
    bool CanOperate,
    bool CanMaintain,
    bool CanOverhaul,
    bool CanManufacture,
    string StatusNote);

public sealed record CityPolicy(
    bool ElectricTransit = false,
    bool JobRetraining = false,
    bool PaymentDesk = false,
    bool PurchaseAid = false,
    bool PriceCap = false,
    bool PowerSaving = false,
    int Budget = 30000,
    int Capacity = 86,
    int RailDay = 22,
    int ShockDay = 8);

public sealed record CityDayRow(
    int Day,
    int Received,
    int Available,
    int AskPrice,
    int ReferencePrice,
    int Sold,
    int Blocked,
    int Gap,
    int Lack,
    int[] MissedByGroup,
    int DayAid,
    int Cash,
    int PaidJobs,
    int Trainees,
    int FarmStock,
    int StoreStock,
    int PowerLoss,
    int FuelUsed,
    int Discount,
    int LongestUnserved);

public sealed record CitySummary(
    int Sold,
    int Blocked,
    int Gap,
    int Lack,
    int PeakPrice,
    int EndPaidJobs,
    int Spent,
    int RemainingCash,
    int Discount,
    int FuelUsed,
    int PowerLoss,
    int EndStoreStock,
    int EndFarmStock,
    int LongestUnserved,
    int[] MissedByGroup);

public sealed record BankState(int Reserve, int Loans, int Deposits, int Debt, int Capital);

public sealed record BankClearingResult(int PendingSettlement, BankState FinalState, string Verdict);

public sealed record HarvestResult(
    int BeanPlots,
    int FarmFuel,
    int PressCapacity,
    bool GrainFirst,
    int GrainFood,
    int OilBatches,
    int FeedMeal,
    int UnpressedBeans,
    int LeftFuel);

public sealed record GovernanceDirective(
    string SupplyPresetId = "domestic_early",
    CityPolicy? City = null,
    int BankBridge = 15,
    int BankWriteoff = 18,
    int BankRecap = 8,
    int BeanPlots = 25,
    int PressCapacity = 40,
    bool GrainFirst = true)
{
    public CityPolicy EffectiveCity => City ?? new CityPolicy(
        ElectricTransit: true, JobRetraining: true, PaymentDesk: true, PurchaseAid: true, PowerSaving: true);
}

public sealed record GovernanceSnapshot(
    int Day,
    GovernanceDirective Directive,
    SupplyPlan ActiveSupplyPlan,
    SupplySummary Supply,
    DepotSummary Depot,
    EquipmentCapability[] Equipment,
    CitySummary City,
    CitySummary BaselineCity,
    BankClearingResult Bank,
    HarvestResult Harvest,
    string CombinedBriefing);

/// <summary>
/// Pure C# implementation of GDD 04 (180-day global supply chain disruption,
/// 4-capability equipment tracking, depot repair turnaround) and GDD 07
/// (90-day 100-household urban livelihood, bank liquidity vs capital clearing,
/// and seasonal grain/oilseed crushing), matching checks/industry.py and checks/society.py.
/// </summary>
public static class IndustrySocietyEngine
{
    public static readonly Dictionary<string, SupplyPlan> SupplyPresets = new(StringComparer.Ordinal)
    {
        ["export_first"] = new("订单优先", ExportFirst: true),
        ["on_demand"] = new("按需维修"),
        ["reserve_18"] = new("保留18件", Reserve: 18),
        ["keep_running"] = new("全保运行", Reserve: 90),
        ["domestic_early"] = new("立即立项", Reserve: 18, Project: SupplyProjectKind.Domestic, StartDay: 1),
        ["domestic_late"] = new("延后立项", Reserve: 18, Project: SupplyProjectKind.Domestic, StartDay: 61),
        ["emergency_salvage"] = new("应急回收", Reserve: 18, Project: SupplyProjectKind.Domestic, StartDay: 61, EmergencyRecoverDay: 61),
        ["barter_trade"] = new("易货补料", Reserve: 18, Project: SupplyProjectKind.Trade, StartDay: 1),
        ["barter_blackout"] = new("易货中断", Reserve: 18, Project: SupplyProjectKind.Trade, StartDay: 1, BlackoutStart: 91, BlackoutDays: 45)
    };

    public static SupplyPlan ResolveSupplyPreset(string id) =>
        SupplyPresets.TryGetValue(id, out var p) ? p : SupplyPresets["domestic_early"];

    public static (SupplySummary Summary, SupplyDayRow[] History) SimulateSupplyChain(
        SupplyPlan plan,
        int days = 180,
        int initialStock = 90,
        int imported = 0,
        int lineDelay = 60,
        HashSet<int>? downtime = null)
    {
        int x = initialStock;
        int[] life = [1, 2, 3, 4, 5, 6];
        var waiting = new List<int>();
        var due = new List<int>();
        var history = new List<SupplyDayRow>(days);
        int? began = null;

        for (int day = 1; day <= days; day++)
        {
            int opening = x;
            int recovered = day == plan.EmergencyRecoverDay ? 6 : 0;
            x += recovered;

            int investment = 0;
            if (plan.Project != SupplyProjectKind.None && day >= plan.StartDay && began == null)
            {
                int cost = plan.Project == SupplyProjectKind.Domestic ? 18 : 6;
                if (x >= cost)
                {
                    began = day;
                    investment = cost;
                    x -= cost;
                }
            }

            int projectDay = began is int b ? day - b : -1;
            bool disrupted = plan.BlackoutDays > 0 && day >= plan.BlackoutStart && day < plan.BlackoutStart + plan.BlackoutDays;
            bool active = downtime == null || !downtime.Contains(day);
            int local = active ? 2 : 0;
            int extra = 0;
            if (active && plan.Project == SupplyProjectKind.Domestic && projectDay >= lineDelay)
                extra = 2;
            if (active && plan.Project == SupplyProjectKind.Trade && projectDay >= 30 && !disrupted)
                extra = 1;
            x += local + extra + imported;

            if (day % 3 == 0) due.Add(day);
            int shipped = 0, late = 0;

            void Export()
            {
                if (active && due.Count > 0 && x >= plan.Reserve + 3)
                {
                    x -= 3;
                    shipped = 1;
                    int d0 = due[0];
                    due.RemoveAt(0);
                    late = d0 < day ? 1 : 0;
                }
            }

            if (plan.ExportFirst) Export();
            int civil = Math.Min(x, 2);
            x -= civil;

            int service = 0;
            int? serviced = null;
            if (waiting.Count > 0 && x > 0)
            {
                serviced = waiting[0];
                waiting.RemoveAt(0);
                x -= 1;
                service = 1;
                life[serviced.Value] = 6;
            }
            if (!plan.ExportFirst) Export();

            var ready = Enumerable.Range(0, life.Length)
                .Where(i => life[i] > 0 && i != serviced)
                .OrderBy(i => life[i])
                .ThenBy(i => i)
                .Take(3)
                .ToArray();

            foreach (int i in ready)
            {
                life[i]--;
                if (life[i] == 0) waiting.Add(i);
            }

            history.Add(new SupplyDayRow(
                day, opening, x, began, investment, recovered, local, extra,
                civil, service, ready.Length, waiting.Count, shipped, late, due.Count));
        }

        int? firstCivilGap = history.FirstOrDefault(r => r.CivilUsed < 2)?.Day;
        int? firstJobGap = history.FirstOrDefault(r => r.ActiveJobs < 3)?.Day;
        var last = history[^1];
        var summary = new SupplySummary(
            plan.Name,
            firstCivilGap,
            firstJobGap,
            history.Sum(r => r.CivilUsed),
            history.Sum(r => r.ActiveJobs),
            history.Sum(r => r.RepairUsed),
            history.Sum(r => r.Shipped),
            history.Sum(r => r.Late),
            last.Stock,
            last.WaitingFleets,
            last.ProjectStartDay,
            last.Backlog,
            history.Min(r => r.Stock),
            history.Max(r => r.Backlog));
        return (summary, history.ToArray());
    }

    public static DepotSummary SimulateDepotMaintenance(
        int org = 21, int wear = 57, int repairable = 8, int arrivalDay = 6, int days = 20)
    {
        int missing = 100 - wear - repairable;
        int stock = 0;
        var rows = new List<DepotDayRow>(days);
        for (int day = 1; day <= days; day++)
        {
            org = Math.Min(100, org + 15);
            int fix = Math.Min(5, repairable);
            repairable -= fix;
            int install = Math.Min(5 - fix, Math.Min(missing, stock));
            stock -= install;
            missing -= install;
            wear += fix + install;
            if (day == arrivalDay) stock += missing;
            bool ready = day >= 2 && org >= 60 && wear >= 70;
            rows.Add(new DepotDayRow(day, org, wear, fix * 4, install, ready));
        }
        int? earliestReady = rows.FirstOrDefault(r => r.ReadyNextMorning)?.Day + 1;
        int? fullEvening = rows.FirstOrDefault(r => r.Wear == 100)?.Day;
        return new DepotSummary(arrivalDay, earliestReady, fullEvening, rows.Sum(r => r.RepairCost), rows.ToArray());
    }

    public static (CitySummary Summary, CityDayRow[] History) SimulateCityLivelihood(CityPolicy plan, int days = 90)
    {
        int setup = (plan.ElectricTransit ? 3500 : 0) + (plan.JobRetraining ? 1800 : 0)
            + (plan.PaymentDesk ? 400 : 0) + (plan.PowerSaving ? 2500 : 0);
        if (setup > plan.Budget)
            throw new InvalidOperationException($"启动投入 {setup} 超过财政预算 {plan.Budget}");

        int treasury = plan.Budget - setup;
        int[] funds = new int[100];
        for (int i = 0; i < 30; i++) funds[i] = 36;
        for (int i = 30; i < 80; i++) funds[i] = 40;
        for (int i = 80; i < 100; i++) funds[i] = 30;

        int[] unserved = new int[100];
        int farm = 0, grain = 28, price = 10;
        var history = new List<CityDayRow>(days);
        var order = Enumerable.Range(0, 100).ToArray();

        for (int day = 1; day <= days; day++)
        {
            bool crisis = day >= plan.ShockDay;
            bool rail = plan.ElectricTransit && day >= plan.RailDay;
            bool saving = plan.PowerSaving && day >= plan.RailDay;

            farm += 100;
            int received = Math.Min(farm, Math.Min(!crisis || rail ? 100 : plan.Capacity, 300 - grain));
            farm -= received;
            grain += received;
            int available = grain;

            int powerLoss = Math.Max(0, (rail ? 20 : 0) - 12 - (saving ? 8 : 0));
            int fuel = rail ? 0 : received;

            if (day == 1 || (crisis && (day - plan.ShockDay) % 7 == 0))
            {
                int cost = crisis && !rail ? 12 : 10;
                price = cost + (Math.Max(0, 100 - available) + 4) / 5;
            }
            int ask = plan.PriceCap ? Math.Min(price, 10) : price;

            bool training = plan.JobRetraining && day >= plan.ShockDay && day < plan.ShockDay + 10;
            bool converted = plan.JobRetraining && day >= plan.ShockDay + 10;
            int paidWork = !crisis ? 80 : 50 + (converted ? 20 : 0);

            for (int i = 0; i < 100; i++)
            {
                int pay = i < 80 ? 14 : 11;
                if (crisis && i < 30) pay = converted && i < 20 ? 13 : 0;
                funds[i] += pay;
            }

            int dayAid = 0, gap = 0, blocked = 0, lack = 0, sold = 0;
            int[] missed = new int[3];

            Array.Sort(order, (a, b) =>
            {
                int cmp = unserved[b].CompareTo(unserved[a]);
                if (cmp != 0) return cmp;
                int ra = ((a - 17 * (day - 1)) % 100 + 100) % 100;
                int rb = ((b - 17 * (day - 1)) % 100 + 100) % 100;
                return ra.CompareTo(rb);
            });

            foreach (int i in order)
            {
                int need = Math.Max(0, ask - funds[i]);
                if (!plan.PaymentDesk && day is >= 11 and <= 12 && i >= 80)
                {
                    blocked++;
                }
                else if (need > 0 && (!plan.PurchaseAid || need > treasury))
                {
                    gap++;
                }
                else if (grain == 0)
                {
                    lack++;
                }
                else
                {
                    treasury -= need;
                    dayAid += need;
                    funds[i] -= ask - need;
                    grain--;
                    sold++;
                    unserved[i] = 0;
                    continue;
                }
                unserved[i]++;
                missed[i < 30 ? 0 : i < 80 ? 1 : 2]++;
            }

            history.Add(new CityDayRow(
                day, received, available, ask, price, sold, blocked, gap, lack,
                missed, dayAid, treasury, paidWork, training ? 20 : 0,
                farm, grain, powerLoss, fuel, (price - ask) * sold, unserved.Max()));
        }

        int[] totalMissed =
        [
            history.Sum(r => r.MissedByGroup[0]),
            history.Sum(r => r.MissedByGroup[1]),
            history.Sum(r => r.MissedByGroup[2])
        ];
        var last = history[^1];
        var summary = new CitySummary(
            history.Sum(r => r.Sold),
            history.Sum(r => r.Blocked),
            history.Sum(r => r.Gap),
            history.Sum(r => r.Lack),
            history.Max(r => r.AskPrice),
            last.PaidJobs,
            plan.Budget - last.Cash,
            last.Cash,
            history.Sum(r => r.Discount),
            history.Sum(r => r.FuelUsed),
            history.Sum(r => r.PowerLoss),
            last.StoreStock,
            last.FarmStock,
            history.Max(r => r.LongestUnserved),
            totalMissed);
        return (summary, history.ToArray());
    }

    public static BankClearingResult SimulateBankClearing(int bridge = 0, int writeoff = 0, int recap = 0)
    {
        int reserve = 20 + bridge;
        int loans = 100;
        int deposits = 110;
        int debt = bridge;

        int paid = Math.Min(35, reserve);
        reserve -= paid;
        deposits -= paid;
        loans -= writeoff;
        reserve += recap;

        int pending = 35 - paid;
        int capital = reserve + loans - deposits - debt;
        var final = new BankState(reserve, loans, deposits, debt, capital);

        string verdict = pending > 0
            ? $"流动性中断：尚有 {pending} 账元支付未能当天清算，需拆借补足准备金。"
            : capital < 0
                ? $"清算恢复但资本穿底（资本 {capital}）：拆借仅解决当天转账，坏账仍需注资填补。"
                : $"清算与资本双稳（待结算 0 · 净资本 {capital}）：流动性与资本充足率同步达标。";
        return new BankClearingResult(pending, final, verdict);
    }

    public static HarvestResult SimulateHarvestProcessing(
        int beanPlots = 20, int farmFuel = 2000, int pressCapacity = 40, bool grainFirst = true)
    {
        int plots = Math.Min(100, farmFuel / 20);
        int g = 100 - beanPlots;
        int powered = grainFirst ? Math.Min(g, plots) : Math.Max(0, plots - beanPlots);
        int grossG = 6 * g + 4 * powered;
        int grossB = 3 * beanPlots + 3 * (plots - powered);
        int batches = Math.Min(pressCapacity, Math.Max(0, (grossB - beanPlots) / 5));
        int carry = Math.Max(0, grossB - beanPlots - batches * 5);
        int food = grossG - g;
        int meal = 3 * batches;
        return new HarvestResult(beanPlots, farmFuel, pressCapacity, grainFirst, food, batches, meal, carry, farmFuel - 20 * plots);
    }

    public static GovernanceSnapshot EvaluateSession(CampaignSession session, GovernanceDirective? overrideDir = null)
    {
        var dir = overrideDir ?? session.GovernanceDirective;
        var supplyPlan = ResolveSupplyPreset(dir.SupplyPresetId);
        var (supply, _) = SimulateSupplyChain(supplyPlan);
        var depot = SimulateDepotMaintenance(arrivalDay: 6);
        var (city, _) = SimulateCityLivelihood(dir.EffectiveCity);
        var (baseCity, _) = SimulateCityLivelihood(new CityPolicy(Budget: dir.EffectiveCity.Budget));
        var bank = SimulateBankClearing(dir.BankBridge, dir.BankWriteoff, dir.BankRecap);

        // Link directly to actual campaign spring fuel once Day 65 passes!
        int effectiveFarmFuel = session.World.Day >= session.Scenario.Rules.SowDay
            ? session.World.Planted
            : session.Scenario.Rules.FarmDemand;
        var harvest = SimulateHarvestProcessing(dir.BeanPlots, effectiveFarmFuel, dir.PressCapacity, dir.GrainFirst);

        bool domesticBuilt = supplyPlan.Project == SupplyProjectKind.Domestic && supply.ProjectStartDay != null;
        bool tradeFlow = supplyPlan.Project == SupplyProjectKind.Trade;
        bool fleetHealthy = supply.FirstJobGapDay == null;

        var equipment = new EquipmentCapability[]
        {
            new("现代电力机车", "铁路运力", true, fleetHealthy, fleetHealthy || domesticBuilt, domesticBuilt,
                domesticBuilt ? "国产控制件投产，全周期可再造" : fleetHealthy ? "现役运转正常，依赖库存备件" : $"第 {supply.FirstJobGapDay} 日起运力缺勤"),
            new("精密数控控制件", "工业母机", true, supply.EndStock > 0, domesticBuilt || tradeFlow, domesticBuilt,
                domesticBuilt ? $"期末余料 {supply.EndStock} 件，60单全交" : tradeFlow ? "靠旧世界易货补料，存在中断风险" : "进口断供，正消耗开局 90 件库存"),
            new("航母与驱逐动力", "海军装备", true, true, true, domesticBuilt,
                "现役战力保持完整代差；大修需按期备齐补充件"),
            new("卫星与通信基站", "信息网络", true, true, domesticBuilt || tradeFlow, domesticBuilt,
                "国内 5G/北斗照常运转，境外海底光缆已物理断联")
        };

        string briefing = supply.FirstJobGapDay != null
            ? $"精卫预警：当前「{supplyPlan.Name}」会在第 {supply.FirstJobGapDay} 日出现运输队缺勤（完成 {supply.TotalJobs}/540）；建议切换「立即立项」提前建国产替代线。应龙汇报：当前民生方案 90 日可完成 {city.Sold:N0}/9,000 次家庭采购（基线 {baseCity.Sold:N0}）。"
            : city.PowerLoss > 0
                ? $"精卫提示：电运替代启用后累计挤占加工用电 {city.PowerLoss} 单位，预算充裕时建议叠加「节能改造」归零电损；国产替代产线已保住 540/540 运输与 {supply.DeliveredOrders}/60 订单。"
                : $"精卫与应龙联合汇报：工业控制件全期不断供（540/540 运输、{supply.DeliveredOrders}/60 订单），城区百户 90 日采购升至 {city.Sold:N0}/9,000（较不干预 +{city.Sold - baseCity.Sold:N0}），有薪岗位恢复至 {city.EndPaidJobs}/80。";

        return new GovernanceSnapshot(
            session.World.Day, dir, supplyPlan, supply, depot, equipment,
            city, baseCity, bank, harvest, briefing);
    }
}
