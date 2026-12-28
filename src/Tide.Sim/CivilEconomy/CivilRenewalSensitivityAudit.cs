using System.Text;

namespace Tide.Sim;

/// <summary>A measured stock ledger; the settlement is authoritative, new projects are paid afterward.</summary>
public sealed record CivilStockDay(
    int ElapsedDay, DateOnly Date, int DomesticProduced, int PlannedNet, int StoredDelta,
    int SettledStock, int ProjectDebit, int ClosingStock);

public sealed record CivilStockTrace(string Name, int OpeningStock, CivilStockDay[] Days, int ScheduledDebitAfterObservation = 0);

public sealed record CivilRenewalOption(int RequestsPerDay, int OptionalReserve, bool EarmarkScheduledProjects = false);

public sealed record CivilRenewalOutcome(
    CivilRenewalOption Option, int LastObservedDay, int? ConflictDay, string? Conflict,
    int Requested, int Serviced, int Backlog, int? FirstServiceShortDay, int ServiceShortDays,
    int BelowReserveAfterMandatoryDays, int ClosingBelowBaseReserveDays, int MinimumStock, int EndingStock,
    int OverflowUnits, int OverflowDays, int MandatoryUnmetUnits, int ProjectDebits, bool Conserved);

public sealed record CivilRenewalRoute(CivilStockTrace Observed, CivilRenewalOutcome[] Outcomes);

public sealed record CivilRenewalReport(string PlanId, int HorizonDays, CivilRenewalRoute[] Routes, string[] Errors)
{
    public bool Passed => Errors.Length == 0 && Routes.All(r => r.Outcomes.All(o => o.Conserved));
}

/// <summary>
/// An audit-only sensitivity experiment. Replay the MEASURED aggregate control-stock net in a
/// shadow account; hypothetical additional civilian service orders consume only stock above a
/// chosen reserve. No service order, benefit, or price enters the real campaign or any save.
/// </summary>
public static class CivilRenewalSensitivityAuditor
{
    // Current long-campaign warehouse limit. Every measured day is independently checked against
    // actual engine settlement; drift in the engine limit makes this audit fail, not silently adapt.
    public const int AuditedStockCapacity = 2000;
    public const int DefaultHorizon = 730;

