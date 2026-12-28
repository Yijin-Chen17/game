namespace Tide.Sim;

public enum EventArtKind { Port, Train }

public sealed record EventOption(
    string Id,
    string Title,
    string ActionVerb,
    string Summary,
    string PreviewText,
    CommandEnvelope? Command,
    bool Enabled = true,
    string? DisabledReason = null);

public sealed record ScenarioEvent(
    string Id,
    int TargetDay,
    DateOnly TargetDate,
    string Sender,
    string Serial,
    string Stamp,
    string LocationCaption,
    string Title,
    string Body,
    int AdvisorIndex,
    string AdvisorName,
    string AdvisorRole,
    string AdvisorNote,
    EventArtKind Art,
    EventOption[] Options,
    bool CanOpenWorkbench = false,
    bool AdvancesDayOnConfirm = true);

public enum VoteStance { Support, Reserve, Oppose, HardBlock }

public sealed record MinisterVote(
    int Index,
    string Name,
    string Role,
    VoteStance Stance,
    string Reason,
    string EvidenceTag);

public sealed record DeliberationProposal(string Id, string Title, string Subtitle);

public sealed record CabinetDeliberation(
    string ProposalId,
    string Title,
    string ChairSummary,
    string SplitSuggestion,
    MinisterVote[] Votes,
    int SupportCount,
    int RequiredVotes,
    string[] HardConflicts,
    bool CanEnact,
    CommandEnvelope? Command,
    bool AlreadyActive = false,
    int ExecutionDay = 0)
{
    /// <summary>True when the proposal passes deliberation, has no hard conflicts, and is not already the active policy.</summary>
    public bool CanSubmit => CanEnact && !AlreadyActive;
}

public sealed record NewsClipping(
    int Day,
    DateOnly Date,
    string PaperName,
    string Headline,
    string Subhead,
    bool IsAlert = false);

public sealed record ChronicleEntry(
    int Day,
    DateOnly Date,
    string Category,
    string Title,
    string Detail,
    bool IsWarning = false,
    int? RetryCheckpointDay = null);

public sealed record EpilogueReport(
    bool Won,
    string Headline,
    string VerdictStamp,
    int? SuppliedDays,
    int TotalDays,
    int FirstSupplyGapDay,
    int TotalFuelGap,
    int PlantedFuel,
    int SowingDemand,
    int SowingPercent,
    int EndPortFuel,
    int EndFarmFuel,
    decimal FinalSatisfaction,
    int FinalTrust,
    int FinalCrisis,
    string[] CausalFindings,
    string[] LegacyCarryOvers,
    string? PromisedFutureNote,
    int? RecommendedRetryDay,
    string RecommendedRetryLabel,
    string BaizeAdvice,
    ChronicleEntry[] Chronicle);

/// <summary>
/// Pure-C# narrative event generator, causal chronicle builder, and Day 90 epilogue reviewer
/// for the 90-day "First Telegram" scenario (GDD 01 §6, GDD 09 §9).
/// All texts, locks, previews, and headlines strictly reflect real CampaignSession state.
/// </summary>
public static class ScenarioEvents
{
    public static int[] DecisionDays(Scenario scenario)
    {
        var r = scenario.Rules;
        return [1, 7, 15, r.ContractDay, r.SailDay, r.RescueDay, r.ReserveDay];
    }

    /// <summary>
    /// Returns the next pending interactive decision or reactive crisis/milestone briefing.
    /// Reactive alerts fire once per condition and do not advance an extra day on confirm.
    /// </summary>
    public static ScenarioEvent? GetPendingDecision(CampaignSession session)
    {
        if (session.World.Complete || session.InContinuation) return null;
        var s = session.Scenario;
        var w = session.World;
        var r = s.Rules;

        // 1. Reactive urgent events (fire immediately once triggered, AdvancesDayOnConfirm = false)
        if (w.FirstFuelGap is int fg && fg == w.Day && !session.IsEventIdResolved("evt_shortage_alert"))
            return BuildShortageAlert(session, fg);

        if (w.Council is { RecoveredDay: null } council && !session.IsEventIdResolved(council.Id()))
            return BuildSupplyCouncil(session, council);

        if (w.Crisis >= r.CrisisThreshold && w.Day >= 7 && w.Day < r.SailDay && !session.IsEventIdResolved("evt_crisis_note"))
            return BuildCrisisPressureEvent(session);

        if (w.ActiveContract == "rail" && w.Day == r.SailDay + 3 && !session.IsEventIdResolved("evt_rail_brief"))
            return BuildRailBriefing(session);

        if (w.ActiveContract is "small" or "port")
        {
            int arrDay = s.Deal(w.ActiveContract).Arrival.DayNumber - s.Start.DayNumber + 1;
            if (w.Day == arrDay && !session.IsEventIdResolved("evt_arrival"))
                return BuildArrivalBriefing(session, arrDay);
        }

        if (w.Day == r.SowDay && !session.IsEventIdResolved("evt_sowing_result"))
            return BuildSowingResultBriefing(session);

        // 2. Scheduled pre-decision telegrams (fire right before execution day)
        int nextDay = w.Day + 1;
        if (!DecisionDays(s).Contains(nextDay)) return null;
        if (session.IsEventResolved(nextDay)) return null;
        return BuildDecisionEvent(session, nextDay);
    }

