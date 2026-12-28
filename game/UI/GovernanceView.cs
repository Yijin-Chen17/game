using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Stage 06 (S6-C) Global Supply Chain Disruption (GDD 04) &amp;
/// Domestic Livelihood, Bank Clearing, and Harvest Processing Console (GDD 07).
/// </summary>
public sealed partial class GovernanceView : Panel
{
    private readonly Font font;
    private CampaignSession? session;

    private string draftSupplyId = "domestic_early";
    private bool draftRail = true, draftJobs = true, draftDesk = true, draftAid = true, draftCap, draftSaving = true;
    private int draftBudget = 30000;
    private int draftBankRecap = 8, draftBridge = 15;
    private int draftPressCap = 40;

    private readonly Label headerMeta;
    private readonly EquipmentMatrixWidget equipWidget;
    private readonly SupplyReportWidget supplyWidget;
    private readonly SocietyReportWidget societyWidget;
    private readonly Label briefingLabel;
    private readonly Label statusLabel;
    private readonly Button btnCommit, compareButton, resetDraft;
    private bool bound, reviewRequired, expiredSowing;
    private bool retainForQuote, resumeAfterQuote;
    private readonly Control comparison;
    private readonly Button[] choices = new Button[5];
    private readonly Button longestRun, savingFirst, savingLast;
    private readonly Label[,] figures = new Label[5, 8];
    private readonly Label[] details = new Label[6];
    private CityOption[] options = [];
    private GovernanceDirective original = new();
    private Revision boundRevision;
    private int boundDay, reviewDay;
    private GovernanceDirective reviewBase = new();
    private readonly Panel supplySheet;
    private readonly GovernanceProjectionPanel projection;
    private readonly CityReceiptPanel receipts;
    private readonly HarvestPlanningPanel harvestPlan;
    private readonly Button harvestButton;
    private readonly WorldAtlas atlas;
    private HarvestFuelBasis? farmSupply;
    private int draftBeans;
    private bool draftGrainFirst;
    private readonly Func<CampaignSession> activeSession;
    public bool ProjectionBusy => projection.IsBusy;

    private readonly Dictionary<string, Button> supplyBtns = new();
    private readonly Button btnRail, btnJobs, btnDesk, btnAid, btnCap, btnSaving;
    private readonly Button btnBud30k, btnBud12k, bankReceipt;
    private readonly Button btnPress40, btnPress12, btnRecap8, btnRecap0, btnBridge;

    public event Action<GovernanceDirective>? DirectiveCommitted;
    public event Action<RequestId>? BankReceiptRequested;
    public event Action? CivilFacilityPreviewRequested;
    public event Action? CivilEconomyOverviewRequested;
    public event Action? CloseRequested;

