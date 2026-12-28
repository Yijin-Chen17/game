namespace Tide.Sim;

public sealed record GrandHistoryEvent(
    int Day,
    DateOnly Date,
    string EraTag,
    string Title,
    string Cause,
    string Impact,
    bool IsAlert = false);

public sealed record GrandYearlyPoint(
    int Year,
    int Day,
    int Fuel,
    int ControlUnits,
    int Treasury,
    int SatisfactionPermille,
    int HouseholdCoveragePct,
    int CoalitionStageIndex);

public sealed record NationalProjectDef(
    string Id,
    string Name,
    string Category,
    string BenefitSummary,
    int GoodsCost,
    int TreasuryCost,
    int DurationDays,
    int AdvisorIndex,
    int ControlCost = 0);

public sealed record NationalProjectBalances(int Goods, int Treasury, int ControlUnits)
{
    public static NationalProjectBalances From(GrandCampaignState state) =>
        new(state.Goods, state.Treasury, state.ControlUnits);
}

public sealed record NationalProjectStartPreview(
    NationalProjectDef? Definition,
    NationalProjectBalances Before,
    NationalProjectBalances? After,
    DateOnly? ExpectedCompletionDate,
    string? RejectionReason,
    bool CompletionRequiresSandbox = false)
{
    public bool CanStart => After != null && RejectionReason == null;
}

public sealed record ActiveNationalProject(
    string Id,
    string Name,
    int StartDay,
    int TotalDays,
    int DaysElapsed)
{
    public int DaysRemaining => Math.Max(0, TotalDays - DaysElapsed);
    public int ProgressPct => TotalDays <= 0 ? 100 : Math.Clamp(DaysElapsed * 100 / TotalDays, 0, 100);
}

public static class NationalProjectCatalog
{
    public const int MaxConcurrentProjects = 2;

    public static readonly NationalProjectDef[] All =
    [
        new("proj_control_line", "精密控制件母机产线", "工业自主",
            "竣工即完成国产替代 · 控制件 +2/日 · 工业品 +8/日", 900, 4000, 90, 1, ControlCost: 18),
        new("proj_elec_rail", "全国电气化干线铁路网", "能源交通",
            "全国燃油基础日耗 −18/日 · 战时调运抗压增强", 1400, 5500, 120, 1, ControlCost: 24),
        new("proj_nw_oil", "西北与东北能源基地扩产", "能源自主",
            "国内自主产油 +32/日 · 显著降低海运封锁风险", 1200, 6000, 150, 1),
        new("proj_deep_ports", "深水枢纽港群扩建", "海运外贸",
            "海运原油与海外回运吞吐 +28/日 · 港务财政 +15/日", 1000, 4500, 100, 2),
        new("proj_urban_grid", "百城电网与民生转岗工程", "社会民生",
            "民生覆盖目标 +6% · 就业目标 +4% · 竣工满意度 +3.0", 800, 5000, 90, 4, ControlCost: 18),
        new("proj_fleet_dock", "现代海空编队综合修造坞", "国防保障",
            "空闲编队整备恢复翻倍 · 军费耗油 −6/日", 1300, 5000, 110, 3)
    ];

    public static NationalProjectDef? Find(string id) =>
        All.FirstOrDefault(p => p.Id == id);

    public static bool IsCivilianInvestment(string id) =>
        id is "proj_control_line" or "proj_elec_rail" or "proj_urban_grid";

    public static string CostSummary(NationalProjectDef def) =>
        $"工业品 {def.GoodsCost:N0} · 财政 {def.TreasuryCost:N0}"
        + (def.ControlCost > 0 ? $" · 控制件 {def.ControlCost:N0}" : "");

    public static string? MissingResources(GrandCampaignState state, NationalProjectDef def)
    {
        var shortages = new List<string>();
        if (state.Goods < def.GoodsCost) shortages.Add($"工业品缺 {def.GoodsCost - state.Goods:N0}");
        if (state.Treasury < def.TreasuryCost) shortages.Add($"财政缺 {def.TreasuryCost - state.Treasury:N0}");
        if (state.ControlUnits < def.ControlCost) shortages.Add($"控制件缺 {def.ControlCost - state.ControlUnits:N0}");
        return shortages.Count == 0 ? null : string.Join(" · ", shortages);
    }
}

public sealed record GrandDayFlow(
    int FuelDelta,
    int ControlDelta,
    int GoodsDelta,
    int TreasuryDelta,
    int MilitaryFuelUpkeep,
    int MaritimeFuelImport,
    int DomesticControlOutput,
    int OverseasOilExtract = 0,
    int OverseasGoodsExtract = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    GrandStorageMovement? Storage = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    GrandCivilEconomyDetails? CivilDetails = null)
{
    // Historic saves without storage reconciliation retain their original displayed estimates.
    [System.Text.Json.Serialization.JsonIgnore]
    public int StoredFuelDelta => Storage?.Fuel ?? FuelDelta;
    [System.Text.Json.Serialization.JsonIgnore]
    public int StoredControlDelta => Storage?.Control ?? ControlDelta;
    [System.Text.Json.Serialization.JsonIgnore]
    public int StoredGoodsDelta => Storage?.Goods ?? GoodsDelta;
    [System.Text.Json.Serialization.JsonIgnore]
    public int StoredTreasuryDelta => Storage?.Treasury ?? TreasuryDelta;
}

/// <summary>Measured inputs used by that settlement, not extra fees or observed district services.
/// Control demand remains aggregate: no verified civilian maintenance share is known.</summary>
public sealed record GrandCivilEconomyDetails(
    int ControlImports, int CombinedControlDemand,
    int RegionalFuelInput, int RegionalGoodsInput, int RegionalGrainInput, int RegionalTreasuryInput,
    int PurchaseAidPlannedExpense, int RetrainingPlannedExpense,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? EmploymentRevenue = null);

public sealed record GrandStorageMovement(int Fuel, int Control, int Goods, int Treasury)
{
    public static int Overflow(int planned, int realized) => Math.Max(0, planned - realized);
    public static int Unmet(int planned, int realized) => Math.Max(0, realized - planned);
}

public sealed record GrandCampaignState(
    bool Active,
    int Day,
    DateOnly Date,
    int Fuel,
    int Grain,
    int Goods,
    int ControlUnits,
    int Treasury,
    int SatisfactionPermille,
    int Trust,
    int Crisis,
    int HouseholdCoveragePct,
    int EmploymentPct,
    int MilitaryReadinessPct,
    int DomesticSubstitutionProgress,
    bool SubstitutionComplete,
    int TotalShortageDays,
    int CoalitionStageIndex,
    string WorldOrderTitle,
    GrandDayFlow LastFlow,
    GrandHistoryEvent[] Chronicle,
    GrandYearlyPoint[] YearlyHistory,
    string[] TriggeredEventIds,
    GrandDecisionPrompt? PendingDecision = null,
    string? CustomOrderOverride = null,
    ActiveNationalProject[]? ActiveProjects = null,
    string[]? CompletedProjectIds = null,
    string[]? CompletedProjects = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string[]? AppliedDecisionChoices = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    GrandCivilDailyLedgerPoint[]? RecentCivilLedger = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    GrandScoreDay[]? RecentScores = null)
{
    public double Satisfaction => SatisfactionPermille / 100.0;
    public bool Reached1949End => Date >= new DateOnly(1949, 12, 31);
    public int CountBuiltNationalProjects() => NationalProjectCatalog.All.Count(def => HasProject(def.Id));
    public bool HasProject(string id) =>
        (CompletedProjectIds != null && CompletedProjectIds.Contains(id, StringComparer.Ordinal))
        || (CompletedProjects != null && CompletedProjects.Contains(id, StringComparer.Ordinal));
    public bool IsProjectActive(string id) => ActiveProjects != null && ActiveProjects.Any(p => p.Id == id);
    public bool HasDecisionChoice(string choiceId) =>
        AppliedDecisionChoices != null && AppliedDecisionChoices.Contains(choiceId, StringComparer.Ordinal);
}

