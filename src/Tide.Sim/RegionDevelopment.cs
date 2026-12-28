using System.Text.Json.Serialization;

namespace Tide.Sim;

[JsonConverter(typeof(JsonStringEnumConverter<RegionBuildingKind>))]
public enum RegionBuildingKind
{
    OilProspecting,
    IndustrialPark,
    PowerGrid,
    GranaryFarm,
    ArsenalDock,
    Fortification
}

public sealed record RegionBuildingSpec(
    RegionBuildingKind Kind,
    string Name,
    string ShortTag,
    string Category,
    int BaseGoodsCost,
    int BaseFuelCost,
    int BaseDays,
    string EffectSummary);

public sealed record RegionDevelopmentState(
    int OilLevel = 0,
    int IndustryLevel = 0,
    int PowerLevel = 0,
    int GranaryLevel = 0,
    int ArsenalLevel = 0,
    int FortLevel = 0,
    bool Prospected = false)
{
    public int LevelOf(RegionBuildingKind kind) => kind switch
    {
        RegionBuildingKind.OilProspecting => OilLevel,
        RegionBuildingKind.IndustrialPark => IndustryLevel,
        RegionBuildingKind.PowerGrid => PowerLevel,
        RegionBuildingKind.GranaryFarm => GranaryLevel,
        RegionBuildingKind.ArsenalDock => ArsenalLevel,
        RegionBuildingKind.Fortification => FortLevel,
        _ => 0
    };

    public RegionDevelopmentState WithLevel(RegionBuildingKind kind, int level, bool markProspected = false) => kind switch
    {
        RegionBuildingKind.OilProspecting => this with { OilLevel = level, Prospected = Prospected || markProspected },
        RegionBuildingKind.IndustrialPark => this with { IndustryLevel = level },
        RegionBuildingKind.PowerGrid => this with { PowerLevel = level },
        RegionBuildingKind.GranaryFarm => this with { GranaryLevel = level },
        RegionBuildingKind.ArsenalDock => this with { ArsenalLevel = level },
        RegionBuildingKind.Fortification => this with { FortLevel = level },
        _ => this
    };

    public int TotalLevels => OilLevel + IndustryLevel + PowerLevel + GranaryLevel + ArsenalLevel + FortLevel;
}

public sealed record ActiveRegionBuild(
    string Id,
    string RegionId,
    RegionBuildingKind Kind,
    int TargetLevel,
    int StartDay,
    int TotalDays,
    int DaysElapsed,
    int GoodsSpent,
    int FuelSpent)
{
    public int DaysRemaining => Math.Max(0, TotalDays - DaysElapsed);
    public int ProgressPct => TotalDays <= 0 ? 100 : Math.Clamp(DaysElapsed * 100 / TotalDays, 0, 100);
}

public readonly record struct RegionBuildCost(int Goods, int Fuel, int Days);

// Shared pre-policy civilian model inputs. These are construction-rule additions,
// not measured service output, local demand, or actual stored deltas.
public readonly record struct CivilRegionalContribution(
    int Fuel, int Goods, int Grain, int PowerMw, int Treasury, int FirstSeasonSatisfactionPermille);

public readonly record struct NationalDevelopmentBonus(
    int DailyFuel,
    int DailyGoods,
    int DailyGrain,
    int PowerMwBonus,
    int DailyTreasury,
    int DailySatisfactionPermille,
    int MilitaryCapBonus,
    int BuildSpeedBonusPct,
    int TotalCompletedLevels,
    int MaxBuildSlots)
{
    public bool HasAny => TotalCompletedLevels > 0;
}

/// <summary>
/// HoI4-inspired state construction queue + Civilization-inspired regional resource prospecting
/// and tile/district yield development engine. Pure deterministic integer math, zero Godot deps.
/// </summary>
public static class RegionDevelopmentEngine
{
    public const int MaxBuildingLevel = 3;
    public const int BaseConcurrentBuildSlots = 2;
    public const int MaxConcurrentBuildSlotsCap = 3;

