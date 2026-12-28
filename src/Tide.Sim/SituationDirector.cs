namespace Tide.Sim;

public enum AlertSeverity
{
    Info,
    ActionNeeded,
    Warning,
    Critical
}

public enum ActionTarget
{
    None,
    MapSite,
    MapRoute,
    EventModal,
    Dispatch,
    Cabinet,
    Inbox,
    Diplomacy,
    Military,
    Governance,
    Theater,
    Vision,
    Grand,
    Epilogue,
    WorldRegion,
    WorldDeploy
}

public sealed record StrategicAlert(
    string Id,
    AlertSeverity Severity,
    string Title,
    string Reason,
    string ActionLabel,
    ActionTarget Target,
    string? TargetArg = null);

public sealed record ObjectiveGoal(
    string Id,
    string Title,
    string ProgressText,
    int ProgressPercent,
    bool Completed,
    bool AtRisk,
    string Hint);

public sealed record SituationBrief(
    string ActLabel,
    string ChapterTitle,
    string OneLineDirective,
    int NextDeadlineDay,
    string NextDeadlineLabel,
    int DaysToDeadline,
    ObjectiveGoal[] Goals,
    StrategicAlert[] Alerts,
    int RecommendedAdvisorIndex,
    string AdvisorQuote);

/// <summary>
/// Pure-C# situational director that condenses simulation state across Q1, S6 bureaus,
/// East Asia 15-zone theater, and the 1936-1949 grand campaign into a single focused brief:
/// current act, core goals, next deadline, and clickable prioritized alerts.
/// Eliminates the "scattered dashboard" problem by telling the player what matters NOW.
/// </summary>
public static class SituationDirector
{
    public static SituationBrief Evaluate(CampaignSession session, TheaterTopology? theater = null)
    {
        var s = session.Scenario;
        var w = session.World;
        var r = s.Rules;
        var gc = session.GrandCampaign;

        if (session.InContinuation && gc is { Active: true })
            return EvaluateGrandCampaign(session, gc, theater);

        var port = w.Stocks.Single(x => x.Id == "S");
        var farm = w.Stocks.Single(x => x.Id == "A");
        var factory = w.Stocks.Single(x => x.Id == "F");
        int freeFuel = port.Fuel - port.Held;
        var pendingEv = ScenarioEvents.GetPendingDecision(session);

        // 1. Determine narrative Act & Chapter
        string actLabel, chapterTitle, directive;
        int nextDay;
        string nextLabel;
        if (w.Complete)
        {
            actLabel = "首季封账";
            chapterTitle = w.Won ? "《第一封回电》圆满渡峰" : "《第一封回电》留有缺口";
            directive = w.Won
                ? "首季双目标全部达成。可打开复盘审阅因果，或步入 1936–1949 大战略续局。"
                : "首季出现断供或农时延误。可由白泽回溯至关键决策节点改写分支，或直接续局。";
            nextDay = s.Duration;
            nextLabel = "可续局";
        }
        else if (w.Day < 1)
        {
            actLabel = "第一幕 · 惊蛰电报";
            chapterTitle = "陌生客轮与第一封回电";
            directive = "处理上海港务急电，决定是否公开现代上海的第一份实证。";
            nextDay = 1;
            nextLabel = "回电";
        }
        else if (w.Day < 7)
        {
            actLabel = "第一幕 · 惊蛰电报";
            chapterTitle = "外界震荡与领事问询";
            directive = "推进至 1 月 7 日外交照会窗口，同时观察港口每日净油消耗。";
            nextDay = 7;
            nextLabel = "外事";
        }
        else if (w.Day < r.ContractDay)
        {
            actLabel = "第二幕 · 沪港寻油";
            chapterTitle = "断供清查与合同筹备";
            directive = $"在 D{r.ContractDay} 前决定设备投向：扩建油港、电气化铁路或快速小单。";
            nextDay = r.ContractDay;
            nextLabel = "签约";
        }
        else if (w.Day < r.SailDay)
        {
            actLabel = "第三幕 · 护航渡峰";
            chapterTitle = "油船启航与护航权衡";
            directive = "评估东亚危机与港口自由油，决定主力舰队出航护航还是留港救援。";
            nextDay = r.SailDay;
            nextLabel = "护航";
        }
        else if (w.Day < r.RescueDay)
        {
            actLabel = "第三幕 · 护航渡峰";
            chapterTitle = "航路守护与近海急情";
            directive = "盯紧上海港基础交通消耗与航期，准备应对近海突发海难。";
            nextDay = r.RescueDay;
            nextLabel = "救援";
        }
        else if (w.Day < r.ReserveDay)
        {
            actLabel = "第四幕 · 春耕争道";
            chapterTitle = "春耕窗口即将开启";
            directive = $"主干铁路双向共用 {s.Edge("S", "A").Capacity:N0} 份/日，请在 D{r.ReserveDay} 前预演发车排班。";
            nextDay = r.ReserveDay;
            nextLabel = "发车";
        }
        else if (w.Day < r.SowDay)
        {
            actLabel = "第四幕 · 春耕争道";
            chapterTitle = "两列油车与播种倒计时";
            directive = $"需在 D{r.SowDay} 晨前送达 {r.FarmDemand:N0} 份农用燃油，警惕粮车抢道延误。";
            nextDay = r.SowDay;
            nextLabel = "播种";
        }
        else
        {
            actLabel = "第五幕 · 收官验账";
            chapterTitle = "稳住期末供应与民心";
            directive = "春耕窗口已过，保持港口余油不断供直至 3 月 30 日首季封账。";
            nextDay = s.Duration;
            nextLabel = "封账";
        }

        // 2. Build dual core objectives
        int? supplied = w.FirstSupplyGap == null ? w.Day : w.SupplyFailures is { } failures ? w.Day - failures.Days : null;
        string supplyStatus = w.FirstSupplyGap is int fg
            ? $"D{fg} 首缺 · {w.SupplyFailures?.FirstCause ?? "明细缺失"}"
            : $"已稳供 {w.Day} / {s.Duration} 日";
        var supplyGoal = new ObjectiveGoal(
            "goal_supply",
            "口粮、民电与交通保供",
            supplyStatus,
            Math.Clamp((supplied ?? 0) * 100 / Math.Max(1, s.Duration), 0, 100),
            w.Complete && w.FirstSupplyGap == null,
            w.FirstSupplyGap != null || freeFuel < 800,
            GrandSupplyRecord.SeasonSummary(w));

        // Transit is a conditional upper bound. Even a previously delayed batch
        // can only be unloaded on a future evening, then used the next morning.
        var farmBatches = w.InTransit.Where(b => b.Cargo == Cargo.Fuel && b.To == "A" && b.Destination == "A").ToArray();
        int Available(Shipment batch) => Math.Max(batch.Due, w.Day + 1) + 1;
        int inTime = farmBatches.Where(b => Available(b) <= r.SowDay).Sum(b => b.Amount);
        var late = farmBatches.Where(b => Available(b) > r.SowDay).OrderBy(Available).ToArray();
        int farmFree = farm.Fuel - farm.Held;
        int farmFuelNow = w.Day >= r.SowDay ? w.Planted : farmFree + inTime;
        int sowPct = Math.Clamp(farmFuelNow * 100 / Math.Max(1, r.FarmDemand), 0, 100);
        bool sowDone = w.Day >= r.SowDay && w.Planted >= r.FarmDemand;
        bool sowFailed = w.Day >= r.SowDay && w.Planted < r.FarmDemand;
        var sowGoal = new ObjectiveGoal(
            "goal_sowing",
            "春耕用油按时到位",
            w.Day >= r.SowDay ? $"实播 {w.Planted:N0} / {r.FarmDemand:N0} 份" :
                farm.Held > 0 ? $"自由 {farmFree:N0} · 预留 {farm.Held:N0}" : $"已到 {farm.Fuel:N0} · 可赶上 {inTime:N0}",
            sowPct,
            sowDone,
            sowFailed || (w.Day >= r.ReserveDay && w.Day < r.SowDay && farmFuelNow < r.FarmDemand),
            $"D{r.SowDay} 晨需 {r.FarmDemand:N0} 份。在库 {farm.Fuel:N0}，预留 {farm.Held:N0}，在途预计能赶上 {inTime:N0}。以播种时自由库存为准。");

        // 3. Collect prioritized actionable alerts (max 3 shown on HUD)
        var alerts = new List<StrategicAlert>();

        if (w.Complete)
        {
            alerts.Add(new("alt_epilogue", w.Won ? AlertSeverity.Info : AlertSeverity.Warning,
                w.Won ? "首季已封账：双目标达标" : "首季已封账：存在复盘缺口",
                "点击查看麒麟主持的终局因果追溯与十四年续局入口。",
                "查看复盘", ActionTarget.Epilogue));
        }
        else if (pendingEv != null)
        {
            alerts.Add(new("alt_pending_evt", AlertSeverity.ActionNeeded,
                $"待批急电：{pendingEv.Title}",
                $"{pendingEv.Sender} · {pendingEv.AdvisorName}候复（{pendingEv.TargetDate:MM月dd日}窗口）",
                "立即拍板", ActionTarget.EventModal));
        }

        if (!w.Complete && w.FirstFuelGap is int gapDay)
        {
            alerts.Add(new("alt_gap", AlertSeverity.Critical,
                $"基础交通燃油断供（累计 -{w.TotalFuelGap:N0}）",
                $"首次短缺发生于第 {gapDay} 日，请立即前往调度核查预留或合同。",
                "去调度", ActionTarget.Dispatch));
        }
        else if (!w.Complete && freeFuel < 1200)
        {
            alerts.Add(new("alt_low_fuel", AlertSeverity.Warning,
                $"上海港可用油偏紧（余 {freeFuel:N0} 份）",
                $"硬预留已锁定 {port.Held:N0} 份，接近基础交通警戒线。",
                "聚焦港口", ActionTarget.MapSite, "S"));
        }

        if (!w.Complete && w.Crisis >= r.CrisisThreshold)
        {
            alerts.Add(new("alt_crisis", AlertSeverity.Warning,
                $"东亚危机升温至 {w.Crisis}",
                $"已达警戒线 {r.CrisisThreshold}，舰队护航费升至 {r.CrisisFee:N0} 份。",
                "查看外交", ActionTarget.Diplomacy));
        }

        if (!w.Complete && w.Day >= r.ReserveDay && w.Day < r.SowDay && farmFuelNow < r.FarmDemand)
        {
            alerts.Add(new("alt_sow_urgent", AlertSeverity.Critical,
                $"春耕尚缺 {r.FarmDemand - farmFuelNow:N0} 份燃油",
                farm.Held > 0 ? $"农区预留 {farm.Held:N0} 份，播种后才释放" :
                late.Length > 0
                    ? $"晚到 {late.Sum(b => b.Amount):N0} · 最早 D{Available(late[0])} 晨可用"
                    : $"D{r.SowDay - 1} 晚前需卸入农区",
                "看时刻表", ActionTarget.Dispatch, "timetable"));
        }
        else if (!w.Complete && w.Plan.ExtraGrain > 0 && w.Day < r.ReserveDay)
        {
            alerts.Add(new("alt_grain_clash", AlertSeverity.Warning,
                "加运粮食可能挤占油车轨道",
                "主干铁路双向共用载量，请提前在调度台对比草案预测。",
                "对比草案", ActionTarget.Dispatch));
        }

        if ((session.ActivePolicy.Closed?.Length ?? 0) > 0)
        {
            string closedId = session.ActivePolicy.Closed![0];
            alerts.Add(new("alt_closed_route", AlertSeverity.Warning,
                $"线路 {closedId} 当前处于封闭状态",
                "货流将被迫绕行或滞留，请确认是否为刻意调度。",
                "检视线路", ActionTarget.MapRoute, closedId));
        }

        AppendWorldMapAlerts(session.WorldMap, alerts);

        if (alerts.Count == 0 && !w.Complete)
        {
            alerts.Add(new("alt_steady", AlertSeverity.Info,
                w.Day < r.ContractDay && factory.Goods >= 2000
                    ? "江淮工厂已备足首份合同设备"
                    : "当前补给线运转平稳",
                w.Day < r.ContractDay
                    ? "可随时点「调度」提前对比油港扩建、铁路改造与小单的 90 日预测。"
                    : "按空格推进日期，或点击顶栏关键节点直达下次决策窗口。",
                "打开调度", ActionTarget.Dispatch));
        }

        var orderedAlerts = alerts
            .OrderByDescending(a => a.Severity)
            .Take(3)
            .ToArray();

        // 4. Contextual advisor voice
        int advIdx = pendingEv?.AdvisorIndex
            ?? (w.FirstFuelGap != null ? 0 : w.Day >= r.ReserveDay - 5 && w.Day <= r.SowDay ? 4 : w.Crisis >= r.CrisisThreshold ? 2 : w.Complete ? 0 : 1);
        string advQuote = orderedAlerts[0].Severity == AlertSeverity.Critical
            ? "先保命脉再谈远略。点上方预警卡片可直接切到对应处决台。"
            : w.Day == 0
                ? "点击「立即拍板」处理上海港来电；若想纵览全局，可随时按空格推进或开调度台。"
                : $"距下次窗口「{nextLabel}」尚有 {Math.Max(0, nextDay - w.Day)} 日，保持可调拨油与运力充裕。";

        return new SituationBrief(
            actLabel, chapterTitle, directive,
            nextDay, nextLabel, Math.Max(0, nextDay - w.Day),
            [supplyGoal, sowGoal],
            orderedAlerts,
            advIdx, advQuote);
    }