public sealed record GrandProjectSpec(
    string Id,
    string ShortName,
    string Title,
    string EffectSummary,
    int TreasuryCost,
    int GoodsCost,
    int FuelCost,
    int ControlBonus = 0,
    int SubProgressBonus = 0,
    int SatisfactionBonus = 0,
    int TrustBonus = 0,
    bool ClearsSeaBlockade = false);

public static class GrandProjectCatalog
{
    public static readonly GrandProjectSpec[] All =
    [
        new("proj_nw_oil", "西北油田扩产", "西北油田与煤制油扩产工程",
            "永久 +28 油/日（国内稳定供给，不受海封锁制约）",
            TreasuryCost: 12000, GoodsCost: 1200, FuelCost: 0),
        new("proj_uhv_grid", "全国特高压网", "全国特高压电网与电铁提速工程",
            "永久 -16 基础油耗/日 · 满意度 +2.00",
            TreasuryCost: 10000, GoodsCost: 1500, FuelCost: 0, SatisfactionBonus: 200),
        new("proj_control_fab", "母机替代基地", "国产精密母机与控制件基地",
            "立增控制件 +120 · 国产替代进度 +40%",
            TreasuryCost: 14000, GoodsCost: 1000, FuelCost: 0, ControlBonus: 120, SubProgressBonus: 40),
        new("proj_ocean_escort", "舰队破封护航", "远洋舰队破封护航巡航",
            "解除东海/南海海区封锁 · 战备回满 · 信任 +4",
            TreasuryCost: 6000, GoodsCost: 0, FuelCost: 2500, TrustBonus: 4, ClearsSeaBlockade: true)
    ];

    public static GrandProjectSpec Find(string id) =>
        All.SingleOrDefault(p => p.Id == id) ?? throw new ArgumentException($"未知国家工程编号: {id}");
}

/// <summary>
/// Stage 07 (S7-B) Multi-year (1936–1949+ / Sandbox) continuous coupled grand strategy loop.
/// Inherits the exact Day 90 state of the First Telegram campaign and couples East Asia
/// maritime/rail logistics, GDD 04 control-unit supply chains, GDD 02 military upkeep,
/// GDD 03/06 7-nation coalition pressure, GDD 07 livelihood &amp; treasury, and GDD 05 dynamic
/// condition-gated world history into a single deterministic integer daily simulation.
/// </summary>
// These are the actual current long-campaign closing limits, not inferred service capacity.
public static class GrandStockLimits
{
    public const int Fuel = 80000, Goods = 50000, Grain = 30000, Control = 2000, Treasury = 999999;
}

public static class GrandCampaignEngine
{
    public static readonly DateOnly GrandEndDate = new(1949, 12, 31);

    public static GrandCampaignState InitializeFromSession(CampaignSession session, TheaterTopology map)
    {
        var w = session.World;
        var port = w.Stocks.Single(s => s.Id == "S");
        int totalFuel = w.Stocks.Sum(s => s.Fuel);
        int totalGrain = w.Stocks.Sum(s => s.Grain);
        int totalGoods = w.Stocks.Sum(s => s.Goods);
        var dip = DiplomacyEngine.EvaluateSession(session);
        var gov = IndustrySocietyEngine.EvaluateSession(session);

        int initControl = Math.Max(30, gov.Supply.EndStock + 50);
        var (initTreasury, coverage, emp) = CityHandover.From(gov.City);
        var handover = SupplyHandover.At(gov.ActiveSupplyPlan, gov.Supply, w.Day);

        var startDate = w.CurrentDate;
        var initEvent = new GrandHistoryEvent(
            w.Day,
            startDate,
            "1936 Q1 续局",
            "《首季渡峰告捷，现代中国转入长期大战略经略》",
            $"承接第 {w.Day} 日实存（总燃油 {totalFuel:N0}、总工业品 {totalGoods:N0}、满意度 {w.Satisfaction:F2}）。",
            $"当前外事阶梯「{dip.Coalition.StageLabel}」，东亚十五区航路与全国七大电网正式并网运行。");

        var pt = new GrandYearlyPoint(
            startDate.Year, w.Day, totalFuel, initControl, initTreasury,
            (int)Math.Round(w.Satisfaction * 100), coverage, (int)dip.Coalition.Stage);

        return new GrandCampaignState(
            Active: true,
            Day: w.Day,
            Date: startDate,
            Fuel: Math.Max(port.Fuel, totalFuel),
            Grain: totalGrain,
            Goods: totalGoods,
            ControlUnits: initControl,
            Treasury: initTreasury,
            SatisfactionPermille: (int)Math.Round(w.Satisfaction * 100),
            Trust: w.Trust,
            Crisis: w.Crisis,
            HouseholdCoveragePct: coverage,
            EmploymentPct: emp,
            MilitaryReadinessPct: 100,
            DomesticSubstitutionProgress: handover.Progress,
            SubstitutionComplete: handover.Producing,
            // Legacy balance/scoring marker. Use GrandSupplyRecord for elapsed days.
            TotalShortageDays: w.FirstSupplyGap != null ? 1 : 0,
            CoalitionStageIndex: (int)dip.Coalition.Stage,
            WorldOrderTitle: "东亚新局萌芽期",
            LastFlow: new GrandDayFlow(0, 0, 0, 0, 0, 0, 0),
            Chronicle: [initEvent],
            YearlyHistory: [pt],
            TriggeredEventIds: ["init_grand"]);
    }