    public static CivilRenewalReport RunAudit(Scenario scenario, TheaterTopology map, string planId,
        int horizonDays = DefaultHorizon)
    {
        if (horizonDays is < 1 or > 730) throw new ArgumentOutOfRangeException(nameof(horizonDays));
        var errors = new List<string>();
        var routes = new List<CivilRenewalRoute>();
        int? initial = null;
        DateOnly? initialDate = null;
        foreach (bool invest in new[] { false, true })
        {
            string name = invest ? "双槽 工→铁→民" : "保留储备";
            var session = new CampaignSession(scenario, scenario.Select(planId));
            session.StepTo(scenario.Duration);
            var entered = session.EnterGrandCampaignMode(map, "civil-renewal-audit");
            if (entered.Status != ReceiptStatus.Accepted) throw new InvalidOperationException(entered.Message);
            var state = session.GrandCampaign!;
            int opening = state.ControlUnits;
            int openingDay = state.Day;
            DateOnly date = state.Date;
            initial ??= opening;
            initialDate ??= date;
            if (opening != initial || date != initialDate)
                errors.Add($"{name}：实际开局库存或日期与对照不同。");

            var days = new List<CivilStockDay>();
            int PayProjects(int elapsed)
            {
                if (!invest) return 0;
                string[] ids = elapsed switch
                {
                    0 => ["proj_control_line", "proj_elec_rail"],
                    90 => ["proj_urban_grid"],
                    _ => []
                };
                int total = 0;
                foreach (var id in ids)
                {
                    var before = session.GrandCampaign!;
                    var quote = GrandCampaignEngine.PreviewNationalProject(before, id, allowAfter1949: false);
                    var receipt = session.StartNationalProject(id, "civil-renewal-audit");
                    var after = session.GrandCampaign!;
                    int debit = before.ControlUnits - after.ControlUnits;
                    if (!quote.CanStart || receipt.Status != ReceiptStatus.Accepted ||
                        debit != NationalProjectCatalog.Find(id)!.ControlCost || quote.After != NationalProjectBalances.From(after))
                        errors.Add($"{name} D{elapsed}：实际工程立项与共享成本规则不符：{receipt.Message}");
                    total += debit;
                }
                return total;
            }

            var startDebit = PayProjects(0);
            days.Add(new(0, date, 0, 0, 0, opening, startDebit, session.GrandCampaign!.ControlUnits));
            for (int elapsed = 1; elapsed <= horizonDays; elapsed++)
            {
                int before = session.GrandCampaign!.ControlUnits;
                var receipt = session.AdvanceGrandCampaignDays(map, 1, stopOnEvent: false,
                    issuer: "civil-renewal-audit", pauseForDecision: false);
                var settled = session.GrandCampaign!;
                if (receipt.Status != ReceiptStatus.Accepted || settled.Day != openingDay + elapsed ||
                    settled.Date != date.AddDays(elapsed))
                {
                    errors.Add($"{name} D{elapsed}：实际推进或日期不一致。");
                    break;
                }
                var flow = settled.LastFlow;
                if (flow.Storage == null || flow.StoredControlDelta != settled.ControlUnits - before ||
                    settled.ControlUnits != Math.Clamp(before + flow.ControlDelta, 0, AuditedStockCapacity))
                    errors.Add($"{name} D{elapsed}：实际计划净流与实入库账不匹配。");
                int debit = PayProjects(elapsed);
                days.Add(new(elapsed, settled.Date, flow.DomesticControlOutput, flow.ControlDelta, flow.StoredControlDelta,
                    settled.ControlUnits, debit, session.GrandCampaign!.ControlUnits));
            }

            int laterKnownDebit = invest && horizonDays < 90 ? NationalProjectCatalog.Find("proj_urban_grid")!.ControlCost : 0;
            var trace = new CivilStockTrace(name, opening, days.ToArray(), laterKnownDebit);
            var options = new List<CivilRenewalOption> { new(0, 0) };
            foreach (int service in new[] { 1, 3, 5 })
                foreach (int reserve in new[] { 0, 18, 90 })
                    options.Add(new(service, reserve));
            if (invest)
                foreach (int service in new[] { 3, 5 })
                    foreach (int reserve in new[] { 18, 90 })
                        options.Add(new(service, reserve, EarmarkScheduledProjects: true));
            var outcomes = options.Select(o => ReplayShadow(trace, o)).ToArray();
            var noProgram = outcomes[0];
            if (noProgram.Conflict != null || noProgram.LastObservedDay != horizonDays ||
                noProgram.EndingStock != trace.Days[^1].ClosingStock)
                errors.Add($"{name}：无额外服务的影子账未复现实际账。");
            routes.Add(new(trace, outcomes));
        }
        return new(planId, horizonDays, routes.ToArray(), errors.ToArray());
    }