    public static readonly RegionBuildingSpec[] Catalog =
    [
        new(RegionBuildingKind.OilProspecting, "能源勘探与煤制油", "油气", "资源挖掘",
            BaseGoodsCost: 160, BaseFuelCost: 0, BaseDays: 8,
            EffectSummary: "每日自主产油 +12~18 份（产油富矿区享额外 +40%~50% 勘探加成）"),
        new(RegionBuildingKind.IndustrialPark, "现代工业园区", "工业", "产能扩建",
            BaseGoodsCost: 140, BaseFuelCost: 100, BaseDays: 7,
            EffectSummary: "每日工业品 +10~13 件 · 财政 +12/日 · 提升全国建设速度"),
        new(RegionBuildingKind.PowerGrid, "区域发电与特高压网", "电力", "能源基建",
            BaseGoodsCost: 150, BaseFuelCost: 60, BaseDays: 7,
            EffectSummary: "全国供电余量 +10 MW · 电气替代每日节油 +6 份"),
        new(RegionBuildingKind.GranaryFarm, "现代农垦与战备粮仓", "农垦", "民生保障",
            BaseGoodsCost: 110, BaseFuelCost: 50, BaseDays: 6,
            EffectSummary: "每日主粮 +18~22 份 · 每日满意度稳定缓冲 +0.02"),
        new(RegionBuildingKind.ArsenalDock, "综合兵工与修造坞", "兵工", "国防工业",
            BaseGoodsCost: 190, BaseFuelCost: 110, BaseDays: 9,
            EffectSummary: "国家军力上限 +18 · 驻区编队每日额外恢复组织度/完好"),
        new(RegionBuildingKind.Fortification, "纵深要塞与防空网", "要塞", "国土防务",
            BaseGoodsCost: 120, BaseFuelCost: 50, BaseDays: 6,
            EffectSummary: "本区驻防战力永久 +18%/级（满级 +54%），显著迟滞敌军反扑")
    ];

    public static RegionBuildingSpec Spec(RegionBuildingKind kind) =>
        Catalog.Single(s => s.Kind == kind);

    public static RegionDevelopmentState GetRegionDev(WorldMapState? state, string regionId)
    {
        if (state?.RegionDevelopments != null && state.RegionDevelopments.TryGetValue(regionId, out var dev))
            return dev;
        return new RegionDevelopmentState();
    }

    public static ActiveRegionBuild[] GetActiveBuilds(WorldMapState? state) =>
        state?.ActiveRegionBuilds ?? [];

    public static int GetOilAffinityPct(WorldRegionDef region) => region.Id switch
    {
        "CHN_WEST" => 150,   // 玉门/陕北油田与煤化工富矿带
        "CHN_NORTH" => 140,  // 松辽页岩油与东北能源走廊
        "CHN_EAST" => 115,   // 舟山/长三角深水炼化扩能
        "CHN_SOUTH" => 120,  // 华南近海与页岩能源
        _ => region.OilYield >= 25 ? 150 : region.OilYield >= 12 ? 125 : 100
    };

    public static int GetIndustryAffinityPct(WorldRegionDef region) => region.Id switch
    {
        "CHN_EAST" => 130,   // 长三角精密制造中心
        "CHN_NORTH" => 120,  // 辽沈华北重工业基地
        "CHN_SOUTH" => 115,  // 珠三角机电与外贸加工
        _ => region.IndustryYield >= 80 ? 120 : 100
    };

    public static string ProspectingDiscoveryNote(string regionId, string regionName) => regionId switch
    {
        "CHN_WEST" => "勘探突破：在玉门与陕北探明高丰度浅层油藏与煤液化矿脉！",
        "CHN_NORTH" => "勘探突破：松辽盆地油页岩与深层含油构造确认可规模开采！",
        "CHN_EAST" => "工艺突破：舟山深水炼化联合体扩容，原油轻质收率大幅跃升！",
        "CHN_SOUTH" => "勘探突破：珠江口外陆架油气与茂名油页岩联合试采成功！",
        _ => $"资源勘探完成：{regionName} 现代采炼设施投产，自主能源供给提升！"
    };

