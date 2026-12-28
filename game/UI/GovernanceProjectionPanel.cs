using Godot;
using System;
using System.Threading;
using System.Threading.Tasks;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>In-place national comparison on the left while the household fixture remains on the right.</summary>
internal sealed partial class GovernanceProjectionPanel : Panel
{
    private readonly TheaterTopology theater;
    private readonly WorldAtlas atlas;
    private readonly Func<CampaignSession> activeSession;
    private readonly Label status, basis, divergence, reconciliation, note;
    private readonly Label[,] values = new Label[6, 3];
    private readonly Button[] periods = new Button[3];
    private readonly Button cancel, switchView;
    private readonly Label[] rowNames = new Label[6];
    private readonly Button previous, next, milestone, follow, last, turn;
    private int cursor;
    private int firstIndex, secondIndex, turnIndex;
    private static readonly string[] FinanceRows = ["期末财政", "民生覆盖 (%)", "就业 (%)", "满意度", "补差计划合计", "转岗计划合计"];
    private static readonly string[] SupplyRows = ["控制件期末", "控制件累计缺口", "替代进度 (%)", "期末燃油", "期末工业品", "期末主粮"];
    private GovernanceComparison? completed;
    private readonly Button timing, employment, coverage;
    private bool weekly;
    private bool employmentDays;
    private readonly Label[] columns = new Label[3];
    private GovernanceBaseline baseline;
    private bool Delayed => baseline != GovernanceBaseline.Original;
    private readonly Button completion;
    private int completionIndex;
    private bool materials;
    private int book;
    private readonly Button[] stocks = new Button[4];
    private static readonly int[] StockRows = [0, 3, 4, 5];
    private GovernanceStock Selected(GovernanceMaterials m) => book switch
    {
        1 => m.Oil, 2 => m.Industry, 3 => m.Food, _ => m.Parts
    };
    private static readonly int[] Horizons = [7, 30, 90];
    private int horizon = 30;
    private CampaignSession? source;
    private Revision revision;
    private GovernanceDirective? proposal;
    private CancellationTokenSource? cancellation;
    private Task<GovernanceComparison>? pending;
    public bool IsBusy => pending != null;