    public static GrandCampaignState AdvanceDays(
        GrandCampaignState state,
        CampaignSession session,
        TheaterTopology map,
        int days,
        bool stopOnMajorEvent = false,
        Func<int, int, bool, IReadOnlyList<TradeDelivery>, (int Fuel, int Goods, bool MajorEvent, WorldMapState Map)>? settleOperations = null, bool pauseForDecision = false)
    {
        if (!state.Active || days <= 0 || (pauseForDecision && state.PendingDecision != null)) return state;

        var cur = state;
        var tradeMap = session.WorldMap;
        var deliveries = new List<TradeDelivery>();
        bool sandbox = session.StrategyDirective.Mode == VictoryMode.Sandbox;
        var theater = TheaterMapEngine.EvaluateSession(session, map);
        var dip = DiplomacyEngine.EvaluateSession(session);
        var mil = MilitaryEngine.EvaluateSession(session);
        var gov = IndustrySocietyEngine.EvaluateSession(session);

        bool esBlocked = session.TheaterDirective.BlockedZones?.Contains("ES") ?? false;
        bool ssBlocked = session.TheaterDirective.BlockedZones?.Contains("SS") ?? false;
        bool theaterReachable = theater.ActiveRoute.Reachable;
        bool ecGridTight = theater.ChinaGrids.Any(g => g.ZoneId == "EC" && g.EffectiveMargin < 10);
        bool domesticProject = SupplyHandover.At(gov.ActiveSupplyPlan, gov.Supply, session.World.Day).Started;
        bool barterProject = gov.ActiveSupplyPlan.Project == SupplyProjectKind.Trade;
        bool electricRail = session.World.ActiveContract == "rail" || gov.Directive.EffectiveCity.ElectricTransit;
        bool pledgeStance = session.Disclosures.Any(d => d.Stance == DiplomaticStance.Pledge)
            || session.World.Plan.Visit == Visit.Talks;
        bool ruptureStance = session.Disclosures.Any(d => d.Stance == DiplomaticStance.Rupture);

        int fuel = cur.Fuel, grain = cur.Grain, goods = cur.Goods;
        int control = cur.ControlUnits, treasury = cur.Treasury;
        int sat = cur.SatisfactionPermille, trust = cur.Trust, crisis = cur.Crisis;
        int coverage = cur.HouseholdCoveragePct, emp = cur.EmploymentPct, readiness = cur.MilitaryReadinessPct;
        int subProg = cur.DomesticSubstitutionProgress;
        bool subDone = cur.SubstitutionComplete;
        int shortageDays = cur.TotalShortageDays;
        int coalIdx = cur.CoalitionStageIndex;
        string worldOrder = cur.WorldOrderTitle;
        var lastFlow = cur.LastFlow;

        var chronicle = new List<GrandHistoryEvent>(cur.Chronicle);
        var yearly = new List<GrandYearlyPoint>(cur.YearlyHistory);
        var recentScores = new Queue<GrandScoreDay>(GrandSatisfaction.Read(cur) == null ? [] : cur.RecentScores!);
        var recentCivil = new Queue<GrandCivilDailyLedgerPoint>((cur.RecentCivilLedger ?? []).TakeLast(GrandCivilDailyLedger.MaxRetainedDays));
        var triggered = new HashSet<string>(cur.TriggeredEventIds, StringComparer.Ordinal);
        var activeProjects = new List<ActiveNationalProject>(cur.ActiveProjects ?? []);
        var completedProjects = new HashSet<string>(cur.CompletedProjectIds ?? [], StringComparer.Ordinal);
        GrandDecisionPrompt? pendingDecision = cur.PendingDecision;
        string? customOrder = cur.CustomOrderOverride;
        int day = cur.Day;
        var date = cur.Date;

        var completedGrandProjects = new HashSet<string>(cur.CompletedProjects ?? [], StringComparer.Ordinal);
        var appliedChoices = new HashSet<string>(cur.AppliedDecisionChoices ?? [], StringComparer.Ordinal);
        bool hasGrandNwOil = completedGrandProjects.Contains("proj_nw_oil");
        bool hasUhvGrid = completedGrandProjects.Contains("proj_uhv_grid");
        bool hasModernOverseasOil = appliedChoices.Contains("oil_modernize");
        bool hasModernOccupiedGov = appliedChoices.Contains("gov_modern_integrate");
        bool hasFarEastOverlandOil = appliedChoices.Contains("open_far_east_line");
        bool hasFinancialClearing = appliedChoices.Contains("lead_standard") || appliedChoices.Contains("shanghai_clearing");
        int bankDrag = BankClearingTrial.DailyFiscalCost(gov.Bank);
        bool balancedHarvest = gov.Harvest.UnpressedBeans == 0;
        int theaterMaxFlow = theater.NetworkFlow?.TotalMaxCapacity ?? (theaterReachable ? 3500 : 0);
        bool shanghaiPortCongested = theater.MajorPorts.Any(p => p.ZoneId == "EC" && p.Congested);

        var atlas = WorldAtlas.Default;
        int partners = WorldMapEngine.CountTradePartners(tradeMap, dip);
        for (int step = 0; step < days; step++)
        {
            if (!sandbox && date >= GrandEndDate) break;

            day++;
            date = date.AddDays(1);
            int eventsBefore = chronicle.Count;
            int openingScore = sat;
            int openingFuel = fuel, openingControl = control, openingGoods = goods, openingGrain = grain, openingTreasury = treasury;

            // 0. Advance Active National Engineering Projects
            for (int pi = activeProjects.Count - 1; pi >= 0; pi--)
            {
                var ap = activeProjects[pi];
                int nextElapsed = ap.DaysElapsed + 1;
                if (nextElapsed >= ap.TotalDays)
                {
                    activeProjects.RemoveAt(pi);
                    completedProjects.Add(ap.Id);
                    var def = NationalProjectCatalog.Find(ap.Id);
                    if (ap.Id == "proj_control_line")
                    {
                        subProg = 100;
                        subDone = true;
                    }
                    else if (ap.Id == "proj_urban_grid")
                    {
                        coverage = Math.Min(100, coverage + 4);
                        emp = Math.Min(98, emp + 4);
                        sat = Math.Min(9900, sat + 300);
                    }
                    AddEvent($"proj_done_{ap.Id}", $"{date.Year} 国家工程", $"《国家工程竣工：{ap.Name}》",
                        $"历经 {ap.TotalDays} 日建设，「{ap.Name}」正式并网投产。",
                        def?.BenefitSummary ?? "国家综合工业与保障能力获得永久提升。", false);
                }
                else
                {
                    activeProjects[pi] = ap with { DaysElapsed = nextElapsed };
                }
            }

            bool hasCtrlProj = completedProjects.Contains("proj_control_line");
            bool hasRailProj = completedProjects.Contains("proj_elec_rail");
            bool hasOilProj = completedProjects.Contains("proj_nw_oil");
            bool hasPortProj = completedProjects.Contains("proj_deep_ports");
            bool hasUrbanProj = completedProjects.Contains("proj_urban_grid");
            bool hasDockProj = completedProjects.Contains("proj_fleet_dock");

            // 1. Supply Chain & Domestic Substitution Progress (GDD 04)
            if (!subDone)
            {
                int progressStep = domesticProject ? 2 : 1;
                if (day % 3 == 0) subProg = Math.Min(100, subProg + progressStep);
                if (subProg >= 100)
                {
                    subDone = true;
                    AddEvent("sub_complete", $"{date.Year} 工业自主", "《精密控制件国产替代全线达产，现代工业脱离旧世界断供威胁》",
                        "华东与华中母机产线完成全周期验证，国产控制件产能稳定释放。",
                        "每日控制件供给提升，现代机车与舰船大修周期恢复正常。");
                }
            }

            // 2. Coupled Daily Resource Flows (East Asia 15-Zone + WorldMap Captures + Regional Builds + Policy/Focus/Era + Active Trade Deals)
            var (overseasOil, overseasGoods, capturedForeign, controlsOverseasOil) =
                EvaluateOverseasYield(atlas, tradeMap, esBlocked, ssBlocked, hasPortProj, hasModernOverseasOil);
            var devBonus = RegionDevelopmentEngine.EvaluateNationalBonus(atlas, tradeMap);
            var polMods = NationalPolicyEngine.EvaluateModifiers(tradeMap);
            deliveries.Clear();
            var tradeFlow = WorldMapEngine.EvaluateDailyTradeFlow(atlas, tradeMap, esBlocked && ssBlocked,
                goods, GrandStockLimits.Fuel - fuel, GrandStockLimits.Grain - grain, deliveries);
            int tradeFuelIn = tradeFlow.FuelIn, tradeGrainIn = tradeFlow.GrainIn;
            int tradeGoodsOut = tradeFlow.GoodsOut, tradeTreasuryIn = tradeFlow.TreasuryIn;
            int worldCoalitionCount = tradeMap?.CoalitionMembers?.Length ?? 0;
            int worldAtWarCount = tradeMap != null ? WorldMapEngine.GetAtWarNations(tradeMap).Length : 0;

            int coalitionPenaltyPct = coalIdx >= (int)CoalitionStage.TradeRestrictions ? 42
                : coalIdx >= (int)CoalitionStage.CommonNote ? 16 : 0;

            int baseSeaImport = (ssBlocked || !theaterReachable) ? 0
                : esBlocked ? (theaterMaxFlow < 2000 ? Math.Max(18, 62 * theaterMaxFlow / 2000) : 62)
                : 96;              // Direct Borneo -> East China Sea -> Shanghai tanker flow
            if (hasPortProj && baseSeaImport > 0) baseSeaImport += 28;
            else if (shanghaiPortCongested && !esBlocked && baseSeaImport > 10) baseSeaImport -= 4;
            int overlandOilBonus = hasFarEastOverlandOil ? 14 : 0;
            int seaFuelImport = baseSeaImport * (100 - coalitionPenaltyPct) / 100 + overlandOilBonus + tradeFuelIn;

            // Domestic refining + Northwest/Daqing energy expansion + Regional Oil/Power development + Policy/Focus/Era
            int yearsElapsed = Math.Max(0, date.Year - 1936);
            int domesticFuel = Math.Max(0, 52 + Math.Min(117, yearsElapsed * 9) + (subDone ? 20 : 0) + (hasOilProj ? 32 : hasGrandNwOil ? 28 : 0) + devBonus.DailyFuel + polMods.DailyFuelBonus);

            int yearDemandGrowth = Math.Min(91, yearsElapsed * (electricRail ? 5 : 7));
            int baseFuelDemand = Math.Max(30, (electricRail ? 98 : 118) + yearDemandGrowth + (ecGridTight ? 6 : 0) - (hasRailProj ? 18 : 0) - (hasUhvGrid ? 16 : 0) - polMods.DailyFuelSaving);
            int milMobilized = coalIdx >= (int)CoalitionStage.TradeRestrictions || esBlocked || ssBlocked || capturedForeign > 0 || worldAtWarCount > 0 ? 1 : 0;
            int garrisonFuel = hasModernOccupiedGov ? capturedForeign * 3 : capturedForeign * 6;
            int garrisonGoods = hasModernOccupiedGov ? capturedForeign : capturedForeign * 2;
            int milFuel = Math.Max(4, (milMobilized == 1 ? 30 : 14) + garrisonFuel - (hasDockProj ? 6 : 0));
            int milGoods = (milMobilized == 1 ? 14 : 4) + garrisonGoods;

            int fuelDelta = domesticFuel + seaFuelImport + overseasOil - baseFuelDemand - milFuel;
            // T16: an exactly fulfilled request may leave an empty warehouse.
            bool fuelShort = fuel + fuelDelta < 0;
            fuel = Math.Clamp(fuel + fuelDelta, 0, GrandStockLimits.Fuel);
            if (fuelShort) shortageDays++;

            // Completing domestic substitution (7/d) sustains even 1942+ mobilized defense demand (4+2+1=7/d)
            int domControlOut = (subDone ? 7 : (domesticProject ? 4 : 2)) + (hasCtrlProj ? 2 : 0);
            int tradeControlIn = barterProject && coalIdx < (int)CoalitionStage.TradeRestrictions && !ssBlocked ? 2 : 0;
            int controlDemand = 4 + (milMobilized == 1 ? 2 : 0) + (date.Year >= 1942 ? 1 : 0);
            int controlDelta = domControlOut + tradeControlIn - controlDemand;
            bool controlShort = control + controlDelta < 0;
            control = Math.Clamp(control + controlDelta, 0, GrandStockLimits.Control);

            int goodsOut = Math.Max(8, (controlShort ? 32 : 50) + Math.Min(36, yearsElapsed * 3) + (hasCtrlProj ? 8 : 0) + overseasGoods + devBonus.DailyGoods + polMods.DailyGoodsDelta);
            // A partner adds demand, subject to production and domestic commitments.
            int goodsExport = Math.Min(Math.Min(goodsOut / 2, partners * 5), Math.Max(0, goods + goodsOut - milGoods - 16 - tradeGoodsOut));
            int goodsDelta = goodsOut - goodsExport - milGoods - 16 - tradeGoodsOut;
            goods = Math.Clamp(goods + goodsDelta, 0, GrandStockLimits.Goods);

            var orders = settleOperations?.Invoke(fuel, goods, hasDockProj, deliveries) ?? default;
            if (orders.Map != null)
            {
                tradeMap = orders.Map;
                partners = WorldMapEngine.CountTradePartners(orders.Map, dip);
            }
            fuel -= orders.Fuel;
            goods -= orders.Goods;
            milFuel += orders.Fuel;
            fuelDelta -= orders.Fuel;
            goodsDelta -= orders.Goods;

            int grainDelta = (balancedHarvest ? 24 : 22) + devBonus.DailyGrain + tradeGrainIn + polMods.DailyGrainBonus - 18;
            grain = Math.Clamp(grain + grainDelta, 0, GrandStockLimits.Grain);

            // Urban completions have already affected employment. Weekly gains apply after tax.
            int taxableEmployment = emp;
            int employmentRevenue = (taxableEmployment - 50) * 2;
            int taxRev = 148 + goodsExport * 4 + employmentRevenue + (subDone ? 12 : 0) + (hasPortProj ? 15 : 0) + (hasFinancialClearing ? 24 : 0) + devBonus.DailyTreasury + tradeTreasuryIn + polMods.DailyTreasuryBonus;
            int modernUpkeep = Math.Min(65, yearsElapsed * 5);
            var (aidSpend, retrainingSpend) = CityPolicyComparison.DailyPlan(gov.Directive.EffectiveCity);
            int welfareSpend = aidSpend + retrainingSpend;
            int govSpend = 112 + modernUpkeep + welfareSpend + milMobilized * 34 + bankDrag;
            int treasuryDelta = taxRev - govSpend;
            treasury = Math.Clamp(treasury + treasuryDelta, 0, GrandStockLimits.Treasury);

            lastFlow = new GrandDayFlow(fuelDelta, controlDelta, goodsDelta, treasuryDelta, milFuel, seaFuelImport, domControlOut, overseasOil, overseasGoods,
                new GrandStorageMovement(fuel - openingFuel, control - openingControl, goods - openingGoods, treasury - openingTreasury),
                new GrandCivilEconomyDetails(tradeControlIn, controlDemand, devBonus.DailyFuel, devBonus.DailyGoods,
                    devBonus.DailyGrain, devBonus.DailyTreasury, aidSpend, retrainingSpend, employmentRevenue));

            int afterWorks = sat;
            int? weeklyTarget = null;
            // 3. Weekly Livelihood, Military Readiness & Diplomatic Evolution
            if (day % 7 == 0)
            {
                if (fuelShort || controlShort)
                {
                    coverage = Math.Max(45, coverage - 3);
                    readiness = Math.Max(40, readiness - (controlShort ? 4 : 2));
                    sat = Math.Max(1500, sat - 45);
                }
                else
                {
                    var targets = WeeklyLivelihoodTargets.For(gov.Directive.EffectiveCity, hasUrbanProj);
                    if (coverage < targets.Coverage) coverage++;
                    if (targets.Employment is int targetEmp && emp < targetEmp) emp++;
                    if (readiness < 100 && goods > 500) readiness = Math.Min(100, readiness + (hasDockProj ? 4 : 2));

                    int baseEqSat = coverage >= 95 ? 9550 : coverage >= 84 ? 8550 : 7200;
                    int eqSat = Math.Clamp(baseEqSat - Math.Max(0, crisis - 20) * 18 - coalIdx * 130, 2800, 9750);
                    weeklyTarget = eqSat;
                    if (sat < eqSat) sat = Math.Min(eqSat, sat + 10);
                    else if (sat > eqSat) sat = Math.Max(eqSat, sat - 8);
                }

                // Couple WorldMap frontline readiness & active wars into Grand Campaign state
                if (tradeMap != null)
                {
                    var liveForms = WorldMapEngine.GetFormations(tradeMap);
                    int avgFormReady = (int)Math.Round(liveForms.Average(WorldMapEngine.Readiness));
                    if (avgFormReady < readiness) readiness = Math.Max(40, (readiness * 2 + avgFormReady) / 3);
                    if (worldAtWarCount > 0)
                    {
                        crisis = Math.Min(100, crisis + 1);
                        if (worldCoalitionCount >= 3 && coalIdx < (int)CoalitionStage.DefensePact) coalIdx++;
                    }
                }

                // Coalition drift based on player's active stance, trust, and military deterrence
                if (ruptureStance)
                {
                    crisis = Math.Min(100, crisis + 1);
                    if (crisis >= 65 && coalIdx < (int)CoalitionStage.DefensePact) coalIdx++;
                }
                else if (pledgeStance && trust >= 55 && !esBlocked && worldAtWarCount == 0)
                {
                    if (crisis > 15) crisis--;
                    if (crisis <= 30 && coalIdx > (int)CoalitionStage.InformationSharing) coalIdx--;
                }
            }

            // 4. Condition-Gated Dynamic Historical Milestones & Autonomous World AI Chronicle (1936–1949)
            EvaluateDynamicMilestones(date, day, coalIdx, esBlocked, subDone, pledgeStance, mil.TenDayWargame.HeldCount,
                partners, triggered, customOrder, ref worldOrder, AddEvent);
            bool majorChronicleAdded = chronicle.Count > eventsBefore;
            EvaluateWorldAiBackgroundEvents(date, coalIdx, pledgeStance, partners, capturedForeign, triggered, AddEvent);

            // 5. Stage 07 (S7-C) Interactive Multi-Year Crises & Autonomous 7-Nation AI Proposals
            bool newPromptArrived = false;
            if (pendingDecision == null)
            {
                var prompt = GrandDecisionCatalog.TryGeneratePrompt(
                    date, day, coalIdx, crisis, esBlocked, subDone, partners, triggered,
                    capturedForeign, controlsOverseasOil, worldCoalitionCount);
                if (prompt != null)
                {
                    triggered.Add(prompt.Id);
                    pendingDecision = prompt;
                    newPromptArrived = true;
                }
            }

            // Capture the actual finished day before a later player command. No replay of
            // historical dates, and no post-command overwrite. Bounded rolling window.
            if (recentScores.Count == 7) recentScores.Dequeue();
            recentScores.Enqueue(new(day, openingScore, afterWorks, sat, weeklyTarget,
                day % 7 == 0 && fuelShort, day % 7 == 0 && controlShort));
            var movement = lastFlow.Storage!;
            recentCivil.Enqueue(new GrandCivilDailyLedgerPoint(day, date, fuel, goods, grain, control, treasury, sat,
                fuelDelta, movement.Fuel, goodsDelta, movement.Goods, grainDelta, grain - openingGrain,
                controlDelta, movement.Control, treasuryDelta, movement.Treasury, domControlOut, tradeControlIn, controlDemand,
                new(coverage, taxableEmployment, emp, employmentRevenue, aidSpend, retrainingSpend)));
            if (recentCivil.Count > GrandCivilDailyLedger.MaxRetainedDays) recentCivil.Dequeue();

            // Record annual snapshot on Dec 31
            if (date.Month == 12 && date.Day == 31)
            {
                yearly.Add(new GrandYearlyPoint(
                    date.Year, day, fuel, control, treasury, sat, coverage, coalIdx));
            }

            if ((pauseForDecision && newPromptArrived) ||
                (stopOnMajorEvent && (orders.MajorEvent || majorChronicleAdded || newPromptArrived)))
                break;
        }

        // Ensure final point is reflected if we reached 1949-12-31
        if (date >= GrandEndDate && !triggered.Contains("era_1949"))
        {
            string finalOrder = !string.IsNullOrWhiteSpace(customOrder)
                ? customOrder!
                : coalIdx >= (int)CoalitionStage.TradeRestrictions
                    ? "多强武装对峙格局"
                    : partners >= 4 && subDone
                        ? "现代工业共同体秩序"
                        : "东亚和平多极世界";
            worldOrder = finalOrder;
            chronicle.Add(new GrandHistoryEvent(
                day, date, "1949 时代总评",
                $"《十四年潮汐落幕：世界步入「{finalOrder}」》",
                $"历经 {day:N0} 日连续治理：满意度 {sat / 100.0:F2}、民生覆盖 {coverage}%、总燃油 {fuel:N0}、控制件 {control:N0}。",
                sandbox
                    ? "当前处于完全自由沙盒模式，世界将继续跨入 1950 年代无限演化。"
                    : "已抵达 1949 年底阶段里程碑；可查看六维国家愿景终评，或随时切换沙盒继续 1950+。"));
            triggered.Add("era_1949");
        }

        return new GrandCampaignState(
            Active: true,
            Day: day,
            Date: date,
            Fuel: fuel,
            Grain: grain,
            Goods: goods,
            ControlUnits: control,
            Treasury: treasury,
            SatisfactionPermille: sat,
            Trust: trust,
            Crisis: crisis,
            HouseholdCoveragePct: coverage,
            EmploymentPct: emp,
            MilitaryReadinessPct: readiness,
            DomesticSubstitutionProgress: subProg,
            SubstitutionComplete: subDone,
            TotalShortageDays: shortageDays,
            CoalitionStageIndex: coalIdx,
            WorldOrderTitle: worldOrder,
            LastFlow: lastFlow,
            Chronicle: chronicle.ToArray(),
            YearlyHistory: yearly.ToArray(),
            TriggeredEventIds: triggered.Order(StringComparer.Ordinal).ToArray(),
            PendingDecision: pendingDecision,
            CustomOrderOverride: customOrder,
            ActiveProjects: activeProjects.ToArray(),
            CompletedProjectIds: completedProjects.Order(StringComparer.Ordinal).ToArray(),
            CompletedProjects: completedGrandProjects.Order(StringComparer.Ordinal).ToArray(),
            AppliedDecisionChoices: appliedChoices.Count > 0 ? appliedChoices.Order(StringComparer.Ordinal).ToArray() : null,
            RecentCivilLedger: recentCivil.Count > 0 ? recentCivil.ToArray() : null,
            RecentScores: recentScores.Count > 0 ? recentScores.ToArray() : null);

        void AddEvent(string id, string era, string title, string cause, string impact, bool isAlert = false)
        {
            if (!triggered.Add(id)) return;
            chronicle.Add(new GrandHistoryEvent(day, date, era, title, cause, impact, isAlert));
        }
    }