    public static string RegionSpecialtyLabel(WorldRegionDef region) => region.Id switch
    {
        "CHN_WEST" => "富油煤化工带 · 油气勘探 +50%",
        "CHN_NORTH" => "重工油页岩带 · 油气 +40% / 工业 +20%",
        "CHN_EAST" => "精密制造核心 · 工业 +30% / 炼化 +15%",
        "CHN_SOUTH" => "外贸电力枢纽 · 能源 +20% / 农垦 +20%",
        _ => region.OilYield >= 25 ? "海外富油区 · 油气勘探 +50%"
            : region.IndustryYield >= 80 ? "重工业高地 · 工业扩产 +20%"
            : region.IsCoastal ? "临海枢纽 · 适配船坞与要塞" : "内陆战略区"
    };

    public static int GetMaxBuildSlots(WorldMapState? state)
    {
        int extra = NationalPolicyEngine.EvaluateModifiers(state).ExtraBuildSlots;
        if (state?.RegionDevelopments == null) return BaseConcurrentBuildSlots + extra;
        int indLevels = 0;
        foreach (var (regId, dev) in state.RegionDevelopments)
        {
            if (state.RegionControllers.GetValueOrDefault(regId) == WorldMapEngine.PlayerNationCode)
                indLevels += dev.IndustryLevel;
        }
        return (indLevels >= 2 ? MaxConcurrentBuildSlotsCap : BaseConcurrentBuildSlots) + extra;
    }

    public static int GetBuildSpeedBonusPct(WorldMapState? state)
    {
        int polBonus = NationalPolicyEngine.EvaluateModifiers(state).BuildSpeedBonusPct;
        int indLevels = 0;
        if (state?.RegionDevelopments != null)
        {
            foreach (var (regId, dev) in state.RegionDevelopments)
            {
                if (state.RegionControllers.GetValueOrDefault(regId) == WorldMapEngine.PlayerNationCode)
                    indLevels += dev.IndustryLevel;
            }
        }
        return Math.Clamp(Math.Min(40, indLevels * 10) + polBonus, -20, 80);
    }

    public static RegionBuildCost ComputeCost(WorldMapState state, RegionBuildingKind kind, int targetLevel)
    {
        var spec = Spec(kind);
        var mods = NationalPolicyEngine.EvaluateModifiers(state);
        int costScalePct = targetLevel switch
        {
            <= 1 => 100,
            2 => 135,
            _ => 175
        };
        int discFactor = 100 - mods.BuildCostDiscountPct;
        int goods = Math.Max(30, spec.BaseGoodsCost * costScalePct / 100 * discFactor / 100);
        int fuel = spec.BaseFuelCost * costScalePct / 100 * discFactor / 100;
        int rawDays = spec.BaseDays + Math.Max(0, targetLevel - 1) * 2;
        int speedPct = GetBuildSpeedBonusPct(state);
        int days = Math.Max(3, rawDays * 100 / (100 + speedPct));
        return new RegionBuildCost(goods, fuel, days);
    }

    public static (int Fuel, int Goods, int Grain, int PowerMw, int FortBonusPct) ComputeSingleLevelDelta(
        WorldRegionDef region, RegionBuildingKind kind)
    {
        return kind switch
        {
            RegionBuildingKind.OilProspecting => (12 * GetOilAffinityPct(region) / 100, 0, 0, 0, 0),
            RegionBuildingKind.IndustrialPark => (0, 10 * GetIndustryAffinityPct(region) / 100, 0, 0, 0),
            RegionBuildingKind.PowerGrid => (6, 0, 0, region.Id == "CHN_SOUTH" ? 12 : 10, 0),
            RegionBuildingKind.GranaryFarm => (0, 0, region.Id == "CHN_SOUTH" ? 22 : 18, 0, 0),
            RegionBuildingKind.ArsenalDock => (0, 0, 0, 0, 0),
            RegionBuildingKind.Fortification => (0, 0, 0, 0, 18),
            _ => (0, 0, 0, 0, 0)
        };
    }

