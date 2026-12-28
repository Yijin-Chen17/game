using Godot;
using System;
using System.Linq;
using System.Collections.Generic;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>Read-only capacity and investment planning, using existing campaign state and rule quotes.</summary>
public sealed partial class CivilInvestmentPlanningView : ColorRect
{
    private readonly Font font;
    private readonly Label phase, historyNote, historyMetrics, historyEmpty, regionName, availableSupply;
    private readonly Dictionary<int, Button> historyModes = new();
    private int historyDays;
    private readonly Label historyTitle;
    private readonly Label[] historyHeaders = new Label[7];
    private readonly Button detailToggle, previousDay, nextDay;
    private readonly Button[] detailFilters = new Button[5];
    private static readonly string[] SummaryHeaders = ["已记录账点", "燃油", "工业品", "主粮", "控制件", "财政", "满意度"];
    private static readonly string[] DailyHeaders = ["资源  /  晨余额较昨收", "晨余额", "计划净额", "实存变化", "收盘", "超仓净额", "未满足净额"];
    private bool daily;
    private string? focusResource;
    private readonly Button close;
    public bool FromHud { get; private set; }
    private int filter, selection;
    private CivilLedgerDay[] recorded = [], matches = [];
    private readonly Label[] stockValue = new Label[5], stockRoom = new Label[5], nationalNames = new Label[3],
        nationalCosts = new Label[3], nationalDetails = new Label[3];
    private readonly ColorRect[] fills = new ColorRect[5];
    private readonly Label[,] historyCells = new Label[5, 7], regionCells = new Label[4, 3];
    private readonly Button prevRegion, nextRegion, regionLink, nationalLink, opportunityLink;
    private CivilInvestmentPlanningSnapshot? snapshot;
    private int regionIndex;
    public event Action? ReturnRequested;
    public event Action<string>? RegionRequested;
    public event Action? NationalRequested;
    public event Action? OpportunityRequested;

