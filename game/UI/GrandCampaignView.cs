using Godot;
using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Stage 07 (S7-B) 1936–1949+ Multi-Year Coupled Grand Strategy Console:
/// multi-scale time progression (+7d/+30d/+90d/+1y/next-event/1949/sandbox 1950+),
/// real coupled daily resource flows, multi-year trend chart, and condition-gated world chronicle.
/// </summary>
public sealed partial class GrandCampaignView : Panel
{
    private readonly Font font;
    private readonly TheaterTopology topology;
    private readonly Texture2D[] portraits;
    private CampaignSession? session;

    private readonly Label headerMeta;
    private readonly Panel timeBar, previewBar;
    private readonly GrandMetricsWidget metricsWidget;
    private readonly GrandTrendChartWidget trendWidget;
    private readonly Control ledgerPane, projectsPane;
    private readonly Button tabLedgerBtn, tabProjectsBtn;
    private readonly VBoxContainer projectsBox;
    private readonly Panel decisionCard;
    private readonly Label decBadge, decTitle, decBrief, decAdvisor;
    private readonly CirclePortrait decAvatar;
    private readonly VBoxContainer decChoicesBox;
    private readonly ScrollContainer chronicleScroll;
    private readonly VBoxContainer chronicleBox;
    private readonly Label qilinBrief;
    private readonly Button btnStep7, btnStep30, btnStep90, btnStep365, btnNextEvt, btnTo1949, btnSandbox1950, btnOpenEpilogue;
    private bool showProjectsTab;
    private string? inlineNotice;
    private bool inlineNoticeAlert;

    public event Action<int, bool>? AdvanceRequested;
    public event Action<string>? DecisionChosen;
    public event Action<string>? ProjectStartRequested;
    public event Action<CampaignSession, Revision>? UrbanTimingRequested;
    public event Action? OpenGrandEpilogueRequested;
    public event Action? EnableSandboxRequested;
    public event Action? SaveRequested;
    public event Action? CloseRequested;