    public static ScenarioEvent? BuildDecisionEvent(CampaignSession session, int targetDay)
    {
        var s = session.Scenario;
        var w = session.World;
        var r = s.Rules;
        DateOnly date = s.Start.AddDays(targetDay - 1);
        RequestId DraftId(int seq) => new(session.BranchId, $"evt-d{targetDay}", seq);

        if (targetDay == 1)
        {
            return new ScenarioEvent(
                "evt_telegram", 1, date,
                "上海港务来电", "沪港 001", "急电",
                $"黄浦江口  /  {date:yyyy 年 M 月 d 日}",
                "第一封回电",
                "清晨，一艘陌生的客轮请求领港。船长说，昨夜地图上还没有这些高楼。他想知道，眼前的城市是否仍叫上海。",
                2, "青鸟", "外交事务主管",
                "两种安排都能接回全部旅客。让船长进港并接受采访，外界会更早确认这里的变化并提升信任，但也会立即抬升东亚关注度。",
                EventArtKind.Port,
                [
                    new("interview", "允许进港，接受采访", "发送进港许可",
                        "供应方信任 +10   ·   东亚危机 +5   ·   形成公开目击报道",
                        $"预览：信任 {w.Trust} → {w.Trust + 10}   ·   危机 {w.Crisis} → {w.Crisis + 5}",
                        CommandEnvelope.Telegram(DraftId(1), true, "第一封回电：允许进港采访")),
                    new("shuttle", "外港接驳，先安置旅客", "安排外港接驳",
                        "供应方信任不变   ·   东亚危机不变   ·   仅作内部安置",
                        $"预览：信任维持 {w.Trust}   ·   危机维持 {w.Crisis}",
                        CommandEnvelope.Telegram(DraftId(2), false, "第一封回电：外港接驳"))
                ]);
        }

        if (targetDay == 7)
        {
            int demoCrisis = w.Plan.Interview ? 20 : 25;
            string demoNote = w.Plan.Interview
                ? "已有元旦目击报道缓冲，东亚危机 +20"
                : "外界此前未见实证，突发威慑致东亚危机 +25";
            return new ScenarioEvent(
                "evt_visit", 7, date,
                "外交事务司", "外字 007", "密电",
                $"上海外滩  /  {date:yyyy 年 M 月 d 日}",
                "首次外事接触",
                "周边各国领事馆与商社发来紧急照会，要求核实上海与华东地区一夜之间的异象。内阁需决定首次正式回应姿态。",
                2, "青鸟", "外交事务主管",
                $"当前供应方信任 {w.Trust}、东亚危机 {w.Crisis}。若计划在月底签约「快速小单」，信任须达到 {r.SmallTrust} 以上；危机超过 {r.CrisisThreshold} 将大幅推高护航耗油。",
                EventArtKind.Port,
                [
                    new("observers", "开放有限观察团", "核发观察团许可",
                        "供应方信任 +5   ·   东亚危机 −5   ·   利好贸易互信",
                        $"预览：信任 {w.Trust} → {w.Trust + 5}   ·   危机 {w.Crisis} → {w.Crisis - 5}",
                        CommandEnvelope.DiplomaticVisit(DraftId(1), Visit.Observers, "开放观察团")),
                    new("talks", "提出互不侵犯谈判", "发出谈判照会",
                        "供应方信任不变   ·   东亚危机 −10   ·   缓和周边戒心",
                        $"预览：信任维持 {w.Trust}   ·   危机 {w.Crisis} → {w.Crisis - 10}",
                        CommandEnvelope.DiplomaticVisit(DraftId(2), Visit.Talks, "互不侵犯谈判")),
                    new("demo", "公开海空实力演示", "下达海空展示令",
                        $"供应方信任不变   ·   {demoNote}",
                        $"预览：信任维持 {w.Trust}   ·   危机 {w.Crisis} → {w.Crisis + demoCrisis}",
                        CommandEnvelope.DiplomaticVisit(DraftId(3), Visit.Demonstration, "公开实力演示"))
                ]);
        }

        if (targetDay == 15)
        {
            int factoryGoods = w.Stocks.Single(x => x.Id == "F").Goods;
            return new ScenarioEvent(
                "evt_supply_audit", 15, date,
                "国家工业与民生联席", "工民 015", "专报",
                $"江淮工业区 / 沿海口岸  /  {date:yyyy 年 M 月 d 日}",
                "全球断供清查与内需稳价",
                $"穿越满两周，境外原供应链彻底中断，沿海外贸厂停单待转，江淮工厂已累计工业品 {factoryGoods:N0} 件。内阁需明确近期产销与对外核验重心。",
                1, "精卫", "工业建设主管",
                $"若月初选择了外港接驳，此刻信任为 {w.Trust}（签约快速小单需 {r.SmallTrust}）。向来华商社开放民用仓库有限核验可稳步补足信任，也能切换电网优先级备战月底合同。",
                EventArtKind.Train,
                [
                    new("civil_steady", "稳住内需与春耕农机备件", "批复稳供保民生",
                        "维持现行铁路优先电网   ·   不新增外交暴露   ·   确保春耕准备就绪",
                        $"预览：维持信任 {w.Trust}、危机 {w.Crisis} 与现行供电策略",
                        null),
                    new("trade_verify", "开放沿海民用仓库有限核验", "核发商社查验单",
                        "供应方信任 +5   ·   东亚危机不变   ·   有助达标月底快速小单门槛",
                        $"预览：信任 {w.Trust} → {Math.Min(100, w.Trust + 5)}   ·   危机维持 {w.Crisis}",
                        CommandEnvelope.Diplomacy(DraftId(1), 5, 0, "沿海民用仓库有限核验")),
                    new("factory_push", "切换「江淮工厂优先」供电保产出", "批准工厂优先供电",
                        "若遇限电优先保工业品制造   ·   为月底 2,000 件基建合同托底",
                        "预览：更新每日电网策略为「江淮工厂优先」",
                        CommandEnvelope.Policy(DraftId(2), session.ActivePolicy with { FactoryFirst = true }, "切工厂优先供电"))
                ],
                CanOpenWorkbench: true);
        }

        if (targetDay == r.ContractDay)
        {
            int goods = w.Stocks.Single(x => x.Id == "F").Goods;
            var portDeal = s.Deal("port");
            var railDeal = s.Deal("rail");
            var smallDeal = s.Deal("small");
            bool canPort = goods >= portDeal.Price;
            bool canRail = goods >= railDeal.Price;
            bool canSmallTrust = w.Trust >= r.SmallTrust;
            bool canSmallGoods = goods >= smallDeal.Price;

            return new ScenarioEvent(
                "evt_contract", r.ContractDay, date,
                "工业建设与外贸联席", "经字 030", "急件",
                $"江淮工业区  /  {date:yyyy 年 M 月 d 日}",
                "首份设备与供油合同",
                $"江淮工厂当前库存工业品 {goods:N0} 件。必须选定一项设备投向：扩建海外油港换取二月底大宗油船，改造国内电气化铁路压低长期日耗，或以快速小单提前周转。",
                1, "精卫", "工业建设主管",
                $"上海港目前余油 {w.Stocks.Single(x => x.Id == "S").Fuel:N0} 份。注意：铁路方案的海外油船 4 月 30 日才到港，落在首季试玩之后，但 2 月 1 日起即可省油三分之一。",
                EventArtKind.Train,
                [
                    new("port", "签署海外油港扩建合同", "签署油港扩建合同",
                        $"支付工业品 {portDeal.Price:N0} 件   ·   {portDeal.Arrival:M月d日}晚到港（留港 {r.RegularCargo:N0} / 护航 {r.EscortCargo:N0} 份）",
                        $"预览：工厂余货 {goods - portDeal.Price:N0} 件   ·   首季内大宗到油",
                        CommandEnvelope.Contract(DraftId(1), "port", "签署油港扩建合同"),
                        Enabled: canPort,
                        DisabledReason: canPort ? null : $"工厂工业品不足 {portDeal.Price:N0} 件"),
                    new("rail", "投入国内铁路电气化改造", "批准铁路电气化",
                        $"支付工业品 {railDeal.Price:N0} 件   ·   2月1日起主干节油   ·   油船 {railDeal.Arrival:M月d日}（本期之后）",
                        $"预览：工厂余货 {goods - railDeal.Price:N0} 件   ·   基础月耗 3,000 → 2,000",
                        CommandEnvelope.Contract(DraftId(2), "rail", "批准铁路电气化"),
                        Enabled: canRail,
                        DisabledReason: canRail ? null : $"工厂工业品不足 {railDeal.Price:N0} 件"),
                    new("small", "签订快速燃油小单", "签订快速小单",
                        $"需信任 ≥ {r.SmallTrust}，支付工业品 {smallDeal.Price:N0} 件   ·   {smallDeal.Arrival:M月d日}晚到港 {r.RegularCargo:N0} 份（固定留港）",
                        $"预览：工厂余货 {goods - smallDeal.Price:N0} 件   ·   保留舰队与 1,000 设备",
                        CommandEnvelope.Contract(DraftId(3), "small", "签订快速燃油小单"),
                        Enabled: canSmallTrust && canSmallGoods,
                        DisabledReason: !canSmallTrust ? $"供应方信任 {w.Trust} 低于门槛 {r.SmallTrust}" : !canSmallGoods ? $"工业品不足 {smallDeal.Price:N0} 件" : null)
                ],
                CanOpenWorkbench: true);
        }

        if (targetDay == r.SailDay)
        {
            int portFree = w.Stocks.Single(x => x.Id == "S").Fuel - w.Stocks.Single(x => x.Id == "S").Held;
            int fee = w.Crisis >= r.CrisisThreshold ? r.CrisisFee : r.EscortFee;
            string contractId = w.ActiveContract ?? w.Plan.Contract;
            bool isSmall = contractId == "small";
            bool hasFuel = portFree >= fee;
            bool ready = WorldMapEngine.CanDispatchFleet(session.WorldMap, "S1", r.SailDay);
            var arrival = w.ExpectedArrival ?? s.Deal(contractId).Arrival;
            string contractTitle = contractId switch { "port" => "海外油港扩建", "rail" => "国内铁路电气化", _ => "快速小单" };

            return new ScenarioEvent(
                "evt_escort", r.SailDay, date,
                "国防事务部", "军字 032", "急电",
                $"东海舰队司令部  /  {date:yyyy 年 M 月 d 日}",
                "油船启航与护航抉择",
                $"「{contractTitle}」合同油船今日启航，预计 {arrival:M月d日}晚抵港。请决定是否派出主力舰队全程护航。",
                3, "白虎", "国防事务主管",
                $"当前东亚危机 {w.Crisis}，护航需从上海港一次性预付 {fee:N0} 份燃油（现可调拨 {portFree:N0} 份）。舰队出航将持续占用至 {arrival:M月d日}晚，期间无法执行近海机动任务。",
                EventArtKind.Port,
                [
                    new("escort", $"派舰队护航（预付 {fee:N0} 份油）", "下达护航出航令",
                        $"到港货量升至 {r.EscortCargo:N0} 份   ·   舰队占用至 {arrival:M月d日}晚",
                        $"预览：上海港扣油 {fee:N0} 份   ·   预计到货 {r.EscortCargo:N0} 份",
                        CommandEnvelope.Escort(DraftId(1), true, "派舰队护航油船"),
                        Enabled: !isSmall && hasFuel && ready,
                        DisabledReason: isSmall ? "快速小单固定留港，不配护航" : !ready ? "S1 正在作战或整备，无法护航" : !hasFuel ? $"可调拨油 {portFree:N0} 不足护航费 {fee:N0}" : null),
                    new("stay", ready ? "舰队留港待命" : "油船常规启航", "批准常规海运",
                        $"零护航耗油   ·   到港货量 {r.RegularCargo:N0} 份",
                        $"预览：保留 {fee:N0} 份港油   ·   预计到货 {r.RegularCargo:N0} 份",
                        CommandEnvelope.Escort(DraftId(2), false, "舰队留港待命"))
                ],
                CanOpenWorkbench: true);
        }

        if (targetDay == r.RescueDay)
        {
            bool onEscort = r.RescueDay <= w.FleetBusyThrough;
            bool fleetBusy = onEscort || !WorldMapEngine.CanDispatchFleet(session.WorldMap, "S2", r.RescueDay);
            DateOnly returnDate = s.Start.AddDays(Math.Max(0, w.FleetBusyThrough - 1));
            return new ScenarioEvent(
                "evt_rescue", r.RescueDay, date,
                "东海海事救助中心", "救字 041", "急电",
                $"长江口外海  /  {date:yyyy 年 M 月 d 日}",
                "近海客轮遇险求援",
                "一艘满载旅客与侨民的客轮在近海浓雾中主机失灵并进水，发出紧急求救信号。海况恶化，须立刻决定搜救力量。",
                3, "白虎", "国防事务主管",
                onEscort
                    ? $"硬冲突提示：主力舰队正在执行 SEA-01 护航任务，预计 {returnDate:M月d日}晚（第 {w.FleetBusyThrough} 日）方能返港，今日无法抽调。只能改派民船接力。"
                    : fleetBusy ? "S2 远洋驱逐支队正在作战或整备，无法出动。请组织民船接力施救。"
                    : "远洋驱逐支队目前待命，可立即出动全速救援，预计后天晚间返港，所需油料已纳入常规预算，可显著提振全国民心。",
                EventArtKind.Port,
                [
                    new("navy", "派遣待命舰队火速救援", "下达舰队救援令",
                        "全部旅客迅速脱险   ·   2月12日晚返港   ·   民生满意度 +2.00",
                        $"预览：民生满意度 {w.Satisfaction:F2} → {Math.Min(100m, w.Satisfaction + 2m):F2}",
                        CommandEnvelope.Rescue(DraftId(1), true, "舰队近海救援"),
                        Enabled: !fleetBusy,
                        DisabledReason: onEscort ? $"舰队护航占用中（至第 {w.FleetBusyThrough} 日返港）" : fleetBusy ? "S2 无法出动" : null),
                    new("civil", "组织近海民船接力施救", "启动民船接力",
                        "稳妥接回全部旅客   ·   不占用主力舰队档期   ·   满意度不变",
                        $"预览：民生满意度维持 {w.Satisfaction:F2}",
                        CommandEnvelope.Rescue(DraftId(2), false, "民船接力救援"))
                ]);
        }

        if (targetDay == r.ReserveDay)
        {
            var port = w.Stocks.Single(x => x.Id == "S");
            int freeFuel = port.Fuel - port.Held;
            int half = r.FarmDemand / 2;
            return new ScenarioEvent(
                "evt_sowing", r.ReserveDay, date,
                "农业与民生事务部", "农字 061", "急件",
                $"上海港 / 内陆农区  /  {date:yyyy 年 M 月 d 日}",
                "春耕油车发运指令",
                $"D{r.SowDay} 晨农区需 {r.FarmDemand:N0} 份燃油。晚间卸货次晨可用。\n主干线双向每日共用 {s.Edge("S", "A").Capacity:N0} 份载量。",
                4, "应龙", "农业与民生主管",
                $"上海港自由燃油 {freeFuel:N0}，农区已存 {w.Stocks.Single(x => x.Id == "A").Fuel:N0}。以下推演保持现有线路与调度，暂不执行后续应急解冻。",
                EventArtKind.Train,
                [
                    new("full_direct", $"目标 {r.FarmDemand:N0} 份 · 主干直达", "确认春耕优先发车",
                        "优先确保春耕预留，检查基础交通缺口。", "核对发车与卸货。",
                        CommandEnvelope.Sowing(DraftId(1), r.FarmDemand, false, 0, "全额春耕优先")),
                    new("half_balance", $"目标 {half:N0} 份 · 减半预留", "确认减半预留发车",
                        "保留更多自由库存用于基础交通。", "核对农区已有燃油与本次补给。",
                        CommandEnvelope.Sowing(DraftId(2), half, false, 0, "减半预留保交通")),
                    new("grain_first", $"目标 {r.FarmDemand:N0} 份 · 优先加运 1,000 份粮", "确认加运粮食排班",
                        "与反向粮车共用主干线。", "核对挤占的车次和晚到量。",
                        CommandEnvelope.Sowing(DraftId(3), r.FarmDemand, false, 1000, "优先加运粮食"))
                ], CanOpenWorkbench: true);
        }

        return null;
    }