    public static int GetRegionFortBonusPct(WorldMapState? state, string regionId)
    {
        var dev = GetRegionDev(state, regionId);
        return dev.FortLevel * 18;
    }

    public static int GetRegionArsenalLevel(WorldMapState? state, string regionId) =>
        GetRegionDev(state, regionId).ArsenalLevel;

    public static int GetEffectiveRegionOilYield(WorldAtlas atlas, WorldMapState? state, string regionId)
    {
        var reg = atlas.Region(regionId);
        var dev = GetRegionDev(state, regionId);
        return reg.OilYield + dev.OilLevel * (12 * GetOilAffinityPct(reg) / 100);
    }

    public static int GetEffectiveRegionIndustryYield(WorldAtlas atlas, WorldMapState? state, string regionId)
    {
        var reg = atlas.Region(regionId);
        var dev = GetRegionDev(state, regionId);
        return reg.IndustryYield + dev.IndustryLevel * (15 * GetIndustryAffinityPct(reg) / 100);
    }

    public static CivilRegionalContribution EvaluateCivilRegionalContribution(WorldRegionDef region, RegionDevelopmentState dev)
    {
        int fuel = dev.OilLevel > 0 ? dev.OilLevel * (12 * GetOilAffinityPct(region) / 100) + (dev.Prospected ? 4 : 0) : 0;
        fuel += dev.PowerLevel > 0 ? dev.PowerLevel * 6 : 0;
        int goods = dev.IndustryLevel > 0 ? dev.IndustryLevel * (10 * GetIndustryAffinityPct(region) / 100) : 0;
        int grain = dev.GranaryLevel > 0 ? dev.GranaryLevel * (region.Id == "CHN_SOUTH" ? 22 : 18) : 0;
        int power = dev.PowerLevel > 0 ? dev.PowerLevel * (region.Id == "CHN_SOUTH" ? 12 : 10) : 0;
        int treasury = (dev.IndustryLevel > 0 ? dev.IndustryLevel * 12 : 0) + (dev.PowerLevel > 0 ? dev.PowerLevel * 6 : 0);
        int sat = dev.GranaryLevel > 0 ? dev.GranaryLevel * 2 : 0;
        return new(fuel, goods, grain, power, treasury, sat);
    }

    public static NationalDevelopmentBonus EvaluateNationalBonus(WorldAtlas atlas, WorldMapState? state)
    {
        if (state?.RegionDevelopments == null || state.RegionDevelopments.Count == 0)
            return new NationalDevelopmentBonus(0, 0, 0, 0, 0, 0, 0, GetBuildSpeedBonusPct(state), 0, GetMaxBuildSlots(state));

        int fuel = 0, goods = 0, grain = 0, power = 0, treasury = 0, sat = 0, milCap = 0, totalLevels = 0, indLevels = 0;
        foreach (var (regId, dev) in state.RegionDevelopments.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (dev.TotalLevels <= 0) continue;
            if (WorldMapEngine.GetRegionController(atlas, state, regId) != WorldMapEngine.PlayerNationCode) continue;
            var reg = atlas.FindRegion(regId);
            if (reg == null) continue;

            totalLevels += dev.TotalLevels;
            indLevels += dev.IndustryLevel;
            var civilian = EvaluateCivilRegionalContribution(reg, dev);
            fuel += civilian.Fuel;
            goods += civilian.Goods;
            grain += civilian.Grain;
            power += civilian.PowerMw;
            treasury += civilian.Treasury;
            sat += civilian.FirstSeasonSatisfactionPermille;
            if (dev.ArsenalLevel > 0)
            {
                milCap += dev.ArsenalLevel * 18;
            }
        }

        int devMultPct = 100 + NationalPolicyEngine.EvaluateModifiers(state).RegionalDevYieldBonusPct;
        int speedBonus = GetBuildSpeedBonusPct(state);
        int slots = GetMaxBuildSlots(state);
        return new NationalDevelopmentBonus(
            fuel * devMultPct / 100,
            goods * devMultPct / 100,
            grain * devMultPct / 100,
            power,
            treasury * devMultPct / 100,
            sat,
            milCap,
            speedBonus,
            totalLevels,
            slots);
    }

