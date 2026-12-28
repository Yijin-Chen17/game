using System.Text;

namespace Tide.Sim;

public sealed record CivilInvestmentEndpoint(int Day, DateOnly Date, int Fuel, int Goods, int Grain,
    int Control, int Treasury, int HouseholdCoveragePct, int EmploymentPct, int SatisfactionPermille, int FreeSlots)
{
    public static CivilInvestmentEndpoint From(GrandCampaignState s) => new(s.Day, s.Date, s.Fuel, s.Goods,
        s.Grain, s.ControlUnits, s.Treasury, s.HouseholdCoveragePct, s.EmploymentPct, s.SatisfactionPermille,
        Math.Max(0, NationalProjectCatalog.MaxConcurrentProjects - (s.ActiveProjects?.Length ?? 0)));
}

public sealed record CivilInvestmentAlternative(string ProjectId, string Name,
    DateOnly? BaselineFirstEligible, DateOnly? DraftFirstEligible, string BaselineEndStatus, string DraftEndStatus,
    bool BaselineSelected = false, bool DraftSelected = false);

public sealed record CivilInvestmentOpportunityResult(Revision BaseRevision, int BaseDay, DateOnly BaseDate, string ProjectId,
    int RequestedDays, int ComparedDays, NationalProjectStartPreview? Quote, CivilInvestmentEndpoint? Baseline,
    CivilInvestmentEndpoint? Draft, CivilInvestmentAlternative[] Alternatives, DateOnly? DraftCompletion,
    string? StopReason, string? UnavailableReason, string? BaselineProjectId = null,
    NationalProjectStartPreview? BaselineQuote = null, DateOnly? BaselineCompletion = null)
{
    public CivilInvestmentDay[] Daily { get; init; } = [];
    public CivilInvestmentLedger? BaselineLedger { get; init; }
    public CivilInvestmentLedger? DraftLedger { get; init; }
    public bool IsCompetition => BaselineProjectId != null;
    public bool Available => Baseline != null && Draft != null && UnavailableReason == null;
}

/// <summary>
/// Counterfactual civilian opportunity cost from the same actual campaign snapshot. Only the
/// named civilian investment command differs. Each future day uses the authoritative daily
/// session command, with unchanged directives, no additional commands or decision answers.
/// No prediction is published into live history, and no hypothetical decision is executed.
/// </summary>
public static class CivilInvestmentOpportunity
{
    public static readonly int[] Horizons = [7, 30, 90, 120];

    public static CivilInvestmentOpportunityResult Compare(Scenario scenario, SessionSnapshot snapshot,
        string[] packOrder, TheaterTopology theater, WorldAtlas atlas, string projectId, int horizonDays,
        CancellationToken cancellationToken = default) =>
        CompareCore(scenario, snapshot, packOrder, theater, atlas, null, projectId, horizonDays, cancellationToken);

    public static CivilInvestmentOpportunityResult CompareChoices(Scenario scenario, SessionSnapshot snapshot,
        string[] packOrder, TheaterTopology theater, WorldAtlas atlas, string leftProjectId, string rightProjectId,
        int horizonDays, CancellationToken cancellationToken = default) =>
        CompareCore(scenario, snapshot, packOrder, theater, atlas, leftProjectId, rightProjectId, horizonDays, cancellationToken);