    public static (GrandCampaignState State, GrandProjectSpec Project) ApplyProject(GrandCampaignState state, string projectId)
    {
        var proj = GrandProjectCatalog.Find(projectId);
        var done = new HashSet<string>(state.CompletedProjects ?? [], StringComparer.Ordinal);
        if (state.IsProjectActive(proj.Id))
            throw new InvalidOperationException($"工程《{proj.Title}》已在施工中。");
        if (state.HasProject(proj.Id))
            throw new InvalidOperationException($"国家工程《{proj.Title}》已建成投产，无需重复建设。");
        if (state.Treasury < proj.TreasuryCost)
            throw new InvalidOperationException($"财政不足（需 {proj.TreasuryCost:N0}，现存 {state.Treasury:N0}）。");
        if (state.Goods < proj.GoodsCost)
            throw new InvalidOperationException($"工业品不足（需 {proj.GoodsCost:N0} 件，现存 {state.Goods:N0} 件）。");
        if (state.Fuel < proj.FuelCost)
            throw new InvalidOperationException($"燃油不足（需 {proj.FuelCost:N0} 份，现存 {state.Fuel:N0} 份）。");

        done.Add(proj.Id);
        int nextSub = Math.Min(100, state.DomesticSubstitutionProgress + proj.SubProgressBonus);
        bool nextSubDone = state.SubstitutionComplete || nextSub >= 100;
        var entry = new GrandHistoryEvent(
            state.Day,
            state.Date,
            $"{state.Date.Year} 国家工程",
            $"《{proj.Title}竣工投产》",
            $"投入财政 {proj.TreasuryCost:N0} · 工业品 {proj.GoodsCost:N0} · 燃油 {proj.FuelCost:N0}。",
            $"永久实效：{proj.EffectSummary}",
            IsAlert: false);

        var nextState = state with
        {
            Treasury = state.Treasury - proj.TreasuryCost,
            Goods = state.Goods - proj.GoodsCost,
            Fuel = state.Fuel - proj.FuelCost,
            ControlUnits = Math.Clamp(state.ControlUnits + proj.ControlBonus, 0, GrandStockLimits.Control),
            DomesticSubstitutionProgress = nextSub,
            SubstitutionComplete = nextSubDone,
            SatisfactionPermille = Math.Clamp(state.SatisfactionPermille + proj.SatisfactionBonus, 1500, 9900),
            Trust = Math.Clamp(state.Trust + proj.TrustBonus, 0, 100),
            MilitaryReadinessPct = proj.ClearsSeaBlockade ? 100 : state.MilitaryReadinessPct,
            CompletedProjects = done.Order(StringComparer.Ordinal).ToArray(),
            Chronicle = state.Chronicle.Append(entry).ToArray()
        };
        return (nextState, proj);
    }

