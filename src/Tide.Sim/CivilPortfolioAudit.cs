using System.Text;

namespace Tide.Sim;

public sealed record CivilProjectWait(
    string ProjectId, int? FirstLegalMorning, int? StartElapsedDay, int? CompletionElapsedDay,
    int WaitingDays, int SlotFullDays, int ShortageDays, int SerialPolicyDays, int EarlierPriorityDays,
    NationalProjectBalances MaxObservedDeficit);

public sealed record CivilPortfolioPoint(
    int ElapsedDay, int ActualDay, DateOnly Date, NationalProjectBalances Reserve,
    NationalProjectBalances Invested, int ActiveCount, int StartedCount, int CompletedCount,
    int Fuel, int HouseholdCoveragePct, int EmploymentPct, int SatisfactionPermille);

public sealed record CivilPortfolioRoute(
    string Name, int PolicySlots, string[] PriorityOrder, CivilProjectWait[] Projects, CivilPortfolioPoint[] Points,
    int ControlOverflowDays, int? FirstControlOverflowDay);

public sealed record CivilPortfolioReport(
    string PlanId, int HorizonDays, CivilPortfolioPoint Opening, CivilPortfolioRoute[] Routes, string[] Errors)
{
    public bool Passed => Errors.Length == 0;
}

/// <summary>
/// Same opening, calendar and daily update cadence; enumerate only fictional civilian investment priority
/// orders. Strict priority, no later-queued project may jump ahead, no other player commands.
/// </summary>
public static class CivilPortfolioAuditor
{
    public const int DefaultHorizon = 365;
    private static readonly string[] ProjectIds = ["proj_control_line", "proj_elec_rail", "proj_urban_grid"];
    private static readonly NationalProjectBalances Zero = new(0, 0, 0);

    private sealed class Trace(string id)
    {
        public string Id => id;
        public NationalProjectDef Def { get; } = NationalProjectCatalog.Find(id)!;
        public int? FirstLegal;
        public int? Start;
        public int? Completion;
        public int Waiting;
        public int Slots;
        public int Shortage;
        public int Serial;
        public int Priority;
        public NationalProjectBalances MaxDeficit = Zero;

        public CivilProjectWait ToResult() => new(Id, FirstLegal, Start, Completion, Waiting, Slots,
            Shortage, Serial, Priority, MaxDeficit);
    }