    public static ChronicleEntry[] BuildChronicle(CampaignSession session)
    {
        var s = session.Scenario;
        var w = session.World;
        var r = s.Rules;
        var list = new List<ChronicleEntry>();

        DateOnly D(int day) => s.Start.AddDays(Math.Max(0, day - 1));

        if (w.Day >= 1)
        {
            list.Add(new(1, D(1), "外电", "第一封回电",
                w.Plan.Interview ? "允许陌生客轮进港并接受采访（信任 +10，危机 +5，形成公开报道）" : "安排外港接驳旅客（信任与危机未变）",
                RetryCheckpointDay: 0));
        }

        if (w.Day >= 7)
        {
            string visitDesc = w.Plan.Visit switch
            {
                Visit.Observers => "开放有限观察团（信任 +5，危机 −5）",
                Visit.Talks => "发起互不侵犯谈判（危机 −10）",
                _ => $"公开海空实力演示（危机 +{(w.Plan.Interview ? 20 : 25)}）"
            };
            list.Add(new(7, D(7), "外交", "首次外事接触", visitDesc, IsWarning: w.Plan.Visit == Visit.Demonstration, RetryCheckpointDay: 6));
        }

        if (w.Day >= r.ContractDay)
        {
            string cDesc = w.ActiveContract switch
            {
                "port" => "签署海外油港扩建合同（支出工业品 2,000，预计 2月29日晚到港）",
                "rail" => "批准国内铁路电气化方案（支出工业品 2,000，2月1日起节油，4月30日到港）",
                "small" => "签订快速小单（支出工业品 1,000，预计 2月15日晚到港 2,000 份）",
                _ => "未能满足合同门槛或设备不足，未签署海外合同"
            };
            list.Add(new(r.ContractDay, D(r.ContractDay), "基建", "设备与供油合同", cDesc,
                IsWarning: w.ActiveContract == null, RetryCheckpointDay: r.ContractDay - 1));
        }

        if (w.Day >= r.SailDay && w.ActiveContract != null)
        {
            bool escorted = w.FleetBusyThrough > 0 && !w.Rescued;
            int cargo = escorted ? r.EscortCargo : r.RegularCargo;
            string eDesc = escorted
                ? $"舰队出航护航 SEA-01（货量 {cargo:N0} 份，舰队占用至第 {w.FleetBusyThrough} 日）"
                : $"未派护航，常规海运启航（货量 {cargo:N0} 份）";
            list.Add(new(r.SailDay, D(r.SailDay), "国防", "油船启航", eDesc, RetryCheckpointDay: r.SailDay - 1));
        }

        if (w.Day >= r.RescueDay)
        {
            list.Add(new(r.RescueDay, D(r.RescueDay), "救援", "近海客轮求援",
                w.Rescued ? "待命舰队火速驰援，2月12日晚返港（满意度 +2.00）" : "主力舰队无法抽调或改派民船接力施救（满意度不变）",
                RetryCheckpointDay: r.RescueDay - 1));
        }

        if (w.ActiveContract is "small" or "port")
        {
            int arrDay = s.Deal(w.ActiveContract).Arrival.DayNumber - s.Start.DayNumber + 1;
            if (w.Day >= arrDay)
            {
                int amt = w.Plan.Escort && w.ActiveContract == "port" ? r.EscortCargo : r.RegularCargo;
                list.Add(new(arrDay, D(arrDay), "海运", "合同油船抵港卸货",
                    $"SEA-01 抵上海港卸入 {amt:N0} 份燃油，次晨起进入可调拨库存"));
            }
        }

        if (w.Day >= r.ReserveDay)
        {
            string sDesc = w.Sowing is { } train
                ? $"预留 {train.Reserved:N0}，港发农区油 {train.PortSent:N0} · {train.TrackSummary()}"
                : "旧档未存实发量，无法判断主干占用";
            list.Add(new(r.ReserveDay, D(r.ReserveDay), "调度", "春耕发运核验", sDesc,
                IsWarning: w.Day >= r.SowDay && w.Planted < r.FarmDemand, RetryCheckpointDay: r.ReserveDay - 1));
        }

        if (w.Council is { } meeting)
            list.Add(new(meeting.Day, D(meeting.Day), "民生", "最近一次保供会",
                $"{meeting.Before:F2} → {meeting.Score:F2} · {meeting.Evidence()}", IsWarning: true,
                RetryCheckpointDay: session.Checkpoints.LastOrDefault(c => c.Day < meeting.Day)?.Day));

        if (w.FirstSupplyGap is int fg)
        {
            string cause = w.SupplyFailures?.FirstCause ?? "基础供应";
            list.Add(new(fg, D(fg), "预警", "首次基础供应缺口",
                $"第 {fg} 日{cause}不足，" + (w.SupplyFailures is { } gaps ? $"全季 {gaps.Days} 日未达标" : "旧档未存总天数"),
                IsWarning: true, RetryCheckpointDay: session.Checkpoints.LastOrDefault(c => c.Day < fg)?.Day));
        }

        if (w.Day >= r.SowDay)
        {
            int pct = r.FarmDemand > 0 ? 100 * w.Planted / r.FarmDemand : 100;
            list.Add(new(r.SowDay, D(r.SowDay), "民生", "农区春耕播种",
                $"实际投入播种用油 {w.Planted:N0} / {r.FarmDemand:N0} 份（保障率 {pct}%）",
                IsWarning: pct < 100, RetryCheckpointDay: r.ReserveDay - 1));
        }

        return list.OrderBy(e => e.Day).ToArray();
    }