    public static NationalDevelopmentBonus PreviewCompletedLevel(WorldAtlas atlas, WorldMapState state,
        string regionId, RegionBuildingKind kind)
    {
        var dev = GetRegionDev(state, regionId);
        var upgraded = dev.WithLevel(kind, Math.Min(MaxBuildingLevel, dev.LevelOf(kind) + 1),
            kind == RegionBuildingKind.OilProspecting);
        var regions = new Dictionary<string, RegionDevelopmentState>(state.RegionDevelopments ?? new(), StringComparer.Ordinal)
            { [regionId] = upgraded };
        return EvaluateNationalBonus(atlas, state with { RegionDevelopments = regions });
    }

    public static (bool Ok, WorldMapState NextState, RegionBuildCost Cost, string Message) TryStartBuild(
        WorldAtlas atlas,
        WorldMapState state,
        int day,
        string regionId,
        RegionBuildingKind kind,
        WorldSupplyCost available)
    {
        var region = atlas.FindRegion(regionId);
        if (region == null) return (false, state, default, $"未知政区：{regionId}");
        if (WorldMapEngine.GetRegionController(atlas, state, regionId) != WorldMapEngine.PlayerNationCode)
            return (false, state, default, $"{region.Name} 并非我方实控政区，无法开展建设。");

        var dev = GetRegionDev(state, regionId);
        int curLv = dev.LevelOf(kind);
        if (curLv >= MaxBuildingLevel)
            return (false, state, default, $"{region.Name} 的「{Spec(kind).Name}」已升至满级（Lv.{MaxBuildingLevel}）。");

        var active = GetActiveBuilds(state);
        if (active.Any(b => b.RegionId == regionId && b.Kind == kind))
            return (false, state, default, $"{region.Name} 的「{Spec(kind).Name}」已在施工队列中。");

        int maxSlots = GetMaxBuildSlots(state);
        if (active.Length >= maxSlots)
            return (false, state, default, $"全国建设队列已满（{active.Length}/{maxSlots}）。请等待在建工程竣工或先增建工业园区扩容。");

        int targetLv = curLv + 1;
        var cost = ComputeCost(state, kind, targetLv);
        if (available.Goods < cost.Goods)
            return (false, state, cost, $"工业品不足：开工需 {cost.Goods} 件（当前可用 {available.Goods} 件）。");
        if (available.Fuel < cost.Fuel)
            return (false, state, cost, $"燃油不足：开工需 {cost.Fuel} 份（当前可用 {available.Fuel} 份）。");

        var build = new ActiveRegionBuild(
            $"bld_{day}_{regionId}_{kind}_{targetLv}",
            regionId, kind, targetLv, day, cost.Days, 0, cost.Goods, cost.Fuel);
        var nextBuilds = active.Append(build).ToArray();
        var spec = Spec(kind);
        string summary = $"【开工建设】{region.Name} 启动「{spec.Name} Lv.{targetLv}」（投入工业品 {cost.Goods}、燃油 {cost.Fuel}，预计 {cost.Days} 日竣工）。";
        var log = new WorldOperationLog(day, WorldMapEngine.PlayerNationCode, WorldMapEngine.PlayerNationCode,
            regionId, "本土建设", summary, false);
        var nextState = state with
        {
            ActiveRegionBuilds = nextBuilds,
            RecentOps = AppendOp(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return (true, nextState, cost, summary);
    }

    public static (bool Ok, WorldMapState NextState, int RefundGoods, string Message) TryCancelBuild(
        WorldAtlas atlas, WorldMapState state, int day, string buildId)
    {
        var active = GetActiveBuilds(state);
        var target = active.FirstOrDefault(b => b.Id == buildId);
        if (target == null) return (false, state, 0, "未找到对应的在建工程。");

        int refund = target.GoodsSpent / 2;
        var nextBuilds = active.Where(b => b.Id != buildId).ToArray();
        string regName = atlas.FindRegion(target.RegionId)?.Name ?? target.RegionId;
        string summary = $"已中止 {regName} 的「{Spec(target.Kind).Name} Lv.{target.TargetLevel}」，回收工业品 {refund} 件。";
        var log = new WorldOperationLog(day, WorldMapEngine.PlayerNationCode, WorldMapEngine.PlayerNationCode,
            target.RegionId, "中止建设", summary, false);
        var nextState = state with
        {
            ActiveRegionBuilds = nextBuilds,
            RecentOps = AppendOp(state.RecentOps, log)
        };
        return (true, nextState, refund, summary);
    }

    internal static (Dictionary<string, RegionDevelopmentState>? Devs, ActiveRegionBuild[]? Builds, List<WorldOperationLog> CompletedLogs, List<string> CompletedRegionIds)
        AdvanceBuildsOneDay(
            WorldAtlas atlas,
            WorldMapState state,
            Dictionary<string, string> controllers,
            int day)
    {
        var active = state.ActiveRegionBuilds;
        if (active == null || active.Length == 0)
            return (state.RegionDevelopments, state.ActiveRegionBuilds, [], []);

        var devs = state.RegionDevelopments == null
            ? new Dictionary<string, RegionDevelopmentState>(StringComparer.Ordinal)
            : new Dictionary<string, RegionDevelopmentState>(state.RegionDevelopments, StringComparer.Ordinal);
        var remaining = new List<ActiveRegionBuild>();
        var logs = new List<WorldOperationLog>();
        var completedRegions = new List<string>();

        foreach (var b in active)
        {
            if (controllers.GetValueOrDefault(b.RegionId) != WorldMapEngine.PlayerNationCode)
            {
                string lostName = atlas.FindRegion(b.RegionId)?.Name ?? b.RegionId;
                logs.Add(new WorldOperationLog(day, WorldMapEngine.PlayerNationCode, WorldMapEngine.PlayerNationCode,
                    b.RegionId, "建设中止", $"{lostName} 控制权变更，在建「{Spec(b.Kind).Name}」被迫停工。", false));
                continue;
            }

            int nextElapsed = b.DaysElapsed + 1;
            if (nextElapsed >= b.TotalDays)
            {
                var curDev = devs.TryGetValue(b.RegionId, out var existing) ? existing : new RegionDevelopmentState();
                bool discovery = b.Kind == RegionBuildingKind.OilProspecting && !curDev.Prospected;
                devs[b.RegionId] = curDev.WithLevel(b.Kind, Math.Min(MaxBuildingLevel, Math.Max(curDev.LevelOf(b.Kind), b.TargetLevel)), discovery);
                string regName = atlas.FindRegion(b.RegionId)?.Name ?? b.RegionId;
                string extra = discovery ? " " + ProspectingDiscoveryNote(b.RegionId, regName) : "";
                logs.Add(new WorldOperationLog(day, WorldMapEngine.PlayerNationCode, WorldMapEngine.PlayerNationCode,
                    b.RegionId, "建设竣工", $"【竣工投产】{regName}「{Spec(b.Kind).Name} Lv.{b.TargetLevel}」正式并网投产！{extra}", false));
                completedRegions.Add(b.RegionId);
            }
            else
            {
                remaining.Add(b with { DaysElapsed = nextElapsed });
            }
        }

        return (devs.Count > 0 ? devs : null, remaining.Count > 0 ? remaining.ToArray() : null, logs, completedRegions);
    }

    private static WorldOperationLog[] AppendOp(WorldOperationLog[] existing, WorldOperationLog entry)
    {
        const int max = WorldMapEngine.MaxRecentOps;
        if (existing.Length < max) return [.. existing, entry];
        var next = new WorldOperationLog[max];
        Array.Copy(existing, existing.Length - (max - 1), next, 0, max - 1);
        next[max - 1] = entry;
        return next;
    }
}