    public GovernanceView(Font font, Texture2D jingweiPortrait, Texture2D yinglongPortrait,
        TheaterTopology theater, WorldAtlas atlas, Func<CampaignSession> activeSession)
    {
        this.activeSession = activeSession;
        this.atlas = atlas;
        this.font = font;

        Position = new(245, 118);
        Size = new(1130, 656);
        Visible = false;
        ZIndex = 34;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f8"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));

        ThemeTokens.MakeLabel(this, "国家工民治理署  /  供应链断供与民生清算", 22, 12, 320, 18, 11, ThemeTokens.Gold, font);
        harvestButton = ThemeTokens.MakeButton(this, "春耕分配", 344, 8, 140, 25, 12, font, () =>
        {
            comparison!.Visible = false;
            harvestPlan!.Visible = !harvestPlan.Visible;
            RefreshView();
        });
        harvestButton.Name = "HarvestAllocation";
        compareButton = ThemeTokens.MakeButton(this, "补差与转岗对比", 494, 8, 186, 25, 12, font, () =>
        {
            harvestPlan!.Visible = false;
            comparison!.Visible = !comparison.Visible;
            RefreshView();
        });
        compareButton.Name = "CityCompare";
        compareButton.TooltipText = "同预算比较百户采购、未购原因与岗位。点方案只改草案，签发后才生效。";
        var liveBtn = ThemeTokens.MakeButton(this, "正式民用实账", 690, 8, 176, 25, 12, font,
            () => CivilEconomyOverviewRequested?.Invoke());
        liveBtn.Name = "OpenCivilEconomyOverview";
        liveBtn.TooltipText = "查看真实战役仓储、区域建设与最近日结，明确与独立试算的边界。";
        var previewBtn = ThemeTokens.MakeButton(this, "市政检修预演", 876, 8, 185, 25, 12, font,
            () => CivilFacilityPreviewRequested?.Invoke(), primary: true);
        previewBtn.Name = "OpenCivilFacilityPreview";
        previewBtn.TooltipText = "独立虚构试点：比较服务、耗件与工程专款；不会签发正式政策。";
        ThemeTokens.MakeLabel(this, "断供恢复与社会治理总控台", 22, 30, 340, 30, 22, ThemeTokens.PaperLight, font);
        headerMeta = ThemeTokens.MakeLabel(this, "", 350, 36, 718, 22, 12, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(this, "×", 1080, 16, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // --- LEFT PANE (GDD 04: 180-day supply chain disruption) ---
        var left = new Panel { Position = new(22, 68), Size = new(536, 496) };
        left.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        AddChild(left);

        var supTip = ThemeTokens.MakeLabel(left, "180 日控制件断供策略《第九十一件》（精卫 · 工业建设）", 14, 10, 508, 18, 11, ThemeTokens.Gold, font);
        supTip.MouseFilter = MouseFilterEnum.Stop;
        supTip.TooltipText = "精密控制件是维持现代机车、机床与舰船大修的核心卡脖子部件。\n订单优先赚取外汇但易透支维修；国产替代早启动可在大战略中彻底摆脱断供。";
        (string Id, string Label)[] spList =
        [
            ("export_first", "订单优先"),
            ("on_demand", "按需维修"),
            ("reserve_18", "保留18件"),
            ("keep_running", "全保运行"),
            ("domestic_early", "立即立项替代"),
            ("domestic_late", "延后至 D61"),
            ("emergency_salvage", "应急回收重启"),
            ("barter_trade", "旧世界易货")
        ];
        for (int i = 0; i < spList.Length; i++)
        {
            var sp = spList[i];
            int col = i % 4;
            int row = i / 4;
            supplyBtns[sp.Id] = ThemeTokens.MakeButton(left, sp.Label, 14 + col * 129, 34 + row * 30, 121, 24, 11, font, () =>
            {
                draftSupplyId = sp.Id;
                RefreshView();
            });
            supplyBtns[sp.Id].Name = "Supply_" + sp.Id;
            var trial = IndustrySocietyEngine.SimulateSupplyChain(IndustrySocietyEngine.ResolveSupplyPreset(sp.Id)).Summary;
            supplyBtns[sp.Id].TooltipText = $"独立试算 · D60 已交 {trial.DeliveredByDay60}/20，D180 已交 {trial.DeliveredOrders}/60\n准时 {trial.OnTimeOrders} · 迟交 {trial.LateOrders} · 未交 {trial.Backlog} · 运输 {trial.TotalJobs}/540";
        }

        equipWidget = new EquipmentMatrixWidget(font) { Position = new(14, 98), Size = new(508, 142) };
        left.AddChild(equipWidget);

        var leftSheet = new Panel { Position = new(14, 248), Size = new(508, 236) };
        leftSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        left.AddChild(leftSheet);
        supplyWidget = new SupplyReportWidget(font) { Position = new(14, 10), Size = new(480, 218) };
        leftSheet.AddChild(supplyWidget);
        supplySheet = leftSheet;
        projection = new GovernanceProjectionPanel(font, theater, atlas, activeSession);
        left.AddChild(projection);
        receipts = new CityReceiptPanel(font);
        left.AddChild(receipts);
        harvestPlan = new HarvestPlanningPanel(font);
        harvestPlan.Pick += (plots, first) =>
        {
            if (farmSupply is not { Settled: false, Fuel: not null }) return;
            draftBeans = plots;
            draftGrainFirst = first;
            RefreshView();
        };
        left.AddChild(harvestPlan);

        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree())
            {
                resumeAfterQuote = retainForQuote;
                retainForQuote = false;
                if (!resumeAfterQuote) bound = false;
                projection.Close();
                receipts.ResetSelection();
            }
        };

        // --- RIGHT PANE (GDD 07: 90-day 100-household livelihood + bank + harvest) ---
        var right = new Panel { Position = new(572, 68), Size = new(536, 496) };
        right.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        AddChild(right);

        ThemeTokens.MakeLabel(right, "城区百户 90 日民生治理", 14, 10, 190, 18, 11, ThemeTokens.Gold, font);
        bankReceipt = ThemeTokens.MakeButton(right, "窗口查回执", 204, 7, 104, 22, 10, font, () =>
        {
            if (session == activeSession() && session?.LatestBankOrder is { } order)
                BankReceiptRequested?.Invoke(order);
        });
        bankReceipt.Name = "BankReceipt";
        btnBud30k = ThemeTokens.MakeButton(right, "预算 30,000", 316, 7, 100, 22, 10, font, () => { draftBudget = 30000; RefreshView(); });
        btnBud12k = ThemeTokens.MakeButton(right, "紧预算 12,000", 422, 7, 100, 22, 10, font, () => { draftBudget = 12000; RefreshView(); });

        btnRail = ThemeTokens.MakeButton(right, "电运替代 (-3,500)", 14, 34, 164, 24, 11, font, () => { draftRail = !draftRail; RefreshView(); });
        btnJobs = ThemeTokens.MakeButton(right, "转岗培训 (-1,800)", 186, 34, 164, 24, 11, font, () => { draftJobs = !draftJobs; RefreshView(); });
        btnDesk = ThemeTokens.MakeButton(right, "离线柜台 (-400)", 358, 34, 164, 24, 11, font, () => { draftDesk = !draftDesk; RefreshView(); });

        btnAid = ThemeTokens.MakeButton(right, "家庭购买补差", 14, 64, 164, 24, 11, font, () => { draftAid = !draftAid; RefreshView(); });
        btnCap = ThemeTokens.MakeButton(right, "行政限价 (≤10)", 186, 64, 164, 24, 11, font, () => { draftCap = !draftCap; RefreshView(); });
        btnSaving = ThemeTokens.MakeButton(right, "节能改造 (-2,500)", 358, 64, 164, 24, 11, font, () => { draftSaving = !draftSaving; RefreshView(); });

        btnPress40 = ThemeTokens.MakeButton(right, "榨油 40 批", 14, 96, 94, 24, 10, font, () => { draftPressCap = 40; RefreshView(); });
        btnPress12 = ThemeTokens.MakeButton(right, "榨油 12 批", 116, 96, 94, 24, 10, font, () => { draftPressCap = 12; RefreshView(); });
        btnBridge = ThemeTokens.MakeButton(right, "短借 15", 218, 96, 100, 24, 10, font, () =>
        {
            draftBridge = draftBridge == 0 ? 15 : 0;
            RefreshView();
        });
        btnBridge.Name = "BankBridge";
        btnRecap8 = ThemeTokens.MakeButton(right, "银行出资 8", 326, 96, 94, 24, 10, font, () => { draftBankRecap = 8; RefreshView(); });
        btnRecap0 = ThemeTokens.MakeButton(right, "暂不出资", 428, 96, 94, 24, 10, font, () => { draftBankRecap = 0; RefreshView(); });

        var rightSheet = new Panel { Position = new(14, 130), Size = new(508, 354) };
        rightSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        right.AddChild(rightSheet);
        societyWidget = new SocietyReportWidget(font) { Position = new(14, 10), Size = new(480, 336) };
        rightSheet.AddChild(societyWidget);
        comparison = new Control { Position = new(12, 7), Size = new(484, 340), Visible = false };
        rightSheet.AddChild(comparison);
        btnBud12k.Name = "CityTightBudget";
        btnBud30k.Name = "CityFullBudget";
        btnRail.Name = "CityRail";
        btnSaving.Name = "CitySaving";
        btnAid.Name = "CityAid";
        btnDesk.Name = "CityDesk";
        btnCap.Name = "CityPriceCap";
        btnRecap8.Name = "BankRecap8";
        btnRecap0.Name = "BankRecap0";
        btnPress12.Name = "HarvestPress12";
        btnPress40.Name = "HarvestPress40";
        btnJobs.Name = "CityTraining";
        ThemeTokens.MakeLabel(comparison, "百户试算  /  90 日 · 前四行只切换补差与转岗    点选写入草案", 0, 0, 484, 21, 12, ThemeTokens.PaperInk, font);
        string[] headings = ["成交", "缺款", "售罄", "岗位", "补差额", "结余", "让电", "最长"];
        int[] widths = [51, 45, 45, 39, 57, 58, 46, 43];
        int x = 97;
        for (int j = 0; j < headings.Length; j++)
        {
            ThemeTokens.MakeLabel(comparison, headings[j], x, 23, widths[j], 18, 11, ThemeTokens.PaperMuted, font, HorizontalAlignment.Right);
            for (int i = 0; i < choices.Length; i++)
            {
                var value = ThemeTokens.MakeLabel(comparison, "", x, 44 + 30 * i, widths[j], 25, 12,
                    ThemeTokens.PaperInk, font, HorizontalAlignment.Right);
                value.Name = $"CityValue{i}_{j}";
                figures[i, j] = value;
            }
            x += widths[j];
        }
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            choices[i] = ThemeTokens.MakeButton(comparison, "", 0, 44 + i * 30, 96, 25, 11, font,
                () => SelectOption(index), onPaper: true);
            choices[i].Name = $"CityChoice{i}";
        }
        for (int i = 0; i < details.Length; i++)
        {
            details[i] = ThemeTokens.MakeLabel(comparison, "", 1, 197 + 23 * i, 482, 22, 11,
                i == 4 ? new Color("175c4c") : ThemeTokens.PaperInk, font);
            details[i].Name = $"CityDetail{i}";
        }