    public static EpilogueReport BuildEpilogue(CampaignSession session)
    {
        var s = session.Scenario;
        var w = session.World;
        var r = s.Rules;
        var port = w.Stocks.Single(x => x.Id == "S");
        var farm = w.Stocks.Single(x => x.Id == "A");
        int sowingPct = r.FarmDemand > 0 ? 100 * w.Planted / r.FarmDemand : 100;
        int? suppliedDays = w.FirstSupplyGap == null ? w.Day : w.Day - w.SupplyFailures?.Days;
        string firstCause = w.SupplyFailures?.FirstCause ?? "基础供应";

        // Fact-grounded headline strictly following GDD 01 §6.3 priority:
        // Basic Shortage > Sowing Delay > Crisis Escalation > Rescue Success > First Ship Arrival
        string headline;
        if (w.FirstSupplyGap is int firstGap)
        {
            headline = sowingPct == 100
                ? $"《春耕按期下地，{firstCause}于{s.Start.AddDays(firstGap - 1):M月d日}首次断供》"
                : $"《第 {firstGap} 日{firstCause}断供，春耕完成 {sowingPct}%》";
        }
        else if (sowingPct < 100)
        {
            headline = w.Sowing is { Late: > 0 } trace && trace.LastArrival == r.SowDay
                ? $"《春耕完成 {sowingPct}%，最后一批农机油晚了一天》"
                : $"《基础供应全季足额，内陆农区春耕完成 {sowingPct}%》";
        }
        else if (w.Crisis >= r.CrisisThreshold)
        {
            headline = $"《全季保供与春耕双达标，东亚危机升至 {w.Crisis} 警界》";
        }
        else if (w.Rescued)
        {
            headline = $"《近海救援与春耕保供双捷，首季民生满意度升至 {w.Satisfaction:F2}》";
        }
        else
        {
            headline = $"《五千份进口燃油顺利抵沪，春耕与基础供应全季足额》";
        }

        // Root-cause causal findings
        var findings = new List<string>();
        if (w.FirstSupplyGap is int fg)
        {
            findings.Add(w.SupplyFailures is { } failures
                ? $"第 {fg} 日{firstCause}首次不足。未达标共 {failures.Days} 天，口粮 {failures.GrainDays} 天、民电 {failures.PowerDays} 天、基础交通 {failures.FuelDays} 天，同日缺口只计一天。累计缺油 {w.TotalFuelGap:N0} 份。"
                : $"第 {fg} 日首次出现基础供应缺口。旧档未记录完整达标天数，累计缺油 {w.TotalFuelGap:N0} 份。");
        }
        else
        {
            findings.Add($"基础保供稳定：{suppliedDays}/{w.Day} 天口粮、民电与基础交通全额交付，无一日断供。");
        }

        if (sowingPct < 100)
        {
            string impact = $"春播 {w.Planted:N0}/{r.FarmDemand:N0} 份，满意度 −{r.SowingPenalty(w.Planted):F2}。";
            findings.Add(w.Sowing is { } train
                ? $"D{r.ReserveDay} {train.TrackSummary()}，港发农区油 {train.PortSent:N0}。{impact}{train.FarmHoldSummary()}迟到 {train.Late:N0} 份。"
                : impact + "旧档缺少发运与卸货记录。");
        }
        else
        {
            findings.Add($"春耕按时完成：{s.Start.AddDays(r.SowDay - 1):M月d日}晨农区备齐 {w.Planted:N0} 份燃油，保障率 100%。");
        }

        findings.Add(w.Rescued
            ? "舰队留港机动生效：2 月 10 日成功派出舰队完成近海救援，额外赢得 +2.00 民生满意度。"
            : "近海救援由民船接力完成（主力舰队执行护航或未派出），旅客平安但未获舰队加分。");

        // Carry-over assets vs future commitments (GDD 01 §6.3: April ship is promised, NOT delivered!)
        var legacy = new List<string>();
        string? futurePromise = null;
        if (w.ActiveContract == "port") legacy.Add("已扩建海外油港（可承接后续大宗航次）");
        if (w.ActiveContract == "rail")
        {
            legacy.Add("已建成国内电气化主干（基础月耗压降至 2,000）");
            futurePromise = $"四月船期承诺：SEA-01 合同油船预计 4 月 30 日晚抵港（{(w.Plan.Escort ? r.EscortCargo : r.RegularCargo):N0} 份），属下季待交承诺，未计入本期已交付库存。";
        }
        if (w.ActiveContract == "small") legacy.Add("保留额外 1,000 件工业品设备与完好机动舰队");
        if (port.Fuel > 0) legacy.Add($"期末上海港结余燃油 {port.Fuel:N0} 份");

        // Baize retry recommendation
        int? retryDay;
        string retryLabel;
        string baizeAdvice;
        if (w.FirstSupplyGap is int initialFailure && (initialFailure < r.ReserveDay || w.FirstFuelGap != initialFailure))
        {
            var prior = session.Checkpoints.LastOrDefault(c => c.Day < initialFailure);
            retryDay = prior?.Day;
            retryLabel = prior?.Label ?? "缺少更早节点";
            baizeAdvice = retryDay is int earlier
                ? $"白泽建议回到 D{earlier} 日终另开分支，复核第 {initialFailure} 日的{firstCause}安排。原局保留。"
                : "未保存首次缺口之前的节点。";
        }
        else if (w.FirstSupplyGap != null && w.ActiveContract == "rail" && w.Plan.Escort)
        {
            retryDay = r.SailDay - 1;
            retryLabel = "护航决定前 (D31)";
            baizeAdvice = "白泽建议：回到第 31 日「护航决定前」另开分支，改为舰队留港待命，即可避免 3 月 1 日断供并赢得近海救援加分。";
        }
        else if (sowingPct < 100)
        {
            retryDay = r.ReserveDay - 1;
            retryLabel = $"春耕发车前 (D{retryDay})";
            string focus = w.Sowing switch
            {
                { TrackCapacity: 0 } => "核对主干停运和替代路线",
                { } t when t.Reserved < r.FarmDemand => "检查可调拨量和春耕预留",
                { } t when t.OpposingGrain > s.Site("S").Ration => "比较减少反向粮运后，能有多少油赶上播种",
                _ => "核对各批次的发车、换乘与首次可用日"
            };
            baizeAdvice = $"白泽建议回到 D{retryDay} 日终另开分支，{focus}。原局保留。";
        }
        else if (w.FirstSupplyGap != null)
        {
            retryDay = r.ContractDay - 1;
            retryLabel = "合同签约前 (D29)";
            baizeAdvice = "白泽建议：回到第 29 日「合同签约前」另开分支，比较油港扩建与铁路留港方案，避免后续断供。";
        }
        else
        {
            retryDay = r.ContractDay - 1;
            retryLabel = "合同签约前 (D29)";
            baizeAdvice = "白泽评价：本季已双线达标！你也可以从第 29 日「合同签约前」另开分支，对比带入下季的余油、节油铁路或结余设备。";
        }

        // Only offer retryDay if checkpoint exists, otherwise fallback to earliest available checkpoint
        if (retryDay is int rd && !session.Checkpoints.Any(c => c.Day == rd))
        {
            var fallback = session.Checkpoints.LastOrDefault(c => c.Day < w.Day) ?? session.Checkpoints.FirstOrDefault();
            retryDay = fallback?.Day;
            retryLabel = fallback == null ? "开局 (D0)" : $"{fallback.Label} (D{fallback.Day})";
        }

        return new EpilogueReport(
            w.Won,
            headline,
            w.Won ? "全季达标" : "存在缺口",
            suppliedDays,
            w.Day,
            w.FirstSupplyGap ?? 0,
            w.TotalFuelGap,
            w.Planted,
            r.FarmDemand,
            sowingPct,
            port.Fuel,
            farm.Fuel,
            w.Satisfaction,
            w.Trust,
            w.Crisis,
            findings.ToArray(),
            legacy.ToArray(),
            futurePromise,
            retryDay,
            retryLabel,
            baizeAdvice,
            BuildChronicle(session));
    }