    public static CivilPortfolioReport RunAudit(Scenario scenario, TheaterTopology map, string planId,
        int horizonDays = DefaultHorizon)
    {
        if (horizonDays is < 1 or > 730)
            throw new ArgumentOutOfRangeException(nameof(horizonDays), "民用投资审计窗口须为 1–730 日。");

        var routeSpecs = new List<(string Name, int PolicySlots, string[] Order)> { ("保留储备", 0, []) };
        foreach (int first in Enumerable.Range(0, ProjectIds.Length))
            foreach (int second in Enumerable.Range(0, ProjectIds.Length).Where(i => i != first))
            {
                int third = Enumerable.Range(0, ProjectIds.Length).Single(i => i != first && i != second);
                string[] order = [ProjectIds[first], ProjectIds[second], ProjectIds[third]];
                string label = string.Join("→", order.Select(ShortName));
                routeSpecs.Add(($"顺序 {label}", 1, order));
                routeSpecs.Add(($"双槽 {label}", NationalProjectCatalog.MaxConcurrentProjects, order));
            }
        int[] checkpoints = new[] { 0, 30, 90, 120, 180, 240, 300, 365, horizonDays }
            .Where(d => d <= horizonDays).Distinct().Order().ToArray();

        CivilPortfolioPoint? opening = null;
        var routes = new List<CivilPortfolioRoute>();
        var errors = new List<string>();
        foreach (var spec in routeSpecs)
        {
            var session = new CampaignSession(scenario, scenario.Select(planId));
            session.StepTo(scenario.Duration);
            var entered = session.EnterGrandCampaignMode(map, "civil-sequence-audit");
            if (entered.Status != ReceiptStatus.Accepted)
                throw new InvalidOperationException(entered.Message);
            var initialized = session.GrandCampaign ?? throw new InvalidOperationException("缺少续局状态");
            var comparison = Point(initialized, 0, Zero, 0, 0);
            if (opening == null) opening = comparison;
            else if (opening != comparison)
                throw new InvalidOperationException("民用投资路线起点不同");
            if (comparison.ActiveCount != 0 || ProjectIds.Any(initialized.HasProject))
                throw new InvalidOperationException("民用投资对照要求三个待建项目均未立项或竣工。");

            var traces = spec.Order.Select(id => new Trace(id)).ToArray();
            var points = new List<CivilPortfolioPoint>();
            var invested = Zero;
            int overflowDays = 0;
            int? firstOverflow = null;
            void Error(int elapsed, string message) => errors.Add($"{spec.Name} D{elapsed}：{message}");

            for (int elapsed = 0; elapsed <= horizonDays; elapsed++)
            {
                var morning = session.GrandCampaign!;
                if (morning.Day != initialized.Day + elapsed || morning.Date != initialized.Date.AddDays(elapsed))
                {
                    Error(elapsed, "实际日历与同截面日历不一致。");
                    break;
                }
                if (elapsed > 0 && morning.LastFlow.ControlDelta > 0 &&
                    GrandStorageMovement.Overflow(morning.LastFlow.ControlDelta, morning.LastFlow.StoredControlDelta) > 0)
                {
                    overflowDays++;
                    firstOverflow ??= elapsed;
                }

                foreach (var t in traces)
                {
                    var active = morning.ActiveProjects?.FirstOrDefault(p => p.Id == t.Id);
                    if (t.Start == null)
                    {
                        if (active != null || morning.HasProject(t.Id))
                            Error(elapsed, $"{t.Id} 未立项却已在建或竣工。");
                        // Earliest legal morning in THIS route, before today's ordered new spending.
                        if (t.FirstLegal == null && GrandCampaignEngine.PreviewNationalProject(morning, t.Id,
                                allowAfter1949: false).CanStart)
                            t.FirstLegal = elapsed;
                    }
                    else if (morning.HasProject(t.Id))
                    {
                        if (t.Completion == null)
                        {
                            t.Completion = elapsed;
                            if (elapsed != t.Start + t.Def.DurationDays)
                                Error(elapsed, $"{t.Id} 竣工日与实际开工日+工期不符。");
                        }
                    }
                    else if (active == null || active.DaysElapsed != elapsed - t.Start ||
                             elapsed >= t.Start + t.Def.DurationDays)
                        Error(elapsed, $"{t.Id} 在建队列与实际日数不符。");
                }

                // Start the ordered head(s) while the policy has capacity AND the real engine permits it.
                foreach (var t in traces.Where(x => x.Start == null))
                {
                    var before = session.GrandCampaign!;
                    if ((before.ActiveProjects?.Length ?? 0) >= spec.PolicySlots) break;
                    var preview = GrandCampaignEngine.PreviewNationalProject(before, t.Id, allowAfter1949: false);
                    if (!preview.CanStart) break;
                    var receipt = session.StartNationalProject(t.Id, "civil-sequence-audit");
                    var after = session.GrandCampaign!;
                    if (receipt.Status != ReceiptStatus.Accepted)
                    {
                        Error(elapsed, $"{t.Id} 合法预览后拒绝实际开工：{receipt.Message}");
                        break;
                    }
                    var debit = Difference(NationalProjectBalances.From(before), NationalProjectBalances.From(after));
                    var cost = new NationalProjectBalances(t.Def.GoodsCost, t.Def.TreasuryCost, t.Def.ControlCost);
                    if (debit != cost || preview.After != NationalProjectBalances.From(after) ||
                        preview.ExpectedCompletionDate != morning.Date.AddDays(t.Def.DurationDays) ||
                        !after.IsProjectActive(t.Id))
                        Error(elapsed, $"{t.Id} 实际开工、扣款或预计竣工日与规则不符。");
                    t.Start = elapsed;
                    invested = Sum(invested, debit); // actual debits, not balance change across a simulated day
                }

                var state = session.GrandCampaign!;
                int activeCount = state.ActiveProjects?.Length ?? 0;
                if (activeCount > spec.PolicySlots || activeCount > NationalProjectCatalog.MaxConcurrentProjects ||
                    state.Goods < 0 || state.Treasury < 0 || state.ControlUnits < 0)
                    Error(elapsed, "施工槽位或库存门禁失效。");

                var pending = traces.Where(x => x.Start == null).ToArray();
                if (pending.Length > 0 && activeCount < spec.PolicySlots &&
                    GrandCampaignEngine.PreviewNationalProject(state, pending[0].Id, allowAfter1949: false).CanStart)
                    Error(elapsed, "队首先行且满足规则/策略时没有开工。");
                if (elapsed < horizonDays)
                {
                    // A waiting day is one complete calendar interval after today's decisions. The
                    // following flags overlap and do not add up to a unique cause of the wait.
                    for (int i = 0; i < pending.Length; i++)
                    {
                        var t = pending[i];
                        t.Waiting++;
                        if (activeCount >= NationalProjectCatalog.MaxConcurrentProjects) t.Slots++;
                        if (spec.PolicySlots == 1 && activeCount >= 1) t.Serial++;
                        if (i > 0) t.Priority++;
                        if (NationalProjectCatalog.MissingResources(state, t.Def) != null)
                        {
                            t.Shortage++;
                            var deficit = new NationalProjectBalances(
                                Math.Max(0, t.Def.GoodsCost - state.Goods),
                                Math.Max(0, t.Def.TreasuryCost - state.Treasury),
                                Math.Max(0, t.Def.ControlCost - state.ControlUnits));
                            t.MaxDeficit = Max(t.MaxDeficit, deficit);
                        }
                    }
                }

                if (Array.BinarySearch(checkpoints, elapsed) >= 0)
                    points.Add(Point(state, elapsed, invested, traces.Count(t => t.Start.HasValue),
                        traces.Count(t => t.Completion.HasValue)));
                if (elapsed == horizonDays) break;
                var step = session.AdvanceGrandCampaignDays(map, 1, stopOnEvent: false, issuer: "civil-sequence-audit",
                    pauseForDecision: false);
                if (step.Status != ReceiptStatus.Accepted)
                {
                    Error(elapsed, $"推进失败：{step.Message}");
                    break;
                }
            }

            if (points.Count != checkpoints.Length) Error(horizonDays, "未覆盖全部同日截面。");
            foreach (var t in traces)
                if (t.Waiting != (t.Start ?? horizonDays))
                    Error(horizonDays, $"{t.Id} 等待天数与实际立项日或观察终点不一致。");
            routes.Add(new(spec.Name, spec.PolicySlots, spec.Order, traces.Select(t => t.ToResult()).ToArray(),
                points.ToArray(), overflowDays, firstOverflow));
        }

        return new(planId, horizonDays, opening!, routes.ToArray(), errors.ToArray());
    }