    private static CivilInvestmentOpportunityResult CompareCore(Scenario scenario, SessionSnapshot snapshot,
        string[] packOrder, TheaterTopology theater, WorldAtlas atlas, string? leftId, string projectId,
        int horizonDays, CancellationToken cancellationToken)
    {
        if (!Horizons.Contains(horizonDays)) throw new ArgumentOutOfRangeException(nameof(horizonDays));
        cancellationToken.ThrowIfCancellationRequested();
        var baseRevision = new Revision(snapshot.BranchId, snapshot.World.Day,
            snapshot.World.Day == 0 ? Phase.Morning : Phase.Summary, snapshot.Sequence);
        var gc = snapshot.GrandCampaign;
        int baseDay = gc?.Day ?? snapshot.World.Day;
        var baseDate = gc?.Date ?? scenario.Start.AddDays(Math.Max(0, baseDay - 1));
        CivilInvestmentOpportunityResult Unavailable(string reason, NationalProjectStartPreview? quote = null,
            NationalProjectStartPreview? leftQuote = null) =>
            new(baseRevision, baseDay, baseDate, projectId, horizonDays, 0, quote, null, null, [], null, null, reason,
                leftId, leftQuote);
        if (!NationalProjectCatalog.IsCivilianInvestment(projectId) ||
            (leftId != null && !NationalProjectCatalog.IsCivilianInvestment(leftId)))
            return Unavailable("仅支持本页三项民用工程。");
        if (leftId == projectId) return Unavailable("请选择两项不同的民用投资。");
        if (gc is not { Active: true } || (snapshot.World.Day < scenario.Duration && gc.Day <= snapshot.World.Day &&
            gc.ActiveProjects is not { Length: > 0 } && gc.CompletedProjects is not { Length: > 0 } &&
            gc.CompletedProjectIds is not { Length: > 0 }))
            return Unavailable("请先完成首季并进入正式续局。");
        var allowAfter1949 = snapshot.StrategyDirective?.Mode == VictoryMode.Sandbox;
        var quote = GrandCampaignEngine.PreviewNationalProject(gc, projectId, allowAfter1949);
        var leftQuote = leftId == null ? null : GrandCampaignEngine.PreviewNationalProject(gc, leftId, allowAfter1949);
        if (gc.PendingDecision != null)
            return Unavailable("当前已有待批复提案。先处理正式提案，预演不代答。", quote, leftQuote);
        if (!quote.CanStart || leftQuote is { CanStart: false })
        {
            var failures = new List<string>();
            if (leftQuote is { CanStart: false }) failures.Add("A案：" + leftQuote.RejectionReason);
            if (!quote.CanStart) failures.Add((leftId == null ? "" : "B案：") + (quote.RejectionReason ?? "当前不可立项。"));
            return Unavailable(string.Join("；", failures), quote, leftQuote);
        }

        CampaignSession Fork()
        {
            var clone = CampaignSession.FromSessionSnapshot(scenario, snapshot, packOrder);
            clone.AttachWorldAtlas(atlas);
            return clone;
        }
        var baseline = Fork();
        var draft = Fork();
        void Begin(CampaignSession branch, string id, NationalProjectStartPreview expected)
        {
            if (branch.StartNationalProject(id, "civil-opportunity-branch").Status != ReceiptStatus.Accepted ||
                expected.After != NationalProjectBalances.From(branch.GrandCampaign!))
                throw new InvalidOperationException("民用草案的真实扣款与当前规则报价不一致。");
        }
        if (leftId != null) Begin(baseline, leftId, leftQuote!);
        Begin(draft, projectId, quote);

        // For two active choices, include all 3 projects. The project already selected in
        // a branch is marked as that branch's own order, never a newly observed opportunity.
        var alternatives = NationalProjectCatalog.All.Where(p => NationalProjectCatalog.IsCivilianInvestment(p.Id) &&
            (leftId != null || p.Id != projectId)).ToArray();
        var datesB = new DateOnly?[alternatives.Length];
        var datesD = new DateOnly?[alternatives.Length];
        void Observe(CampaignSession branch, DateOnly?[] dates, string? selectedId)
        {
            var s = branch.GrandCampaign!;
            if (s.PendingDecision != null || (!allowAfter1949 && s.Reached1949End)) return;
            for (int i = 0; i < alternatives.Length; i++)
                if (alternatives[i].Id != selectedId && dates[i] == null &&
                    GrandCampaignEngine.PreviewNationalProject(s, alternatives[i].Id, allowAfter1949).CanStart)
                    dates[i] = s.Date;
        }
        Observe(baseline, datesB, leftId);
        Observe(draft, datesD, projectId);

        var daily = new List<CivilInvestmentDay>(horizonDays);
        var orderedA = baseline.GrandCampaign!;
        var orderedB = draft.GrandCampaign!;
        CivilInvestmentLedger? ledgerA = null, ledgerB = null;
        int comparedDays = 0;
        DateOnly? completion = null, leftCompletion = null;
        string? stop = null;
        while (comparedDays < horizonDays)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!allowAfter1949 && baseline.GrandCampaign!.Reached1949End)
            {
                stop = "已到1949正式终点";
                break;
            }
            foreach (var branch in new[] { baseline, draft })
            {
                int oldDay = branch.GrandCampaign!.Day;
                var r = branch.AdvanceGrandCampaignDays(theater, 1, false, "civil-opportunity-branch", pauseForDecision: true);
                if (r.Status != ReceiptStatus.Accepted || branch.GrandCampaign!.Day != oldDay + 1)
                    throw new InvalidOperationException("预演分支未能结算同一真实日。");
            }
            comparedDays++;
            var bs = baseline.GrandCampaign!;
            var ds = draft.GrandCampaign!;
            if (bs.Day != ds.Day || bs.Date != ds.Date)
                throw new InvalidOperationException("预演端点不在同一日期。");
            ledgerA = CivilInvestmentLedger.Append(gc, orderedA, bs, ledgerA);
            ledgerB = CivilInvestmentLedger.Append(gc, orderedB, ds, ledgerB);
            daily.Add(new(bs.Date, ledgerA, ledgerB));
            if (completion == null && ds.HasProject(projectId)) completion = ds.Date;
            if (leftId != null && leftCompletion == null && bs.HasProject(leftId)) leftCompletion = bs.Date;
            if (bs.PendingDecision != null || ds.PendingDecision != null)
            {
                stop = bs.PendingDecision != null && ds.PendingDecision != null ? "两案出现待批复提案"
                    : bs.PendingDecision != null ? "A案出现待批复提案" : "B案出现待批复提案";
                break; // same completed date in both branches, never guess the answer
            }
            Observe(baseline, datesB, leftId);
            Observe(draft, datesD, projectId);
        }
        if (stop == null && !allowAfter1949 && baseline.GrandCampaign!.Reached1949End)
            stop = "已到1949正式终点";

        string Status(CampaignSession branch, string id, string? selectedId)
        {
            var s = branch.GrandCampaign!;
            if (s.HasProject(id)) return selectedId == id ? "本案已竣工" : "已竣工";
            if (s.IsProjectActive(id)) return selectedId == id ? "本案在建" : "原在建";
            if (s.PendingDecision != null) return "待提案批复，未再测";
            var q = GrandCampaignEngine.PreviewNationalProject(s, id, allowAfter1949);
            return q.CanStart ? "端点可立项" : q.RejectionReason ?? "未达到条件";
        }
        var rows = alternatives.Select((p, i) => new CivilInvestmentAlternative(p.Id, p.Name,
            datesB[i], datesD[i], Status(baseline, p.Id, leftId), Status(draft, p.Id, projectId),
            p.Id == leftId, p.Id == projectId)).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        return new(baseRevision, baseDay, baseDate, projectId, horizonDays, comparedDays, quote,
            CivilInvestmentEndpoint.From(baseline.GrandCampaign!), CivilInvestmentEndpoint.From(draft.GrandCampaign!),
            rows, completion, stop, null, leftId, leftQuote, leftCompletion)
            { BaselineLedger = ledgerA, DraftLedger = ledgerB, Daily = daily.ToArray() };
    }

    public static string FormatMarkdown(CivilInvestmentOpportunityResult r)
    {
        var b = new StringBuilder();
        string leftName = r.BaselineQuote?.Definition?.Name ?? r.BaselineProjectId ?? "暂不立项";
        string rightName = r.Quote?.Definition?.Name ?? r.ProjectId;
        b.AppendLine($"### A {leftName} / B {rightName} · D{r.BaseDay} {r.BaseDate:yyyy-MM-dd} · 请求{r.RequestedDays}日");
        if (!r.Available) { b.AppendLine($"未运行：{r.UnavailableReason}"); return b.ToString(); }
        string Completion(DateOnly? date, bool hasOrder) => !hasOrder ? "无新增" : date?.ToString("yyyy-MM-dd") ?? "窗口内未竣工";
        b.AppendLine($"同日比较{r.ComparedDays}日；{r.StopReason ?? "窗口结束"}；A竣工：{Completion(r.BaselineCompletion,r.IsCompetition)}；B竣工：{Completion(r.DraftCompletion,true)}。");
        string Cost(NationalProjectStartPreview? q) => q?.Definition is { } def ? NationalProjectCatalog.CostSummary(def) : "无新增扣款";
        b.AppendLine($"即日成本 A：{Cost(r.BaselineQuote)}；B：{Cost(r.Quote)}。");
        var a = r.Baseline!;
        var d = r.Draft!;
        b.AppendLine("|指标|A方案|B方案|B−A|");
        b.AppendLine("|---|---:|---:|---:|");
        void Row(string label, int x, int y) => b.AppendLine($"|{label}|{x}|{y}|{y-x:+0;-0;0}|");
        Row("油",a.Fuel,d.Fuel); Row("工",a.Goods,d.Goods); Row("粮",a.Grain,d.Grain); Row("控",a.Control,d.Control);
        Row("财",a.Treasury,d.Treasury); Row("民生覆盖%",a.HouseholdCoveragePct,d.HouseholdCoveragePct);
        Row("就业%",a.EmploymentPct,d.EmploymentPct); Row("M(×100)",a.SatisfactionPermille,d.SatisfactionPermille);
        Row("空槽",a.FreeSlots,d.FreeSlots);
        string Opportunity(bool own, DateOnly? date) => own ? "本案已选（今日实际草案下令）" : date?.ToString("yyyy-MM-dd") ?? "未观察到";
        foreach (var p in r.Alternatives)
            b.AppendLine($"- {p.Name}：A {Opportunity(p.BaselineSelected,p.BaselineFirstEligible)}；B {Opportunity(p.DraftSelected,p.DraftFirstEligible)}；端点 {p.BaselineEndStatus} | {p.DraftEndStatus}。");
        if (r.BaselineLedger is { } left && r.DraftLedger is { } right)
        {
            b.AppendLine().AppendLine("|方案|项目|开工前|扣款|开工后|日净额合计|超上限|未满足|实变|期末|首次缺口|");
            b.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|");
            foreach (var (side, ledger) in new[] { ("A", left), ("B", right) })
            foreach (var item in ledger.Lines)
            {
                var f = item.Flow;
                b.AppendLine($"|{side}|{f.Name}|{item.Before}|{item.Cost}|{item.AfterOrder}|{f.Plan}|{f.Overflow}|{f.Unmet}|{f.Stored}|{f.Closing}|{f.FirstUnmet?.ToString("yyyy-MM-dd") ?? "无"}|");
            }
        }
        for (int i = 0; i < 5; i++)
        {
            var change = InvestmentTurningPoints.Read(r.Daily, i);
            if (change.FirstTie == null && change.FirstReversal == null) continue;
            b.AppendLine($"- {r.Daily[0].A.At(i).Flow.Name} · 开工后 B−A {change.OpeningGap}，分化后首平 {change.FirstTie?.ToString("yyyy-MM-dd") ?? "未见"}，首次反向 {change.FirstReversal?.ToString("yyyy-MM-dd") ?? "未见"}。");
        }
        return b.ToString();
    }
}