    // --- Reactive mid-quarter & crisis events ---

    private static ScenarioEvent BuildCrisisPressureEvent(CampaignSession session)
    {
        var w = session.World;
        var r = session.Scenario.Rules;
        DateOnly date = w.CurrentDate;
        RequestId DraftId(int seq) => new(session.BranchId, "evt-crisis", seq);

        return new ScenarioEvent(
            "evt_crisis_note", w.Day, date,
            "多国驻沪领事联席", "外警 01", "急电",
            $"上海外滩领事馆区  /  {date:yyyy 年 M 月 d 日}",
            "多国领事联合照会",
            $"东亚危机已升至 {w.Crisis}（突破警界 {r.CrisisThreshold}）。多国航运商联合要求我方澄清军事动向，海运保险与护航燃油成本已从 {r.EscortFee:N0} 份跃升至 {r.CrisisFee:N0} 份。",
            2, "青鸟", "外交事务主管",
            $"在 2 月 1 日油船启航前发出民用航运安全保证，可将危机压回 {Math.Max(0, w.Crisis - 10)} 并缓和护航成本；若坚持战略威慑，请确保上海港留足 {r.CrisisFee:N0} 份油。",
            EventArtKind.Port,
            [
                new("deescalate", "公布民用航运安全保证照会", "发出安全保证照会",
                    "东亚危机 −10   ·   供应方信任 +5   ·   降低海运戒备与护航成本",
                    $"预览：危机 {w.Crisis} → {Math.Max(0, w.Crisis - 10)}   ·   信任 {w.Trust} → {Math.Min(100, w.Trust + 5)}",
                    CommandEnvelope.Diplomacy(DraftId(1), 5, -10, "民用航运安全保证")),
                new("deter", "维持当前战略威慑姿态", "批示维持现状",
                    "不作外交退让   ·   危机维持现状   ·   护航需按高危标准备油",
                    $"预览：危机维持 {w.Crisis}   ·   信任维持 {w.Trust}",
                    null)
            ],
            CanOpenWorkbench: true,
            AdvancesDayOnConfirm: false);
    }

    private static ScenarioEvent BuildRailBriefing(CampaignSession session)
    {
        var w = session.World;
        var r = session.Scenario.Rules;
        DateOnly date = w.CurrentDate;
        int portFuel = w.Stocks.Single(x => x.Id == "S").Fuel;
        return new ScenarioEvent(
            "evt_rail_brief", w.Day, date,
            "铁道与电力调度中心", "铁电 035", "通报",
            $"沪宁电气化主干  /  {date:yyyy 年 M 月 d 日}",
            "电气化主干首周节油评估",
            $"国内主干铁路电气化已稳定运行，基础交通月净耗由 {r.RoadBudget:N0} 份压降至 {r.RailBudget:N0} 份。当前上海港余油 {portFuel:N0} 份。",
            1, "精卫", "工业建设主管",
            "提醒：本合同附带的海外油船预计 4 月 30 日才抵沪（属于第二季度）。三月初锁定春耕燃油前，请务必先在调度台核对港口自由余油是否够撑日常交通。",
            EventArtKind.Train,
            [
                new("ack_rail", "已知悉节油进度与四月船期", "批阅存档",
                    "保持电气化铁路优先供电   ·   持续监测上海港余油",
                    $"当前上海港实存 {portFuel:N0} 份 · 四月油船未计入首季交付",
                    null)
            ],
            CanOpenWorkbench: true,
            AdvancesDayOnConfirm: false);
    }

    private static ScenarioEvent BuildArrivalBriefing(CampaignSession session, int arrDay)
    {
        var s = session.Scenario;
        var w = session.World;
        var r = s.Rules;
        DateOnly date = s.Start.AddDays(arrDay - 1);
        var port = w.Stocks.Single(x => x.Id == "S");
        int unloaded = w.Plan.Escort && w.ActiveContract == "port" ? r.EscortCargo : r.RegularCargo;
        return new ScenarioEvent(
            "evt_arrival", arrDay, date,
            "上海港务局外高桥码头", $"港卸 {arrDay:000}", "捷报",
            $"上海港深水泊位  /  {date:yyyy 年 M 月 d 日} 晚",
            "合同油船抵沪卸货完毕",
            $"合同油船 SEA-01 已顺利靠泊并完成卸货，向上海港注入 {unloaded:N0} 份燃油。当晚港口实存升至 {port.Fuel:N0} 份。",
            2, "青鸟", "外交事务主管",
            "按规则，当晚入库的外来燃油须自明晨起方可发车调拨。接下来请与应龙核对春耕油车排班，切勿被同日粮运挤占主干载量。",
            EventArtKind.Port,
            [
                new("ack_arrival", "验收卸货单，准备次晨调拨", "签收港口卸货单",
                    $"上海港实存 {port.Fuel:N0} 份   ·   明晨起进入可调拨账目",
                    $"已核验入库 {unloaded:N0} 份   ·   春耕目标 {r.FarmDemand:N0} 份",
                    null)
            ],
            CanOpenWorkbench: true,
            AdvancesDayOnConfirm: false);
    }

    // Only opening an actual telegram runs the branches. HUD unread indicators
    // and reminder scans should not run a forecast.
    public static ScenarioEvent PreviewSowing(CampaignSession session)
    {
        if (GetPendingDecision(session) is not { Id: "evt_sowing" } ev)
            throw new InvalidOperationException("当前没有待回复的春耕指令。");
        return ev with
        {
            Options = ev.Options.Select(option =>
            {
                if (option.Command!.Payload.ExtraGrain > session.Scenario.Capacity)
                    return option with { Enabled = false, Command = null, DisabledReason = "加运量超过仓储上限。" };
                var result = SowingReply.Evaluate(session, option.Command);
                return option with { Summary = result.Summary, PreviewText = result.Preview(session.Scenario.Rules.SowDay) };
            }).ToArray()
        };
    }

    public static ScenarioEvent PreviewShortage(CampaignSession session, ScenarioEvent alert)
    {
        var w = session.World;
        if (alert.Id != "evt_shortage_alert" || alert.TargetDay != w.Day ||
            w.FirstFuelGap != w.Day || session.IsEventIdResolved(alert.Id) || w.Complete)
            throw new InvalidOperationException("该交通急报已过期。");
        var fresh = BuildShortageAlert(session, w.Day);
        int days = Math.Min(7, session.Scenario.Duration - w.Day);
        var release = fresh.Options.Single(o => o.Id == "release_500");
        var result = ForecastEngine.Compare(session, new(1, days, release.Command == null ? [] : [release.Command]));
        string Describe(ForecastEndpoint end)
        {
            string sow = w.Day < session.Scenario.Rules.SowDay && end.EndDay >= session.Scenario.Rules.SowDay
                ? $"    春耕 {end.SowingPercent}%" : "";
            return $"D{w.Day + 1}–{end.EndDay} 新增交通缺油 {end.TotalFuelGap - w.TotalFuelGap:N0} 份{sow}    港余 {end.PortFuel:N0} 份";
        }
        return fresh with
        {
            Options = fresh.Options.Select(o => o.Id == "keep_hold"
                ? o with { PreviewText = Describe(result.Baseline) }
                : !o.Enabled ? o
                : result.AllDraftCommandsAccepted ? o with
                {
                    Summary = result.DraftReceipts.Single().Message,
                    PreviewText = Describe(result.Draft)
                }
                : o with { Enabled = false, Command = null, DisabledReason = "当前库存无法执行释放。" }).ToArray()
        };
    }