    public static CivilRenewalOutcome ReplayShadow(CivilStockTrace trace, CivilRenewalOption option)
    {
        if (option.RequestsPerDay < 0 || option.OptionalReserve < 0 || option.OptionalReserve > AuditedStockCapacity ||
            trace.Days.Length == 0 || trace.Days[0].ElapsedDay != 0 || trace.ScheduledDebitAfterObservation < 0)
            throw new ArgumentException("影子审计参数或实际账本无效。");

        int stock = trace.OpeningStock;
        int requested = 0, serviced = 0, shortDays = 0, belowReserveDays = 0, closingBelowReserveDays = 0, minStock = stock;
        int spill = 0, spillDays = 0, unmet = 0, projectDebits = 0, accountedNet = 0, lastDay = 0;
        int? firstShort = null, conflictDay = null;
        string? conflict = null;
        bool consistent = stock >= 0 && stock <= AuditedStockCapacity;
        int observedPrevious = trace.OpeningStock;
        int remainingScheduledDebits = trace.Days.Sum(d => d.ProjectDebit) + trace.ScheduledDebitAfterObservation;

        foreach (var d in trace.Days)
        {
            bool opening = d.ElapsedDay == 0;
            if (!opening && (d.ElapsedDay != lastDay + 1 || d.Date != trace.Days[0].Date.AddDays(d.ElapsedDay)))
            {
                consistent = false;
                break;
            }
            int observedExpected = opening ? observedPrevious
                : Math.Clamp(observedPrevious + d.PlannedNet, 0, AuditedStockCapacity);
            if (d.SettledStock != observedExpected || d.StoredDelta != observedExpected - observedPrevious ||
                d.ProjectDebit < 0 || d.ProjectDebit > observedExpected || d.ClosingStock != observedExpected - d.ProjectDebit)
            {
                consistent = false;
                break;
            }
            observedPrevious = d.ClosingStock;

            // A day emits a hypothetical number of municipal maintenance requests, with exactly the
            // same number of assumed service slots. One hypothetical request consumes one virtual X;
            // reserved stock is never drawn down by this EXTRA program. Existing mandatory flows and
            // separately authorized building payments still follow the recorded ledger.
            int raw = stock + d.PlannedNet;
            int baseAvailable = Math.Max(raw, 0);
            int due = opening ? 0 : option.RequestsPerDay;
            int outstanding = requested + due - serviced;
            int effectiveReserve = option.OptionalReserve + (option.EarmarkScheduledProjects ? remainingScheduledDebits : 0);
            int allowed = Math.Max(0, baseAvailable - effectiveReserve);
            int used = Math.Min(due, Math.Min(outstanding, allowed));
            int adjusted = baseAvailable - used;
            int afterService = Math.Min(AuditedStockCapacity, adjusted);
            int todayUnmet = Math.Max(0, -raw);
            int todayOverflow = Math.Max(0, adjusted - AuditedStockCapacity);

            // The aggregate engine uses positive-vs-zero control stock for other coupled outputs.
            // Do NOT extrapolate frozen observed flows after crossing that boundary or after a
            // recorded building payment becomes unaffordable. Stop before the first incompatible day.
            if ((afterService == 0) != (d.SettledStock == 0))
            {
                conflictDay = d.ElapsedDay;
                conflict = "额外服务改变实际正库存/零库存状态，其他耦合量可能变化";
                break;
            }
            if (d.ProjectDebit > afterService)
            {
                conflictDay = d.ElapsedDay;
                conflict = $"固定工程付款缺 {d.ProjectDebit - afterService} 件，不能继续假定原立项";
                break;
            }

            if (option.RequestsPerDay == 0 && afterService != d.SettledStock)
                consistent = false; // no hypothetical order must reproduce every physical closing point
            if (used > 0 && adjusted < effectiveReserve)
                consistent = false;
            if (!opening && due > 0)
            {
                if (baseAvailable < effectiveReserve) belowReserveDays++;
                if (used < due)
                {
                    firstShort ??= d.ElapsedDay;
                    shortDays++;
                }
            }
            requested += due;
            serviced += used;
            spill += todayOverflow;
            if (todayOverflow > 0) spillDays++;
            unmet += todayUnmet;
            accountedNet += d.PlannedNet;
            projectDebits += d.ProjectDebit;
            remainingScheduledDebits -= d.ProjectDebit;
            stock = afterService - d.ProjectDebit;
            if (!opening && due > 0 && stock < option.OptionalReserve) closingBelowReserveDays++;
            minStock = Math.Min(minStock, stock);
            lastDay = d.ElapsedDay;
        }

        int reconstructed = trace.OpeningStock + accountedNet + unmet - spill - serviced - projectDebits;
        bool conserved = consistent && reconstructed == stock && stock >= 0 && serviced <= requested;
        return new(option, lastDay, conflictDay, conflict, requested, serviced, requested - serviced,
            firstShort, shortDays, belowReserveDays, closingBelowReserveDays, minStock, stock, spill, spillDays, unmet, projectDebits, conserved);
    }