    public static NationalProjectStartPreview PreviewNationalProject(
        GrandCampaignState state, string projectId, bool allowAfter1949 = true)
    {
        var def = NationalProjectCatalog.Find(projectId);
        var before = NationalProjectBalances.From(state);
        NationalProjectStartPreview Reject(string reason) => new(def, before, null, null, reason);
        if (!state.Active)
            return Reject("请先进入 1936–1949 大战略阶段后再立项国家工程。");
        if (!allowAfter1949 && state.Reached1949End)
            return Reject("已到达 1949 年底，切入沙盒后可继续建设。");
        if (def == null)
            return Reject($"未知国家工程编号：{projectId}");
        if (state.HasProject(projectId))
            return Reject($"「{def.Name}」已竣工投产，无需重复立项。");
        if (state.IsProjectActive(projectId))
            return Reject($"「{def.Name}」已在施工队列中。");
        if ((state.ActiveProjects?.Length ?? 0) >= NationalProjectCatalog.MaxConcurrentProjects)
            return Reject($"同时施工的国家工程已达上限（{NationalProjectCatalog.MaxConcurrentProjects}/{NationalProjectCatalog.MaxConcurrentProjects}）。");
        if (NationalProjectCatalog.MissingResources(state, def) is { } missing)
            return Reject($"立项「{def.Name}」资源不足：{missing}。");

        var after = new NationalProjectBalances(before.Goods - def.GoodsCost,
            before.Treasury - def.TreasuryCost, before.ControlUnits - def.ControlCost);
        var completion = state.Date.AddDays(def.DurationDays);
        return new(def, before, after, completion, null,
            !allowAfter1949 && completion > GrandEndDate);
    }

