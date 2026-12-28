using Godot;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>Two isolated daily forecasts from the current true opening state. Only the formal project page can confirm a live order.</summary>
public sealed partial class CivilInvestmentOpportunityView : ColorRect
{
    private readonly Label basis, leftCost, cost, resultStatus, completion;
    private readonly Button[] leftProjects = new Button[4], projects = new Button[3], periods = new Button[4];
    private readonly Button cancel, swap, quoteLeft, quoteRight;
    private readonly Label assumptions, selectedDay;
    private readonly Button[] navigation = new Button[5];
    private int activeBook, selectedIndex, firstTie, firstReversal;
    private readonly Button[] books = new Button[6];
    private readonly Label[] rowLabels = new Label[9];
    private static readonly string[] EndRows = ["燃油", "工业品", "主粮", "控制件", "财政", "民生覆盖", "就业", "满意度 M", "施工空槽"];
    private static readonly string[] BookRows = ["开工前", "立项扣款", "开工后", "计划净额合计", "超上限", "未满足净额", "累计实变", "期末余额", "首次缺口"];
    private readonly Label[,] figures = new Label[9,3];
    private readonly Label[,] other = new Label[3,4];
    private readonly Panel[] otherCards = new Panel[3];
    private readonly string[] projectIds = ["proj_control_line", "proj_elec_rail", "proj_urban_grid"];
    private Func<bool>? sourceIsCurrent;
    private SessionSnapshot? source;
    private Scenario? scenario;
    private TheaterTopology? theater;
    private WorldAtlas? atlas;
    private string[] packOrder = [];
    private CancellationTokenSource? pending;
    private long runToken;
    private int leftSelection = -1, selection, horizon = 30;
    public bool IsBusy { get; private set; }
    public bool SourceIsCurrent => sourceIsCurrent?.Invoke() == true;
    public CivilInvestmentOpportunityResult? LatestResult { get; private set; }
    public event Action? ReturnRequested;
    public event Action<string>? QuoteRequested;