public static class CivilInvestmentOpportunityAudit
{
    public static (bool Passed, string Markdown) Run(Scenario scenario, TheaterTopology theater, WorldAtlas atlas, string planId)
    {
        var s = new CampaignSession(scenario, scenario.Select(planId));
        s.EnsureWorldMap(atlas);
        s.StepTo(scenario.Duration);
        s.EnterGrandCampaignMode(theater, "civil-opportunity-audit");
        var errors = new List<string>();
        var b = new StringBuilder();
        CivilInvestmentOpportunityResult Read(string id, int days)
        {
            var saved = s.CaptureSessionSnapshot();
            var before = System.Text.Json.JsonSerializer.Serialize(saved, Scenario.JsonOptions);
            var start = System.Diagnostics.Stopwatch.StartNew();
            var r = CivilInvestmentOpportunity.Compare(scenario, saved, s.PackOrder, theater, atlas, id, days);
            start.Stop();
            b.AppendLine(CivilInvestmentOpportunity.FormatMarkdown(r));
            b.AppendLine($"本次同步参考测量（实际 UI 后台执行）：{start.Elapsed.TotalMilliseconds:F1} ms。");
            if (before != System.Text.Json.JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions))
                errors.Add("预演改变来源会话。");
            return r;
        }

        var first = Read("proj_urban_grid", 7);
        if (!first.Available || first.ComparedDays != 7 || first.Baseline!.Day != first.Draft!.Day)
            errors.Add("开局同日七日预演未成功。");
        foreach (var (id, window) in new[] { ("proj_control_line", 90), ("proj_elec_rail", 120) })
        {
            var single = Read(id, window);
            if (!single.Available || single.ComparedDays != window ||
                single.DraftCompletion != single.BaseDate.AddDays(window))
                errors.Add($"实际独立方案 {id} 未在真实工期窗口竣工。");
        }
        if (s.StartNationalProject("proj_elec_rail", "civil-opportunity-audit").Status != ReceiptStatus.Accepted)
            errors.Add("真实对照单槽工程未能开工。");
        var limited = Read("proj_urban_grid", 30);
        var other = limited.Alternatives.SingleOrDefault(p => p.ProjectId == "proj_control_line");
        if (!limited.Available || other?.BaselineFirstEligible != limited.BaseDate || other.DraftFirstEligible != null ||
            limited.Draft?.FreeSlots != 0)
            errors.Add("双槽机会成本未被真实合法性检查捕捉。");
        var after = Read("proj_urban_grid", 90);
        if (!after.Available || after.DraftCompletion != after.BaseDate.AddDays(90) ||
            after.Alternatives.Single(p => p.ProjectId == "proj_control_line").DraftFirstEligible != after.DraftCompletion)
            errors.Add("竣工释放的真实施工槽没有对应下一项可行动日。");