    private static CivilPortfolioPoint Point(GrandCampaignState s, int elapsed, NationalProjectBalances invested,
        int started, int completed) => new(elapsed, s.Day, s.Date, NationalProjectBalances.From(s), invested,
        s.ActiveProjects?.Length ?? 0, started, completed, s.Fuel, s.HouseholdCoveragePct, s.EmploymentPct, s.SatisfactionPermille);
    private static NationalProjectBalances Difference(NationalProjectBalances a, NationalProjectBalances b) =>
        new(a.Goods - b.Goods, a.Treasury - b.Treasury, a.ControlUnits - b.ControlUnits);
    private static NationalProjectBalances Sum(NationalProjectBalances a, NationalProjectBalances b) =>
        new(a.Goods + b.Goods, a.Treasury + b.Treasury, a.ControlUnits + b.ControlUnits);
    private static NationalProjectBalances Max(NationalProjectBalances a, NationalProjectBalances b) =>
        new(Math.Max(a.Goods, b.Goods), Math.Max(a.Treasury, b.Treasury), Math.Max(a.ControlUnits, b.ControlUnits));

    private static string ShortName(string id) => id switch
    {
        "proj_control_line" => "工",
        "proj_elec_rail" => "铁",
        "proj_urban_grid" => "民",
        _ => throw new ArgumentException($"不在民用投资范围：{id}")
    };