    public GrandCampaignView(Font font, TheaterTopology topology, Texture2D[] portraits)
    {
        this.font = font;
        this.topology = topology;
        this.portraits = portraits;

        Position = new(245, 118);
        Size = new(1130, 656);
        Visible = false;
        ZIndex = 35;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024fa"), ThemeTokens.Gold, 8, 2, 20, new(0, 6)));

        ThemeTokens.MakeLabel(this, "中长期国家经略  /  1936–1949 跨系统耦合", 22, 12, 340, 18, 11, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "十四年大战略续局与动态编年史", 22, 30, 360, 30, 22, ThemeTokens.PaperLight, font);
        headerMeta = ThemeTokens.MakeLabel(this, "", 380, 36, 688, 22, 12, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(this, "×", 1080, 16, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // Multi-scale time bar
        var bar = timeBar = new Panel { Position = new(22, 68), Size = new(1086, 42) };
        bar.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        AddChild(bar);
        ThemeTokens.MakeLabel(bar, "多尺度连续推演：", 14, 9, 114, 24, 12, ThemeTokens.Gold, font);
        btnStep7 = ThemeTokens.MakeButton(bar, "+7 日", 132, 7, 74, 28, 12, font, () => AdvanceRequested?.Invoke(7, false));
        btnStep30 = ThemeTokens.MakeButton(bar, "+30 日", 214, 7, 80, 28, 12, font, () => AdvanceRequested?.Invoke(30, false));
        btnStep90 = ThemeTokens.MakeButton(bar, "+90 日", 302, 7, 80, 28, 12, font, () => AdvanceRequested?.Invoke(90, false));
        btnStep365 = ThemeTokens.MakeButton(bar, "+1 年", 390, 7, 78, 28, 12, font, () => AdvanceRequested?.Invoke(365, false));
        btnNextEvt = ThemeTokens.MakeButton(bar, "推进至下个历史节点", 478, 7, 162, 28, 12, font, () => AdvanceRequested?.Invoke(5200, true));
        btnTo1949 = ThemeTokens.MakeButton(bar, "推演至 1949 年底", 648, 7, 152, 28, 12, font, () => AdvanceRequested?.Invoke(5200, false), primary: true);
        btnSandbox1950 = ThemeTokens.MakeButton(bar, "切入 1950+ 无限沙盒", 812, 7, 164, 28, 11, font, () => EnableSandboxRequested?.Invoke());
        ThemeTokens.MakeButton(bar, "保存存档", 986, 7, 86, 28, 12, font, () => SaveRequested?.Invoke());

        previewBar = new Panel { Position = bar.Position, Size = bar.Size };
        previewBar.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.BrassLine, 5));
        AddChild(previewBar);
        ThemeTokens.MakeLabel(previewBar, "首季规划预览    /    提前转入将结束首季调度，按今日库存接续，时间推进 1 日。", 14, 6, 724, 30, 14, ThemeTokens.GoldBright, font);
        ThemeTokens.MakeButton(previewBar, "返回首季", 757, 5, 123, 32, 13, font, () => CloseRequested?.Invoke());
        ThemeTokens.MakeButton(previewBar, "结束首季并转入续局", 893, 5, 182, 32, 13, font, () => AdvanceRequested?.Invoke(1, true));

        // Left Pane Tab Switcher: Coupled Ledger & Curve vs National Strategic Engineering Projects
        tabLedgerBtn = ThemeTokens.MakeButton(this, "耦合总账与曲线", 22, 118, 264, 28, 12, font, () =>
        {
            showProjectsTab = false;
            if (session != null) Bind(session);
        });
        tabProjectsBtn = ThemeTokens.MakeButton(this, "国家战略工程 (0/6)", 294, 118, 268, 28, 12, font, ShowProjects);

        ledgerPane = new Control { Position = new(22, 152), Size = new(540, 414) };
        AddChild(ledgerPane);

        var leftTop = new Panel { Position = new(0, 0), Size = new(540, 202) };
        leftTop.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        ledgerPane.AddChild(leftTop);
        ThemeTokens.MakeLabel(leftTop, "跨系统每日真实耦合总账（油路 · 海外回运 · 备件 · 军务 · 民生 · 财政）", 14, 7, 512, 20, 11, ThemeTokens.Gold, font);
        metricsWidget = new GrandMetricsWidget(font) { Position = new(12, 30), Size = new(516, 166) };
        leftTop.AddChild(metricsWidget);

        var leftBot = new Panel { Position = new(0, 210), Size = new(540, 204) };
        leftBot.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        ledgerPane.AddChild(leftBot);
        ThemeTokens.MakeLabel(leftBot, "1936–1949+ 多年度国力演化曲线（满意度 · 民生覆盖 · 燃油 · 备件）", 14, 7, 512, 20, 11, ThemeTokens.Gold, font);
        trendWidget = new GrandTrendChartWidget(font) { Position = new(12, 28), Size = new(516, 170) };
        leftBot.AddChild(trendWidget);
        btnOpenEpilogue = ThemeTokens.MakeButton(leftBot, "阅览 1949 时代终章史册 →", 12, 172, 516, 26, 11, font, () => OpenGrandEpilogueRequested?.Invoke());
        btnOpenEpilogue.Visible = false;

        projectsPane = new Panel { Position = new(22, 152), Size = new(540, 414), Visible = false };
        ((Panel)projectsPane).AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        AddChild(projectsPane);
        ThemeTokens.MakeLabel(projectsPane, "国家长期战略工程队列（同时施工上限 2 项 · 竣工永久改变每日耦合账目）", 14, 8, 512, 20, 11, ThemeTokens.Gold, font);
        var projScroll = new ScrollContainer
        {
            Position = new(10, 32),
            Size = new(520, 374),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        projectsPane.AddChild(projScroll);
        projectsBox = new VBoxContainer { CustomMinimumSize = new(508, 0), Size = new(508, 0) };
        projectsBox.AddThemeConstantOverride("separation", 6);
        projScroll.AddChild(projectsBox);

        // Right Pane: Interactive Crisis / AI Proposal Card + Archival Parchment Chronicle
        var rightSheet = new Panel { Position = new(574, 120), Size = new(534, 446) };
        rightSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 10));
        AddChild(rightSheet);
        ThemeTokens.MakeLabel(rightSheet, "1936–1949+ 动态世界编年史与列强自主提案（可亲自拍板改写历史）", 16, 10, 502, 22, 12, ThemeTokens.PaperInk, font);
        rightSheet.AddChild(new ColorRect { Position = new(16, 35), Size = new(502, 1), Color = ThemeTokens.PaperRule, MouseFilter = MouseFilterEnum.Ignore });

        // Interactive Crisis & 7-Nation AI Proposal Action Card (visible when PendingDecision != null)
        decisionCard = new Panel { Position = new(14, 42), Size = new(506, 268), Visible = false, ClipContents = true };
        decisionCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0d292f"), ThemeTokens.Gold, 6, 2, 10));
        rightSheet.AddChild(decisionCard);