    public CivilInvestmentOpportunityView(Font font)
    {
        Size = new(1600,900);
        Color = new Color("020c11da");
        ZIndex = 69;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        var sheet = new Panel { Position = new(160,55), Size = new(1280,790), MouseFilter = MouseFilterEnum.Stop };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2228"), ThemeTokens.Brass, 8, 2, 22));
        AddChild(sheet);
        ThemeTokens.MakeLabel(sheet, "工民治理署  /  民用投资决策", 24, 10, 900, 24, 13, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(sheet, "同一开局 · 两种投资选择", 24, 35, 1000, 35, 27, ThemeTokens.PaperLight, font);
        var back = ThemeTokens.MakeButton(sheet, "返回投资规划", 1090, 20, 166, 37, 14, font, () => ReturnRequested?.Invoke());
        back.Name = "OpportunityReturn";
        basis = ThemeTokens.MakeLabel(sheet, "", 24, 73, 1232, 23, 14, ThemeTokens.Dim, font);
        basis.Name = "OpportunityBasis";

        string[] names = ["精密控制件", "电气化铁路", "百城电网转岗"];
        ThemeTokens.MakeLabel(sheet, "方案 A", 24, 102, 73, 34, 15, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(sheet, "方案 B", 24, 144, 73, 34, 15, ThemeTokens.Gold, font);
        leftProjects[0] = ThemeTokens.MakeButton(sheet, "暂不立项", 103, 102, 154, 34, 14, font,
            () => { leftSelection = -1; BeginRun(); });
        leftProjects[0].Name = "OpportunityLeftWait";
        for (int i = 0; i < projects.Length; i++)
        {
            int n = i;
            leftProjects[i+1] = ThemeTokens.MakeButton(sheet, names[i], 263+i*162, 102, 154, 34, 14, font,
                () => { if (selection != n) { leftSelection = n; BeginRun(); } });
            leftProjects[i+1].Name = $"OpportunityLeftProject{i}";
            projects[i] = ThemeTokens.MakeButton(sheet, names[i], 103+i*162, 144, 154, 34, 14, font,
                () => { if (leftSelection != n) { selection = n; BeginRun(); } });
            projects[i].Name = $"OpportunityProject{i}";
        }
        swap = ThemeTokens.MakeButton(sheet, "互换 A / B", 589, 144, 152, 34, 14, font,
            () => { if (leftSelection >= 0) { (leftSelection,selection) = (selection,leftSelection); BeginRun(); } });
        swap.Name = "OpportunitySwap";
        ThemeTokens.MakeLabel(sheet, "同一条件窗口", 770, 101, 486, 20, 13, ThemeTokens.Dim, font);
        for (int i = 0; i < periods.Length; i++)
        {
            int days = CivilInvestmentOpportunity.Horizons[i];
            periods[i] = ThemeTokens.MakeButton(sheet, $"{days}日", 770+i*122, 126, 115, 39, 15, font,
                () => { horizon = days; BeginRun(); });
            periods[i].Name = $"OpportunityHorizon{days}";
        }
        leftCost = ThemeTokens.MakeLabel(sheet, "", 24, 188, 1232, 25, 14, ThemeTokens.Gold, font);
        leftCost.Name = "OpportunityLeftCost";
        leftCost.MouseFilter = MouseFilterEnum.Stop;
        cost = ThemeTokens.MakeLabel(sheet, "", 24, 215, 1232, 25, 14, ThemeTokens.Gold, font);
        cost.Name = "OpportunityCost";
        cost.MouseFilter = MouseFilterEnum.Stop;
        resultStatus = ThemeTokens.MakeLabel(sheet, "", 24, 244, 1048, 28, 14, ThemeTokens.Mint, font);
        resultStatus.Name = "OpportunityStatus";
        resultStatus.MouseFilter = MouseFilterEnum.Stop;
        cancel = ThemeTokens.MakeButton(sheet, "取消计算", 1090, 242, 166, 34, 13, font, () =>
        {
            StopTask();
            resultStatus.Text = "已取消；可重新选择方案或时段。";
            resultStatus.TooltipText = resultStatus.Text;
        });
        cancel.Name = "OpportunityCancel";

        var left = Card(sheet, 24, 282, 620, 355);
        for (int i = 0; i < books.Length; i++)
        {
            int n = i;
            books[i] = ThemeTokens.MakeButton(left, i == 0 ? "全国端点" : EndRows[i - 1] + "账",
                14 + 99 * i, 6, 94, 27, 13, font, () =>
                {
                    if (sourceIsCurrent?.Invoke() == true && LatestResult is { Available: true } result)
                        ShowBook(result, n);
                });
            books[i].Name = $"OpportunityBook{i}";
            books[i].TooltipText = i == 0 ? "比较同日实际端点。" :
                "开工前减立项扣款得到开工后余额。逐日计划净额减超上限、加未满足净额等于累计实变。仅统计两案共同结算日。";
        }
        string[] hdrs = ["指标", "方案 A", "方案 B", "B − A"];
        int[] xs = [14, 178, 323, 468], ws = [155, 138, 138, 138];
        for (int i=0;i<4;i++)
            ThemeTokens.MakeLabel(left, hdrs[i], xs[i], 36, ws[i], 22, 13, ThemeTokens.Dim, font);
        for (int i=0;i<EndRows.Length;i++)
        {
            int y = 60+i*31;
            if (i%2==0)
                left.AddChild(new ColorRect{ Position=new(8,y), Size=new(604,29), Color=new Color("19383d"), MouseFilter=MouseFilterEnum.Ignore });
            rowLabels[i] = ThemeTokens.MakeLabel(left, EndRows[i], xs[0], y, ws[0], 29, 14, ThemeTokens.PaperLight, font);
            for (int j=0;j<3;j++)
            {
                figures[i,j] = ThemeTokens.MakeLabel(left, "—", xs[j+1], y, ws[j+1], 29, 15,
                    j==2 ? ThemeTokens.Mint : ThemeTokens.PaperLight, font, HorizontalAlignment.Right);
                figures[i,j].Name = $"OpportunityValue{i}_{j}";
            }
        }

        var right = Card(sheet, 658, 282, 598, 355);
        ThemeTokens.MakeLabel(right, "三项工程 · 已选或下一次可行动", 14, 8, 570, 24, 16, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(right, "分别核验真实公共施工槽、资源；非自动下单。", 14, 33, 570, 19, 12, ThemeTokens.Dim, font);
        for (int i=0;i<3;i++)
        {
            int y = 56+i*98;
            var row = Card(right, 12,y,574,94);
            otherCards[i] = row;
            other[i,0] = ThemeTokens.MakeLabel(row, "—", 12,3,550,23,14,ThemeTokens.PaperLight,font);
            other[i,1] = ThemeTokens.MakeLabel(row, "—", 12,26,550,20,13,ThemeTokens.Foreground,font);
            other[i,2] = ThemeTokens.MakeLabel(row, "—", 12,47,550,20,13,ThemeTokens.Foreground,font);
            other[i,3] = ThemeTokens.MakeLabel(row, "", 12,68,550,20,12,ThemeTokens.Amber,font);
            for (int j=0;j<4;j++)
            {
                other[i,j].Name = $"OpportunityAlternative{i}_{j}";
                other[i,j].MouseFilter = MouseFilterEnum.Stop;
            }
        }
        completion = ThemeTokens.MakeLabel(sheet, "", 24, 646, 1232, 27, 14, ThemeTokens.Mint, font);
        completion.Name = "OpportunityCompletion";

        selectedDay = ThemeTokens.MakeLabel(sheet, "", 24, 677, 493, 29, 14, ThemeTokens.Gold, font);
        selectedDay.Name = "OpportunitySelectedDay";
        string[] steps = ["前日", "次日", "首次持平", "首次反向", "回到期末"];
        int[] widths = [94, 94, 169, 169, 138];
        int start = 524;
        for (int i = 0; i < steps.Length; i++)
        {
            int action = i;
            navigation[i] = ThemeTokens.MakeButton(sheet, steps[i], start, 676, widths[i], 30, 13, font, () =>
            {
                if (sourceIsCurrent?.Invoke() != true || LatestResult is not { Available: true } r || activeBook == 0) return;
                int day = action switch
                {
                    0 => selectedIndex - 1, 1 => selectedIndex + 1, 2 => firstTie, 3 => firstReversal, _ => r.Daily.Length - 1
                };
                if (day >= 0 && day < r.Daily.Length) ShowBook(r, activeBook, day);
            });
            navigation[i].Name = $"OpportunityDay{i}";
            start += widths[i] + 14;
        }
        navigation[2].TooltipText = "从开工后余额开始比较，仅在两案分化后记录第一次持平。";
        navigation[3].TooltipText = "首次与最初非零差额相反的日期，持平不算反向。不推算窗口外结果。";
        assumptions = ThemeTokens.MakeLabel(sheet, "两案从同一真实快照出发，各自最多今日开一项；既有计划照常推进，逐日结算，无新增后续指令，任一遇待批复提案则共同停止。", 24, 680, 1232, 26, 13, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeLabel(sheet, "“可行动”仅是窗口内首次真实规则资格，不是已开工；未观察到不等于永远不可行。差额不是收益率或地区实物服务。", 24, 709, 1232, 26, 13, ThemeTokens.Dim, font);
        ThemeTokens.MakeLabel(sheet, "预演不下单。前往国家工程页复核今日报价，确认后才会扣款开工。", 24, 742, 805, 28, 14, ThemeTokens.Gold, font);
        quoteLeft = ThemeTokens.MakeButton(sheet, "转 A 工程核价", 850, 740, 195, 34, 14, font, () => RequestQuote(true));
        quoteRight = ThemeTokens.MakeButton(sheet, "转 B 工程核价", 1061, 740, 195, 34, 14, font, () => RequestQuote(false));
        quoteLeft.Name = "OpportunityQuoteA";
        quoteRight.Name = "OpportunityQuoteB";
    }

    private void RequestQuote(bool left)
    {
        if (!Visible || IsBusy || !SourceIsCurrent || LatestResult is not { Available: true } result) return;
        if ((left ? result.BaselineProjectId : result.ProjectId) is { } project)
            QuoteRequested?.Invoke(project);
    }

    private static Panel Card(Control parent, int x, int y, int w, int h)
    {
        var p = new Panel { Position = new(x,y), Size = new(w,h), MouseFilter = MouseFilterEnum.Stop };
        p.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("112f35"), ThemeTokens.BrassLine,5,1));
        parent.AddChild(p);
        return p;
    }

    public void Open(CampaignSession session, TheaterTopology topology, WorldAtlas map, Func<bool> isCurrent)
    {
        StopTask();
        source = session.CaptureSessionSnapshot();
        scenario = session.Scenario;
        packOrder = session.PackOrder.ToArray();
        theater = topology;
        atlas = map;
        sourceIsCurrent = isCurrent;
        leftSelection = -1;
        selection = 0;
        horizon = 30;
        Visible = true;
        var g = source.GrandCampaign;
        int free = g == null ? 0 : CivilInvestmentEndpoint.From(g).FreeSlots;
        basis.Text = $"基准 D{g?.Day ?? source.World.Day} · {g?.Date:yyyy-MM-dd} · 版本 #{source.Sequence} · 当前施工空槽 {free}/{NationalProjectCatalog.MaxConcurrentProjects} · 条件预演，非已发生事实";
        BeginRun();
    }

    private void ClearFigures()
    {
        LatestResult = null;
        quoteLeft.Disabled = quoteRight.Disabled = true;
        quoteLeft.TooltipText = quoteRight.TooltipText = "完成可行方案比较后才能前往核价。";
        activeBook = 0;
        assumptions.Visible = true;
        selectedDay.Visible = false;
        foreach (var button in navigation) button.Visible = false;
        for (int i = 0; i < rowLabels.Length; i++) rowLabels[i].Text = EndRows[i];
        foreach (var book in books) { book.Disabled = true; ThemeTokens.StyleButton(book); }
        foreach (var l in figures) l.Text = "—";
        foreach (var l in other) { l.Text = ""; l.TooltipText = ""; }
        foreach (var row in otherCards) row.Visible = false;
        completion.Text = "";
    }

    private void StopTask()
    {
        runToken++;
        pending?.Cancel();
        pending?.Dispose();
        pending = null;
        IsBusy = false;
        cancel.Disabled = true;
    }

    private void BeginRun()
    {
        StopTask();
        ClearFigures();
        if (source is not { } snapshot || scenario is not { } sc || theater is not { } topo || atlas is not { } map)
            return;
        var gc = snapshot.GrandCampaign!;
        bool sandbox = snapshot.StrategyDirective?.Mode == VictoryMode.Sandbox;
        NationalProjectStartPreview Quote(int i) => GrandCampaignEngine.PreviewNationalProject(gc, projectIds[i], sandbox);
        ThemeTokens.StyleButton(leftProjects[0],active:leftSelection==-1);
        for (int i=0;i<projects.Length;i++)
        {
            var eligibility = Quote(i);
            string hint = eligibility.CanStart ? $"当前可立项：{NationalProjectCatalog.CostSummary(eligibility.Definition!)}" : eligibility.RejectionReason!;
            projects[i].Disabled = leftSelection==i;
            leftProjects[i+1].Disabled = selection==i;
            projects[i].TooltipText = projects[i].Disabled ? "已在A案选择；可互换或先更换A案。" : hint;
            leftProjects[i+1].TooltipText = leftProjects[i+1].Disabled ? "已在B案选择；可先更换B案。" : hint;
            ThemeTokens.StyleButton(projects[i],active:i==selection);
            ThemeTokens.StyleButton(leftProjects[i+1],active:i==leftSelection);
        }
        swap.Disabled = leftSelection < 0;
        for (int i=0;i<periods.Length;i++) ThemeTokens.StyleButton(periods[i],active:CivilInvestmentOpportunity.Horizons[i]==horizon);
        if (sourceIsCurrent?.Invoke() != true)
        {
            resultStatus.Text = "正式状态已变更，请返回后重新打开。";
            return;
        }
        string id = projectIds[selection];
        string? leftId = leftSelection>=0 ? projectIds[leftSelection] : null;
        string CostLine(string title, NationalProjectStartPreview? q)
        {
            if (q == null) return $"{title} 暂不新增工程 · 今日不扣款";
            var def=q.Definition!;
            return $"{title} {def.Name} · 工{def.GoodsCost:N0} 财{def.TreasuryCost:N0} 控{def.ControlCost:N0} · 工期{def.DurationDays}日"
                + (q.After is { } a ? $" · 扣款后 工{a.Goods:N0} 财{a.Treasury:N0} 控{a.ControlUnits:N0}" : $" · {q.RejectionReason}");
        }
        leftCost.Text = CostLine("A", leftSelection>=0 ? Quote(leftSelection) : null);
        cost.Text = CostLine("B",Quote(selection));
        leftCost.TooltipText = leftCost.Text;
        cost.TooltipText = cost.Text;
        resultStatus.Text = $"正在比较 {horizon} 日真实分支… 可取消或切换方案。";
        resultStatus.TooltipText = resultStatus.Text;
        IsBusy = true;
        cancel.Disabled = false;
        var cts = new CancellationTokenSource();
        pending = cts;
        long token = runToken;
        _ = RunAsync(sc,snapshot,packOrder,topo,map,leftId,id,horizon,token,cts.Token);
    }

    private async Task RunAsync(Scenario sc, SessionSnapshot snapshot, string[] packs, TheaterTopology topo,
        WorldAtlas map, string? leftId, string id, int days, long run, CancellationToken ct)
    {
        try
        {
            var result = await Task.Run(() => leftId == null
                ? CivilInvestmentOpportunity.Compare(sc,snapshot,packs,topo,map,id,days,ct)
                : CivilInvestmentOpportunity.CompareChoices(sc,snapshot,packs,topo,map,leftId,id,days,ct),ct);
            Callable.From(() =>
            {
                if (ct.IsCancellationRequested || !IsInstanceValid(this) || !IsInsideTree() || run!=runToken || !Visible) return;
                StopTask();
                if (sourceIsCurrent?.Invoke()!=true)
                {
                    ClearFigures();
                    resultStatus.Text="正式状态已变更，已丢弃预演；请返回后重开。";
                    return;
                }
                Render(result);
            }).CallDeferred();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Callable.From(() =>
            {
                if (ct.IsCancellationRequested || !IsInstanceValid(this) || !IsInsideTree() || run!=runToken || !Visible) return;
                StopTask();
                resultStatus.Text = $"预演失败：{ex.Message}";
                GD.PushWarning($"民用投资预演失败：{ex}");
            }).CallDeferred();
        }
    }

    private void ShowBook(CivilInvestmentOpportunityResult r, int index, int? selected = null)
    {
        if (index > 0 && r.Daily.Length == 0) return;
        activeBook = index;
        selectedIndex = selected ?? r.Daily.Length - 1;
        assumptions.Visible = index == 0;
        selectedDay.Visible = index > 0;
        foreach (var button in navigation) button.Visible = index > 0;
        for (int i = 0; i < books.Length; i++)
        {
            books[i].Disabled = i > 0 && r.Daily.Length == 0;
            ThemeTokens.StyleButton(books[i], i == index);
        }
        var names = index == 0 ? EndRows : BookRows;
        for (int i = 0; i < names.Length; i++) rowLabels[i].Text = names[i];
        if (index > 0)
        {
            var point = r.Daily[selectedIndex];
            var aLine = point.A.At(index - 1);
            var bLine = point.B.At(index - 1);
            var change = InvestmentTurningPoints.Read(r.Daily, index - 1);
            selectedDay.Text = $"左账截至 {point.Date:yyyy-MM-dd} · 第 {selectedIndex + 1}/{r.Daily.Length} 日 · 开工后差 {change.OpeningGap:+#,0;-#,0;0}";
            rowLabels[7].Text = selectedIndex == r.Daily.Length - 1 ? "期末余额" : "当日余额";
            int Mark(int n, string title, DateOnly? when)
            {
                int i = Array.FindIndex(r.Daily, d => d.Date == when);
                navigation[n].Text = title + (when is { } date ? $" · {date:MM/dd}" : " · 无");
                navigation[n].Disabled = i < 0 || i == selectedIndex;
                return i;
            }
            firstTie = Mark(2, "首次持平", change.FirstTie);
            firstReversal = Mark(3, "首次反向", change.FirstReversal);
            navigation[0].Disabled = selectedIndex == 0;
            navigation[1].Disabled = navigation[4].Disabled = selectedIndex == r.Daily.Length - 1;
            static int[] Values(CivilInvestmentLine l) => [l.Before, l.Cost, l.AfterOrder, l.Flow.Plan,
                l.Flow.Overflow, l.Flow.Unmet, l.Flow.Stored, l.Flow.Closing];
            var x = Values(aLine);
            var y = Values(bLine);
            for (int i = 0; i < x.Length; i++)
            {
                figures[i,0].Text = x[i].ToString("N0");
                figures[i,1].Text = y[i].ToString("N0");
                figures[i,2].Text = (y[i] - x[i]).ToString("+#,0;-#,0;0");
                figures[i,2].AddThemeColorOverride("font_color", x[i] == y[i] ? ThemeTokens.Dim : ThemeTokens.Mint);
            }
            var firstA = aLine.Flow.FirstUnmet;
            var firstB = bLine.Flow.FirstUnmet;
            figures[8,0].Text = firstA?.ToString("yyyy-MM-dd") ?? "截至当日无";
            figures[8,1].Text = firstB?.ToString("yyyy-MM-dd") ?? "截至当日无";
            figures[8,2].Text = firstA is { } da && firstB is { } db ? $"{db.DayNumber - da.DayNumber:+0;-0;0} 日" : "—";
            figures[8,2].AddThemeColorOverride("font_color", ThemeTokens.Dim);
            return;
        }
        var a = r.Baseline!;
        var b = r.Draft!;
        int[] va = [a.Fuel,a.Goods,a.Grain,a.Control,a.Treasury,a.HouseholdCoveragePct,a.EmploymentPct,a.SatisfactionPermille,a.FreeSlots];
        int[] vb = [b.Fuel,b.Goods,b.Grain,b.Control,b.Treasury,b.HouseholdCoveragePct,b.EmploymentPct,b.SatisfactionPermille,b.FreeSlots];
        for (int i=0;i<va.Length;i++)
        {
            string V(int n) => i==7 ? (n/100m).ToString("F2") : i is 5 or 6 ? $"{n}%" : $"{n:N0}";
            string D(int n) => i==7 ? (n/100m).ToString("+0.00;-0.00;0.00") :
                n.ToString("+#,0;-#,0;0")+(i is 5 or 6 ? "百分点" : "");
            figures[i,0].Text = V(va[i]);
            figures[i,1].Text = V(vb[i]);
            figures[i,2].Text = D(vb[i]-va[i]);
            // Positive stock/opportunity differences are not universally good/bad; color only indicate difference.
            figures[i,2].AddThemeColorOverride("font_color", vb[i]==va[i]?ThemeTokens.Dim:ThemeTokens.Mint);
        }
    }

    private void Render(CivilInvestmentOpportunityResult r)
    {
        LatestResult = r;
        if (!r.Available)
        {
            resultStatus.Text = $"未运行：{r.UnavailableReason}";
            resultStatus.TooltipText = resultStatus.Text;
            return;
        }
        var a = r.Baseline!;
        var b = r.Draft!;
        quoteLeft.Disabled = !r.IsCompetition;
        quoteRight.Disabled = false;
        quoteLeft.TooltipText = r.IsCompetition ? $"核对今日报价 · {r.BaselineQuote!.Definition!.Name}" : "方案 A 暂不立项。";
        quoteRight.TooltipText = $"核对今日报价 · {r.Quote!.Definition!.Name}";
        string span = r.StopReason ?? "已覆盖所选窗口";
        resultStatus.Text = $"共同比较 {r.ComparedDays}/{r.RequestedDays} 日 · 端点 {a.Date:yyyy-MM-dd} · {span}";
        resultStatus.TooltipText = resultStatus.Text;
        ShowBook(r, 0);
        for (int i=0;i<r.Alternatives.Length;i++)
        {
            var p=r.Alternatives[i];
            otherCards[i].Visible = true;
            string Show(bool own, DateOnly? date, string status) => own ? "本案今日选定 · "+status
                : date?.ToString("最早 yyyy-MM-dd") ?? "窗内未观察到 · "+EndStatus(status);
            other[i,0].Text=p.Name;
            other[i,1].Text=$"A：{Show(p.BaselineSelected,p.BaselineFirstEligible,p.BaselineEndStatus)}";
            other[i,2].Text=$"B：{Show(p.DraftSelected,p.DraftFirstEligible,p.DraftEndStatus)}";
            string Delay(DateOnly? date, string side, string status) => date is { } d
                ? $"{side}案再考虑此工程：基准后{d.DayNumber-r.BaseDate.DayNumber}日（未下单）"
                : $"{side}案窗内无追加资格记录 · {EndStatus(status)}";
            other[i,3].Text = p.BaselineSelected ? Delay(p.DraftFirstEligible,"B",p.DraftEndStatus)
                : p.DraftSelected ? Delay(p.BaselineFirstEligible,"A",p.BaselineEndStatus)
                : p.BaselineFirstEligible is { } baseD && p.DraftFirstEligible is { } draftD
                    ? $"两案首次资格日期 B−A {(draftD.DayNumber-baseD.DayNumber):+0;-0;0} 日"
                : p.BaselineFirstEligible is { } ? "B案窗口内未观察到 · "+EndStatus(p.DraftEndStatus)
                : p.DraftFirstEligible is { } ? "A案窗口内未观察到 · "+EndStatus(p.BaselineEndStatus)
                : p.BaselineEndStatus == p.DraftEndStatus && p.BaselineEndStatus is "原在建" or "已竣工"
                    ? $"该工程端点{p.BaselineEndStatus}；无需重新立项"
                    : "两案窗口内均未观察到";
            string tip=$"端点实际资格：A {p.BaselineEndStatus}\nB {p.DraftEndStatus}";
            for (int j=0;j<4;j++) other[i,j].TooltipText=tip;
        }
        string Completion(string label, DateOnly? end, NationalProjectStartPreview? q) => q==null ? $"{label}无新增工程"
            : end is { } date ? $"{label}模拟竣工 {date:yyyy-MM-dd}"
            : $"{label}窗口内未竣工（规则预计{q.ExpectedCompletionDate:yyyy-MM-dd}"+(q.CompletionRequiresSandbox?"，须沙盒":"")+"）";
        completion.Text = Completion("A",r.BaselineCompletion,r.BaselineQuote)+"  |  "+Completion("B",r.DraftCompletion,r.Quote);
        completion.TooltipText = completion.Text;
    }

    private static string EndStatus(string s) => s.Contains("施工") && s.Contains("上限") ? "施工槽满"
        : s.Contains("资源不足") ? "端点资金/物资不足" : s.Contains("待提案") ? "待提案"
        : s.Contains("原在建") ? "原在建" : s.Contains("已竣工") ? "已竣工" : s.Contains("1949") ? "已到正式终点" : "见端点资格";

    public override void _Process(double delta)
    {
        if (!Visible || sourceIsCurrent == null || sourceIsCurrent()) return;
        StopTask();
        ClearFigures();
        sourceIsCurrent = null;
        resultStatus.Text = "正式状态已变更，已丢弃预演；请返回后重开。";
    }

    public void Close()
    {
        StopTask();
        ClearFigures();
        Visible=false;
        source=null;
        sourceIsCurrent=null;
    }

    public override void _ExitTree()
    {
        pending?.Cancel();
        pending?.Dispose();
    }
}