    private static SituationBrief EvaluateGrandCampaign(CampaignSession session, GrandCampaignState gc, TheaterTopology? theater)
    {
        bool sandbox = session.StrategyDirective.Mode == VictoryMode.Sandbox;
        int year = gc.Date.Year;
        string actLabel = sandbox ? "1950+ 自由沙盒" : year <= 1938 ? "大战略 · 重建秩序" : year <= 1941 ? "大战略 · 风暴前夜" : year <= 1945 ? "大战略 · 全球抉择" : "大战略 · 新世界";
        string chapterTitle = gc.WorldOrderTitle;
        string directive = gc.PendingDecision != null
            ? $"重大节点停表：{gc.PendingDecision.Title}，请前往大战略控制台拍板。"
            : sandbox
                ? "无限沙盒已开启，可自由调整东亚战区、外交公开与长期发展愿景。"
                : $"持续经略至 1949 年底（当前 {gc.Date:yyyy年M月}），兼顾油路、备件替代与民心。";

        var fuelGoal = new ObjectiveGoal(
            "gc_fuel",
            "国家能源与战备稳态",
            $"燃油 {gc.Fuel:N0} · 战备 {gc.MilitaryReadinessPct}% · 缺供 {GrandSupplyRecord.Read(session.World, gc).Count}",
            Math.Clamp(gc.MilitaryReadinessPct, 0, 100),
            gc.Reached1949End && gc.TotalShortageDays == 0,
            gc.Fuel < 1000 || gc.ControlUnits < 15,
            "国产替代完成后可摆脱海外精密控制件断供制约。");

        var subGoal = new ObjectiveGoal(
            "gc_sub",
            "精密控制件国产替代",
            gc.SubstitutionComplete ? "已全线达产（自主可控）" : $"替代进度 {gc.DomesticSubstitutionProgress}%",
            gc.DomesticSubstitutionProgress,
            gc.SubstitutionComplete,
            !gc.SubstitutionComplete && gc.ControlUnits < 20,
            "在工民治理署或续局过程中推进国产替代工程。");

        var alerts = new List<StrategicAlert>();
        if (gc.PendingDecision != null)
        {
            alerts.Add(new("gc_evt", AlertSeverity.ActionNeeded,
                $"待拍板：{gc.PendingDecision.Title}",
                $"{gc.PendingDecision.InitiatorName}来电 · 推进已在此节点自动暂停。",
                "前往拍板", ActionTarget.Grand));
        }

        var blocked = session.TheaterDirective.BlockedZones ?? [];
        if (blocked.Length > 0)
        {
            alerts.Add(new("gc_blk", AlertSeverity.Warning,
                $"东亚海区封锁：{string.Join(" / ", blocked)}",
                theater != null ? "航路已自动重新寻路绕行，海运吞吐受压。" : "海运进口受限，可切东亚十五区战区处置。",
                "看战区图", ActionTarget.Theater));
        }

        if (gc.CoalitionStageIndex >= (int)CoalitionStage.TradeRestrictions)
        {
            alerts.Add(new("gc_coal", AlertSeverity.Critical,
                "列强进入贸易限制阶梯",
                "进口油料遭遇明显折损，建议外交缓和或加紧国内替代。",
                "看外交司", ActionTarget.Diplomacy));
        }

        AppendWorldMapAlerts(session.WorldMap, alerts);

        if (gc.ActiveProjects is { Length: > 0 } projs && alerts.Count < 3)
        {
            var p0 = projs[0];
            alerts.Add(new("gc_proj", AlertSeverity.Info,
                $"国家工程施工：{p0.Name} ({p0.ProgressPct}%)",
                $"距竣工尚余 {p0.DaysRemaining} 日（当前在建 {projs.Length}/{NationalProjectCatalog.MaxConcurrentProjects} 项）。",
                "看工程队", ActionTarget.Grand));
        }

        if (alerts.Count == 0)
        {
            alerts.Add(new("gc_flow", AlertSeverity.Info,
                "全国大战略运行平稳",
                $"财政 {gc.Treasury:N0} · 百户覆盖 {gc.HouseholdCoveragePct}% · 满意度 {gc.Satisfaction:F1}",
                "打开续局", ActionTarget.Grand));
        }

        int daysLeft = sandbox ? 0 : Math.Max(0, GrandCampaignEngine.GrandEndDate.DayNumber - gc.Date.DayNumber);
        return new SituationBrief(
            actLabel, chapterTitle, directive,
            gc.Day + daysLeft, sandbox ? "无限期" : "1949终章", daysLeft,
            [fuelGoal, subGoal],
            alerts.OrderByDescending(a => a.Severity).Take(3).ToArray(),
            gc.PendingDecision?.AdvisorIndex ?? 0,
            gc.PendingDecision?.AdvisorAdvice ?? "统筹十四年全局：每一次外事公开与基建选择都会在后半叶显现回响。");
    }