        decBadge = ThemeTokens.MakeLabel(decisionCard, "", 14, 8, 478, 16, 10, ThemeTokens.GoldBright, font);
        decTitle = ThemeTokens.MakeLabel(decisionCard, "", 14, 24, 478, 22, 14, ThemeTokens.PaperLight, font);
        decBrief = ThemeTokens.MakeLabel(decisionCard, "", 14, 48, 478, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        decAvatar = new CirclePortrait { Position = new(14, 88), Size = new(34, 34), RimColor = ThemeTokens.Gold, RimWidth = 1.5f };
        decisionCard.AddChild(decAvatar);
        decAdvisor = ThemeTokens.MakeLabel(decisionCard, "", 56, 86, 436, 38, 10, ThemeTokens.Mint, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        decChoicesBox = new VBoxContainer { Position = new(14, 128), Size = new(478, 132) };
        decChoicesBox.AddThemeConstantOverride("separation", 5);
        decisionCard.AddChild(decChoicesBox);

        chronicleScroll = new ScrollContainer
        {
            Position = new(14, 42),
            Size = new(506, 394),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rightSheet.AddChild(chronicleScroll);
        chronicleBox = new VBoxContainer { CustomMinimumSize = new(494, 0), Size = new(494, 0) };
        chronicleBox.AddThemeConstantOverride("separation", 8);
        chronicleScroll.AddChild(chronicleBox);

        // Bottom Qilin summary bar
        var qBox = new Panel { Position = new(22, 574), Size = new(1086, 64) };
        qBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.BrassLine, 6, 1));
        AddChild(qBox);
        var qFace = new CirclePortrait { Position = new(10, 8), Size = new(48, 48), RimColor = ThemeTokens.Gold, RimWidth = 1.8f };
        qFace.SetTexture(portraits[0]);
        qBox.AddChild(qFace);
        ThemeTokens.MakeLabel(qBox, "麒麟 · 国家协调委员会主席（长周期战略总览）", 68, 6, 380, 18, 11, ThemeTokens.Gold, font);
        qilinBrief = ThemeTokens.MakeLabel(qBox, "", 68, 24, 1004, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
    }

    public void ShowNotice(string message, bool isAlert = false)
    {
        inlineNotice = message;
        inlineNoticeAlert = isAlert;
        qilinBrief.Text = message;
        qilinBrief.AddThemeColorOverride("font_color", isAlert ? ThemeTokens.Alert : ThemeTokens.Mint);
    }

    public void ShowProjects()
    {
        showProjectsTab = true;
        if (session != null) Bind(session);
    }

    public void Bind(CampaignSession session)
    {
        this.session = session;
        var gc = session.GrandCampaign ?? GrandCampaignEngine.InitializeFromSession(session, topology);
        bool sandbox = session.StrategyDirective.Mode == VictoryMode.Sandbox;
        bool at1949 = gc.Reached1949End && !sandbox;
        bool hasPending = gc.PendingDecision != null;
        previewBar.Visible = !session.World.Complete && !session.InContinuation;
        timeBar.Visible = !previewBar.Visible;

        headerMeta.Text = $"{gc.Date:yyyy / MM / dd}（第 {gc.Day:N0} 日） · {gc.WorldOrderTitle} · {(sandbox ? "无限沙盒" : "动态战役")}";
        headerMeta.AddThemeColorOverride("font_color", sandbox ? ThemeTokens.GoldBright : gc.Reached1949End ? ThemeTokens.Mint : ThemeTokens.Foreground);

        btnStep7.Disabled = btnStep30.Disabled = btnStep90.Disabled = btnStep365.Disabled = btnNextEvt.Disabled = btnTo1949.Disabled = at1949 || hasPending;
        btnNextEvt.Text = hasPending ? "请先拍板右侧提案" : "推进至下个历史节点";
        btnTo1949.Text = sandbox ? "+3 年自由演化" : at1949 ? "已达 1949 年底" : "推演至 1949 年底";
        string pendingTip = hasPending ? "右侧尚有待批复的历史危机或列强提案，请先拍板再继续推进。" : "遇到需要批复的提案会暂停。";
        btnStep7.TooltipText = btnStep30.TooltipText = btnStep90.TooltipText = btnStep365.TooltipText = btnNextEvt.TooltipText = btnTo1949.TooltipText = pendingTip;
        ThemeTokens.StyleButton(btnSandbox1950, active: sandbox, primary: at1949);

        int doneCount = gc.CountBuiltNationalProjects();
        int activeCount = gc.ActiveProjects?.Length ?? 0;
        tabProjectsBtn.Text = activeCount > 0
            ? $"国家战略工程 ({doneCount}/6 · 在建{activeCount})"
            : $"国家战略工程 ({doneCount}/6)";
        ThemeTokens.StyleButton(tabLedgerBtn, active: !showProjectsTab);
        ThemeTokens.StyleButton(tabProjectsBtn, active: showProjectsTab, primary: activeCount > 0 && !showProjectsTab);
        ledgerPane.Visible = !showProjectsTab;
        projectsPane.Visible = showProjectsTab;

        btnOpenEpilogue.Visible = gc.Reached1949End;
        if (gc.Reached1949End)
        {
            ThemeTokens.StyleButton(btnOpenEpilogue, active: false, primary: true);
            trendWidget.Size = new(516, 140);
        }
        else
        {
            trendWidget.Size = new(516, 170);
        }

        var supply = GrandSupplyRecord.Read(session.World, gc);
        metricsWidget.SetState(gc, supply);
        RenderProjects(gc);
        var chartSeries = gc.YearlyHistory.ToList();
        if (chartSeries.Count > 0 && gc.Date.Year > chartSeries[^1].Year)
        {
            chartSeries.Add(new GrandYearlyPoint(
                gc.Date.Year, gc.Day, gc.Fuel, gc.ControlUnits, gc.Treasury,
                gc.SatisfactionPermille, gc.HouseholdCoveragePct, gc.CoalitionStageIndex));
        }
        trendWidget.SetHistory(chartSeries.ToArray());
        RenderPendingDecision(gc.PendingDecision, gc.Date);
        RenderChronicle(gc);

        if (previewBar.Visible)
        {
            qilinBrief.Text = "查看工程不会扣款。建议先完成首季 90 天的供油和春耕目标。若选择提前转入，请先保存首季进度。";
            qilinBrief.AddThemeColorOverride("font_color", ThemeTokens.Paper);
        }
        else if (!string.IsNullOrEmpty(inlineNotice))
        {
            qilinBrief.Text = inlineNotice;
            qilinBrief.AddThemeColorOverride("font_color", inlineNoticeAlert ? ThemeTokens.Alert : ThemeTokens.Mint);
            inlineNotice = null;
            inlineNoticeAlert = false;
        }
        else if (hasPending)
        {
            qilinBrief.AddThemeColorOverride("font_color", ThemeTokens.GoldBright);
            qilinBrief.Text = $"[待批复] 右侧存在 {gc.PendingDecision!.TriggerDate:yyyy-MM-dd} 的《{gc.PendingDecision.Title.Trim('《', '》')}》，请先做出抉择再继续推进（批复将直接改变资源、联署与东海封锁状态）。";
        }
        else if (gc.Reached1949End)
        {
            qilinBrief.AddThemeColorOverride("font_color", ThemeTokens.Foreground);
            qilinBrief.Text = $"十四年大战略里程碑已抵达（{gc.Date:yyyy-MM-dd}）：世界步入「{gc.WorldOrderTitle}」，满意度 {gc.Satisfaction:F2}、民生覆盖 {gc.HouseholdCoveragePct}%、{supply.Breakdown}。{(sandbox ? "沙盒模式下可继续推进至 1950 年代。" : "可点击上方「切入 1950+ 无限沙盒」继续自由演化。")}";
        }
        else
        {
            qilinBrief.AddThemeColorOverride("font_color", ThemeTokens.Foreground);
            qilinBrief.Text = $"当前日期 {gc.Date:yyyy-MM-dd}，国产控制件替代进度 {gc.DomesticSubstitutionProgress}%，东亚外事阶梯「{DiplomacyEngine.StageLabel((CoalitionStage)gc.CoalitionStageIndex)}」。任意修改外交、军务、工民或东亚封锁策略都会即时影响后续每日耦合账目。";
        }
    }

    private void RenderPendingDecision(GrandDecisionPrompt? prompt, DateOnly currentDate)
    {
        foreach (var child in decChoicesBox.GetChildren()) child.QueueFree();
        if (prompt == null)
        {
            decisionCard.Visible = false;
            chronicleScroll.Position = new(14, 42);
            chronicleScroll.Size = new(506, 394);
            return;
        }

        decisionCard.Visible = true;
        chronicleScroll.Position = new(14, 318);
        chronicleScroll.Size = new(506, 118);

        string kindLabel = prompt.Kind switch
        {
            GrandProposalKind.AiTradeOffer => "列强 AI 自主商贸提案",
            GrandProposalKind.AiBlockadeWarning => "多国 AI 自主限贸照会",
            GrandProposalKind.TechExportRequest => "列强 AI 工业标准邀约",
            GrandProposalKind.AiPeaceMediation => "重大国际斡旋急电",
            _ => "历史转折危机决策"
        };
        string overdue = currentDate > prompt.TriggerDate ? " · 逾期未决" : "";
        decBadge.Text = $"[{kindLabel}] {prompt.TriggerDate:yyyy-MM-dd}{overdue} · 发起方：{prompt.InitiatorName}";
        decBadge.AddThemeColorOverride("font_color", currentDate > prompt.TriggerDate ? ThemeTokens.Alert : ThemeTokens.GoldBright);
        decTitle.Text = prompt.Title;
        decBrief.Text = prompt.Briefing;
        int avIdx = Math.Clamp(prompt.AdvisorIndex, 0, portraits.Length - 1);
        decAvatar.SetTexture(portraits[avIdx]);
        decAdvisor.Text = prompt.AdvisorAdvice;

        for (int i = 0; i < prompt.Choices.Length; i++)
        {
            var c = prompt.Choices[i];
            string cid = c.Id;
            bool isDanger = c.EnableEastSeaBlockade;
            var btn = new Button
            {
                CustomMinimumSize = new(476, 40),
                Size = new(476, 40),
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            ThemeTokens.StyleButton(btn, active: false, primary: i == 0, danger: isDanger);
            btn.Pressed += () => DecisionChosen?.Invoke(cid);
            decChoicesBox.AddChild(btn);

            Color tCol = i == 0 ? ThemeTokens.Ink : ThemeTokens.PaperLight;
            Color sCol = i == 0 ? new Color("1b3536") : isDanger ? new Color("ffd4c7") : ThemeTokens.Mint;
            ThemeTokens.MakeLabel(btn, $"{i + 1}. {c.Title}", 10, 2, 456, 19, 12, tCol, font);
            ThemeTokens.MakeLabel(btn, c.Consequence, 10, 20, 456, 17, 10, sCol, font);
        }
    }

    private void RenderProjects(GrandCampaignState gc)
    {
        foreach (var child in projectsBox.GetChildren()) child.QueueFree();
        foreach (var def in NationalProjectCatalog.All)
        {
            bool done = gc.HasProject(def.Id);
            var active = gc.ActiveProjects?.FirstOrDefault(p => p.Id == def.Id);
            bool sandbox = session?.StrategyDirective.Mode == VictoryMode.Sandbox;
            bool ended = gc.Reached1949End && !sandbox;
            var preview = GrandCampaignEngine.PreviewNationalProject(gc, def.Id, allowAfter1949: sandbox);

            var card = new Panel { CustomMinimumSize = new(506, 56), Size = new(506, 56) };
            Color borderCol = done ? ThemeTokens.Mint : active != null ? ThemeTokens.GoldBright : ThemeTokens.BrassLine;
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("112f35"), borderCol, 5, 1));
            projectsBox.AddChild(card);

            ThemeTokens.MakeLabel(card, $"[{def.Category}] {def.Name}", 10, 5, 340, 18, 12,
                done ? ThemeTokens.Mint : ThemeTokens.PaperLight, font);
            var benefit = ThemeTokens.MakeLabel(card, def.BenefitSummary, 10, 24, 360, 16, 10, ThemeTokens.Gold, font);
            if (def.Id == "proj_urban_grid")
            {
                benefit.Text = "竣工时覆盖、就业各 +4 个百分点，满意度 +3.00（有上限）";
                benefit.MouseFilter = MouseFilterEnum.Stop;
                benefit.TooltipText = "竣工当日先增加覆盖和就业，上限分别为 100% 和 98%，满意度上限 99。\n" +
                    "之后在供应达标的周结中，覆盖目标增加 6 个百分点（最高 100%），就业目标升至 98%。";
            }
            ThemeTokens.MakeLabel(card, $"{NationalProjectCatalog.CostSummary(def)} · {def.DurationDays}日",
                10, 39, 360, 14, 9, ThemeTokens.Dim, font);

            string pid = def.Id;
            if (previewBar.Visible)
                ThemeTokens.MakeLabel(card, "续局开放", 380, 16, 118, 22, 12, ThemeTokens.Gold, font, HorizontalAlignment.Center);
            else if (done)
            {
                var badge = ThemeTokens.MakeLabel(card, "已竣工投产 ✓", 386, 16, 110, 22, 11, ThemeTokens.Mint, font, HorizontalAlignment.Center);
                _ = badge;
            }
            else if (active != null)
            {
                ThemeTokens.MakeLabel(card, $"施工 {active.ProgressPct}% · 剩{active.DaysRemaining}日", 376, 10, 122, 18, 10, ThemeTokens.GoldBright, font, HorizontalAlignment.Center);
                if (pid == "proj_urban_grid" && session is { InContinuation: true } source)
                {
                    var revision = source.CurrentRevision;
                    bool training = source.GovernanceDirective.EffectiveCity.JobRetraining;
                    var trial = ThemeTokens.MakeButton(card, training ? "试算停转岗" : "试算开转岗", 382, 29, 110, 23, 11, font,
                        () => UrbanTimingRequested?.Invoke(source, revision));
                    trial.Name = "ProjectUrbanTiming";
                    var city = source.GovernanceDirective.EffectiveCity with { JobRetraining = !training };
                    string? blocked = gc.PendingDecision != null ? "请先批复当前提案。" : ended ? "已到正式终点。" :
                        CityPolicyComparison.SetupCost(city) > city.Budget ? "启动费超预算，请先在治理署调整。" : null;
                    trial.Disabled = blocked != null;
                    trial.TooltipText = blocked ?? $"预计 {gc.Date.AddDays(active.DaysRemaining):yyyy-MM-dd} 竣工。进入治理署比较立即调整与竣工后调整，只改转岗草案，不签发。";
                    continue;
                }
                var bg = new ColorRect { Position = new(382, 34), Size = new(110, 6), Color = new Color("091b1f") };
                card.AddChild(bg);
                card.AddChild(new ColorRect { Position = new(382, 34), Size = new(110f * active.ProgressPct / 100f, 6), Color = ThemeTokens.GoldBright });
            }
            else
            {
                var btn = ThemeTokens.MakeButton(card, "立项开工", 392, 12, 104, 32, 11, font,
                    () => ProjectStartRequested?.Invoke(pid), primary: preview.CanStart);
                btn.Name = $"Start_{pid}";
                btn.Disabled = !preview.CanStart;
                if (ended) btn.Text = "沙盒开放";
                if (!preview.CanStart)
                    btn.TooltipText = preview.RejectionReason!;
                else if (NationalProjectCatalog.IsCivilianInvestment(pid))
                {
                    var after = preview.After!;
                    btn.TooltipText = $"核对余额后确认 · 预计竣工 {preview.ExpectedCompletionDate:yyyy-MM-dd}\n"
                        + $"工业品 {preview.Before.Goods:N0} → {after.Goods:N0} · 财政 {preview.Before.Treasury:N0} → {after.Treasury:N0}\n"
                        + $"控制件 {preview.Before.ControlUnits:N0} → {after.ControlUnits:N0}"
                        + (preview.CompletionRequiresSandbox ? " · 需转入沙盒完成" : "");
                }
                else btn.TooltipText = $"开工将立即拨付：{NationalProjectCatalog.CostSummary(def)}";
            }
        }
    }

