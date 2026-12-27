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

public sealed record GrandDayFlow(
    int FuelDelta,
    int ControlDelta,
    int GoodsDelta,
    int TreasuryDelta,
    int MilitaryFuelUpkeep,
    int MaritimeFuelImport,
    int DomesticControlOutput);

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
    string[]? CompletedProjects = null)
{
    public double Satisfaction => SatisfactionPermille / 100.0;
    public bool Reached1949End => Date >= new DateOnly(1949, 12, 31);
    public bool HasProject(string id) => CompletedProjects?.Contains(id, StringComparer.Ordinal) ?? false;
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
        int initTreasury = Math.Max(8000, gov.City.RemainingCash + 15000);
        int coverage = Math.Clamp(gov.City.Sold * 100 / 9000, 60, 100);
        int emp = Math.Clamp(gov.City.EndPaidJobs * 100 / 80, 50, 100);
        bool subDone = gov.ActiveSupplyPlan.Project == SupplyProjectKind.Domestic && w.Day >= 61;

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
            DomesticSubstitutionProgress: subDone ? 100 : (gov.ActiveSupplyPlan.Project == SupplyProjectKind.Domestic ? 65 : 20),
            SubstitutionComplete: subDone,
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
        bool stopOnMajorEvent = false)
    {
        if (!state.Active || days <= 0) return state;

        var cur = state;
        bool sandbox = session.StrategyDirective.Mode == VictoryMode.Sandbox;
        var theater = TheaterMapEngine.EvaluateSession(session, map);
        var dip = DiplomacyEngine.EvaluateSession(session);
        var mil = MilitaryEngine.EvaluateSession(session);
        var gov = IndustrySocietyEngine.EvaluateSession(session);

        bool esBlocked = session.TheaterDirective.BlockedZones?.Contains("ES") ?? false;
        bool ssBlocked = session.TheaterDirective.BlockedZones?.Contains("SS") ?? false;
        bool theaterReachable = theater.ActiveRoute.Reachable;
        bool ecGridTight = theater.ChinaGrids.Any(g => g.ZoneId == "EC" && g.EffectiveMargin < 10);
        bool domesticProject = gov.ActiveSupplyPlan.Project == SupplyProjectKind.Domestic;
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
        var triggered = new HashSet<string>(cur.TriggeredEventIds, StringComparer.Ordinal);
        GrandDecisionPrompt? pendingDecision = cur.PendingDecision;
        string? customOrder = cur.CustomOrderOverride;
        int day = cur.Day;
        var date = cur.Date;

        var completedProjects = new HashSet<string>(cur.CompletedProjects ?? [], StringComparer.Ordinal);
        bool hasNwOil = completedProjects.Contains("proj_nw_oil");
        bool hasUhvGrid = completedProjects.Contains("proj_uhv_grid");

        for (int step = 0; step < days; step++)
        {
            if (!sandbox && date >= GrandEndDate) break;

            day++;
            date = date.AddDays(1);
            int eventsBefore = chronicle.Count;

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

            // 2. Coupled Daily Resource Flows (East Asia 15-Zone + Diplomacy + Military + Industry)
            int coalitionPenaltyPct = coalIdx >= (int)CoalitionStage.TradeRestrictions ? 42
                : coalIdx >= (int)CoalitionStage.CommonNote ? 16 : 0;

            int baseSeaImport = (ssBlocked || !theaterReachable) ? 0
                : esBlocked ? 62   // Detour via South China Sea -> Pearl River Delta -> inland rail!
                : 96;              // Direct Borneo -> East China Sea -> Shanghai tanker flow
            int seaFuelImport = baseSeaImport * (100 - coalitionPenaltyPct) / 100;

            // Domestic refining + Northwest/Daqing energy expansion vs progressive multi-year industrial/civil demand
            int yearsElapsed = Math.Max(0, date.Year - 1936);
            int domesticFuel = 52 + Math.Min(117, yearsElapsed * 9) + (subDone ? 20 : 0) + (hasNwOil ? 28 : 0);

            int yearDemandGrowth = Math.Min(91, yearsElapsed * (electricRail ? 5 : 7));
            int baseFuelDemand = Math.Max(40, (electricRail ? 98 : 118) + yearDemandGrowth + (ecGridTight ? 6 : 0) - (hasUhvGrid ? 16 : 0));
            int milMobilized = coalIdx >= (int)CoalitionStage.TradeRestrictions || esBlocked || ssBlocked ? 1 : 0;
            int milFuel = milMobilized == 1 ? 30 : 14;
            int milGoods = milMobilized == 1 ? 14 : 4;

            int fuelDelta = domesticFuel + seaFuelImport - baseFuelDemand - milFuel;
            fuel = Math.Clamp(fuel + fuelDelta, 0, 80000);
            bool fuelShort = fuel == 0 && fuelDelta < 0;
            if (fuelShort) shortageDays++;

            // Completing domestic substitution (7/d) sustains even 1942+ mobilized defense demand (4+2+1=7/d)
            int domControlOut = subDone ? 7 : (domesticProject ? 4 : 2);
            int tradeControlIn = barterProject && coalIdx < (int)CoalitionStage.TradeRestrictions && !ssBlocked ? 2 : 0;
            int controlDemand = 4 + (milMobilized == 1 ? 2 : 0) + (date.Year >= 1942 ? 1 : 0);
            int controlDelta = domControlOut + tradeControlIn - controlDemand;
            control = Math.Clamp(control + controlDelta, 0, 2000);

            int goodsOut = (control > 0 ? 50 : 32) + Math.Min(36, yearsElapsed * 3);
            int goodsExport = Math.Min(goodsOut / 2, dip.TradePartnersCount * 5);
            int goodsDelta = goodsOut - goodsExport - milGoods - 16;
            goods = Math.Clamp(goods + goodsDelta, 0, 50000);

            grain = Math.Clamp(grain + 22 - 18, 0, 30000);

            int taxRev = 148 + goodsExport * 4 + (emp - 50) * 2 + (subDone ? 12 : 0);
            int modernUpkeep = Math.Min(65, yearsElapsed * 5);
            int welfareSpend = (gov.Directive.EffectiveCity.PurchaseAid ? 34 : 0)
                + (gov.Directive.EffectiveCity.JobRetraining ? 14 : 0);
            int govSpend = 112 + modernUpkeep + welfareSpend + milMobilized * 34;
            int treasuryDelta = taxRev - govSpend;
            treasury = Math.Clamp(treasury + treasuryDelta, 0, 999999);

            lastFlow = new GrandDayFlow(fuelDelta, controlDelta, goodsDelta, treasuryDelta, milFuel, seaFuelImport, domControlOut);

            // 3. Weekly Livelihood, Military Readiness & Diplomatic Evolution
            if (day % 7 == 0)
            {
                if (fuelShort || control == 0)
                {
                    coverage = Math.Max(45, coverage - 3);
                    readiness = Math.Max(40, readiness - (control == 0 ? 4 : 2));
                    sat = Math.Max(1500, sat - 45);
                }
                else
                {
                    int targetCov = gov.Directive.EffectiveCity.JobRetraining && gov.Directive.EffectiveCity.PurchaseAid ? 98 : 84;
                    if (coverage < targetCov) coverage = Math.Min(targetCov, coverage + 1);
                    if (emp < 94 && gov.Directive.EffectiveCity.JobRetraining) emp = Math.Min(94, emp + 1);
                    if (readiness < 100 && goods > 500) readiness = Math.Min(100, readiness + 2);

                    int baseEqSat = coverage >= 95 ? 9550 : coverage >= 84 ? 8550 : 7200;
                    int eqSat = Math.Clamp(baseEqSat - Math.Max(0, crisis - 20) * 18 - coalIdx * 130, 2800, 9750);
                    if (sat < eqSat) sat = Math.Min(eqSat, sat + 10);
                    else if (sat > eqSat) sat = Math.Max(eqSat, sat - 8);
                }

                // Coalition drift based on player's active stance, trust, and military deterrence
                if (ruptureStance)
                {
                    crisis = Math.Min(100, crisis + 1);
                    if (crisis >= 65 && coalIdx < (int)CoalitionStage.DefensePact) coalIdx++;
                }
                else if (pledgeStance && trust >= 55 && !esBlocked)
                {
                    if (crisis > 15) crisis--;
                    if (crisis <= 30 && coalIdx > (int)CoalitionStage.InformationSharing) coalIdx--;
                }
            }

            // 4. Condition-Gated Dynamic Historical Milestones (1936–1949, never hardcoded outcomes!)
            EvaluateDynamicMilestones(date, day, coalIdx, esBlocked, subDone, pledgeStance, mil.TenDayWargame.HeldCount,
                dip.TradePartnersCount, triggered, customOrder, ref worldOrder, AddEvent);

            // 5. Stage 07 (S7-C) Interactive Multi-Year Crises & Autonomous 7-Nation AI Proposals
            bool newPromptArrived = false;
            if (pendingDecision == null)
            {
                var prompt = GrandDecisionCatalog.TryGeneratePrompt(
                    date, day, coalIdx, crisis, esBlocked, subDone, dip.TradePartnersCount, triggered);
                if (prompt != null)
                {
                    triggered.Add(prompt.Id);
                    pendingDecision = prompt;
                    newPromptArrived = true;
                }
            }

            // Record annual snapshot on Dec 31
            if (date.Month == 12 && date.Day == 31)
            {
                yearly.Add(new GrandYearlyPoint(
                    date.Year, day, fuel, control, treasury, sat, coverage, coalIdx));
            }

            if (stopOnMajorEvent && (chronicle.Count > eventsBefore || newPromptArrived))
                break;
        }

        // Ensure final point is reflected if we reached 1949-12-31
        if (date >= GrandEndDate && !triggered.Contains("era_1949"))
        {
            string finalOrder = !string.IsNullOrWhiteSpace(customOrder)
                ? customOrder!
                : coalIdx >= (int)CoalitionStage.TradeRestrictions
                    ? "多强武装对峙格局"
                    : dip.TradePartnersCount >= 4 && subDone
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
            CompletedProjects: completedProjects.Order(StringComparer.Ordinal).ToArray());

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
        if (done.Contains(proj.Id))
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
            ControlUnits = Math.Clamp(state.ControlUnits + proj.ControlBonus, 0, 2000),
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

    public static (GrandCampaignState NextState, GrandChoice AppliedChoice) ResolveDecision(
        GrandCampaignState state, string choiceId)
    {
        if (state.PendingDecision is not { } prompt)
            throw new InvalidOperationException("当前没有待批复的多年度危机或外事提案。");
        var choice = prompt.Choices.SingleOrDefault(c => c.Id == choiceId)
            ?? throw new ArgumentException($"未知的决策选项 {choiceId}");

        int nextFuel = Math.Clamp(state.Fuel + choice.FuelDelta, 0, 80000);
        int nextGoods = Math.Clamp(state.Goods + choice.GoodsDelta, 0, 50000);
        int nextCtrl = Math.Clamp(state.ControlUnits + choice.ControlDelta, 0, 2000);
        int nextTreas = Math.Clamp(state.Treasury + choice.TreasuryDelta, 0, 999999);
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
            PendingDecision = null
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