    public GovernanceProjectionPanel(Font font, TheaterTopology theater, WorldAtlas atlas, Func<CampaignSession> activeSession)
    {
        this.theater = theater;
        this.atlas = atlas;
        this.activeSession = activeSession;
        Position = new(14, 98);
        Size = new(508, 386);
        Visible = false;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        Label Line(string text, int y, int size = 12) =>
            ThemeTokens.MakeLabel(this, text, 14, y, 480, 21, size, ThemeTokens.PaperInk, font);
        ThemeTokens.MakeLabel(this, "续局预演", 14, 10, 74, 25, 14, ThemeTokens.PaperInk, font);
        switchView = ThemeTokens.MakeButton(this, "查看物资", 94, 10, 104, 25, 11, font, () =>
        {
            if (!Current() || completed == null) return;
            materials = !materials;
            Render(completed);
        }, onPaper: true);
        switchView.Name = "GovMaterials";
        switchView.Disabled = true;
        for (int i = 0; i < periods.Length; i++)
        {
            int days = Horizons[i];
            periods[i] = ThemeTokens.MakeButton(this, $"{days} 日", 210 + i * 70, 10, 64, 25, 11, font,
                () => { horizon = days; Start(); }, onPaper: true);
            periods[i].Name = $"GovDays{days}";
        }
        cancel = ThemeTokens.MakeButton(this, "停止", 422, 10, 71, 25, 11, font,
            () => { Stop(); Clear("已停止。点击天数或更改草案可重新预演。"); }, onPaper: true);
        cancel.Name = "GovStop";
        basis = Line("", 41, 11);
        basis.Name = "GovBasis";
        timing = ThemeTokens.MakeButton(this, "比较签发时点", 14, 88, 120, 22, 11, font, () =>
        {
            if (!Current()) return;
            baseline = baseline switch
            {
                GovernanceBaseline.Original => GovernanceBaseline.WeeklyClose,
                GovernanceBaseline.WeeklyClose when GovernanceForecast.BuildingUrbanGrid(source!.GrandCampaign!) =>
                    GovernanceBaseline.UrbanCompletion,
                _ => GovernanceBaseline.Original
            };
            Start();
        }, onPaper: true);
        timing.Name = "GovTiming";
        status = Line("", 64);
        status.Name = "GovStatus";
        status.AddThemeColorOverride("font_color", new Color("175c4c"));
        string[] titles = ["维持原案", "签发草案", "草案 − 原案"];
        for (int j = 0; j < 3; j++)
        {
            int x = 142 + j * 116;
            columns[j] = ThemeTokens.MakeLabel(this, titles[j], x, 89, 114, 21, 11, ThemeTokens.PaperMuted, font, HorizontalAlignment.Right);
            for (int i = 0; i < rowNames.Length; i++)
            {
                int y = 112 + i * 25;
                if (j == 0) rowNames[i] = ThemeTokens.MakeLabel(this, FinanceRows[i], 14, y, 126, 22, 12, ThemeTokens.PaperInk, font);
                var cell = ThemeTokens.MakeLabel(this, "", x, y, 114, 22, 13,
                    j == 2 ? new Color("175c4c") : ThemeTokens.PaperInk, font, HorizontalAlignment.Right);
                cell.Name = $"GovValue{i}_{j}";
                values[i,j] = cell;
            }
        }
        for (int i = 0; i < stocks.Length; i++)
        {
            int index = i;
            stocks[i] = ThemeTokens.MakeButton(this, "", 14, 112 + StockRows[i] * 25, 122, 23, 11, font, () =>
            {
                if (!Current() || completed == null || !materials) return;
                book = index;
                Render(completed);
            }, onPaper: true);
            stocks[i].Name = $"GovStock{i}";
            stocks[i].TooltipText = "查本项累计缺口、超仓和首次缺货日期。切换物资保留选定日期。";
        }
        coverage = ThemeTokens.MakeButton(this, "", 14, 137, 122, 23, 11, font, () =>
        {
            if (!Current() || completed == null || materials) return;
            int selected = Array.FindLastIndex(completed.Days, cursor, d => d.Current.Week != null);
            if (selected < 0) selected = Array.FindIndex(completed.Days, d => d.Current.Week != null);
            if (selected < 0) return;
            cursor = selected;
            employmentDays = false;
            weekly = !weekly;
            Render(completed);
        }, onPaper: true);
        coverage.Name = "GovCoverage";
        coverage.TooltipText = "查所选日或此前最近的周结，尚未周结时跳到窗口内首次周结。显示两案增长目标及真实缺口。";
        employment = ThemeTokens.MakeButton(this, "", 14, 162, 122, 23, 11, font, () =>
        {
            if (!Current() || completed == null || materials) return;
            weekly = false;
            employmentDays = !employmentDays;
            Render(completed);
        }, onPaper: true);
        employment.Name = "GovEmployment";
        employment.TooltipText = "统计整个已算窗口内右案就业率高于、低于左案的日数。最大差按绝对值取首次，持平从首次分化后算起。";
        divergence = Line("", 267);
        reconciliation = Line("", 291, 11);
        divergence.Name = "GovDivergence";
        reconciliation.Name = "GovReconciliation";
        note = Line("", 321, 11);
        note.Name = "GovDayEffect";
        note.MouseFilter = MouseFilterEnum.Stop;
        Button Jump(string name, string text, int x, int width, Func<int> target, int y = 347)
        {
            var button = ThemeTokens.MakeButton(this, text, x, y, width, 24, 11, font, () =>
            {
                if (!Current() || completed == null) return;
                int index = target();
                if (index < 0 || index >= completed.Days.Length) return;
                cursor = index;
                Render(completed);
            }, onPaper: true);
            button.Name = "Gov" + name;
            return button;
        }
        completion = Jump("Completion", "", 14, 480, () => completionIndex, 39);
        completion.TooltipText = "跳到已立项的百城电网与民生转岗工程竣工日。当天按原令结算，试签从下一天起影响费用。";
        turn = Jump("Turn", "", 14, 122, () => turnIndex, 112);
        turn.TooltipText = "跳到财政差首次反向的日期。以两案当日结余比较，持平不算反向。只检查已预演的日期。";
        previous = Jump("Previous", "前日", 14, 60, () => cursor - 1);
        next = Jump("Next", "次日", 80, 60, () => cursor + 1);
        milestone = Jump("First", "", 146, 121, () => firstIndex);
        follow = Jump("Follow", "", 273, 121, () => secondIndex);
        last = Jump("Last", "回到期末", 400, 93, () => completed!.Days.Length - 1);
        Clear("");
    }