        longestRun = ThemeTokens.MakeButton(comparison, "", 1, 265, 482, 23, 11, font,
            receipts.ShowFirstMissOfRun, onPaper: true);
        longestRun.Name = "CityLongestRun";
        longestRun.TooltipText = "只看百户 90 日试算。同长时先查最早出现的记录，再按当日队列选户。\n末行只调整节能。让电是加工部门累计让出的电量。";

        savingFirst = ThemeTokens.MakeButton(comparison, "", 302, 311, 88, 23, 11, font,
            () => receipts.ShowSavingChange(true), onPaper: true);
        savingLast = ThemeTokens.MakeButton(comparison, "", 395, 311, 88, 23, 11, font,
            () => receipts.ShowSavingChange(false), onPaper: true);
        savingFirst.Name = "CitySavingFirst";
        savingLast.Name = "CitySavingLast";

        // --- BOTTOM BRIEFING & COMMIT ROW ---
        var bBox = new Panel { Position = new(22, 574), Size = new(744, 64) };
        bBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.BrassLine, 6, 1));
        AddChild(bBox);
        var jFace = new CirclePortrait { Position = new(10, 8), Size = new(48, 48), RimColor = ThemeTokens.Gold, RimWidth = 1.8f };
        jFace.SetTexture(jingweiPortrait);
        bBox.AddChild(jFace);
        var yFace = new CirclePortrait { Position = new(64, 8), Size = new(48, 48), RimColor = ThemeTokens.Mint, RimWidth = 1.8f };
        yFace.SetTexture(yinglongPortrait);
        bBox.AddChild(yFace);
        ThemeTokens.MakeLabel(bBox, "精卫（工业）· 应龙（民生）联合研判", 122, 6, 260, 18, 11, ThemeTokens.Gold, font);
        briefingLabel = ThemeTokens.MakeLabel(bBox, "", 122, 24, 610, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        briefingLabel.Name = "GovernanceBriefing";
        resetDraft = ThemeTokens.MakeButton(this, "恢复原案", 778, 574, 103, 38, 12, font, RestoreDraft);
        resetDraft.Name = "GovernanceRestore";
        resetDraft.TooltipText = "放弃本页全部未签发修改，恢复当前生效的治理预案。";
        btnCommit = ThemeTokens.MakeButton(this, "签发治理预案", 889, 574, 219, 38, 14, font, CommitDirective, primary: true);
        btnCommit.Name = "CitySign";
        statusLabel = ThemeTokens.MakeLabel(this, "", 778, 616, 330, 20, 11, ThemeTokens.Mint, font, HorizontalAlignment.Center);
    }

    public void PreserveDraftForQuote(CampaignSession source)
    {
        retainForQuote = IsVisibleInTree() && bound && session == source && BuildDraft() != original;
    }

    public void Bind(CampaignSession session)
    {
        bool same = bound && this.session == session;
        bool resume = resumeAfterQuote;
        resumeAfterQuote = false;
        if (same && session.CurrentRevision == boundRevision)
        {
            if (resume) RefreshView();
            return;
        }
        var pending = same ? BuildDraft() : original;
        var live = session.GovernanceDirective;
        bool closed = session.World.Day >= session.Scenario.Rules.SowDay || session.InContinuation;
        // Preserve the first unreviewed baseline across multiple refreshes. The season
        // revision day stops at D90, so use the strategic day for continuation drafts.
        if (!same || !reviewRequired)
        {
            reviewBase = original;
            reviewDay = boundDay;
            expiredSowing = false;
        }
        expiredSowing |= same && closed && (pending.BeanPlots != original.BeanPlots || pending.GrainFirst != original.GrainFirst);
        var rebased = same ? GovernanceDraft.Rebase(original, pending, live, closed) : live;
        reviewRequired = same && rebased != live;
        farmSupply = null;
        if (this.session != session)
        {
            comparison.Visible = harvestPlan.Visible = false;
            receipts.ResetSelection();
        }
        this.session = session;
        boundRevision = session.CurrentRevision;
        boundDay = session.StrategicDay;
        bound = true;
        original = live;
        LoadDraft(rebased);
    }

    public void OpenHouseholds()
    {
        harvestPlan.Visible = false;
        comparison.Visible = true;
        RefreshView();
    }

    public void PreviewUrbanTiming()
    {
        if (session != activeSession() || session?.GrandCampaign is not { } state ||
            !GovernanceForecast.BuildingUrbanGrid(state) || BuildDraft() != original) return;
        draftJobs = !original.EffectiveCity.JobRetraining;
        projection.SelectUrbanTiming();
        OpenHouseholds();
    }

    private void RestoreDraft()
    {
        if (session == null) return;
        bound = false;
        Bind(activeSession());
    }

    private void LoadDraft(GovernanceDirective d)
    {
        draftSupplyId = d.SupplyPresetId;
        draftBeans = d.BeanPlots;
        draftGrainFirst = d.GrainFirst;
        var c = d.EffectiveCity;
        draftRail = c.ElectricTransit;
        draftJobs = c.JobRetraining;
        draftDesk = c.PaymentDesk;
        draftAid = c.PurchaseAid;
        draftCap = c.PriceCap;
        draftSaving = c.PowerSaving;
        draftBudget = c.Budget;
        draftBridge = d.BankBridge;
        draftBankRecap = d.BankRecap;
        draftPressCap = d.PressCapacity;
        RefreshView();
    }

    public void SetPreviewState(string supplyId, bool budgetTight, bool powerSaving, int pressCap, int recap)
    {
        draftSupplyId = supplyId;
        draftBudget = budgetTight ? 12000 : 30000;
        draftSaving = powerSaving;
        draftPressCap = pressCap;
        draftBankRecap = recap;
        RefreshView();
    }

    private GovernanceDirective BuildDraft()
    {
        var c = original.EffectiveCity with
        {
            ElectricTransit = draftRail, JobRetraining = draftJobs, PaymentDesk = draftDesk,
            PurchaseAid = draftAid, PriceCap = draftCap, PowerSaving = draftSaving, Budget = draftBudget
        };
        return original with
        {
            SupplyPresetId = draftSupplyId, City = c == original.EffectiveCity ? original.City : c,
            BeanPlots = draftBeans, GrainFirst = draftGrainFirst,
            BankBridge = draftBridge, BankRecap = draftBankRecap, PressCapacity = draftPressCap
        };
    }

    private void SelectOption(int index)
    {
        if (options[index].Summary == null) return;
        var c = options[index].Policy;
        draftAid = c.PurchaseAid;
        draftJobs = c.JobRetraining;
        draftSaving = c.PowerSaving;
        RefreshView();
    }

    private void RefreshComparison(CityPolicy city)
    {
        options = CityPolicyComparison.Compare(city);
        for (int i = 0; i < options.Length; i++)
        {
            var row = options[i];
            bool selected = city == row.Policy;
            choices[i].Text = (selected ? "草案 · " : "") + row.Name;
            choices[i].Disabled = row.Summary == null;
            choices[i].TooltipText = row.Summary == null ? $"启动费 {row.Setup:N0} 超过预算" :
                i == 4 ? "只调整节能，保留当前补差和转岗设置。" : "保留电运、柜台、限价、节能等其他草案设置。";
            if (row.Summary is { } summary)
                choices[i].TooltipText += $"\n最长连续未购 {summary.LongestUnserved} 日。加工累计让电 {summary.PowerLoss:N0}。";
            ThemeTokens.StyleButton(choices[i], selected, onPaper: true);
            int[] values = row.Summary is { } s
                ? [s.Sold, s.Gap, s.Lack, s.EndPaidJobs, row.AidPaid!.Value, s.RemainingCash, s.PowerLoss, s.LongestUnserved] : [];
            for (int j = 0; j < figures.GetLength(1); j++)
            {
                figures[i,j].Text = values.Length == 0 ? (j == 0 ? "超预算" : "—") : $"{values[j]:N0}";
                if (j == 7 && values.Length != 0) figures[i,j].Text += "日";
                figures[i,j].AddThemeColorOverride("font_color", selected ? new Color("146556") : ThemeTokens.PaperInk);
            }
        }
        var pick = options.Single(r => r.Policy == city);
        var result = pick.Summary!;
        static string Day(int? n) => n.HasValue ? $"第{n}日" : "未发生";
        details[0].Text = $"草案预算 {city.Budget:N0}   −   固定投入 {pick.Setup:N0}   −   成交补差 {pick.AidPaid:N0}   ＝   结余 {result.RemainingCash:N0}";
        details[1].Text = $"首次缺款未购 {Day(pick.FirstGapDay)}   ·   转岗上薪 {Day(pick.ReturnToWorkDay)}   ·   渠道受阻 {result.Blocked} 户次";
        var rates = pick.Rates;
        string Rate(int i) => $"{rates[i].Missed}/{rates[i].Attempts} ({rates[i].Percent:F2}%)";
        details[2].Text = $"未购率   外贸 {Rate(0)}   在岗 {Rate(1)}   给付 {Rate(2)}";
        longestRun.Visible = !session!.InContinuation && receipts.TrialRun != null;
        details[3].Visible = !longestRun.Visible;
        details[3].Text = "最长为同户连续未购天数。末行只调节能，列出加工累计让电。";
        if (longestRun.Visible && receipts.TrialRun is { } run)
            longestRun.Text = $"查首笔  /  {run.First.Group} {run.First.Household:000} 户    最长连续未购 {run.Days} 日    D{run.First.Day}–{run.Last.Day}";
        savingFirst.Visible = savingLast.Visible = false;
        details[5].Size = new(482, 22);
        if (session!.InContinuation)
        {
            details[4].TooltipText = "";
            var (aid, jobs) = CityPolicyComparison.DailyPlan(city);
            details[4].Text = $"已在续局   /   草案每日计划费用   补差 {aid} ＋ 转岗 {jobs} ＝ {aid + jobs}   ·   不重置财政";
            details[5].Text = "上表为独立百户试算。续局按日结算，覆盖和就业随每周供给情况调整。";
        }
        else
        {
            var h = pick.Handover!.Value;
            details[4].Text = $"若沿用至首次续局   /   财政 {h.Treasury:N0}   ·   民生覆盖 {h.Coverage}%   ·   就业 {h.Employment}%";
            details[4].MouseFilter = MouseFilterEnum.Stop;
            details[4].TooltipText = "续局初值取结余＋15,000、成交占比和有薪岗位占比。首季不即时扣款。";
            details[5].Text = "先建节能启动费超过预算，无法比较。";
            if (receipts.Saving is { } x)
            {
                string info = $"缓建相对先建 · 多购 {x.Gained} 户次，少购 {x.Lost} 户次，实补差额 {x.ExtraAid:+#,0;-#,0;0}，加工多让电 {x.DivertedPower}。";
                choices[4].TooltipText += "\n" + info;
                details[5].Text = info;
                if (x.First is { } first && x.Last is { } last)
                {
                    details[5].Size = new(298, 22);
                    details[5].Text = $"缓建节能 · {x.Beneficiaries} 户多购 {x.Gained} 次 · 少购 {x.Lost} 次 · 让电 +{x.DivertedPower}";
                    savingFirst.Visible = savingLast.Visible = true;
                    savingFirst.Text = $"首 D{first.Day} · {first.Household:000}";
                    savingLast.Text = $"末 D{last.Day} · {last.Household:000}";
                    savingFirst.TooltipText = savingLast.TooltipText = info +
                        "\n按日期和户号查缓建新增成交的首末笔。打开当前草案小票，再点末行切换节能，同日同户对照。";
                }
            }
        }
    }

    private void CommitDirective()
    {
        if (session == null || (session.World.Complete && session.GrandCampaign is not { Active: true })) return;
        if (session != activeSession() || session.CurrentRevision != boundRevision)
        {
            Bind(activeSession());
            if (!reviewRequired && !expiredSowing) statusLabel.Text = "局势已变，已重载生效方案";
            return;
        }
        if (btnCommit.Disabled) return;
        if (reviewRequired)
        {
            reviewRequired = expiredSowing = false;
            RefreshView();
            return;
        }
        DirectiveCommitted?.Invoke(BuildDraft());
    }

    private void RefreshView()
    {
        if (session == null) return;
        var draft = BuildDraft();
        bankReceipt.Disabled = session.LatestBankOrder == null;
        bankReceipt.TooltipText = bankReceipt.Disabled ? "签发短借或出资变更后，可查该笔单行清算试算的回执。"
            : "从最近一笔开始，按签发顺序翻查本分支已有回执。不会执行草案或再次扣款。";
        resetDraft.Disabled = draft == original;
        if (resetDraft.Disabled) reviewRequired = false;
        societyWidget.Visible = !comparison.Visible;
        compareButton.Text = comparison.Visible ? "返回百户总账" : "补差与转岗对比";
        var city = draft.EffectiveCity;
        int setup = CityPolicyComparison.SetupCost(city);
        bool showProjection = comparison.Visible && session.InContinuation && setup <= city.Budget;
        bool showReceipts = comparison.Visible && !session.InContinuation && setup <= city.Budget;
        harvestButton.Text = harvestPlan.Visible ? "返回工民总览" : "春耕分配";
        if (harvestPlan.Visible)
        {
            farmSupply ??= HarvestFuelBasis.Read(session, atlas);
            harvestPlan.Display(farmSupply, draft);
        }
        supplySheet.Visible = equipWidget.Visible = !showProjection && !showReceipts && !harvestPlan.Visible;
        if (showReceipts) receipts.ShowDraft(city);
        else receipts.Visible = false;
        if (showProjection) projection.Preview(session, draft);
        else projection.Close();
        if (setup > city.Budget)
        {
            societyWidget.Visible = comparison.Visible = false;
            compareButton.Text = "补差与转岗对比";
            btnCommit.Disabled = true;
            btnCommit.Text = "启动费超预算";
            btnCommit.TooltipText = "";
            headerMeta.Text = $"固定投入 {setup:N0} · 预算 {city.Budget:N0}";
            briefingLabel.Text = "当前草案无法支付全部固定投入。可增加预算、取消一项建设，或恢复生效方案。";
            statusLabel.Text = $"启动费 {setup:N0} 超过预算，请调整方案";
            return;
        }
        if (comparison.Visible) RefreshComparison(city);
        var snap = IndustrySocietyEngine.EvaluateSession(session, draft);

        var handover = SupplyHandover.At(snap.ActiveSupplyPlan, snap.Supply, session.Scenario.Duration);
        string progress = session.GrandCampaign is { Active: true } current
            ? $"当前替代 {current.DomesticSubstitutionProgress}% · 切案不重置"
            : $"首季交接替代 {handover.Progress}%";
        headerMeta.Name = "GovernanceHeader";
        headerMeta.Text = $"{progress}    |    运输 {snap.Supply.TotalJobs}/540 · 订单 {snap.Supply.DeliveredOrders}/60    |    百户采购 {snap.City.Sold:N0}/9,000 · 在岗 {snap.City.EndPaidJobs}/80";
        headerMeta.AddThemeColorOverride("font_color",
            snap.Supply.FirstJobGapDay == null && snap.City.Sold >= 8500 ? ThemeTokens.Mint : ThemeTokens.Amber);

        foreach (var (id, b) in supplyBtns) ThemeTokens.StyleButton(b, draftSupplyId == id);
        ThemeTokens.StyleButton(btnBud30k, draftBudget == 30000);
        ThemeTokens.StyleButton(btnBud12k, draftBudget == 12000);
        ThemeTokens.StyleButton(btnRail, draftRail);
        ThemeTokens.StyleButton(btnJobs, draftJobs);
        ThemeTokens.StyleButton(btnDesk, draftDesk);
        ThemeTokens.StyleButton(btnAid, draftAid);
        ThemeTokens.StyleButton(btnCap, draftCap);
        ThemeTokens.StyleButton(btnSaving, draftSaving);
        ThemeTokens.StyleButton(btnPress40, draftPressCap == 40);
        ThemeTokens.StyleButton(btnPress12, draftPressCap == 12);
        ThemeTokens.StyleButton(btnRecap8, draftBankRecap == 8);
        var clearing = BankClearingTrial.Run(draftBridge, draft.BankWriteoff, draftBankRecap);
        var transfer = clearing.Transfers;
        btnBridge.Text = draftBridge == 0 ? "暂不短借" : $"短借 {draftBridge}";
        ThemeTokens.StyleButton(btnBridge, draftBridge > 0);
        btnBridge.TooltipText = $"点击切换至{(draftBridge == 0 ? "短借 15" : "不短借")}。付款请求 35，先清算，后核销和出资。\n"
            + $"收款行准备与客户存款各增 {transfer.RecipientDeposits}，待付 {clearing.Result.PendingSettlement} 仍在付款行。\n"
            + $"出借方债权 {transfer.LenderClaim}，出资方投入 {transfer.InvestorContribution}。不增加财政收入。";
        string BankHint(int capital)
        {
            var trial = BankClearingTrial.Run(draft.BankBridge, draft.BankWriteoff, capital);
            return $"单行试算 · 拆借 {draft.BankBridge} → 支付 {trial.Paid} → 核销 {draft.BankWriteoff} → 出资 {capital}\n"
                + $"{trial.Result.Verdict}\n续局负资本计划支出 {BankClearingTrial.DailyFiscalCost(trial.Result)}/日。单行出资额不直接扣减全国财政。";
        }
        btnRecap8.TooltipText = BankHint(8);
        btnRecap0.TooltipText = BankHint(0);
        ThemeTokens.StyleButton(btnRecap0, draftBankRecap == 0);

        equipWidget.SetEquipment(snap.Equipment);
        supplyWidget.SetData(snap.Supply, snap.Depot);
        var harvest = farmSupply?.Fuel != null ? farmSupply.Evaluate(draft) : snap.Harvest;
        var fuelSource = session.World.Day >= session.Scenario.Rules.SowDay ? "实扣" :
            farmSupply?.Fuel != null ? "调度预演" : "按足额假设";
        societyWidget.SetData(snap.City, snap.BaselineCity, snap.Bank, harvest, fuelSource, draft);
        briefingLabel.Text = harvestPlan.Visible
            ? $"应龙 · 当前生效分配为豆田 {original.BeanPlots} 块、{(original.GrainFirst ? "主粮" : "大豆")}优先。播种前按既有订单预演，后续调度可能改变到田燃料。"
            : snap.CombinedBriefing;
        btnBud30k.TooltipText = btnBud12k.TooltipText = btnSaving.TooltipText = "";
        if (showReceipts)
        {
            string tradeoff = "";
            if (receipts.Saving is { } x)
            {
                int sold = x.Gained - x.Lost;
                tradeoff = $"缓建比先建多让电 {x.DivertedPower}，成交差 {sold:+#,0;-#,0;0}。";
                btnSaving.TooltipText = tradeoff + "仅比较百户试算，未换算加工减产或失业。";
            }
            if (receipts.Funding is { } f)
            {
                string Hint(int budget) => $"百户 90 日避免缺款需 {f.Required:N0}，预算 {budget:N0} 还差 {f.Shortfall(budget):N0}。\n" +
                    $"固定 {f.Setup:N0} ＋ 实补 {f.Aid:N0} ＋ 核资留余 {f.VerificationBalance:N0}。先验资后查货，未购不扣款。\n" +
                    $"达到门槛仍售罄 {f.SoldOut} 户次、渠道受阻 {f.Blocked} 户次。只试算，不增拨。";
                btnBud30k.TooltipText = Hint(30000);
                btnBud12k.TooltipText = Hint(12000);
                string margin = f.Required > city.Budget ? $"差 {f.Shortfall(city.Budget):N0}" : $"余 {city.Budget - f.Required:N0}";
                briefingLabel.Text = $"百户 90 日避免缺款需 {f.Required:N0}，本案{margin}。足额仍售罄 {f.SoldOut}、受阻 {f.Blocked} 户次。{tradeoff}";
            }
            else if (tradeoff.Length > 0)
                briefingLabel.Text = $"百户 90 日未开补差，提高预算不会自动补款。{tradeoff}";
        }

        if (supplySheet.Visible && draftSupplyId == "barter_trade")
        {
            var shock = IndustrySocietyEngine.SimulateSupplyChain(IndustrySocietyEngine.ResolveSupplyPreset("barter_blackout")).Summary;
            briefingLabel.Text = $"易货风险试算 · 若 D91–135 中断，准时 {snap.Supply.OnTimeOrders} → {shock.OnTimeOrders}，迟交 {snap.Supply.LateOrders} → {shock.LateOrders}，未交 {snap.Supply.Backlog} → {shock.Backlog}。中断情景不随草案签发。";
        }
        else if (supplySheet.Visible && draftSupplyId == "domestic_late" && snap.Supply.ProjectStartDay == null)
        {
            var trial = IndustrySocietyEngine.SimulateSupplyChain(snap.ActiveSupplyPlan);
            var opening = trial.History[snap.ActiveSupplyPlan.StartDay - 1].Opening;
            briefingLabel.Text = $"D61 申请时仅余 {opening} 件，立项需 18 件，期内未启动。可比较应急回收方案的运输缺勤与未交单量。";
        }

        else if (supplySheet.Visible && draftSupplyId == "emergency_salvage")
        {
            briefingLabel.Text = $"回收试算 · D{snap.Supply.ProjectStartDay} 回收 6 件后立项，D{snap.Supply.FirstExtraOutputDay} 才增产。独立试算的后续交货不能提前计作首季投产。";
        }

        if (draft.BankRecap != original.BankRecap || draftBridge != original.BankBridge)
        {
            var priorBank = IndustrySocietyEngine.SimulateBankClearing(original.BankBridge, original.BankWriteoff, original.BankRecap);
            briefingLabel.Text = $"跨行试算 · 到账 {transfer.RecipientDeposits}/35，待付 {snap.Bank.PendingSettlement}，借款未偿 {transfer.LenderClaim}。"
                + $"出资 {transfer.InvestorContribution} 不追付。续局负资本支出 {BankClearingTrial.DailyFiscalCost(priorBank)} → {BankClearingTrial.DailyFiscalCost(snap.Bank)} / 日。";
        }

        bool changed = draft != session.GovernanceDirective;
        bool locked = session.World.Complete && session.GrandCampaign is not { Active: true };
        btnCommit.Disabled = locked || !changed;
        var edits = GovernanceDraft.DescribeChanges(original, draft);
        btnCommit.Text = locked ? "首季已封账" : !changed ? "当前方案已生效" :
            reviewRequired ? $"复核 {edits.Count} 项变更" : session.InContinuation
                ? $"立即签发 · {edits.Count} 项" : $"签发治理预案 · {edits.Count} 项";
        btnCommit.TooltipText = statusLabel.TooltipText = string.Join("\n", edits);
        statusLabel.Text = expiredSowing ? "播种已结算，未签发的田块和农机调整已移除" :
            reviewRequired ? "局势已变，保留可用调整。复核不签发" :
            changed ? string.Join(" · ", edits.Take(2)) + (edits.Count > 2 ? $" 等 {edits.Count} 项" : "") :
            $"当前生效：{IndustrySocietyEngine.ResolveSupplyPreset(original.SupplyPresetId).Name} · 预算 {original.EffectiveCity.Budget:N0}";
        statusLabel.MouseFilter = MouseFilterEnum.Stop;
        if (reviewRequired)
        {
            var applied = GovernanceDraft.DescribeChanges(reviewBase, original);
            string since = reviewDay == boundDay ? $"D{boundDay} 日内更新" : $"D{reviewDay} → D{boundDay}";
            string prior = applied.Count == 0 ? "生效方案未变" : "已生效   " + Summary(applied);
            briefingLabel.Text = $"{since}    {prior}\n仍待签   {Summary(edits)}    ·    复核不签发";
            string history = applied.Count == 0 ? prior : "已生效\n" + string.Join("\n", applied);
            btnCommit.TooltipText = statusLabel.TooltipText = $"{since}\n{history}\n仍待签\n" + string.Join("\n", edits);
        }

        static string Summary(List<string> items) =>
            string.Join("   ", items.Take(2)) + (items.Count > 2 ? $" 等 {items.Count} 项" : "");
    }
}