    public static string FormatMarkdown(CivilPortfolioReport report)
    {
        string Resource(NationalProjectBalances b) => $"{b.ControlUnits}/{b.Goods}/{b.Treasury}";
        string ActualDate(int? day) => day is int d ? $"D{d} ({report.Opening.Date.AddDays(d):yyyy-MM-dd})" : "未观测到";
        var sb = new StringBuilder();
        sb.AppendLine("# 民用投资顺序与双槽对照");
        sb.AppendLine($"\n开局 `{report.PlanId}`，第 {report.Opening.ActualDay} 日，{report.Opening.Date:yyyy-MM-dd}；库存（控制件/工业品/财政）{Resource(report.Opening.Reserve)}；观察 {report.HorizonDays} 日。");
        sb.AppendLine("工=工业自主，铁=交通电气化，民=社会民生。六种优先顺序分别按单槽自限、双槽可用时立即开工；队首未具备条件时不跳过。保留储备不立项。全部路线每天推进1日、无其他玩家命令（不因待批复事件暂停）。这是受控对照，不代表正常交互中所有事件选择，不作加权排名。");
        sb.AppendLine($"\n结算、开工与同日门禁：**{(report.Passed ? "PASS" : "FAIL")}**");
        foreach (string error in report.Errors) sb.AppendLine($"- {error}");
        sb.AppendLine("\n### 施工进度与真实等待");
        sb.AppendLine("首次合法日=该路线当日上午、当日新拨款前共享引擎首次允许；并非保证当天分配到槽位。等待按未立项的完整日历区间累计；后列阻塞标记可重叠，不能相加当作唯一原因。资源缺口峰值顺序同库存；未立项/未完成记录为未观测到。");
        sb.AppendLine("\n|路线|工程|首次合法日|实际立项日|实际竣工日|等待日|满槽日|资源短缺日|单槽自限日|前序等待日|峰值缺口|");
        sb.AppendLine("|---|---|---|---|---|---:|---:|---:|---:|---:|---|");
        foreach (var route in report.Routes)
            foreach (var t in route.Projects)
                sb.AppendLine($"|{route.Name}|{ShortName(t.ProjectId)}|{ActualDate(t.FirstLegalMorning)}|{ActualDate(t.StartElapsedDay)}|{ActualDate(t.CompletionElapsedDay)}|{t.WaitingDays}|{t.SlotFullDays}|{t.ShortageDays}|{t.SerialPolicyDays}|{t.EarlierPriorityDays}|{Resource(t.MaxObservedDeficit)}|");
        sb.AppendLine("\n### 每日结算的控制件溢出");
        sb.AppendLine("正计划净流量未能入库的日数（基于真实储存变动，不把到达容量但无溢出的日子计入）。与表中前置资源短缺分开判断。");
        sb.AppendLine("\n|路线|溢出日数|首次溢出日|");
        sb.AppendLine("|---|---:|---|");
        foreach (var route in report.Routes)
            sb.AppendLine($"|{route.Name}|{route.ControlOverflowDays}|{ActualDate(route.FirstControlOverflowDay)}|");
        sb.AppendLine("\n### 相同时间截面");
        sb.AppendLine("所有余额与累计投资为当日结算及本路线新拨款后的数值；累计投资仅合计开工真实扣款，不是日余额之差。");
        sb.AppendLine("\n|路线|经过日/日期|在建/已立项/已竣工|累计投资|库存|燃油|民生%|就业%|满意度|");
        sb.AppendLine("|---|---|---|---|---|---:|---:|---:|---:|");
        foreach (var route in report.Routes)
            foreach (var p in route.Points)
                sb.AppendLine($"|{route.Name}|D{p.ElapsedDay} ({p.Date:yyyy-MM-dd})|{p.ActiveCount}/{p.StartedCount}/{p.CompletedCount}|{Resource(p.Invested)}|{Resource(p.Reserve)}|{p.Fuel}|{p.HouseholdCoveragePct}|{p.EmploymentPct}|{p.SatisfactionPermille / 100.0:F2}|");
        return sb.ToString();
    }
}