    private static ScenarioEvent BuildSupplyCouncil(CampaignSession session, SupplyCouncil meeting)
    {
        DateOnly date = session.Scenario.Start.AddDays(meeting.Day - 1);
        return new(meeting.Id(), meeting.Day, date, "国家协调委员会", $"保供 {meeting.Day:000}", "急议",
            $"民生核验  /  {date:yyyy 年 M 月 d 日}", "麒麟召集基本生活保供会",
            $"第 {meeting.Day} 日满意度 {meeting.Before:F2} → {meeting.Score:F2}，跌破 60。当天{meeting.Evidence()}。",
            4, "应龙", "农业与民生主管",
            $"当前满意度 {session.World.Satisfaction:F2}。本次日结已入账，会议不另扣分。恢复到 65 后，再跌破 60 才会重开。",
            EventArtKind.Train,
            [
                new("check_grid", "核对次日供电与交通", "进入调度核验",
                    "逐项查民用、炼化、铁路和工厂用电，再决定是否调整顺序。",
                    "只打开调度台，维持暂停。签发前不改变供电顺序。", null),
                new("acknowledge", "记录缺口，暂时维持安排", "签收会议记录",
                    "保留当前命令与已发生的缺口，返回地图。",
                    "会议已记录，日历不会自动推进。", null)
            ], AdvancesDayOnConfirm: false);
    }

    private static ScenarioEvent BuildShortageAlert(CampaignSession session, int gapDay)
    {
        var w = session.World;
        DateOnly date = w.CurrentDate;
        var port = w.Stocks.Single(x => x.Id == "S");
        int releaseAmt = Math.Min(500, port.Held);
        RequestId DraftId(int seq) => new(session.BranchId, "evt-gap", seq);

        return new ScenarioEvent(
            "evt_shortage_alert", gapDay, date,
            "国家应急调度室", $"急警 {gapDay:000}", "特急",
            $"上海港主干枢纽  /  {date:yyyy 年 M 月 d 日}",
            "基础交通首笔断供急报",
            $"今日（第 {gapDay} 日）上海港自由可调拨油不足，基础交通出现首笔缺口 {w.Latest?.FuelGap ?? 0:N0} 份！当前仓内实存 {port.Fuel:N0} 份，其中 {port.Held:N0} 份处于硬预留锁定状态。",
            0, "麒麟", "国家协调委员会主席",
            port.Held > 0
                ? $"今日缺口已结算。现可调拨 {port.Fuel - port.Held:N0} 份。释放预留只影响后续供给，也可能挤占尚未发车的春耕用油。"
                : $"今日缺口已结算。现可调拨 {port.Fuel:N0} 份，已无预留可释放。可查调度或从更早节点另开分支。",
            EventArtKind.Train,
            [
                new("release_500", $"紧急释放 {releaseAmt:N0} 份预留油保交通", "下达应急解冻令",
                    $"预留 {port.Held:N0} → {port.Held - releaseAmt:N0} 份，仓内总量不变。当天缺口保留。",
                    $"预览：上海港预留 {port.Held:N0} → {port.Held - releaseAmt:N0} 份",
                    releaseAmt > 0 ? CommandEnvelope.Reserve(DraftId(1), "S", -releaseAmt, "应急释放预留保交通") : null,
                    Enabled: releaseAmt > 0,
                    DisabledReason: releaseAmt > 0 ? null : "当前上海港已无剩余硬预留可释放"),
                new("keep_hold", "维持当前安排", "批示维持原案",
                    "不改变预留或队列，继续按现行计划结算。",
                    "预览：保留当前预留与发车队列，可在第 90 日复盘回溯",
                    null)
            ],
            CanOpenWorkbench: true,
            AdvancesDayOnConfirm: false);
    }

    private static ScenarioEvent BuildSowingResultBriefing(CampaignSession session)
    {
        var w = session.World;
        var r = session.Scenario.Rules;
        DateOnly date = w.CurrentDate;
        int pct = r.FarmDemand > 0 ? 100 * w.Planted / r.FarmDemand : 100;
        int lateOil = w.Sowing?.Late ?? 0;
        string body = pct == 100
            ? $"内陆农区今晨如期开犁，{w.Planted:N0} 份农机燃油全额投入播种，春耕保障率 100%，夏粮根基已稳！"
            : $"今晨播种截止，内陆农区实际可用燃油仅 {w.Planted:N0} / {r.FarmDemand:N0} 份（保障率 {pct}%），民生满意度已额外扣减 {r.SowingPenalty(w.Planted):F2}。" +
              w.Sowing?.FarmHoldSummary() +
              (lateOil > 0 ? $"另有 {lateOil:N0} 份油晚到错过农时。" : "");

        return new ScenarioEvent(
            "evt_sowing_result", r.SowDay, date,
            "农业与民生事务部", "农验 065", pct == 100 ? "捷报" : "警示",
            $"内陆春耕农区  /  {date:yyyy 年 M 月 d 日}",
            pct == 100 ? "春耕全额开犁捷报" : "春耕未能满额播报",
            body,
            4, "应龙", "农业与民生主管",
            pct == 100
                ? "接下来只需稳住最后 25 天的基础供油与口粮，即可全季高分收官。"
                : "春耕已无法补播。你可以继续推进至第 90 日查看完整因果复盘，或立刻用白泽的历史节点从第 60 日另开分支重排车次。",
            EventArtKind.Train,
            [
                new("ack_sowing", pct == 100 ? "嘉奖农区与铁路部门，稳步收官" : "记入春耕复盘账册，继续推进",
                    "签收春耕验收单",
                    $"春耕保障率 {pct}%   ·   当前满意度 {w.Satisfaction:F2}",
                    $"距首季复盘（第 90 日）还剩 {session.Scenario.Duration - w.Day} 天",
                    null)
            ],
            CanOpenWorkbench: false,
            AdvancesDayOnConfirm: false);
    }

    // --- Formal 5-Minister Council Deliberation (GDD 09 §7.4 & U10) ---

    public static DeliberationProposal[] GetProposals(CampaignSession session) =>
    [
        new("prop_port", "签署海外油港扩建合同", "D30前 · 支出 2,000 工业品，2月底大宗到油"),
        new("prop_rail", "批准国内铁路电气化改造", "D30前 · 支出 2,000 工业品，月耗 3,000→2,000"),
        new("prop_escort", "派遣主力舰队护航油船", "D32前 · 预付护航油，货量升至 5,000 份"),
        new("prop_sowing_full", "全额锁定 2,000 份春耕直达", "D61前 · 比较交通缺口与播种量"),
        new("prop_grain_first", "春耕首日优先加运 1,000 份粮", "D61前 · 检验主干双向共用载量冲突")
    ];

    public static bool IsProposalActive(CampaignSession session, string proposalId)
    {
        var w = session.World;
        var r = session.Scenario.Rules;
        string currentContract = w.ActiveContract ?? w.Plan.Contract;
        return proposalId switch
        {
            "prop_port" => currentContract == "port",
            "prop_rail" => currentContract == "rail",
            "prop_escort" => w.Plan.Escort && currentContract != "small",
            "prop_grain_first" => (w.Plan.Reserve ?? r.FarmDemand) == r.FarmDemand && !w.Plan.ViaFactory && w.Plan.ExtraGrain == 1000,
            _ => (w.Plan.Reserve ?? r.FarmDemand) == r.FarmDemand && !w.Plan.ViaFactory && w.Plan.ExtraGrain == 0
        };
    }