internal sealed partial class EquipmentMatrixWidget(Font font) : Control
{
    private EquipmentCapability[] items = [];
    public void SetEquipment(EquipmentCapability[] list) { items = list; QueueRedraw(); }

    public override void _Draw()
    {
        DrawString(font, new Vector2(4, 12), "180 日试算 · 四维状态", HorizontalAlignment.Left, 150, 10, ThemeTokens.Dim);
        DrawString(font, new Vector2(168, 12), "能用   保养   大修   再造", HorizontalAlignment.Left, 170, 10, ThemeTokens.Dim);
        DrawString(font, new Vector2(344, 12), "断供影响说明", HorizontalAlignment.Left, 160, 10, ThemeTokens.Dim);

        float rowH = 31f;
        for (int i = 0; i < items.Length; i++)
        {
            var e = items[i];
            float y = 18f + i * rowH;
            DrawRect(new Rect2(0, y, Size.X, rowH - 3f), new Color("112f35"));
            DrawRect(new Rect2(0, y, Size.X, rowH - 3f), new Color("d7b06b2e"), false, 1f);

            DrawString(font, new Vector2(8, y + 18), e.Name, HorizontalAlignment.Left, 154, 11, ThemeTokens.PaperLight);
            bool[] flags = [e.CanOperate, e.CanMaintain, e.CanOverhaul, e.CanManufacture];
            for (int c = 0; c < 4; c++)
            {
                var p = new Rect2(168 + c * 42, y + 5, 34, 18);
                Color col = flags[c] ? ThemeTokens.Mint : ThemeTokens.Alert;
                DrawRect(p, new Color(col.R, col.G, col.B, 0.22f));
                DrawRect(p, col, false, 1f);
                DrawString(font, p.Position + new Vector2(0, 13), flags[c] ? "✓" : "×", HorizontalAlignment.Center, 34, 11, col);
            }
            DrawString(font, new Vector2(342, y + 18), e.StatusNote, HorizontalAlignment.Left, 162, 10, ThemeTokens.Dim);
        }
    }
}