    public void SelectUrbanTiming()
    {
        horizon = 90;
        baseline = GovernanceBaseline.UrbanCompletion;
    }

    public void Preview(CampaignSession session, GovernanceDirective draft)
    {
        source = session;
        revision = session.CurrentRevision;
        proposal = draft;
        Visible = true;
        Start();
    }

    private void Start()
    {
        Stop();
        if (source == null || proposal == null || !Current()) { Clear("局势已变，请重新打开治理署。"); return; }
        for (int i = 0; i < periods.Length; i++)
            ThemeTokens.StyleButton(periods[i], horizon == Horizons[i], onPaper: true);
        var g = source.GrandCampaign!;
        bool building = GovernanceForecast.BuildingUrbanGrid(g);
        if (!building && baseline == GovernanceBaseline.UrbanCompletion) baseline = GovernanceBaseline.Original;
        timing.Text = baseline switch
        {
            GovernanceBaseline.Original => "比较签发时点",
            GovernanceBaseline.WeeklyClose when building => "比较竣工后签",
            _ => "返回原案对比"
        };
        timing.TooltipText = "右案立即试签。左案可选维持原案、下次周结后签" +
            (building ? "、民生工程竣工后签" : "") + "。仅比较，不预约。";
        ThemeTokens.StyleButton(timing, Delayed, onPaper: true);
        timing.Disabled = !Delayed && proposal == source.GovernanceDirective;
        columns[0].Text = baseline switch
        {
            GovernanceBaseline.WeeklyClose => "周结后签",
            GovernanceBaseline.UrbanCompletion => "竣工后签",
            _ => "维持原案"
        };
        columns[1].Text = Delayed ? "立即签" : "签发草案";
        columns[2].Text = Delayed ? "立即 − 延后" : "草案 − 原案";
        basis.Text = $"{g.Date:yyyy-MM-dd} 起   ·   财政 {g.Treasury:N0}   ·   覆盖 {g.HouseholdCoveragePct}%   ·   就业 {g.EmploymentPct}%   ·   未签发";
        if (proposal == source.GovernanceDirective)
        {
            Clear("当前与生效方案一致。选择右侧方案，可查看续局差额。");
            return;
        }
        Clear("正在两份副本中按日结算…");
        var snapshot = source.CaptureSessionSnapshot();
        var sc = source.Scenario;
        var packs = source.PackOrder;
        var draft = proposal;
        int days = horizon;
        var comparison = baseline;
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        cancel.Disabled = false;
        pending = Task.Run(() => GovernanceForecast.CompareAgainst(sc, snapshot, packs, theater, atlas, draft, days, comparison, token), token);
    }

    private bool Current() => source != null && source == activeSession() && source.CurrentRevision == revision;