    public static CabinetDeliberation Deliberate(CampaignSession session, string proposalId)
    {
        var s = session.Scenario;
        var w = session.World;
        var r = s.Rules;
        var port = w.Stocks.Single(x => x.Id == "S");
        var factory = w.Stocks.Single(x => x.Id == "F");
        int freeFuel = port.Fuel - port.Held;
        int fee = w.Crisis >= r.CrisisThreshold ? r.CrisisFee : r.EscortFee;
        RequestId DraftId() => new(session.BranchId, $"council-{proposalId}", 1);

        var hardConflicts = new List<string>();
        var votes = new List<MinisterVote>();
        string title, chairSummary, split;
        CommandEnvelope? cmd;
        int executionDay;

        switch (proposalId)
        {
            case "prop_port":
                title = "签署海外油港扩建合同";
                executionDay = r.ContractDay;
                bool canContract = session.CanModify(CommandKind.SetContract);
                bool enoughGoods = factory.Goods >= s.Deal("port").Price;
                if (!canContract) hardConflicts.Add($"第 {r.ContractDay} 日签约窗口已关闭");
                if (!enoughGoods) hardConflicts.Add($"江淮工厂工业品 {factory.Goods:N0} 不足 {s.Deal("port").Price:N0} 件");
                votes.Add(new(1, "精卫", "工业", enoughGoods ? VoteStance.Support : VoteStance.HardBlock,
                    enoughGoods ? $"厂存 {factory.Goods:N0} 件够付设备款，不影响日常排产。" : $"工业品仅 {factory.Goods:N0} 件，存在硬缺口！", $"厂存 {factory.Goods:N0}"));
                votes.Add(new(2, "青鸟", "外交", VoteStance.Support,
                    $"对方承诺 2 月 29 日晚交货，扩建港口可带入下季合作。", "2月29日到港"));
                votes.Add(new(3, "白虎", "国防", w.Plan.Escort ? VoteStance.Reserve : VoteStance.Support,
                    w.Plan.Escort ? "若配套护航，舰队将占期至 2 月底无法执行近海救援。" : "留港方案可保近海机动能力。", w.Plan.Escort ? "护航占期" : "舰队机动"));
                votes.Add(new(4, "应龙", "民生", VoteStance.Support,
                    "2 月底油船抵沪正好衔接 3 月 1 日春耕发车窗口。", "保春耕供油"));
                votes.Add(new(5, "白泽", "档案", canContract ? VoteStance.Support : VoteStance.HardBlock,
                    canContract ? "时间窗合法，与后续春耕日程无硬冲突。" : "已过第 30 日截止窗，无法追改合同。", $"D{w.Day}/D{r.ContractDay}"));
                chairSummary = "麒麟主持：油港方案能在首季拿到最多现油，核心取舍在于 2 月 1 日是否动用舰队护航。";
                split = "可拆分为「先签油港扩建，护航留待 D32 前结合危机值再议」。";
                cmd = CommandEnvelope.Contract(DraftId(), "port", "内阁审议通过：签署油港扩建");
                break;

            case "prop_rail":
                title = "批准国内铁路电气化改造";
                executionDay = r.ContractDay;
                bool canRailWin = session.CanModify(CommandKind.SetContract);
                bool railGoods = factory.Goods >= s.Deal("rail").Price;
                if (!canRailWin) hardConflicts.Add($"第 {r.ContractDay} 日签约窗口已关闭");
                if (!railGoods) hardConflicts.Add($"工厂工业品不足 {s.Deal("rail").Price:N0} 件");
                votes.Add(new(1, "精卫", "工业", railGoods ? VoteStance.Support : VoteStance.HardBlock,
                    $"2 月 1 日起主干月耗直降 1,000 份，长期工业收益最高。", "月省 1,000 份"));
                votes.Add(new(2, "青鸟", "外交", VoteStance.Reserve,
                    "合同油船延至 4 月 30 日到港，首季内不会有海外到油入库。", "4月30日承诺"));
                votes.Add(new(3, "白虎", "国防", w.Plan.Escort ? VoteStance.Oppose : VoteStance.Support,
                    w.Plan.Escort ? "无首季到油还扣 2,000 护航费，三月必断供！反对配套护航。" : "搭配舰队留港，既省油又保近海救援。", w.Plan.Escort ? "高断供风险" : "留港稳妥"));
                votes.Add(new(4, "应龙", "民生", w.Plan.Escort ? VoteStance.Oppose : VoteStance.Support,
                    w.Plan.Escort ? "若同时护航，3 月 1 日锁春耕油后交通将立即短缺 66 份。" : "留港配合电气化节油，春耕与日常交通皆可足额。", "春耕安全"));
                votes.Add(new(5, "白泽", "档案", canRailWin ? VoteStance.Support : VoteStance.HardBlock,
                    canRailWin ? "请特别标注：四月船期只作下季承诺，不计入首季交付。" : "合同窗口已关闭。", "口径分离"));
                chairSummary = "麒麟主持：铁路电气化是极佳的长期方案，但必须与「舰队留港」绑定，切忌叠加护航。";
                split = "建议采纳：批准铁路电气化，同时在 D32 前改设舰队留港。";
                cmd = CommandEnvelope.Contract(DraftId(), "rail", "内阁审议通过：铁路电气化");
                break;

            case "prop_escort":
                title = "派遣主力舰队护航油船";
                executionDay = r.SailDay;
                bool canEscWin = session.CanModify(CommandKind.SetEscort);
                bool isSmall = (w.ActiveContract ?? w.Plan.Contract) == "small";
                bool hasFee = freeFuel >= fee;
                if (!canEscWin) hardConflicts.Add($"第 {r.SailDay} 日启航窗口已关闭");
                if (isSmall) hardConflicts.Add("快速小单协议不支持舰队护航");
                if (!hasFee) hardConflicts.Add($"上海港可调拨油 {freeFuel:N0} 不足护航费 {fee:N0} 份");
                votes.Add(new(1, "精卫", "工业", hasFee ? VoteStance.Support : VoteStance.HardBlock,
                    $"护航可把到港油量从 2,000 提至 5,000 份，净增 3,000 份缓冲。", $"净增 +{r.EscortCargo - r.RegularCargo}"));
                votes.Add(new(2, "青鸟", "外交", isSmall ? VoteStance.HardBlock : w.Crisis >= r.CrisisThreshold ? VoteStance.Oppose : VoteStance.Support,
                    isSmall ? "小单合同无护航条款。" : w.Crisis >= r.CrisisThreshold ? $"当前危机 {w.Crisis} 过高，护航费已涨至 {fee:N0} 份！" : $"当前危机 {w.Crisis} 可控，护航费维持 {fee:N0} 份。", $"危机 {w.Crisis}"));
                votes.Add(new(3, "白虎", "国防", VoteStance.Support,
                    "舰队具备绝对技术代差，可确保油船满载安全抵港，但期间无法参与近海救援。", "战备就绪"));
                votes.Add(new(4, "应龙", "民生", (w.ActiveContract ?? w.Plan.Contract) == "rail" ? VoteStance.Oppose : VoteStance.Reserve,
                    (w.ActiveContract ?? w.Plan.Contract) == "rail" ? "铁路方案首季无到油，扣护航油将导致 3 月断供！" : "将错失 2 月 10 日近海救援 +2 满意度机会。", "民生权衡"));
                votes.Add(new(5, "白泽", "档案", canEscWin ? VoteStance.Support : VoteStance.HardBlock,
                    canEscWin ? "费用将在第 32 日一次性扣除，不会重复按日扣费。" : "油船已启航，无法追改护航。", $"费 {fee:N0} 份"));
                chairSummary = "麒麟主持：护航用短期 2,000 份油与舰队档期，换取油港方案期末多留 1,000 份战略储备。";
                split = "若走铁路方案或危机 ≥ 50，建议先降危机或改走舰队留港。";
                cmd = CommandEnvelope.Escort(DraftId(), true, "内阁审议通过：派舰队护航");
                break;

            default:
                return SowingCouncil.Review(session, proposalId, DraftId());
        }

        int supportCount = votes.Count(v => v.Stance == VoteStance.Support);
        bool canEnact = supportCount >= 3 && hardConflicts.Count == 0 && cmd != null;
        bool alreadyActive = IsProposalActive(session, proposalId);

        return new CabinetDeliberation(
            proposalId, title, chairSummary, split, votes.ToArray(),
            supportCount, 3, hardConflicts.ToArray(), canEnact, cmd, alreadyActive, executionDay);
    }

    // --- Live In-World Newspaper Clippings (fact-grounded, never invents unhappened events) ---