internal sealed partial class SupplyReportWidget(Font font) : Control
{
    private SupplySummary? s;
    private DepotSummary? depot;
    private Label? orders, deadlines;
    private static string Day(int? day) => day is int n ? $"D{n}" : "无";
    public void SetData(SupplySummary supply, DepotSummary depotSummary)
    {
        s = supply;
        depot = depotSummary;
        if (orders == null || deadlines == null)
        {
            orders = ThemeTokens.MakeLabel(this, "", 0, 85, 480, 20, 12, ThemeTokens.PaperInk, font);
            orders.Name = "SupplyOrders";
            deadlines = ThemeTokens.MakeLabel(this, "", 0, 106, 480, 20, 11, ThemeTokens.PaperInk, font);
            deadlines.Name = "SupplyDeadlines";
        }
        orders.Text = $"D60 已交 {s.DeliveredByDay60}/20    ·    期末已交 {s.DeliveredOrders}/60    准时 {s.OnTimeOrders}    迟交 {s.LateOrders}    未交 {s.Backlog}";
        deadlines.Text = $"首次逾期 {Day(s.FirstMissedDeadline)}    首次补交 {Day(s.FirstLateShipment)}    首次清欠 {Day(s.FirstBacklogClearance)}    最终清欠 {Day(s.FinalBacklogClearance)}";
        deadlines.AddThemeColorOverride("font_color", s.FirstMissedDeadline != null ? ThemeTokens.Vermilion : ThemeTokens.PaperInk);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (s == null || depot == null) return;
        DrawString(font, new Vector2(0, 14), $"180 日独立试算 · {s.PlanName}（初始 90 件控制件 · 本地日产 2 件）", HorizontalAlignment.Left, Size.X, 12, ThemeTokens.PaperInk);
        DrawLine(new(0, 22), new(Size.X, 22), ThemeTokens.PaperRule, 1f);

        (string Name, int Val, int Max, string Txt, bool Good)[] bars =
        [
            ("运输任务出勤", s.TotalJobs, 540, $"{s.TotalJobs} / 540", s.TotalJobs == 540),
            ("准时交付", s.OnTimeOrders, 60, $"{s.OnTimeOrders} / 60", s.OnTimeOrders == 60),
            ("期末备件余量", Math.Min(s.EndStock, 90), 90, $"{s.EndStock} 件（待修 {s.EndWaiting} 队）", s.EndStock >= 18)
        ];
        for (int i = 0; i < bars.Length; i++)
        {
            var b = bars[i];
            float y = 26f + i * 20f;
            DrawString(font, new Vector2(0, y + 14), b.Name, HorizontalAlignment.Left, 98, 11, ThemeTokens.PaperInk);
            DrawRect(new Rect2(102, y + 4, 214, 12), new Color("dfd3b5"));
            DrawRect(new Rect2(102, y + 4, 214 * Math.Clamp(b.Val / (float)b.Max, 0f, 1f), 12), b.Good ? new Color("257a62") : ThemeTokens.Vermilion);
            DrawString(font, new Vector2(324, y + 14), b.Txt, HorizontalAlignment.Left, 156, 11, b.Good ? new Color("1f6b56") : ThemeTokens.Vermilion);
        }

        string gapNote = s.FirstJobGapDay is int gd
            ? $"首次运输缺勤：第 {gd} 日（未达 3 队/日） · 民用保障 {s.TotalCivil}/360"
            : $"全期运输无缺勤（540/540） · 民用保障 {s.TotalCivil}/360 · 最低库存 {s.MinStock} 件";
        DrawString(font, new Vector2(0, 144), gapNote, HorizontalAlignment.Left, Size.X, 11,
            s.FirstJobGapDay == null ? new Color("1f6b56") : ThemeTokens.Vermilion);

        DrawLine(new(0, 156), new(Size.X, 156), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, 174), "后方装备大修周期（受损编队完好 57% · 第 6 日晚补件到厂）", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperInk);
        DrawString(font, new Vector2(0, 194), $"• 最早可提前接令：第 {depot.EarliestReadyMorning} 日晨（组织≥60、完好≥70）", HorizontalAlignment.Left, Size.X, 11, new Color("1f6b56"));
        DrawString(font, new Vector2(0, 212), $"• 留厂修满出厂：第 {depot.FullRepairEvening} 日晚（完好 100% · 总修费 {depot.TotalRepairCost} 工业品）", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperMuted);
    }
}