    public static string FormatMarkdown(CivilRenewalReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 民用设备检修资源敏感性（影子审计，不是新增游戏规则）");
        sb.AppendLine($"\n真实开局 `{report.PlanId}`；每天推进1日，共请求观察 {report.HorizonDays} 日。储备对照无工程，工→铁→民沿R08双槽在D0开工前两项、D90第三项；不下其他命令，不因待批复暂停。");
        sb.AppendLine("GDD 04 §7采用虚构X和一份常规检修消耗一件的独立试验；GDD 07 §8要求公共服务按实际人、设施和物料服务能力结算。此处借用单位而非正式成本，暂不改游戏的总需求、产量、项目价格或存档。");
        sb.AppendLine("每天假定增加1/3/5份民用检修请求及同数服务位，按先到先处理的总量账支付（每份1虚构X）；只使用实际计划净流后的可留库存，保留0/18/90件的选项用于参数敏感性，不代表已经具备所需维修设施/班组。未付留下未结请求，现有工程付款可使用储备。实际引擎净流聚合了基础需求，无法从它分出已有民用需求，额外请求不得解释为现有费用。另在投资路线测试已知计划的工程专用预留：加上尚未支付的预定工程金额（已明确安排但在观察窗外的付款仍计入；不使用未来产量或隐含事件信息）。");
        sb.AppendLine("服务份数只代表假设性检修订单实际拨料，不证明服务已经验收、居民覆盖率提升或产生收入。影子不回灌其他引擎状态；若库存正/零状态发生改变或原建设付款不可行，停止在上一可比日，不能把提前终止的结果当完整终点。");
        sb.AppendLine($"\n实际账本及影子守恒门禁：**{(report.Passed ? "PASS" : "FAIL")}**");
        foreach (string error in report.Errors) sb.AppendLine($"- {error}");
        sb.AppendLine("\n### 原引擎实际控制件收支");
        sb.AppendLine("自产为实测每日本地产量；净计划额已包含其他补充与合计需求，不能与自产重复相加。溢出为计划净额超过实际入库的部分，短缺为反向差额。");
        sb.AppendLine("\n|真实路线|实际末日|初存|自产累计|计划净额|实际入库净额|工程付款|累计溢出量/日|未满足净额|末存|");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var route in report.Routes)
        {
            var trace = route.Observed;
            int overflowUnits = trace.Days.Sum(d => GrandStorageMovement.Overflow(d.PlannedNet, d.StoredDelta));
            int overflowDays = trace.Days.Count(d => GrandStorageMovement.Overflow(d.PlannedNet, d.StoredDelta) > 0);
            int unmet = trace.Days.Sum(d => GrandStorageMovement.Unmet(d.PlannedNet, d.StoredDelta));
            sb.AppendLine($"|{trace.Name}|{trace.Days[^1].ElapsedDay}|{trace.OpeningStock}|{trace.Days.Sum(d => d.DomesticProduced)}|{trace.Days.Sum(d => d.PlannedNet)}|{trace.Days.Sum(d => d.StoredDelta)}|{trace.Days.Sum(d => d.ProjectDebit)}|{overflowUnits}/{overflowDays}|{unmet}|{trace.Days[^1].ClosingStock}|");
        }
        sb.AppendLine("\n### 影子额外服务选择");
        sb.AppendLine("同一真实流量路径，按额外审批额度与储备选择分别计算；不加权排名。保留库存只约束额外订单，不阻止既有刚性需求和已安排工程。专用预留另保留已公布的计划工程付款。低于有效保留按刚性流后、付额外请求前统计；收盘低于基础保留为工程付款后的状态。库存栏为最后可比日，不一定是请求观察终点。");
        sb.AppendLine("\n|真实路线|假设请求/日|基础保留|工程专用预留|最后可比日|已拨料/总请求|未结请求|短拨日|首次短拨|刚性流后低于有效保留日|收盘低于基础保留日|最低/末存|溢出量/日|净流短缺量|止步原因|");
        sb.AppendLine("|---|---:|---:|---|---:|---:|---:|---:|---|---:|---:|---|---|---:|---|");
        foreach (var route in report.Routes)
            foreach (var o in route.Outcomes)
            {
                string firstShort = o.FirstServiceShortDay is int f ? $"D{f}" : "—";
                string stop = o.ConflictDay is int c ? $"D{c} {o.Conflict}" : "—";
                sb.AppendLine($"|{route.Observed.Name}|{o.Option.RequestsPerDay}|{o.Option.OptionalReserve}|{(o.Option.EarmarkScheduledProjects ? "是" : "否")}|D{o.LastObservedDay}|{o.Serviced}/{o.Requested}|{o.Backlog}|{o.ServiceShortDays}|{firstShort}|{o.BelowReserveAfterMandatoryDays}|{o.ClosingBelowBaseReserveDays}|{o.MinimumStock}/{o.EndingStock}|{o.OverflowUnits}/{o.OverflowDays}|{o.MandatoryUnmetUnits}|{stop}|");
            }
        return sb.ToString();
    }
}