    public static (bool Ok, GrandCampaignState NextState, string Message) StartNationalProject(
        GrandCampaignState state, string projectId, bool allowAfter1949 = true)
    {
        var preview = PreviewNationalProject(state, projectId, allowAfter1949);
        if (!preview.CanStart)
            return (false, state, preview.RejectionReason!);
        var def = preview.Definition!;
        var active = state.ActiveProjects ?? [];
        var after = preview.After!;
        var nextActive = active.Append(new ActiveNationalProject(def.Id, def.Name, state.Day, def.DurationDays, 0)).ToArray();
        var log = new GrandHistoryEvent(
            state.Day, state.Date, $"{state.Date.Year} 工程立项",
            $"《开工建设：{def.Name}》",
            $"拨付 {NationalProjectCatalog.CostSummary(def)}，预计工期 {def.DurationDays} 日。",
            def.BenefitSummary, false);
        var next = state with
        {
            Goods = after.Goods,
            Treasury = after.Treasury,
            ControlUnits = after.ControlUnits,
            ActiveProjects = nextActive,
            Chronicle = state.Chronicle.Append(log).ToArray()
        };
        return (true, next, $"已开工建设「{def.Name}」（工期 {def.DurationDays} 日）。");
    }

    public static (int OverseasOil, int OverseasGoods, int CapturedForeignCount, bool ControlsOverseasOil) EvaluateOverseasYield(
        WorldAtlas atlas, WorldMapState? worldMap, bool esBlocked, bool ssBlocked, bool hasDeepPorts, bool hasModernizedOil = false)
    {
        if (worldMap == null) return (0, 0, 0, false);
        int oil = 0, goods = 0, foreignCount = 0;
        bool hasOilZone = false;
        foreach (var r in atlas.Regions)
        {
            if (r.OwnerCode == WorldMapEngine.PlayerNationCode) continue;
            if (!worldMap.RegionControllers.TryGetValue(r.Id, out var ctrl) || ctrl != WorldMapEngine.PlayerNationCode)
                continue;
            foreignCount++;
            bool isMaritime = r.Id is "DEI_OIL" or "PER_GULF" or "SEA_IND" or "JPN_HOME" or "AUS_DOM" or "GBR_HOME" or "USA_WEST" or "USA_EAST";
            int seaFactorPct = !isMaritime ? 100 : ssBlocked ? 15 : esBlocked ? 65 : 100;
            if (hasDeepPorts && seaFactorPct >= 65) seaFactorPct = Math.Min(120, seaFactorPct + 20);
            bool pacified = WorldMapEngine.GetRegionCompliance(atlas, worldMap, r.Id) >= 80;
            if (r.OilYield > 0)
            {
                if (r.Id is "DEI_OIL" or "PER_GULF" or "SEA_IND") hasOilZone = true;
                int zoneOil = Math.Max(1, r.OilYield * seaFactorPct / 100);
                if (hasModernizedOil) zoneOil = zoneOil * 125 / 100;
                if (pacified) zoneOil = zoneOil * 125 / 100;
                oil += zoneOil;
            }
            if (r.IndustryYield > 0)
            {
                int zoneGoods = Math.Max(1, r.IndustryYield * seaFactorPct / 400);
                if (pacified) zoneGoods = zoneGoods * 125 / 100;
                goods += zoneGoods;
            }
        }
        return (oil, goods, foreignCount, hasOilZone);
    }