internal sealed partial class SocietyReportWidget(Font font) : Control
{
    private CitySummary? c, b;
    private BankClearingResult? bank;
    private HarvestResult? h;

    private string fuelBasis = "", bankTitle = "";
    public void SetData(CitySummary city, CitySummary baseline, BankClearingResult bankRes, HarvestResult harvestRes, string basis, GovernanceDirective draft)
    {
        c = city; b = baseline; bank = bankRes; h = harvestRes; fuelBasis = basis;
        bankTitle = $"单行清算试算 · 借入 {draft.BankBridge} → 付出 {BankClearingTrial.PaymentRequest - bankRes.PendingSettlement}/{BankClearingTrial.PaymentRequest} → 核销 {draft.BankWriteoff} → 出资 {draft.BankRecap}";
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (c == null || b == null || bank == null || h == null) return;

        DrawString(font, new Vector2(0, 14), "百户 90 日民生采购账单（外贸 30 户 · 在岗 50 户 · 固定给付 20 户）", HorizontalAlignment.Left, Size.X, 12, ThemeTokens.PaperInk);
        DrawLine(new(0, 22), new(Size.X, 22), ThemeTokens.PaperRule, 1f);

        // Dual comparison bar: baseline vs active policy
        DrawString(font, new Vector2(0, 44), "成功采购", HorizontalAlignment.Left, 68, 11, ThemeTokens.PaperInk);
        DrawRect(new Rect2(74, 30, 260, 9), new Color("dfd3b5"));
        DrawRect(new Rect2(74, 30, 260 * b.Sold / 9000f, 9), new Color("476c68"));
        DrawRect(new Rect2(74, 42, 260, 10), new Color("dfd3b5"));
        DrawRect(new Rect2(74, 42, 260 * c.Sold / 9000f, 10), c.Sold >= 8500 ? new Color("257a62") : new Color("c18c3c"));
        DrawString(font, new Vector2(342, 46), $"{b.Sold:N0} → {c.Sold:N0} / 9,000", HorizontalAlignment.Left, 138, 11,
            c.Sold > b.Sold ? new Color("1f6b56") : ThemeTokens.PaperInk);

        DrawString(font, new Vector2(0, 74), $"期末有薪岗位：{c.EndPaidJobs}/80   ·   最高米价：{c.PeakPrice}   ·   加工电损：{c.PowerLoss}",
            HorizontalAlignment.Left, Size.X, 11, c.PowerLoss > 0 ? ThemeTokens.Vermilion : ThemeTokens.PaperInk);
        DrawString(font, new Vector2(0, 94), $"财政已支出：{c.Spent:N0}   ·   剩余预算：{c.RemainingCash:N0}   ·   最长连续未购：{c.LongestUnserved} 日",
            HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperMuted);

        // 3 household groups missed purchases
        var box = new Rect2(0, 108, Size.X, 46);
        DrawRect(box, new Color("ebe0c6"));
        DrawRect(box, ThemeTokens.PaperRule, false, 1f);
        DrawString(font, new Vector2(10, 126), $"未购原因分解：支付受理失败 {c.Blocked}  ·  家庭资金不足 {c.Gap}  ·  门店售罄 {c.Lack}", HorizontalAlignment.Left, Size.X - 20, 11, ThemeTokens.PaperInk);
        DrawString(font, new Vector2(10, 145), $"三类代表家庭未购户次：外贸停工组 {c.MissedByGroup[0]}  |  正常在岗组 {c.MissedByGroup[1]}  |  固定给付组 {c.MissedByGroup[2]}", HorizontalAlignment.Left, Size.X - 20, 11, ThemeTokens.PaperMuted);

        // Bank liquidity vs capital section
        DrawLine(new(0, 168), new(Size.X, 168), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, 186), bankTitle, HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperInk);
        var bankBox = new Rect2(0, 196, Size.X, 46);
        var final = bank.FinalState;
        bool stressed = bank.PendingSettlement > 0 || final.Capital < 0;
        DrawRect(bankBox, new Color(stressed ? "f4dfd6" : final.Capital == 0 ? "f2e6c5" : "dfece3"));
        DrawRect(bankBox, stressed ? ThemeTokens.Vermilion : ThemeTokens.PaperRule, false, 1f);
        DrawString(font, new Vector2(10, 214), $"准备 {final.Reserve} ＋ 贷款 {final.Loans} − 存款 {final.Deposits} − 借入 {final.Debt} ＝ 资本 {final.Capital}",
            HorizontalAlignment.Left, Size.X - 20, 11, stressed ? ThemeTokens.Vermilion : ThemeTokens.PaperInk);
        DrawString(font, new Vector2(10, 233), $"{bank.Verdict} · 续局负资本支出 {BankClearingTrial.DailyFiscalCost(bank)}/日", HorizontalAlignment.Left, Size.X - 20, 10, ThemeTokens.PaperInk);