    private void RenderChronicle(GrandCampaignState gc)
    {
        foreach (var child in chronicleBox.GetChildren()) child.QueueFree();
        foreach (var ev in gc.Chronicle.Reverse())
        {
            bool longTitle = ev.Title.Length > 24;
            int cardH = longTitle ? 104 : 88;
            var card = new Panel { CustomMinimumSize = new(492, cardH), Size = new(492, cardH), ClipContents = true };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                ev.IsAlert ? new Color("f4dfd6") : new Color("ebe0c6"),
                ev.IsAlert ? ThemeTokens.Vermilion : ThemeTokens.PaperBorder, 4, 1));
            chronicleBox.AddChild(card);

            ThemeTokens.MakeLabel(card, $"{ev.Date:yyyy-MM-dd}  ·  {ev.EraTag}", 10, 5, 260, 16, 10,
                ev.IsAlert ? ThemeTokens.Vermilion : new Color("1f6b56"), font);
            ThemeTokens.MakeLabel(card, ev.Title, 10, 22, 472, longTitle ? 36 : 20, 12, ThemeTokens.PaperInk, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
            ThemeTokens.MakeLabel(card, $"{ev.Cause} {ev.Impact}", 10, longTitle ? 60 : 44, 472, 38, 10, ThemeTokens.PaperMuted, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        }
    }
}