    public static GrandCampaignState ApplyDisclosureEffect(GrandCampaignState state, DisclosurePlan disclosure)
    {
        int trustDelta = disclosure.Stance switch
        {
            DiplomaticStance.Pledge => 5,
            DiplomaticStance.Neutral => 1,
            DiplomaticStance.Exclusion => -4,
            DiplomaticStance.Rupture => -10,
            _ => 0
        };
        int crisisDelta = disclosure.Stance switch
        {
            DiplomaticStance.Pledge => -5,
            DiplomaticStance.Neutral => 0,
            DiplomaticStance.Exclusion => 6,
            DiplomaticStance.Rupture => 12,
            _ => 0
        };
        if (disclosure.Content == DisclosureContent.Fleet) crisisDelta += 4;
        int coalDelta = disclosure.Stance == DiplomaticStance.Pledge && state.CoalitionStageIndex > 1 ? -1
            : disclosure.Stance == DiplomaticStance.Rupture && state.CoalitionStageIndex < 5 ? 1 : 0;

        return state with
        {
            Trust = Math.Clamp(state.Trust + trustDelta, 0, 100),
            Crisis = Math.Clamp(state.Crisis + crisisDelta, 0, 100),
            CoalitionStageIndex = Math.Clamp(state.CoalitionStageIndex + coalDelta, 0, 7)
        };
    }

    private static void EvaluateWorldAiBackgroundEvents(
        DateOnly date, int coalIdx, bool pledgeStance, int partners, int capturedForeign,
        HashSet<string> triggered, Action<string, string, string, string, string, bool> add)
    {
        if (date >= new DateOnly(1936, 7, 18) && !triggered.Contains("ai_spain_1936"))
        {
            add("ai_spain_1936", "1936 欧洲局势", "《伊比利亚内战爆发，德意英法在西欧展开代理人博弈》",
                "欧洲旧秩序张力持续发酵，各国军工采购向重型装备倾斜。",
                partners >= 3 ? "英法德商团同步加大对华民用机床与钢材询单。" : "地中海航运保费上浮，外贸商船转向东亚稳定口岸。", false);
        }
        if (date >= new DateOnly(1938, 7, 29) && !triggered.Contains("ai_far_east_1938"))
        {
            string title = capturedForeign > 0
                ? "《苏联远东军区与日本海军同步转入高度战备》"
                : "《远东边境格局重构：苏日放弃常规陆军试探》";
            add("ai_far_east_1938", "1938 远东动态", title,
                capturedForeign > 0
                    ? "我方在海外战区的军事行动引发北疆与西太列强连锁增兵。"
                    : "现代中国坐镇东北与华北，原历史张鼓峰类边境摩擦失去触发条件。",
                capturedForeign > 0 ? "周边军事动员压力抬升，需注意补给与换防节奏。" : "东北亚陆地边境总体平稳，工业走廊持续满产。", capturedForeign > 0);
        }
        if (date >= new DateOnly(1940, 6, 22) && !triggered.Contains("ai_europe_1940"))
        {
            bool peacefulEurope = pledgeStance && coalIdx <= (int)CoalitionStage.CommonNote && partners >= 4;
            add("ai_europe_1940", "1940 欧陆转折",
                peacefulEurope ? "《中欧多边经济条约签署，西欧暂时避免全面闪击战》" : "《欧陆战火重燃，西欧工业中心转入全面战时体制》",
                peacefulEurope ? "东亚和平稳定与前期外交通报延缓了欧洲军备竞赛的失控步伐。" : "全球列强阵营分裂加速，殖民地与海上航线进入战时管制。",
                peacefulEurope ? "欧亚贸易与工业标准对接进入窗口期。" : "海外原料价格剧烈波动，国产能源与控制件成为关键底牌。", !peacefulEurope);
        }
        if (date >= new DateOnly(1943, 2, 2) && !triggered.Contains("ai_global_1943"))
        {
            add("ai_global_1943", "1943 全球格局", "《全球技术扩散显现：多国仿制现代电气化铁路与通信网》",
                "穿越七年后，首批与中国建交并采购成套设备的国家开始出现产业代际跃升。",
                "世界整体工业产能抬升，国际竞争正从旧式炮舰转向能源、电网与标准体系。", false);
        }
    }