    public static NewsClipping[] BuildNewsFeed(CampaignSession session)
    {
        var s = session.Scenario;
        var w = session.World;
        var r = s.Rules;
        DateOnly D(int day) => s.Start.AddDays(Math.Max(0, day - 1));
        var list = new List<NewsClipping>();

        if (w.Day >= 1)
        {
            list.Add(w.Plan.Interview
                ? new(1, D(1), "《申江号外》", "黄浦江晨雾惊现现代高楼群，外籍客轮船长登岸受访", "多国领事馆连夜发电向本国核实上海异象。")
                : new(1, D(1), "《沪港公报》", "陌生理货客轮于吴淞外港完成旅客接驳安置", "港务部门暂未开放港口观光与媒体采访。"));
            list.Add(w.Plan.Interview
                ? new(2, D(2), "伦敦《远东时评》· 海外", "「一夜之间浮现的钢铁都会」——船长证词引发伦敦股市震动", "英方航运公会紧急要求远东舰队确认长江口灯塔与电讯频率。")
                : new(2, D(2), "《东京晨讯》· 海外", "上海无线电频段突现未知高强度加密信号，华东海面航行待核", "外务省向驻沪领事发出密电，要求查明原定抵沪商船去向。"));
        }

        if (w.Day >= 7)
        {
            list.Add(w.Plan.Visit switch
            {
                Visit.Observers => new(7, D(7), "《东亚商讯》", "华东当局有限开放外国观察团，商界贸易信心显著回升", $"供应方信任度升至 {w.Trust}，多方商社洽谈工业品换油。"),
                Visit.Talks => new(7, D(7), "《亚太电讯》", "中方发出区域互不侵犯照会，东亚紧张局势暂时缓和", $"东亚危机指标回落，周边海运保持通畅。"),
                _ => new(7, D(7), "《远东防务报》", "东海海空出现跨时代编队演练，周边多国紧急提高戒备", $"东亚危机大幅跃升至 {w.Crisis}，海运保费飙升。", IsAlert: true)
            });
            if (w.Day >= 10)
            {
                list.Add(w.Plan.Visit == Visit.Demonstration
                    ? new(10, D(10), "纽约《大西洋先驱》· 海外", "无桨翼高速银机掠过东海云层，远东海军参谋部连夜重写预案", "美欧保险公会同步上调西太平洋战险费率。", IsAlert: true)
                    : new(10, D(10), "纽约《大西洋先驱》· 海外", "华东发出理性克制的商贸信号，欧陆工业代表团拟赴沪洽谈", "多国实业家开始评估以原油与金属交换现代机床的可能。"));
            }
        }

        if (w.Day >= 15)
        {
            list.Add(new(15, D(15), "《江淮经讯》", "跨境供应链归零满两周，沿海厂区转向国内需求与内循环调拨",
                $"江淮工业品库存在线 {w.Stocks.Single(x => x.Id == "F").Goods:N0} 件，为月底首份基建合同蓄势。"));
        }

        if (w.Day >= r.ContractDay && w.ActiveContract != null)
        {
            list.Add(w.ActiveContract switch
            {
                "port" => new(r.ContractDay, D(r.ContractDay), "《工商日报》", "两千件现代设备启运海外，换取二月底大宗燃油直供", "江淮工业区满负荷交付，海外油港同步扩建。"),
                "rail" => new(r.ContractDay, D(r.ContractDay), "《交通周刊》", "华东主干铁路启动全面电气化，下月起燃油消耗压降三成", "海外油船约定四月底抵沪，首季将主靠节油渡峰。"),
                _ => new(r.ContractDay, D(r.ContractDay), "《申江商报》", "快速燃油小单火速落槌，千件工业品换取二月中旬现货", "首批二千份应急油料将于十五日抵沪卸货。")
            });
            list.Add(new(r.ContractDay + 1, D(r.ContractDay + 1), "伦敦《泰晤士商讯》· 海外",
                w.ActiveContract == "rail" ? "华东巨型电气化改造引发欧陆机车商震惊" : "东方新式精密设备抵港，国际原油现货竞价升温",
                "多国商社重新评估远东工业产能与航运契约可靠性。"));
        }

        if (w.Day >= r.RescueDay)
        {
            list.Add(w.Rescued
                ? new(r.RescueDay, D(r.RescueDay), "《民生晚报》", "现代护卫舰破浪疾驰，长江口遇险客轮全员获救", "市民盛赞应急响应速度，全国民生满意度显著提振。")
                : new(r.RescueDay, D(r.RescueDay), "《海事简报》", "沿海民船接力驰援遇险客轮，全部旅客安全登岸", "主力舰队正执行外海护航或留守任务，未参与此次搜救。"));
            if (w.Rescued)
            {
                list.Add(new(r.RescueDay + 1, D(r.RescueDay + 1), "《东京朝日电讯》· 海外",
                    "未知灰色巨舰顶风全速破浪，遇险客轮半小时内获救",
                    "各国海军武官对现代海上通信与航速感到高度震动。", IsAlert: true));
            }
        }

        if (w.ActiveContract is "small" or "port")
        {
            int arrDay = s.Deal(w.ActiveContract).Arrival.DayNumber - s.Start.DayNumber + 1;
            if (w.Day >= arrDay)
            {
                int amt = w.Plan.Escort && w.ActiveContract == "port" ? r.EscortCargo : r.RegularCargo;
                list.Add(new(arrDay, D(arrDay), "《港务快讯》", $"合同油轮如期靠泊上海港，{amt:N0} 份燃油连夜卸入储罐", "港务局确认油料将于次晨正式并入全国调拨账目。"));
            }
        }

        if (w.FirstSupplyGap is int fg)
        {
            list.Add(new(fg, D(fg), "《交通紧急号外》", $"上海枢纽基础供油首现缺口，累计欠供达 {w.TotalFuelGap:N0} 份", "调度部门正紧急协调春耕硬预留与日常交通用油。", IsAlert: true));
        }

        if (w.Day >= r.SowDay)
        {
            int pct = r.FarmDemand > 0 ? 100 * w.Planted / r.FarmDemand : 100;
            list.Add(pct == 100
                ? new(r.SowDay, D(r.SowDay), "《农时专刊》", "两列春耕油车准点入库，内陆农区今晨 100% 开犁播种", "农机作业全面铺开，首季夏粮丰收可期。")
                : new(r.SowDay, D(r.SowDay), "《农时警讯》", $"春耕油料未能满额抵农，今晨实际播种保障率仅 {pct}%", "主干铁路排班或预留缺口造成部分地块错过农时。", IsAlert: true));
        }

        foreach (var dp in session.Disclosures)
        {
            if (w.Day >= dp.Day)
            {
                string aud = dp.IsWorld ? "全球各国代表" : string.Join("、", dp.Audience.Select(c => DiplomacyEngine.Profile(c).Name));
                bool alert = dp.Stance is DiplomaticStance.Exclusion or DiplomaticStance.Rupture || dp.Content is DisclosureContent.Fleet or DisclosureContent.All;
                list.Add(new(dp.Day, D(dp.Day), "《外事公报》",
                    $"中方执行「{DiplomacyEngine.ContentLabel(dp.Content)}」，面向{aud}公布立场",
                    $"配套立场：{DiplomacyEngine.StanceLabel(dp.Stance)}；各国领事馆与新闻社正在核验并转报本国。", IsAlert: alert));
            }
        }

        var dip = DiplomacyEngine.EvaluateSession(session);
        if (dip.Coalition.FirstThresholdDay is int cDay && w.Day >= cDay)
        {
            string members = string.Join("、", dip.Coalition.EligiblePowers.Select(c => DiplomacyEngine.Profile(c).Name));
            list.Add(new(cDay, D(cDay), "《国际电讯》",
                $"多国就中国局势达成「{dip.Coalition.StageLabel}」门槛（{dip.Coalition.EligiblePowers.Length} 国）",
                $"当前满足连续两周联署条件：{members}。可通过互惠承诺或定向商贸分化压力。", IsAlert: true));
        }

        if (session.WorldMap is { } wm)
        {
            foreach (var op in wm.RecentOps.Where(o => o.IsWarEvent).TakeLast(6))
            {
                list.Add(new(Math.Max(1, op.Day), D(Math.Max(1, op.Day)), "《远东战讯》",
                    $"【{op.ActionLabel}】{op.TargetCode} 战区战况通报",
                    op.Summary, IsAlert: true));
            }
            foreach (var rx in WorldMapEngine.GetRecentReactions(wm)
                .Where(r => r.IsSevere || r.Kind is WorldReactionKind.MilitaryAid or WorldReactionKind.PeaceOverture)
                .TakeLast(6))
            {
                list.Add(new(Math.Max(1, rx.Day), D(Math.Max(1, rx.Day)), "《环球电讯》",
                    rx.Title,
                    rx.Detail, IsAlert: rx.IsSevere));
            }
        }

        return list.OrderByDescending(n => n.Day).ToArray();
    }
}