        // Use the old-save shape for a real source snapshot, without rebuilding historical days.
        var old = s.CaptureSessionSnapshot() with { GrandCampaign = s.GrandCampaign! with { RecentCivilLedger = null } };
        var oldLoaded = CampaignSession.FromSessionSnapshot(scenario, old, s.PackOrder);
        oldLoaded.AttachWorldAtlas(atlas);
        var oldPreview = CivilInvestmentOpportunity.Compare(scenario, oldLoaded.CaptureSessionSnapshot(),
            oldLoaded.PackOrder, theater, atlas, "proj_urban_grid", 7);
        if (!oldPreview.Available || oldLoaded.GrandCampaign!.RecentCivilLedger != null)
            errors.Add("旧档预演误写历史。");

        // Real upcoming scheduled proposal boundary in this opening, on an independent source.
        var dateBeforeOffer = new DateOnly(1936, 9, 14);
        s.AdvanceGrandCampaignDays(theater, dateBeforeOffer.DayNumber - s.GrandCampaign!.Date.DayNumber,
            false, "civil-opportunity-audit", pauseForDecision: true);
        if (s.GrandCampaign!.PendingDecision == null)
        {
            var cutoff = Read("proj_urban_grid", 30);
            if (!cutoff.Available || cutoff.ComparedDays >= 30 || cutoff.StopReason == null ||
                cutoff.Baseline!.Date != cutoff.Draft!.Date)
                errors.Add("已知待批复边界没有共同停止。");
            s.AdvanceGrandCampaignDays(theater, 1, false, "civil-opportunity-audit", pauseForDecision: true);
        }
        var pending = Read("proj_urban_grid", 30);
        if (pending.Available || pending.UnavailableReason?.Contains("待批复") != true)
            errors.Add("真实未批复提案未停止预演。");
        return (errors.Count == 0, $"# 民用真实同日投资对比预演\n\n门禁：**{(errors.Count == 0 ? "PASS" : "FAIL")}**\n\n"
            + string.Join("\n", errors.Select(e => "- " + e)) + "\n\n" +
            "两案仅草案于基准日提交一次选定民用立项；当前指令固定、每日按真实命令结算、下一提案不代答。其他工程日期只是独立检查最早符合资格，不表示同时购买。\n\n" + b);
    }
}