    public static (GrandCampaignState NextState, GrandChoice AppliedChoice) ResolveDecision(
        GrandCampaignState state, string choiceId)
    {
        if (state.PendingDecision is not { } prompt)
            throw new InvalidOperationException("当前没有待批复的多年度危机或外事提案。");
        var choice = prompt.Choices.SingleOrDefault(c => c.Id == choiceId)
            ?? throw new ArgumentException($"未知的决策选项 {choiceId}");

        int nextFuel = Math.Clamp(state.Fuel + choice.FuelDelta, 0, GrandStockLimits.Fuel);
        int nextGoods = Math.Clamp(state.Goods + choice.GoodsDelta, 0, GrandStockLimits.Goods);
        int nextCtrl = Math.Clamp(state.ControlUnits + choice.ControlDelta, 0, GrandStockLimits.Control);
        int nextTreas = Math.Clamp(state.Treasury + choice.TreasuryDelta, 0, GrandStockLimits.Treasury);
        int nextTrust = Math.Clamp(state.Trust + choice.TrustDelta, 0, 100);
        int nextCrisis = Math.Clamp(state.Crisis + choice.CrisisDelta, 0, 100);
        int nextCoal = Math.Clamp(state.CoalitionStageIndex + choice.CoalitionDelta, 0, 7);
        int nextSat = Math.Clamp(state.SatisfactionPermille + choice.SatisfactionDelta, 1500, 9900);
        string nextOrder = !string.IsNullOrWhiteSpace(choice.WorldOrderOverride)
            ? choice.WorldOrderOverride! : state.WorldOrderTitle;
        string? customOrder = !string.IsNullOrWhiteSpace(choice.WorldOrderOverride)
            ? choice.WorldOrderOverride : state.CustomOrderOverride;

        var entry = new GrandHistoryEvent(
            state.Day,
            state.Date,
            $"{state.Date.Year} 国家拍板",
            $"《批复：{prompt.Title.Trim('《', '》')} → {choice.Title}》",
            $"发起方：{prompt.InitiatorName}。",
            $"实效：{choice.Consequence}",
            IsAlert: choice.CrisisDelta > 0 || choice.EnableEastSeaBlockade);

        var nextChronicle = state.Chronicle.Append(entry).ToArray();
        var nextChoices = new HashSet<string>(state.AppliedDecisionChoices ?? [], StringComparer.Ordinal) { choice.Id };
        var nextState = state with
        {
            Fuel = nextFuel,
            Goods = nextGoods,
            ControlUnits = nextCtrl,
            Treasury = nextTreas,
            Trust = nextTrust,
            Crisis = nextCrisis,
            CoalitionStageIndex = nextCoal,
            SatisfactionPermille = nextSat,
            WorldOrderTitle = nextOrder,
            CustomOrderOverride = customOrder,
            Chronicle = nextChronicle,
            PendingDecision = null,
            AppliedDecisionChoices = nextChoices.Order(StringComparer.Ordinal).ToArray()
        };
        return (nextState, choice);
    }

    private static void EvaluateDynamicMilestones(
        DateOnly date, int day, int coalIdx, bool esBlocked, bool subDone, bool pledge,
        int theatersHeld, int tradePartners, HashSet<string> triggered, string? customOrder, ref string worldOrder,
        Action<string, string, string, string, string, bool> add)
    {
        if (date >= new DateOnly(1937, 7, 7) && !triggered.Contains("hist_1937"))
        {
            if (coalIdx <= (int)CoalitionStage.JointProposal && !esBlocked)
            {
                if (string.IsNullOrWhiteSpace(customOrder)) worldOrder = "东亚威慑和平期";
                add("hist_1937", "1937 东亚改道", "《原卢沟桥节点消解：东亚转入经贸与技术对话》",
                    "现代国防体系与克制公开策略改变了周边战略评估，旧战局未在华北爆发。",
                    "华北与东北工业走廊保持完整，东亚提前避开全面陆战。", false);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(customOrder)) worldOrder = "东海紧张对峙期";
                add("hist_1937", "1937 东海危机", "《东亚海空对峙升级，周边列强试探海上封锁》",
                    "高强度军事暴露或东海封锁引发多国联动施压。",
                    $"我军三战区推演守住 {theatersHeld}/3，南洋油运改经华南珠三角陆海联运。", true);
            }
        }

        if (date >= new DateOnly(1938, 9, 30) && !triggered.Contains("hist_1938"))
        {
            if (pledge && tradePartners >= 3)
            {
                add("hist_1938", "1938 欧洲蝴蝶效应", "《英法未受东亚牵制，中欧条约谈判延缓欧陆全面摊牌》",
                    "东亚局势可控释放了英国外交议席，欧洲主要国家转向多边条约复审。",
                    "全球大宗原料与机床贸易窗口延续，欧亚商路保持畅通。", false);
            }
            else
            {
                add("hist_1938", "1938 欧洲危机", "《中欧领土危机急剧升温，英法加速重整军备》",
                    "跨地区议程挤占与高警戒态势削弱了欧洲多边约束机制。",
                    "欧美军工原料需求暴涨，国际航运保费与油价承压。", true);
            }
        }

        if (date >= new DateOnly(1939, 9, 1) && !triggered.Contains("hist_1939"))
        {
            if (coalIdx >= (int)CoalitionStage.TradeRestrictions)
            {
                if (string.IsNullOrWhiteSpace(customOrder)) worldOrder = "多极阵营封锁期";
                add("hist_1939", "1939 国际重组", "《欧亚摩擦叠加，多国工业贸易进入集团化壁垒》",
                    "多国联合限制叠加欧洲紧张局势，全球自由贸易体系分裂。",
                    subDone ? "国产替代产线已提前达产，中国核心工业未受致命冲击。" : "进口控制件承压，急需加快国内替代产线建设。", true);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(customOrder)) worldOrder = "现代工业扩散期";
                add("hist_1939", "1939 工业辐射", "《现代铁路与电网标准开始向周边国家输出》",
                    $"已有 {tradePartners} 国与中国建立工业商贸合作，和平发展路线显现红利。",
                    "财政税收与工业产能稳步爬坡，世界工业化进程提前数十年。", false);
            }
        }

        if (date >= new DateOnly(1941, 12, 7) && !triggered.Contains("hist_1941"))
        {
            if (!esBlocked && coalIdx <= (int)CoalitionStage.CommonNote)
            {
                add("hist_1941", "1941 太平洋平稳", "《太平洋航道避开全面封锁，南洋能源供应稳定》",
                    "现代中国在西太平洋的威慑力与互惠通航承诺化解了能源抢夺冲动。",
                    "东亚与东南亚港口吞吐量创下新高。", false);
            }
            else
            {
                add("hist_1941", "1941 太平洋海运危机", "《西太平洋航道摩擦爆发，能源运输全面转入护航体制》",
                    "列强对现代海空力量的忌惮与航道封锁触发远洋紧张。",
                    "西北能源东调与华南陆海通道成为国家保供生命线。", true);
            }
        }

        if (date >= new DateOnly(1945, 9, 2) && !triggered.Contains("hist_1945"))
        {
            string eraOrder = subDone && coalIdx <= (int)CoalitionStage.CommonNote
                ? "以现代工业为核心的多边秩序"
                : "多极竞争与技术扩散时代";
            if (string.IsNullOrWhiteSpace(customOrder)) worldOrder = eraOrder;
            add("hist_1945", "1945 秩序重塑", $"《穿越第十年：世界提前迈入「{(string.IsNullOrWhiteSpace(customOrder) ? eraOrder : customOrder)}」》",
                "九年多跨时代技术、能源与外交博弈已彻底改写原时间线格局。",
                "各国开始围绕现代电网、通信与工业标准展开长期竞合。", false);
        }
    }
}