internal sealed partial class GrandMetricsWidget : Control
{
    private readonly Font font;
    private GrandCampaignState? gc;
    public GrandMetricsWidget(Font font)
    {
        this.font = font;
        MouseFilter = MouseFilterEnum.Ignore;
    }
    private string supplyDays = "—";
    public void SetState(GrandCampaignState state, GrandSupplyRecord record)
    {
        gc = state;
        supplyDays = record.Count;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (gc == null) return;
        var f = gc.LastFlow;
        string Movement(int planned, int stored)
        {
            int excess = GrandStorageMovement.Overflow(planned, stored);
            int unmet = GrandStorageMovement.Unmet(planned, stored);
            return excess > 0 ? $"日实{stored:+0;-0;0} · 超仓{excess}"
                : unmet > 0 ? $"日实{stored:+0;-0;0} · 缺{unmet}"
                : $"日实{stored:+0;-0;0}";
        }
        string fuelSub = Movement(f.FuelDelta, f.StoredFuelDelta);
        if (f.FuelDelta == f.StoredFuelDelta)
            fuelSub += f.OverseasOilExtract > 0 ? $" (海外+{f.OverseasOilExtract})" : $" (海+{f.MaritimeFuelImport})";
        (string Label, string Val, string Delta, Color Col)[] cards =
        [
            ("战略燃油储备", $"{gc.Fuel:N0}", fuelSub, gc.Fuel > 2000 ? ThemeTokens.Gold : ThemeTokens.Alert),
            ("精密控制件", $"{gc.ControlUnits:N0}", $"替代{gc.DomesticSubstitutionProgress}% · {Movement(f.ControlDelta, f.StoredControlDelta)}", gc.SubstitutionComplete ? ThemeTokens.Mint : ThemeTokens.Amber),
            ("工业品与财政", $"{gc.Goods:N0}件/{gc.Treasury:N0}", $"财政{Movement(f.TreasuryDelta, f.StoredTreasuryDelta)}", ThemeTokens.PaperLight),
            ("民生覆盖 / 在岗", $"{gc.HouseholdCoveragePct}% / {gc.EmploymentPct}%", $"满意度 {gc.Satisfaction:F2}", gc.HouseholdCoveragePct >= 90 ? ThemeTokens.Mint : ThemeTokens.Amber),
            ("三军战备 / 耗油", $"{gc.MilitaryReadinessPct}%", $"日军耗 -{f.MilitaryFuelUpkeep} 油", gc.MilitaryReadinessPct >= 85 ? ThemeTokens.Mint : ThemeTokens.Alert),
            ("外事联署 / 危机", DiplomacyEngine.StageLabel((CoalitionStage)gc.CoalitionStageIndex), $"危机 {gc.Crisis} · 缺供 {supplyDays}", gc.CoalitionStageIndex >= 3 ? ThemeTokens.Alert : ThemeTokens.Mint)
        ];

        for (int i = 0; i < cards.Length; i++)
        {
            int col = i % 2;
            int row = i / 2;
            var rect = new Rect2(col * 260, row * 55, 252, 49);
            DrawRect(rect, new Color("112f35"));
            DrawRect(rect, ThemeTokens.BrassLine, false, 1f);
            var c = cards[i];
            int valSize = c.Val.Length >= 12 ? 12 : 14;
            DrawString(font, rect.Position + new Vector2(10, 16), c.Label, HorizontalAlignment.Left, 150, 10, ThemeTokens.Dim);
            DrawString(font, rect.Position + new Vector2(10, 38), c.Val, HorizontalAlignment.Left, 134, valSize, c.Col);
            DrawString(font, rect.Position + new Vector2(142, 37), c.Delta, HorizontalAlignment.Right, 100, 10, ThemeTokens.Foreground);
        }
    }
}