    public CivilInvestmentPlanningView(Font font)
    {
        this.font = font;
        Size = new(1600, 900);
        Color = new Color("020c11d8");
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        ZIndex = 68;

        var sheet = new Panel { Position = new(160, 55), Size = new(1280, 790), MouseFilter = MouseFilterEnum.Stop };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2228"), ThemeTokens.Brass, 8, 2, 22));
        AddChild(sheet);
        ThemeTokens.MakeLabel(sheet, "工民治理署  /  民用投资规划", 24, 10, 900, 24, 13, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(sheet, "库存容量 · 已记录趋势 · 下一项投资", 24, 35, 950, 35, 24, ThemeTokens.PaperLight, font);
        close = ThemeTokens.MakeButton(sheet, "返回实账", 1115, 20, 141, 36, 13, font, () => ReturnRequested?.Invoke());
        close.Name = "PlanningReturn";
        phase = ThemeTokens.MakeLabel(sheet, "", 24, 72, 1232, 23, 13, ThemeTokens.Mint, font);
        phase.Name = "PlanningPhase";

        string[] stockNames = ["燃油", "工业品", "主粮", "控制件", "财政"];
        for (int i = 0; i < 5; i++)
        {
            var c = Card(sheet, 24 + i*248, 102, 240, 97);
            ThemeTokens.MakeLabel(c, stockNames[i] + "库容", 12, 5, 216, 21, 13, ThemeTokens.Gold, font);
            stockValue[i] = ThemeTokens.MakeLabel(c, "", 12, 27, 216, 24, 14, ThemeTokens.PaperLight, font);
            stockValue[i].Name = $"PlanningStock{i}";
            c.AddChild(new ColorRect { Position = new(12, 56), Size = new(216, 8), Color = ThemeTokens.DeepVoid, MouseFilter = MouseFilterEnum.Ignore });
            fills[i] = new ColorRect { Position = new(12, 56), Size = new(0, 8), Color = ThemeTokens.Mint, MouseFilter = MouseFilterEnum.Ignore };
            c.AddChild(fills[i]);
            stockRoom[i] = ThemeTokens.MakeLabel(c, "", 12, 70, 216, 21, 12, ThemeTokens.Dim, font);
        }

        var history = Card(sheet, 24, 209, 1232, 190);
        historyTitle = ThemeTokens.MakeLabel(history, "实存记录点 · 不补插、不同阶段不混账", 14, 6, 580, 23, 16, ThemeTokens.Gold, font);
        detailToggle = ThemeTokens.MakeButton(history, "单日明细", 627, 4, 138, 25, 12, font, () =>
        {
            daily = !daily;
            filter = 0;
            RenderHistory();
        });
        detailToggle.Name = "PlanningDaily";
        string[] labels = ["全部记录", "有未满足", "有超仓", "跨日变动", "民生变动"];
        for (int i = 0; i < labels.Length; i++)
        {
            int id = i;
            detailFilters[i] = ThemeTokens.MakeButton(history, labels[i], 14 + i * 85, 4, 79, 25, 12, font,
                () => { filter = id; FilterDays(); });
            detailFilters[i].Name = $"PlanningFilter{i}";
        }
        previousDay = ThemeTokens.MakeButton(history, "上一条", 443, 4, 84, 25, 12, font, () => ShowDay(selection - 1));
        previousDay.Name = "PlanningPreviousDay";
        nextDay = ThemeTokens.MakeButton(history, "下一条", 534, 4, 84, 25, 12, font, () => ShowDay(selection + 1));
        nextDay.Name = "PlanningNextDay";
        int[] periods = [0, 7, 30, 90];
        for (int i=0;i<periods.Length;i++)
        {
            int days = periods[i];
            var btn = ThemeTokens.MakeButton(history, days == 0 ? "年点" : $"近 {days} 日",
                779+i*108, 4, 100, 25, 12, font, () => { historyDays = days; RenderHistory(); });
            btn.Name = days == 0 ? "PlanningHistoryYears" : $"PlanningHistory{days}";
            historyModes[days] = btn;
        }
        historyNote = ThemeTokens.MakeLabel(history, "", 14, 31, 1204, 18, 12, ThemeTokens.Dim, font);
        historyNote.Name = "PlanningHistoryNote";
        historyMetrics = ThemeTokens.MakeLabel(history, "", 14, 50, 1204, 18, 12, ThemeTokens.Mint, font);
        historyMetrics.Name = "PlanningHistoryMetrics";
        historyMetrics.MouseFilter = MouseFilterEnum.Stop;
        int[] hx = [14, 253, 424, 595, 766, 937, 1105];
        int[] hw = [226, 161, 161, 161, 161, 161, 110];
        var hh = SummaryHeaders;
        for (int c = 0; c < hh.Length; c++)
            historyHeaders[c] = ThemeTokens.MakeLabel(history, hh[c], hx[c], 69, hw[c], 17, 11, ThemeTokens.Gold, font);
        for (int r = 0; r < 5; r++)
        {
            int y = 87 + 19*r;
            if (r % 2 == 0)
                history.AddChild(new ColorRect { Position = new(10,y), Size = new(1212,18), Color = new Color("19383d"), MouseFilter = MouseFilterEnum.Ignore });
            for (int c = 0; c < hh.Length; c++)
            {
                historyCells[r,c] = ThemeTokens.MakeLabel(history, "", hx[c], y, hw[c], 18, 12, ThemeTokens.Foreground, font);
                historyCells[r,c].Name = $"PlanningHistory{r}_{c}";
            }
        }
        historyEmpty = ThemeTokens.MakeLabel(history, "尚无该阶段已保存/已结算账点。", 14, 94, 1200, 40, 14, ThemeTokens.Amber, font);
        historyEmpty.Name = "PlanningHistoryEmpty";

        var national = Card(sheet, 24, 410, 510, 350);
        ThemeTokens.MakeLabel(national, "国家民用工程（续局）", 12, 6, 486, 24, 16, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(national, "规则原价；仅可立项时显示即时扣款后余额。", 12, 31, 486, 22, 11, ThemeTokens.Dim, font);
        for (int i = 0; i < 3; i++)
        {
            var row = Card(national, 10, 57+i*78, 490, 72);
            nationalNames[i] = ThemeTokens.MakeLabel(row, "", 8, 5, 474, 18, 13, ThemeTokens.PaperLight, font);
            nationalNames[i].Name = $"PlanningNationalName{i}";
            nationalCosts[i] = ThemeTokens.MakeLabel(row, "", 8, 25, 474, 18, 11, ThemeTokens.Gold, font);
            nationalDetails[i] = ThemeTokens.MakeLabel(row, "", 8, 44, 474, 24, 11, ThemeTokens.Mint, font);
            nationalDetails[i].Name = $"PlanningNationalDetail{i}";
            nationalDetails[i].MouseFilter = MouseFilterEnum.Stop;
        }
        nationalLink = ThemeTokens.MakeButton(national, "查看国家工程", 260, 300, 240, 37, 13, font, () => NationalRequested?.Invoke());
        opportunityLink = ThemeTokens.MakeButton(national, "对比投资预演", 10, 300, 240, 37, 13, font, () => OpportunityRequested?.Invoke(), primary: true);
        opportunityLink.Name = "PlanningOpportunityLink";
        nationalLink.Name = "PlanningNationalLink";

        var region = Card(sheet, 546, 410, 710, 350);
        ThemeTokens.MakeLabel(region, "区域民用建设 · 下一等级/在建信息", 12, 6, 686, 23, 16, ThemeTokens.Gold, font);
        regionName = ThemeTokens.MakeLabel(region, "", 12, 34, 432, 24, 14, ThemeTokens.PaperLight, font);
        regionName.Name = "PlanningRegionName";
        prevRegion = ThemeTokens.MakeButton(region, "上一地区", 456, 31, 109, 28, 12, font, () => SelectRegion(regionIndex - 1));
        prevRegion.Name = "PlanningRegionPrev";
        nextRegion = ThemeTokens.MakeButton(region, "下一地区", 575, 31, 109, 28, 12, font, () => SelectRegion(regionIndex + 1));
        nextRegion.Name = "PlanningRegionNext";
        availableSupply = ThemeTokens.MakeLabel(region, "", 12, 58, 686, 19, 11, ThemeTokens.Dim, font);
        for (int r = 0; r < 4; r++)
        {
            var box = Card(region, 10, 80+r*54, 690, 53);
            regionCells[r,0] = ThemeTokens.MakeLabel(box, "", 8, 4, 674, 21, 13, ThemeTokens.PaperLight, font);
            regionCells[r,0].Name = $"PlanningRegionQuote{r}";
            regionCells[r,1] = ThemeTokens.MakeLabel(box, "", 8, 27, 674, 21, 12, ThemeTokens.Gold, font);
            regionCells[r,2] = ThemeTokens.MakeLabel(box, "", 8, 27, 674, 21, 12, ThemeTokens.Dim, font);
            regionCells[r,2].Visible = false;
            for (int c = 0; c < 2; c++) regionCells[r,c].MouseFilter = MouseFilterEnum.Stop;
        }
        regionLink = ThemeTokens.MakeButton(region, "打开所选地区正式建设台（不下单）", 10, 300, 690, 37, 13, font,
            () => { if (snapshot is { Regions.Length: >0 }) RegionRequested?.Invoke(snapshot.Regions[regionIndex].RegionId); }, primary: true);
        regionLink.Name = "PlanningRegionLink";
    }

    private Panel Card(Control parent, int x, int y, int w, int h)
    {
        var panel = new Panel { Position = new(x,y), Size = new(w,h), MouseFilter = MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("112f35"), ThemeTokens.BrassLine, 5, 1));
        parent.AddChild(panel);
        return panel;
    }

    public void Open(CivilInvestmentPlanningSnapshot data, string? focus = null, bool fromHud = false)
    {
        snapshot = data;
        FromHud = fromHud;
        focusResource = focus;
        close.Text = fromHud ? "返回原界面" : "返回实账";
        regionIndex = 0;
        Visible = true;
        phase.Text = $"正式{(data.InContinuation ? "续局" : "首季")} D{data.Day} · {data.Date:yyyy-MM-dd} · 当前规则报价，非收益保证 · "
            + (data.InContinuation ? "真实国家结算上限" : "节点仓容合计，不等于指定仓可用量") + " · 只读";
        for (int i = 0; i < 5; i++)
        {
            var s = data.Headroom[i];
            stockValue[i].Text = s.Stored.HasValue && s.Capacity.HasValue ? $"{s.Stored:N0} / {s.Capacity:N0}" : "未建实账";
            stockRoom[i].Text = s.Headroom is int room ?
                (s.AboveCapacity > 0 ? $"超上限 {s.AboveCapacity:N0}" : $"余量 {room:N0}") : "无正式容量数据";
            fills[i].Size = new(s.Stored is int stored && s.Capacity is int max && max > 0 ? 216f * Math.Clamp(stored/(float)max,0,1) : 0, 8);
            fills[i].Color = s.Headroom == 0 ? ThemeTokens.Amber : ThemeTokens.Mint;
        }
        daily = focus != null;
        filter = 0;
        historyDays = data.InContinuation ? 30 : 0;
        RenderHistory();
        for (int i = 0; i < 3; i++)
        {
            var p = data.NationalProjects[i];
            nationalNames[i].Text = p.Name;
            nationalCosts[i].Text = p.Cost;
            string detail = p.Status;
            if (p.ExpectedCompletion is { } completion) detail += $" · 预计{completion:yyyy-MM-dd}";
            if (p.After is { } after) detail += $" · 余工{after.Goods} 财{after.Treasury} 控{after.ControlUnits}";
            if (p.NeedsSandbox) detail += " · 须沙盒";
            nationalDetails[i].Text = detail;
            nationalDetails[i].TooltipText = detail;
            nationalDetails[i].AddThemeColorOverride("font_color", p.CanStart ? ThemeTokens.Mint : ThemeTokens.Dim);
        }
        nationalLink.Disabled = opportunityLink.Disabled = !data.InContinuation;
        availableSupply.Text = data.InContinuation
            ? $"全国可用工{data.AvailableConstructionSupply.Goods:N0}、油{data.AvailableConstructionSupply.Fuel:N0} · 竣工次日计入"
            : $"自由油{data.AvailableConstructionSupply.Fuel:N0}、工厂可用工{data.AvailableConstructionSupply.Goods:N0} · 竣工次日计入";
        SelectRegion(0);
    }

    private void RenderHistory()
    {
        if (snapshot is not { } data) return;
        foreach (var (days, btn) in historyModes)
        {
            btn.Disabled = !data.InContinuation && days != 0;
            if (days == 0) btn.Text = data.InContinuation ? "年点" : "日结";
            ThemeTokens.StyleButton(btn, active: days == historyDays);
        }

        recorded = data.InContinuation && historyDays != 0
            ? GrandCivilDailyLedger.Inspect(data.RecentLedger, data.Day, historyDays) : [];
        if (recorded.Length == 0) daily = false;
        detailToggle.Visible = data.InContinuation && historyDays != 0;
        detailToggle.Disabled = recorded.Length == 0;
        detailToggle.Text = daily ? "返回趋势" : "单日明细";
        historyTitle.Visible = !daily;
        foreach (var button in detailFilters) button.Visible = daily;
        previousDay.Visible = nextDay.Visible = daily;
        for (int c = 0; c < 7; c++) historyHeaders[c].Text = (daily ? DailyHeaders : SummaryHeaders)[c];
        if (daily)
        {
            FilterDays();
            return;
        }
        historyEmpty.Text = "尚无该阶段已保存/已结算账点。";
        foreach (var cell in historyCells) cell.AddThemeColorOverride("font_color", ThemeTokens.Foreground);
        CivilRecordedLedgerPoint[] points;
        if (data.InContinuation && historyDays != 0)
        {
            var window = GrandCivilDailyLedger.Summarize(data.RecentLedger, data.Day, historyDays);
            string range = window.FirstDate is { } first && window.LastDate is { } last
                ? $"{first:yyyy-MM-dd} 至 {last:yyyy-MM-dd}" : "无记录";
            historyNote.Text = $"近 {historyDays} 日实际结算 {window.RecordedDays}/{historyDays} 点（{range}） · "
                + (window.Complete ? "完整" : "未覆盖全部窗口；旧档不补") + " · 最多5个真实分布采样";
            points = window.Samples.Select(p => new CivilRecordedLedgerPoint($"{p.Date:MM-dd} · D{p.Day}", p.Day,
                p.Fuel, p.Goods, p.Grain, p.Control, p.Treasury, p.SatisfactionPermille / 100m)).ToArray();
            if (window.RecordedDays == 0)
            {
                historyMetrics.Text = "无实际日结记录，不能判定满仓、超仓或净额未满足。";
                historyMetrics.TooltipText = "只在后续真实推进日开始积累；不从当前余额、年点或旧估计重建。";
            }
            else
            {
                var control = window.Resources[3];
                historyMetrics.Text = $"在已录{window.RecordedDays}日：控件收盘满仓{control.FullClosingDays}日、超仓{control.OverflowUnits}件/{control.OverflowDays}日、未满足净额{control.UnmetUnits}件；油/工/粮/财净额未满足日 "
                    + string.Join("/", window.Resources.Where((_,i) => i != 3).Select(r => r.UnmetDays));
                historyMetrics.TooltipText = "定义：日结到达上限、计划与实变正差、反向净差（非地区服务短缺）；不含日结后命令。\n" +
                    string.Join("\n", window.Resources.Select(r =>
                    $"{r.Name}：收盘满仓{r.FullClosingDays}日；正差{r.OverflowUnits}/{r.OverflowDays}日；未满足净额{r.UnmetUnits}/{r.UnmetDays}日。"));
            }
        }
        else
        {
            points = data.RetainedHistory;
            historyNote.Text = $"保留 {data.RetainedCount} 点，展示近 {points.Length} 点。{data.HistoryProvenance}";
            historyMetrics.Text = "实存记录点不以当前命令后余额改写。";
            historyMetrics.TooltipText = historyMetrics.Text;
        }
        historyEmpty.Visible = points.Length == 0;
        for (int i = 0; i < 5; i++)
        {
            for (int c = 0; c < 7; c++) { historyCells[i,c].Text = ""; historyCells[i,c].Visible = i < points.Length; }
            if (i >= points.Length) continue;
            var p = points[i];
            string[] fields = [p.Label, Show(p.Fuel), Show(p.Goods), Show(p.Grain), Show(p.Control), Show(p.Treasury), p.Satisfaction.ToString("F2")];
            for (int c = 0; c < fields.Length; c++) historyCells[i,c].Text = fields[c];
        }
    }

    private void FilterDays()
    {
        for (int i = 0; i < detailFilters.Length; i++) ThemeTokens.StyleButton(detailFilters[i], active: i == filter);
        matches = recorded.Where(d => filter switch
        {
            1 => d.HasUnmet,
            2 => d.HasOverflow,
            3 => d.HasInterveningChange,
            4 => d.HasJobChange,
            _ => true
        }).ToArray();
        ShowDay(matches.Length - 1);
    }

    private void ShowDay(int index)
    {
        selection = index;
        previousDay.Disabled = index <= 0;
        nextDay.Disabled = index >= matches.Length - 1;
        historyEmpty.Visible = matches.Length == 0;
        foreach (var cell in historyCells)
        {
            cell.Visible = matches.Length > 0;
            cell.Text = "";
        }
        string scope = $"近 {historyDays} 日已记录 {recorded.Length}/{historyDays} 日";
        historyMetrics.TooltipText = "跨日变化只对比相邻两日的昨收与今晨，可能含立项、支付等。缺少相邻点记为 —。未满足是库存净额，不能推断家庭服务。";
        if (matches.Length == 0)
        {
            historyNote.Text = scope;
            historyMetrics.Text = "仅检查已记录日结，缺失日期不作推断。";
            historyEmpty.Text = filter == 4
                ? "未见可核实的民生变动。跨日比较需要相邻两天都有民生记录。"
                : "已记录日中没有符合此条件的可核对账点。";
            return;
        }
        var day = matches[index];
        var p = day.Point;
        string jobs = p.Jobs is { } settled
            ? $"覆盖 {settled.Coverage}%   就业（计税 → 收市）{settled.TaxableEmployment}% → {settled.ClosingEmployment}%   就业税收 {settled.EmploymentRevenue}   计划补差 {settled.PlannedAid} / 转岗 {settled.PlannedTraining}"
            : "旧账未记录覆盖、就业计税及补差和转岗计划";
        historyNote.Text = $"{p.Date:yyyy-MM-dd} · D{p.Day}    {scope}    筛选 {index + 1}/{matches.Length}    满意度 {p.SatisfactionPermille/100.0:F2}    ·    {jobs}";
        historyMetrics.TooltipText += " 就业税收先于每周岗位调整。补差与转岗是全国计划费用，无法从中识别实际领款户。";
        static string Signed(int x) => x.ToString("+#,0;-#,0;0");
        historyMetrics.Text = $"控制件  自产 {p.LocalControlOutput:N0} ＋ 补入 {p.ControlImports:N0} − 合计需求 {p.CombinedControlDemand:N0}    计划 {Signed(p.PlannedControl)}  /  实变 {Signed(p.StoredControl)}    ·    "
            + (p.ControlPlanReconciles ? "计划核对一致" : "计划与分项不符") + "    ·    未满足为库存净额，不代表家庭服务缺口";
        if (filter == 4 && p.Jobs is { } now)
        {
            string daily = $"计税后就业变化 {Signed(now.ClosingEmployment - now.TaxableEmployment)} 个百分点";
            historyMetrics.Text = day.PriorJobs is { } prior
                ? $"较昨日收市    覆盖 {Signed(now.Coverage - prior.Coverage)} 个百分点    就业 {Signed(now.ClosingEmployment - prior.ClosingEmployment)} 个百分点    就业税收 {Signed(now.EmploymentRevenue - prior.EmploymentRevenue)}    补差计划 {Signed(now.PlannedAid - prior.PlannedAid)}    转岗计划 {Signed(now.PlannedTraining - prior.PlannedTraining)}    ·    {daily}"
                : $"上日民生记录缺失，跨日变动未知。    {daily}";
            historyMetrics.TooltipText = "始终与相邻日比较，即使该日不在筛选结果里。就业、覆盖与计划费用可能同时变化，不能据此判断单项政策的净收益。";
        }
        for (int i = 0; i < day.Lines.Length; i++)
        {
            var l = day.Lines[i];
            string change = l.BetweenDays is int n ? Signed(n) : "—";
            string[] fields = [$"{l.Resource}  /  {change}", $"{l.Opening:N0}", Signed(l.Plan), Signed(l.Stored),
                $"{l.Closing:N0}", $"{l.Overflow:N0}", $"{l.Unmet:N0}"];
            for (int j = 0; j < fields.Length; j++)
            {
                var cell = historyCells[i,j];
                cell.Text = j == 0 && l.Resource == focusResource ? "▶ " + fields[j] : fields[j];
                var color = j == 6 && l.Unmet > 0 ? ThemeTokens.Alert : j == 5 && l.Overflow > 0 ? ThemeTokens.Amber
                    : j == 0 && l.Resource == focusResource ? ThemeTokens.Gold
                    : j == 0 && l.BetweenDays is < 0 or > 0 ? ThemeTokens.Mint : ThemeTokens.Foreground;
                cell.AddThemeColorOverride("font_color", color);
            }
        }
    }

    private void SelectRegion(int selected)
    {
        if (snapshot is not { } data) return;
        bool any = data.Regions.Length > 0;
        regionIndex = any ? Math.Clamp(selected, 0, data.Regions.Length - 1) : 0;
        prevRegion.Disabled = !any || regionIndex == 0;
        nextRegion.Disabled = !any || regionIndex == data.Regions.Length - 1;
        regionLink.Disabled = !any;
        regionName.Text = any ? $"{data.Regions[regionIndex].Name} · {regionIndex+1}/{data.Regions.Length}" : "未有实际地图状态";
        for (int i = 0; i < 4; i++)
        {
            if (!any) { for (int c=0;c<3;c++) regionCells[i,c].Text="—"; continue; }
            var q = data.Regions[regionIndex].Quotes[i];
            string cost = q.Cost is { } cst ? $"工{cst.Goods} 油{cst.Fuel} · {cst.Days}日" : "—";
            string status = q.CanStart ? "可开工" : ShortStatus(q.Status);
            string level = q.TargetLevel is int target ? $"Lv{target}" : "满级";
            regionCells[i,0].Text = $"{q.Name} {level} · {cost}  |  {status}";
            regionCells[i,0].AddThemeColorOverride("font_color", q.CanStart ? ThemeTokens.Mint : ThemeTokens.Foreground);
            string timing = q.ExpectedCompletionDay is int due ? $"预计D{due}" + (q.ExpectedCompletionDate is { } date ? $" ({date:MM-dd})" : "") : "无可执行日期";
            string left = q.After is { } after ? $"开工后余 工{after.Goods} 油{after.Fuel}" : ShortStatus(q.Status);
            string phaseInput = $"竣工规则：{q.PhaseRuleInput}";
            regionCells[i,1].Text = $"{timing} · {left} · {phaseInput}";
            regionCells[i,0].TooltipText = regionCells[i,1].TooltipText = $"{q.Status}\n{timing} · {left}\n{q.TimingNote}\n{phaseInput}";
        }
    }

    private static string ShortStatus(string status) => status.Contains("已达满") ? "已满级" :
        status.Contains("在建") ? "在建（已付）" : status.Contains("队列已满") ? "队列满" :
        status.Contains("不足") ? "资源不足" : "暂不可开工";
    private static string Show(int? n) => n?.ToString("N0") ?? "—";
    public bool Resume()
    {
        if (snapshot == null) return false;
        Visible = true;
        return true;
    }

    public void Close() { Visible = false; snapshot = null; }
}