    private void Clear(string reason)
    {
        completed = null;
        switchView.Disabled = true;
        completion.Visible = employment.Visible = coverage.Visible = false;
        weekly = false;
        employmentDays = false;
        basis.Visible = true;
        previous.Visible = next.Visible = milestone.Visible = follow.Visible = last.Visible = turn.Visible = false;
        note.TooltipText = "";
        foreach (var button in stocks) button.Visible = false;
        foreach (var label in rowNames) label.Visible = true;
        status.Text = reason;
        foreach (var cell in values) cell.Text = "—";
        divergence.Text = reconciliation.Text = note.Text = "";
    }

    public override void _Process(double delta)
    {
        if (!Visible || source == null) return;
        if (!Current())
        {
            Stop();
            source = null;
            basis.Text = "";
            Clear("局势已变，已丢弃预演。请重新打开治理署。");
            return;
        }
        if (pending is not { IsCompleted: true } task) return;
        Stop();
        if (task.IsCanceled) return;
        if (task.IsFaulted)
        {
            Clear("预演失败，未签发。请重新选择天数。");
            GD.PushWarning(task.Exception!.GetBaseException().Message);
            return;
        }
        Render(task.Result);
    }

    private void Render(GovernanceComparison r)
    {
        if (r.End is not { } endpoint) { Clear(r.Status); return; }
        if (!ReferenceEquals(completed, r)) cursor = r.Days.Length - 1;
        completed = r;
        if (Delayed && r.DeferredOn == null) columns[0].Text = "维持原案";
        if (baseline == GovernanceBaseline.UrbanCompletion)
        {
            completionIndex = Array.FindIndex(r.Days, d => d.Date == r.DeferredOn);
            completion.Visible = completionIndex >= 0;
            basis.Visible = !completion.Visible;
            if (completionIndex == cursor)
            {
                // A deferred signature always has a next settled day in this preview.
                completionIndex++;
                completion.Text = $"民生工程 {r.DeferredOn:yyyy-MM-dd} 竣工 · 查左案次日生效 · 未预约";
            }
            else completion.Text = $"查民生工程竣工日 {r.DeferredOn:yyyy-MM-dd} · 左案次日生效 · 未预约";
            basis.Text = r.UrbanCompletedOn is { } done
                ? $"民生工程 {done:yyyy-MM-dd} 竣工 · 预演止于竣工日，左案未试签 · 未预约"
                : "窗口内未到竣工日，左案仍按原方案。仅预演，未预约。";
        }
        else if (Delayed)
            basis.Text = r.DeferredOn is { } date
                ? $"同一草案 · 左案 {date:yyyy-MM-dd} 周结后试签，次日生效 · 仅预演，未预约"
                : "本窗口未覆盖周结后的生效日，左案仍按原方案。仅预演，未预约。";
        var end = r.Days[cursor];
        previous.Visible = next.Visible = milestone.Visible = follow.Visible = last.Visible = true;
        previous.Disabled = cursor == 0;
        next.Disabled = last.Disabled = cursor == r.Days.Length - 1;
        int Mark(Button button, string title, DateOnly? date)
        {
            int index = Array.FindIndex(r.Days, d => d.Date == date);
            button.Disabled = index < 0 || index == cursor;
            button.Text = index < 0 ? $"{title} · 无" : $"{title} · {date:MM/dd}";
            return index;
        }
        static DateOnly? Earlier(DateOnly? a, DateOnly? b) => a == null || b < a ? b : a;
        var left = Selected(endpoint.Current.Materials);
        var right = Selected(endpoint.Proposed.Materials);
        firstIndex = materials ? Mark(milestone, "首次见底", Earlier(left.FirstEmpty, right.FirstEmpty))
            : Mark(milestone, "就业分化", r.FirstEmploymentGap);
        secondIndex = materials ? Mark(follow, "首次缺货", Earlier(left.FirstUnmet, right.FirstUnmet))
            : Mark(follow, "税收分化", r.FirstRevenueGap);
        if (end.Current.Week == null) weekly = false;
        coverage.Visible = !materials && Array.Exists(r.Days, d => d.Current.Week != null);
        rowNames[1].Visible = !coverage.Visible;
        coverage.Text = weekly ? "覆盖 (%) · 返回" : "覆盖 (%) · 查周结";
        ThemeTokens.StyleButton(coverage, weekly, onPaper: true);
        employment.Visible = !materials;
        rowNames[2].Visible = materials;
        employment.Text = employmentDays ? "就业 (%) · 返回" : "就业 (%) · 查天数";
        ThemeTokens.StyleButton(employment, employmentDays, onPaper: true);
        switchView.Disabled = false;
        switchView.Text = materials ? "查看财政民生" : "查看物资";
        for (int i = 0; i < rowNames.Length; i++)
            rowNames[i].Text = (materials ? SupplyRows[i] : FinanceRows[i]).Replace("期末", cursor == r.Days.Length - 1 ? "期末" : "当日");
        for (int i = 0; i < stocks.Length; i++)
        {
            var label = rowNames[StockRows[i]];
            label.Visible = !materials;
            stocks[i].Visible = materials;
            stocks[i].Text = label.Text;
            ThemeTokens.StyleButton(stocks[i], book == i, onPaper: true);
        }
        turnIndex = Mark(turn, "财政反向", r.FirstTreasuryReversal);
        turn.Visible = !materials && turnIndex >= 0;
        rowNames[0].Visible = !materials && !turn.Visible;
        status.Text = $"{end.Date:yyyy-MM-dd} · 至第 {cursor + 1} 日累计 · 已算 {r.Days.Length}/{horizon} 日 · {r.Status}";
        var a = end.Current;
        var b = end.Proposed;
        void Row(int i, int left, int right)
        {
            int d = right - left;
            bool scaled = !materials && i == 3;
            values[i,0].Text = scaled ? $"{left / 100.0:F2}" : $"{left:N0}";
            values[i,1].Text = scaled ? $"{right / 100.0:F2}" : $"{right:N0}";
            values[i,2].Text = (d > 0 ? "+" : "") + (scaled ? $"{d / 100.0:F2}" : $"{d:N0}");
        }
        if (materials)
        {
            var x = a.Materials;
            var y = b.Materials;
            Row(0, x.Control, y.Control);
            var current = Selected(x);
            var proposed = Selected(y);
            rowNames[1].Text = $"{current.Name}累计缺口";
            Row(1, current.Unmet, proposed.Unmet);
            Row(2, x.Progress, y.Progress);
            Row(3, x.Fuel, y.Fuel);
            Row(4, x.Goods, y.Goods);
            Row(5, x.Grain, y.Grain);
            divergence.Text = $"{current.Name}首次见底    {When(current.FirstEmpty)} → {When(proposed.FirstEmpty)}";
            reconciliation.Text = $"首次缺货    {When(current.FirstUnmet)} → {When(proposed.FirstUnmet)}    ·    见底当天仍可能足额供应";
            note.Text = book != 0
                ? $"{current.Name}累计    计划净额 {Signed(current.Plan)} → {Signed(proposed.Plan)}    实变 {Signed(current.Stored)} → {Signed(proposed.Stored)}    超仓 {current.Overflow} → {proposed.Overflow}"
                : $"控制件合计    自产 {x.Domestic} → {y.Domestic}    补入 {x.Imports} → {y.Imports}    需求 {x.Demand} → {y.Demand}    超仓 {x.Overflow} → {y.Overflow}";
            note.TooltipText = (Delayed ? $"左为{columns[0].Text}，右为立即签。" : "左为原案，右为草案。") +
                "累计计划净额减超仓加缺口等于实变。按全国日结统计，遇待批复提案停算。";
            return;
        }
        var change = r.DailyEffect(cursor);
        note.Text = $"当日财政差变化 {Signed(change.Treasury)}    费用 {Signed(change.Fees)}    银行 {Signed(change.Bank)}    就业税收 {Signed(change.Tax)}    其余 {Signed(change.Other)}    上下限 {Signed(change.Limits)}";
        note.TooltipText = "只改整份治理指令。遇待批复提案停算。工程竣工先计入就业，周调整在计税后生效。费用为计划数，百分比差为百分点。";
        Row(0, a.Treasury, b.Treasury);
        Row(1, a.Coverage, b.Coverage);
        Row(2, a.Employment, b.Employment);
        Row(3, a.Satisfaction, b.Satisfaction);
        Row(4, a.PlannedAid, b.PlannedAid);
        Row(5, a.PlannedTraining, b.PlannedTraining);
        static string When(DateOnly? date) => date?.ToString("yyyy-MM-dd") ?? "无";
        divergence.Text = $"首次分化    覆盖 {When(r.FirstCoverageGap)}    就业 {When(r.FirstEmploymentGap)}    就业税收 {When(r.FirstRevenueGap)}";
        if (weekly && a.Week is { } currentWeek && b.Week is { } proposedWeek)
        {
            string Explain(int index, GovernanceWeek w)
            {
                string prefix = columns[index].Text + (w.Urban ? " · 民生工程已成" : "");
                if (w.ShortFuel || w.ShortControl)
                {
                    string reason = w.ShortFuel && w.ShortControl ? "缺油和控制件" : w.ShortFuel ? "缺油" : "缺控制件";
                    return $"{prefix} · {reason}，覆盖降 3 点（最低 45%），就业暂停增长";
                }
                string jobs = w.Targets.Employment is int target ? $"就业目标 {target}%" : "就业无增长条件";
                return $"{prefix} · 供应足额 · 覆盖目标 {w.Targets.Coverage}% · {jobs}";
            }
            divergence.Text = Explain(0, currentWeek);
            reconciliation.Text = Explain(1, proposedWeek);
            note.Text = "足额且有目标时，每周增长 1 个百分点，达到即停，高于不降。就业周增量次日计税。";
            firstIndex = Mark(milestone, "上周结", Array.FindLast(r.Days, d => d.Date < end.Date && d.Current.Week != null)?.Date);
            secondIndex = Mark(follow, "下周结", Array.Find(r.Days, d => d.Date > end.Date && d.Current.Week != null)?.Date);
            return;
        }
        if (employmentDays)
        {
            var gap = r.Employment;
            string side = Delayed ? "立即签" : "草案";
            divergence.Text = $"全窗 {r.Days.Length} 日 · {side}就业率较高 {gap.HigherDays} 日，较低 {gap.LowerDays} 日" +
                (gap.PeakOn == null ? " · 始终持平" : $" · 最大差 {Signed(gap.PeakPoints)} 个百分点");
            firstIndex = Mark(milestone, "最大差", gap.PeakOn);
            secondIndex = Mark(follow, "再持平", gap.FirstTieAfterGap);
        }
        static string Signed(int n) => n.ToString("+#,0;-#,0;0");
        reconciliation.Text = $"费用影响 {Signed(end.FeeEffect)}    银行 {Signed(end.BankEffect)}    就业税收 {Signed(end.EmploymentRevenueEffect)}    其余 {Signed(end.ResidualEffect)}    上下限 {Signed(end.LimitEffect)}";
    }

    private void Stop()
    {
        cancellation?.Cancel();
        cancellation?.Dispose();
        cancellation = null;
        pending = null;
        cancel.Disabled = true;
    }

    public void Close()
    {
        Stop();
        source = null;
        completed = null;
        materials = false;
        book = 0;
        baseline = GovernanceBaseline.Original;
        switchView.Text = "查看物资";
        for (int i = 0; i < rowNames.Length; i++) rowNames[i].Text = FinanceRows[i];
        proposal = null;
        Visible = false;
    }

    public override void _ExitTree() => Stop();
}