internal sealed partial class GrandTrendChartWidget : Control
{
    private readonly Font font;
    private GrandYearlyPoint[] pts = [];
    public GrandTrendChartWidget(Font font)
    {
        this.font = font;
        MouseFilter = MouseFilterEnum.Ignore;
    }
    public void SetHistory(GrandYearlyPoint[] history) { pts = history; QueueRedraw(); }

    public override void _Draw()
    {
        var plot = new Rect2(38, 8, Size.X - 50, Size.Y - 52);
        DrawRect(plot, new Color("08191c"));
        DrawRect(plot, ThemeTokens.BrassLine, false, 1f);

        for (int g = 0; g <= 4; g++)
        {
            float y = plot.Position.Y + plot.Size.Y * g / 4f;
            DrawLine(new(plot.Position.X, y), new(plot.End.X, y), new Color("d7b06b1c"), 1f);
            DrawString(font, new Vector2(2, y + 4), $"{100 - g * 25}%", HorizontalAlignment.Right, 32, 9, ThemeTokens.Dim);
        }

        if (pts.Length >= 2)
        {
            void DrawSeries(Func<GrandYearlyPoint, float> selector, Color col)
            {
                var line = new Vector2[pts.Length];
                for (int i = 0; i < pts.Length; i++)
                {
                    float x = plot.Position.X + plot.Size.X * i / (pts.Length - 1f);
                    float v = Math.Clamp(selector(pts[i]), 0f, 1f);
                    float y = plot.End.Y - plot.Size.Y * v;
                    line[i] = new(x, y);
                }
                DrawPolyline(line, col, 2.2f, true);
                DrawCircle(line[^1], 3.5f, col);
            }

            DrawSeries(p => p.SatisfactionPermille / 10000f, ThemeTokens.GoldBright);
            DrawSeries(p => p.HouseholdCoveragePct / 100f, ThemeTokens.Mint);
            DrawSeries(p => MathF.Min(1f, p.Fuel / 30000f), new Color("86c5da"));
            DrawSeries(p => MathF.Min(1f, p.ControlUnits / 1500f), ThemeTokens.Amber);

            // X-axis year ticks (disambiguate same-year initial & year-end points!)
            bool sameYearBounds = pts.Length == 2 && pts[0].Year == pts[1].Year;
            if (sameYearBounds)
            {
                DrawString(font, new Vector2(plot.Position.X - 4, plot.End.Y + 13), $"{pts[0].Year}初", HorizontalAlignment.Left, 48, 9, ThemeTokens.Dim);
                DrawString(font, new Vector2(plot.End.X - 44, plot.End.Y + 13), $"{pts[1].Year}末", HorizontalAlignment.Right, 48, 9, ThemeTokens.Gold);
            }
            else
            {
                int step = Math.Max(1, pts.Length / 6);
                int lastYearDrawn = -1;
                for (int i = 0; i < pts.Length; i += step)
                {
                    if (pts[i].Year == lastYearDrawn) continue;
                    float x = plot.Position.X + plot.Size.X * i / (pts.Length - 1f);
                    DrawString(font, new Vector2(x - 16, plot.End.Y + 13), pts[i].Year.ToString(), HorizontalAlignment.Center, 32, 9, ThemeTokens.Dim);
                    lastYearDrawn = pts[i].Year;
                }
                if ((pts.Length - 1) % step != 0 && pts[^1].Year != lastYearDrawn)
                    DrawString(font, new Vector2(plot.End.X - 24, plot.End.Y + 13), pts[^1].Year.ToString(), HorizontalAlignment.Center, 32, 9, ThemeTokens.Gold);
            }
        }
        else
        {
            DrawString(font, plot.Position + new Vector2(0, plot.Size.Y * 0.5f), "点击上方「+1年」或「推演至 1949 年底」生成多年国力曲线",
                HorizontalAlignment.Center, plot.Size.X, 11, ThemeTokens.Dim);
        }

        // Color-matched legend swatches cleanly separated below X-axis ticks
        (string Name, Color Col)[] legend =
        [
            ("满意度", ThemeTokens.GoldBright),
            ("民生覆盖", ThemeTokens.Mint),
            ("战略燃油", new Color("86c5da")),
            ("控制件备件", ThemeTokens.Amber)
        ];
        float lx = 38f;
        float ly = Size.Y - 12f;
        for (int i = 0; i < legend.Length; i++)
        {
            DrawRect(new Rect2(lx, ly, 8, 8), legend[i].Col);
            DrawString(font, new Vector2(lx + 12, ly + 8), legend[i].Name, HorizontalAlignment.Left, 68, 10, ThemeTokens.Foreground);
            lx += i == 3 ? 82f : 96f;
        }
    }
}