    private static void AppendWorldMapAlerts(WorldMapState? wm, List<StrategicAlert> alerts)
    {
        if (wm == null) return;
        var atlas = WorldAtlas.Default;

        // 1. Enemy counter-attack in progress -> critical deploy reinforcement alert
        var counterOp = WorldMapEngine.GetActiveOperations(wm).FirstOrDefault(o => !o.IsPlayerAttack);
        if (counterOp != null)
        {
            var reg = atlas.Region(counterOp.TargetRegionId);
            var atk = atlas.Nation(counterOp.AttackerCode);
            int gar = WorldMapEngine.GarrisonPower(atlas, wm, reg.Id);
            int enemyPow = wm.NationStrength.GetValueOrDefault(atk.Code, atk.MilitaryPower);
            alerts.Add(new($"wm_ca_{reg.Id}", AlertSeverity.Critical,
                $"{atk.Name}反扑{reg.Name}（剩 {counterOp.DaysRemaining} 日）",
                $"驻防 {gar} 对敌 {enemyPow} · 立即调派空闲编队增援防区！",
                "调防增援", ActionTarget.WorldDeploy, reg.Id));
        }

        // 2. Coalition 3-day intervention warning -> critical diplomacy/frontline alert
        if (wm.InterventionDays is { Count: > 0 } notices)
        {
            var first = notices.OrderBy(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).First();
            var nat = atlas.FindNation(first.Key);
            var capReg = atlas.Regions.FirstOrDefault(r => r.OwnerCode == first.Key)?.Id ?? "CHN_EAST";
            int daysLeft = Math.Max(0, first.Value - wm.CurrentDay);
            alerts.Add(new($"wm_int_{first.Key}", AlertSeverity.Critical,
                $"{nat?.Name ?? first.Key}发出参战警告（剩 {daysLeft} 日）",
                $"最早第 {first.Value} 日加入战争；停战或将紧张度压至 70 以下可解除。",
                "查看危局", ActionTarget.WorldRegion, capReg));
        }

        // 3. Player offensive suffering supply delay -> critical supply alert
        var delayedOp = WorldMapEngine.GetPlayerActiveOperations(wm).FirstOrDefault(o => o.SupplyDelayDays > 0);
        if (delayedOp != null)
        {
            var reg = atlas.Region(delayedOp.TargetRegionId);
            alerts.Add(new($"wm_sup_{reg.Id}", AlertSeverity.Critical,
                $"{reg.Name}攻势断供（{delayedOp.SupplyDelayDays}/{WorldMapEngine.SupplyDelayLimit} 日）",
                "燃油或工业品不足导致推进暂停，连续 3 日断供部队将撤回。",
                "检视前线", ActionTarget.WorldRegion, reg.Id));
        }

        // 4. Encircled CHN-controlled province -> warning alert
        foreach (var r in atlas.Regions)
        {
            if (r.OwnerCode == WorldMapEngine.PlayerNationCode) continue;
            if (WorldMapEngine.GetRegionController(atlas, wm, r.Id) != WorldMapEngine.PlayerNationCode) continue;
            var sup = WorldMapEngine.ComputeSupplyStatus(atlas, wm, r.Id);
            if (sup.IsEncircled)
            {
                alerts.Add(new($"wm_enc_{r.Id}", AlertSeverity.Warning,
                    $"{r.Name}孤立断供（驻防 -35%）",
                    "该占领区与本土及沿海港口失去陆海连接，请尽快打通补给廊道。",
                    "定位战区", ActionTarget.WorldRegion, r.Id));
                break;
            }
        }
    }
}