        // Harvest & oilseed crushing section
        DrawLine(new(0, 256), new(Size.X, 256), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, 274), $"收获试算 · 豆田 {h.BeanPlots} 块 · {fuelBasis}燃料 {h.FarmFuel:N0} · 压榨 {h.PressCapacity} 批", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperInk);
        var hBox = new Rect2(0, 284, Size.X, 46);
        bool bottleneck = h.PressLimited;
        DrawRect(hBox, bottleneck ? new Color("f4dfd6") : new Color("dfece3"));
        DrawRect(hBox, bottleneck ? ThemeTokens.Vermilion : new Color("257a62"), false, 1f);
        DrawString(font, new Vector2(10, 302), $"净主粮 {h.GrainFood}  ·  食用油 {h.OilBatches} 批  ·  蛋白饲料 {h.FeedMeal}  ·  待加工积压 {h.UnpressedBeans}",
            HorizontalAlignment.Left, Size.X - 20, 11, bottleneck ? ThemeTokens.Vermilion : new Color("1f6b56"));
        DrawString(font, new Vector2(10, 321),
            bottleneck ? "已达压榨上限，余豆未计入食用油和饲料。" : h.UnpressedBeans > 0 ? "余豆不足一批，未计入成品。" : "留种后可用大豆已全部加工。收获试算不提前入库。",
            HorizontalAlignment.Left, Size.X - 20, 10, ThemeTokens.PaperInk);
    }
}
