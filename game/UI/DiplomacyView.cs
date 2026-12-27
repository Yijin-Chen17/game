using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Stage 06 (S6-A) 7-Nation Reaction AI, 5-Dimension Exposure (A/E/M/F/L) Monitor,
/// 7-Stage Coalition Ladder, and Active Disclosure Planner (GDD 03 &amp; GDD 06).
/// </summary>
public sealed partial class DiplomacyView : Panel
{
    private readonly Font font;
    private readonly Texture2D qingniaoPortrait;

    private CampaignSession? session;
    private DiplomacySnapshot? liveSnapshot;

    // Draft disclosure planner state
    private DisclosureContent draftContent = DisclosureContent.BatchReceipt;
    private DiplomaticStance draftStance = DiplomaticStance.Pledge;
    private bool draftIsWorld;
    private readonly HashSet<string> draftAudience = new(["GBR", "USA"], StringComparer.Ordinal);
    private int draftDayOffset = 1; // +1, +7, +14
    private int previewHorizon = 30; // 7, 30, 90
    private int planSeq;

    // UI references
    private readonly Label coalitionMeta;
    private readonly CoalitionLadderWidget ladderWidget;
    private readonly PowerMatrixWidget matrixWidget;
    private readonly Label qingniaoNote;
    private readonly Label scheduleStatus;
    private readonly Label previewHeader;
    private readonly DiplomacyForecastWidget forecastWidget;
    private readonly Label previewVerdict;
    private readonly Button btnCommit;
    private readonly Button btnWithdraw;

    private readonly Dictionary<DisclosureContent, Button> contentBtns = new();
    private readonly Dictionary<DiplomaticStance, Button> stanceBtns = new();
    private readonly Dictionary<string, Button> powerToggleBtns = new();
    private readonly Button btnWorldToggle;
    private readonly Dictionary<int, Button> dayOffsetBtns = new();
    private readonly Dictionary<int, Button> horizonBtns = new();

    public event Action<DisclosurePlan>? ScheduleDisclosureRequested;
    public event Action<string>? CancelDisclosureRequested;
    public event Action? CloseRequested;

    public DiplomacyView(Font font, Texture2D qingniaoPortrait)
    {
        this.font = font;
        this.qingniaoPortrait = qingniaoPortrait;

        Position = new(245, 118);
        Size = new(1130, 656);
        Visible = false;
        ZIndex = 34;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f8"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));

        // Top header
        ThemeTokens.MakeLabel(this, "外事与情报司  /  选受众、预览影响、排入日程", 22, 12, 280, 18, 11, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "七国反应与主动公开规划器", 22, 30, 320, 30, 22, ThemeTokens.PaperLight, font);
        coalitionMeta = ThemeTokens.MakeLabel(this, "", 346, 36, 720, 22, 12, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(this, "×", 1080, 16, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // 7-Stage Coalition Escalation Ladder
        ladderWidget = new CoalitionLadderWidget(font) { Position = new(22, 68), Size = new(1086, 42) };
        AddChild(ladderWidget);

        // Left Column (574px): 7 Major Powers 5D Exposure & Domestic 4-Faction Matrix
        var leftPanel = new Panel { Position = new(22, 120), Size = new(574, 444) };
        leftPanel.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        AddChild(leftPanel);

        var leftTitle = ThemeTokens.MakeLabel(leftPanel, "七大列强五维认知（A 异常 · E 工业 · M 军力 · F 未来 · L 依赖）与国内四派态势", 14, 10, 546, 20, 12, ThemeTokens.Gold, font);
        leftTitle.MouseFilter = MouseFilterEnum.Stop;
        leftTitle.TooltipText = "A 异常认知：确认时空异象程度\nE 工业认知：对现代工业产能的评估\nM 军力认知：对现代海空陆代差的敬畏\nF 未来认知：掌握历史档案信息程度\nL 依赖度：对我方能源/机床/贸易的依存\n国内四派：行政 / 安全 / 工商 / 舆论";
        matrixWidget = new PowerMatrixWidget(font) { Position = new(10, 36), Size = new(554, 400) };
        matrixWidget.PowerClicked += code =>
        {
            draftIsWorld = false;
            if (draftAudience.Contains(code) && draftAudience.Count > 1) draftAudience.Remove(code);
            else draftAudience.Add(code);
            RefreshControlsAndPreview();
        };
        leftPanel.AddChild(matrixWidget);

        // Bottom-left Qingniao diplomatic briefing bar
        var qBox = new Panel { Position = new(22, 574), Size = new(574, 64) };
        qBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.BrassLine, 6, 1));
        AddChild(qBox);
        var qFace = new CirclePortrait { Position = new(10, 8), Size = new(48, 48), RimColor = ThemeTokens.Gold, RimWidth = 1.8f };
        qFace.SetTexture(qingniaoPortrait);
        qBox.AddChild(qFace);
        ThemeTokens.MakeLabel(qBox, "青鸟 · 外交事务主管", 68, 6, 200, 18, 11, ThemeTokens.Gold, font);
        qingniaoNote = ThemeTokens.MakeLabel(qBox, "", 68, 24, 494, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        // Right Column (502px): Active Disclosure Planner & Live Archival Forecast
        var rightPanel = new Panel { Position = new(608, 120), Size = new(500, 518) };
        rightPanel.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        AddChild(rightPanel);

        ThemeTokens.MakeLabel(rightPanel, "政策预设（五类外事公开路线）", 14, 10, 220, 18, 11, ThemeTokens.Gold, font);
        (DisclosurePolicyPreset Preset, string Name)[] presets =
        [
            (DisclosurePolicyPreset.CautiousContact, "谨慎接触"),
            (DisclosurePolicyPreset.TargetedTrade, "定向贸易"),
            (DisclosurePolicyPreset.LimitedDeterrence, "有限威慑"),
            (DisclosurePolicyPreset.WarningCooperation, "预警合作"),
            (DisclosurePolicyPreset.OpenAid, "开放援建")
        ];
        for (int i = 0; i < presets.Length; i++)
        {
            var pr = presets[i];
            ThemeTokens.MakeButton(rightPanel, pr.Name, 14 + i * 95, 32, 89, 26, 11, font, () => ApplyPreset(pr.Preset));
        }

        // Content selector
        ThemeTokens.MakeLabel(rightPanel, "公开内容", 14, 66, 68, 24, 11, ThemeTokens.Dim, font);
        (DisclosureContent Content, string Label)[] contents =
        [
            (DisclosureContent.BatchReceipt, "批次验收"),
            (DisclosureContent.Fair, "工业展"),
            (DisclosureContent.Fleet, "舰队展示"),
            (DisclosureContent.Archive, "未来档案"),
            (DisclosureContent.All, "综合开放")
        ];
        for (int i = 0; i < contents.Length; i++)
        {
            var c = contents[i];
            contentBtns[c.Content] = ThemeTokens.MakeButton(rightPanel, c.Label, 84 + i * 81, 66, 76, 24, 11, font, () =>
            {
                draftContent = c.Content;
                RefreshControlsAndPreview();
            });
        }

        // Stance selector
        ThemeTokens.MakeLabel(rightPanel, "配套立场", 14, 98, 68, 24, 11, ThemeTokens.Dim, font);
        (DiplomaticStance Stance, string Label)[] stances =
        [
            (DiplomaticStance.Pledge, "互惠承诺"),
            (DiplomaticStance.Neutral, "中性克制"),
            (DiplomaticStance.Exclusion, "排他限行"),
            (DiplomaticStance.Rupture, "强硬决裂")
        ];
        for (int i = 0; i < stances.Length; i++)
        {
            var st = stances[i];
            stanceBtns[st.Stance] = ThemeTokens.MakeButton(rightPanel, st.Label, 84 + i * 101, 98, 96, 24, 11, font, () =>
            {
                draftStance = st.Stance;
                RefreshControlsAndPreview();
            });
        }

        // Audience selector (Global + 7 individual powers)
        ThemeTokens.MakeLabel(rightPanel, "受众对象", 14, 130, 68, 24, 11, ThemeTokens.Dim, font);
        btnWorldToggle = ThemeTokens.MakeButton(rightPanel, "全球", 84, 130, 50, 24, 11, font, () =>
        {
            draftIsWorld = !draftIsWorld;
            if (!draftIsWorld && draftAudience.Count == 0) { draftAudience.Add("GBR"); draftAudience.Add("USA"); }
            RefreshControlsAndPreview();
        });
        for (int i = 0; i < DiplomacyEngine.Powers.Length; i++)
        {
            var p = DiplomacyEngine.Powers[i];
            string code = p.Code;
            string shortName = p.Name[..1];
            powerToggleBtns[code] = ThemeTokens.MakeButton(rightPanel, shortName, 140 + i * 50, 130, 44, 24, 11, font, () =>
            {
                draftIsWorld = false;
                if (draftAudience.Contains(code))
                {
                    if (draftAudience.Count > 1) draftAudience.Remove(code);
                }
                else draftAudience.Add(code);
                RefreshControlsAndPreview();
            });
            powerToggleBtns[code].TooltipText = $"{p.Name}（{p.FocusSummary}）";
        }

        // Timing & Horizon row
        ThemeTokens.MakeLabel(rightPanel, "执行日期", 14, 162, 68, 24, 11, ThemeTokens.Dim, font);
        foreach (var (offset, idx, txt) in new[] { (1, 0, "次日"), (7, 1, "+7日"), (14, 2, "+14日") })
        {
            dayOffsetBtns[offset] = ThemeTokens.MakeButton(rightPanel, txt, 84 + idx * 60, 162, 54, 24, 11, font, () =>
            {
                draftDayOffset = offset;
                RefreshControlsAndPreview();
            });
        }
        ThemeTokens.MakeLabel(rightPanel, "推演视野", 278, 162, 58, 24, 11, ThemeTokens.Dim, font);
        foreach (var (hz, idx, txt) in new[] { (7, 0, "7日"), (30, 1, "30日"), (90, 2, "期末") })
        {
            horizonBtns[hz] = ThemeTokens.MakeButton(rightPanel, txt, 338 + idx * 50, 162, 46, 24, 11, font, () =>
            {
                previewHorizon = hz;
                RefreshControlsAndPreview();
            });
        }

        // Warm archival parchment preview sheet
        var sheet = new Panel { Position = new(14, 196), Size = new(472, 238) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        rightPanel.AddChild(sheet);

        previewHeader = ThemeTokens.MakeLabel(sheet, "草案隔离推演（基线 → 草案）", 14, 10, 444, 22, 13, ThemeTokens.PaperInk, font);
        sheet.AddChild(new ColorRect { Position = new(14, 34), Size = new(444, 1), Color = ThemeTokens.PaperRule });

        forecastWidget = new DiplomacyForecastWidget(font) { Position = new(14, 42), Size = new(444, 140) };
        sheet.AddChild(forecastWidget);

        var verdictBox = new Panel { Position = new(14, 188), Size = new(444, 40) };
        verdictBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("e7dcc0"), ThemeTokens.PaperRule, 4, 1));
        sheet.AddChild(verdictBox);
        previewVerdict = ThemeTokens.MakeLabel(verdictBox, "", 10, 4, 424, 32, 11, ThemeTokens.PaperInk, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        // Action row
        btnCommit = ThemeTokens.MakeButton(rightPanel, "确认排入公开日程", 14, 446, 304, 36, 14, font, CommitDraftPlan, primary: true);
        btnWithdraw = ThemeTokens.MakeButton(rightPanel, "撤回末项未执行", 328, 446, 158, 36, 12, font, WithdrawLatestPlan, danger: true);
        scheduleStatus = ThemeTokens.MakeLabel(rightPanel, "", 14, 488, 472, 22, 11, ThemeTokens.Mint, font);
    }

    public void Bind(CampaignSession session)
    {
        this.session = session;
        liveSnapshot = DiplomacyEngine.EvaluateSession(session);
        RefreshControlsAndPreview();
    }

    public void TargetPower(string code)
    {
        draftAudience.Clear();
        draftAudience.Add(code);
        draftIsWorld = false;
        RefreshControlsAndPreview();
    }

    public void ApplyPreset(DisclosurePolicyPreset preset)
    {
        bool inGrand = session?.GrandCampaign is { Active: true } && session.InContinuation;
        int curDay = inGrand ? session!.StrategicDay : (session?.World.Day ?? 0);
        int maxDay = inGrand ? curDay + 365 : (session?.Scenario.Duration ?? 90);
        int targetDay = Math.Min(maxDay, Math.Max(1, curDay + draftDayOffset));
        var plan = DiplomacyEngine.BuildPresetPlan(preset, targetDay, "preview");
        draftContent = plan.Content;
        draftStance = plan.Stance;
        draftIsWorld = plan.IsWorld;
        draftAudience.Clear();
        foreach (var c in plan.Audience) draftAudience.Add(c);
        RefreshControlsAndPreview();
    }

    private DisclosurePlan BuildDraftPlan(string id)
    {
        bool inGrand = session?.GrandCampaign is { Active: true } && session.InContinuation;
        int curDay = inGrand ? session!.StrategicDay : (session?.World.Day ?? 0);
        int maxDay = inGrand ? curDay + 365 : (session?.Scenario.Duration ?? 90);
        int execDay = Math.Clamp(curDay + draftDayOffset, Math.Max(1, curDay), maxDay);
        string title = $"{DiplomacyEngine.ContentLabel(draftContent)}·{DiplomacyEngine.StanceLabel(draftStance)}";
        return new DisclosurePlan(
            id,
            title,
            execDay,
            draftContent,
            draftStance,
            draftIsWorld ? [] : draftAudience.Order(StringComparer.Ordinal).ToArray(),
            draftIsWorld);
    }

    private void CommitDraftPlan()
    {
        if (session == null) return;
        bool inGrand = session.GrandCampaign is { Active: true } && session.InContinuation;
        if (session.World.Complete && !inGrand) return;
        int curDay = inGrand ? session.StrategicDay : session.World.Day;
        string id = $"DISC-{curDay:00}-{++planSeq}";
        ScheduleDisclosureRequested?.Invoke(BuildDraftPlan(id));
    }

    private void WithdrawLatestPlan()
    {
        if (session == null) return;
        int curDay = session.InContinuation ? session.StrategicDay : session.World.Day;
        var cancelable = session.Disclosures.LastOrDefault(d => d.Day > curDay);
        if (cancelable != null)
            CancelDisclosureRequested?.Invoke(cancelable.Id);
    }

    private void RefreshControlsAndPreview()
    {
        if (session == null) return;
        liveSnapshot = DiplomacyEngine.EvaluateSession(session);

        // Coalition header & 7-stage ladder
        var co = liveSnapshot.Coalition;
        coalitionMeta.Text = $"当前阶梯：{co.StageLabel}  ·  联署倾向 {co.EligiblePowers.Length}/7 国  ·  工业采信 {liveSnapshot.ConfirmedIndustryCount}/7  ·  商谈合作 {liveSnapshot.TradePartnersCount}/7";
        coalitionMeta.AddThemeColorOverride("font_color",
            co.Stage >= CoalitionStage.CommonNote ? ThemeTokens.Alert : co.Stage >= CoalitionStage.JointProposal ? ThemeTokens.Amber : ThemeTokens.Mint);
        ladderWidget.SetStage(co.Stage, co.EligiblePowers.Length);
        matrixWidget.SetPowers(liveSnapshot.Powers, draftIsWorld ? null : draftAudience);
        qingniaoNote.Text = liveSnapshot.AdvisorNote;

        // Style selector pills
        foreach (var (c, b) in contentBtns) ThemeTokens.StyleButton(b, draftContent == c);
        foreach (var (st, b) in stanceBtns) ThemeTokens.StyleButton(b, draftStance == st);
        ThemeTokens.StyleButton(btnWorldToggle, draftIsWorld);
        foreach (var (code, b) in powerToggleBtns) ThemeTokens.StyleButton(b, !draftIsWorld && draftAudience.Contains(code));
        foreach (var (off, b) in dayOffsetBtns) ThemeTokens.StyleButton(b, draftDayOffset == off);
        foreach (var (hz, b) in horizonBtns) ThemeTokens.StyleButton(b, previewHorizon == hz);

        // Live isolated forecast comparison
        var draftPlan = BuildDraftPlan("preview");
        var fc = DiplomacyEngine.ForecastDisclosure(session, draftPlan, previewHorizon);
        string audDesc = draftPlan.IsWorld ? "全球 7 国" : string.Join("、", draftPlan.Audience.Select(c => DiplomacyEngine.Profile(c).Name));
        previewHeader.Text = $"第 {draftPlan.Day} 日执行 → 推演至 D{fc.EndDay}（受众：{audDesc}）";
        forecastWidget.SetForecast(fc);
        previewVerdict.Text = fc.Summary;
        previewVerdict.AddThemeColorOverride("font_color",
            fc.Draft.Coalition.EligiblePowers.Length > fc.Baseline.Coalition.EligiblePowers.Length
                ? ThemeTokens.Vermilion : new Color("1f6b56"));

        bool inGrand = session.GrandCampaign is { Active: true } && session.InContinuation;
        int curDay = inGrand ? session.StrategicDay : session.World.Day;
        bool canCommit = inGrand || (!session.World.Complete && session.World.Day < session.Scenario.Duration);
        btnCommit.Disabled = !canCommit;
        var cancelable = session.Disclosures.LastOrDefault(d => d.Day > curDay);
        btnWithdraw.Disabled = cancelable == null;
        scheduleStatus.Text = session.Disclosures.Count == 0
            ? "当前尚未排入主动公开日程；各国按自然观察与首季里程碑更新认知。"
            : $"已排入 {session.Disclosures.Count} 项公开日程（最新：D{session.Disclosures[^1].Day} {session.Disclosures[^1].Title}）。";
    }
}

internal sealed partial class CoalitionLadderWidget(Font font) : Control
{
    private CoalitionStage stage = CoalitionStage.None;
    private int eligibleCount;
    private static readonly string[] Labels =
    [
        "1 互通消息", "2 联合提案", "3 共同照会", "4 联合限制", "5 防务协定", "6 批准介入", "7 联合行动"
    ];

    public void SetStage(CoalitionStage st, int eligible)
    {
        stage = st;
        eligibleCount = eligible;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("0d262b"));
        DrawRect(new Rect2(Vector2.Zero, Size), ThemeTokens.BrassLine, false, 1f);

        float pad = 10f;
        float gap = 8f;
        float stepW = (Size.X - pad * 2f - gap * 6f) / 7f;
        for (int i = 0; i < 7; i++)
        {
            int idx = i + 1;
            bool reached = (int)stage >= idx;
            bool current = (int)stage == idx;
            var rect = new Rect2(pad + i * (stepW + gap), 7f, stepW, Size.Y - 14f);
            Color fill = !reached
                ? new Color("133036")
                : idx >= 4 ? new Color("5a2219") : idx == 3 ? new Color("543817") : new Color("184b44");
            Color border = current ? ThemeTokens.GoldBright : reached ? (idx >= 3 ? ThemeTokens.Alert : ThemeTokens.Mint) : new Color("d7b06b2e");
            DrawRect(rect, fill);
            DrawRect(rect, border, false, current ? 1.8f : 1f);
            string text = current && eligibleCount > 0 ? $"{Labels[i]} ({eligibleCount})" : Labels[i];
            DrawString(font, rect.Position + new Vector2(0, 19), text, HorizontalAlignment.Center, rect.Size.X, 11,
                current ? ThemeTokens.PaperLight : reached ? ThemeTokens.Foreground : ThemeTokens.Dim);
        }
    }
}

internal sealed partial class PowerMatrixWidget : Control
{
    private readonly Font font;
    private PowerState[] powers = [];
    private HashSet<string>? selectedTargets;
    private int hoveredIdx = -1;

    public event Action<string>? PowerClicked;

    public PowerMatrixWidget(Font font)
    {
        this.font = font;
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = "点击任意列强行可快速切换为右侧「受众对象」并刷新隔离预测";
        MouseExited += () => { if (hoveredIdx != -1) { hoveredIdx = -1; QueueRedraw(); } };
    }

    public void SetPowers(PowerState[] items, HashSet<string>? targets = null)
    {
        powers = items;
        selectedTargets = targets != null ? new HashSet<string>(targets, StringComparer.Ordinal) : null;
        QueueRedraw();
    }

    private int RowIndexAt(Vector2 pos)
    {
        if (powers.Length == 0 || pos.Y < 22f) return -1;
        int idx = (int)((pos.Y - 22f) / 53f);
        return idx >= 0 && idx < powers.Length ? idx : -1;
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseMotion mm)
        {
            int idx = RowIndexAt(mm.Position);
            MouseDefaultCursorShape = idx >= 0 ? CursorShape.PointingHand : CursorShape.Arrow;
            if (idx != hoveredIdx) { hoveredIdx = idx; QueueRedraw(); }
        }
        else if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb)
        {
            int idx = RowIndexAt(mb.Position);
            if (idx >= 0)
            {
                PowerClicked?.Invoke(powers[idx].Code);
                AcceptEvent();
            }
        }
    }

    public override void _Draw()
    {
        if (powers.Length == 0) return;

        // Column headers
        DrawString(font, new Vector2(8, 14), "国家 / 立场（点击切换受众）", HorizontalAlignment.Left, 134, 10, ThemeTokens.Dim);
        DrawString(font, new Vector2(142, 14), "A 异常   E 工业   M 军力   F 未来   L 依赖", HorizontalAlignment.Left, 240, 10, ThemeTokens.Dim);
        DrawString(font, new Vector2(392, 14), "风险 / 贸易 / 票", HorizontalAlignment.Left, 100, 10, ThemeTokens.Dim);
        DrawString(font, new Vector2(494, 14), "四派倾向", HorizontalAlignment.Left, 58, 10, ThemeTokens.Dim);

        float rowH = 53f;
        for (int i = 0; i < powers.Length; i++)
        {
            var p = powers[i];
            float y = 22f + i * rowH;
            bool isTarget = selectedTargets == null || selectedTargets.Contains(p.Code);
            bool isHover = i == hoveredIdx;
            var card = new Rect2(0, y, Size.X, rowH - 5f);
            Color bg = isHover
                ? new Color("19444c")
                : p.CoalitionEligible ? new Color("2e1b18") : p.ActionLabel == "商谈合作" ? new Color("123632") : new Color("112f35");
            Color bd = isHover || (selectedTargets != null && isTarget)
                ? ThemeTokens.GoldBright
                : p.CoalitionEligible ? ThemeTokens.Alert : p.ActionLabel == "商谈合作" ? new Color("8adab966") : new Color("d7b06b30");
            DrawRect(card, bg);
            DrawRect(card, bd, false, (isHover || (selectedTargets != null && isTarget)) ? 1.8f : 1f);
            if (selectedTargets != null && isTarget)
                DrawRect(new Rect2(0, y, 4, rowH - 5f), ThemeTokens.GoldBright);

            // Country name + action pill
            DrawString(font, new Vector2(10, y + 20), p.Name, HorizontalAlignment.Left, 54, 14, ThemeTokens.PaperLight);
            Color actCol = p.ActionLabel switch
            {
                "支持联署" => ThemeTokens.Alert,
                "要求保证" => ThemeTokens.Amber,
                "商谈合作" => ThemeTokens.Mint,
                "派员核实" => ThemeTokens.Gold,
                _ => ThemeTokens.Dim
            };
            var pill = new Rect2(64, y + 7, 68, 20);
            DrawRect(pill, new Color(actCol.R, actCol.G, actCol.B, 0.18f));
            DrawRect(pill, actCol, false, 1f);
            DrawString(font, pill.Position + new Vector2(0, 14), p.ActionLabel, HorizontalAlignment.Center, pill.Size.X, 10, actCol);
            DrawString(font, new Vector2(10, y + 39), p.CoalitionEligible ? "联署资格：已达标" : $"连周达标：{p.SupportStreak}/2",
                HorizontalAlignment.Left, 124, 10, p.CoalitionEligible ? ThemeTokens.Alert : ThemeTokens.Dim);

            // 5 exposure bars (A, E, M, F, L) with 60-threshold tick
            int[] vals = [p.Exposure.A, p.Exposure.E, p.Exposure.M, p.Exposure.F, p.Exposure.L];
            Color[] cols = [ThemeTokens.Gold, ThemeTokens.Mint, ThemeTokens.Alert, ThemeTokens.Amber, new Color("86c5da")];
            for (int d = 0; d < 5; d++)
            {
                float bx = 142f + d * 48f;
                float bw = 40f;
                DrawString(font, new Vector2(bx, y + 17), vals[d].ToString(), HorizontalAlignment.Center, bw, 11,
                    vals[d] >= 60 ? cols[d] : ThemeTokens.Dim);
                var track = new Rect2(bx, y + 23, bw, 8);
                DrawRect(track, new Color("08191c"));
                DrawRect(new Rect2(bx, y + 23, bw * vals[d] / 100f, 8), cols[d]);
                // 60% confirmation tick line
                float tickX = bx + bw * 0.6f;
                DrawLine(new(tickX, y + 21), new(tickX, y + 33), new Color("ffffff66"), 1f);
            }

            // Risk / Trade / Vote numbers
            DrawString(font, new Vector2(392, y + 22), $"险{p.Risk:00}  商{p.Trade:00}", HorizontalAlignment.Left, 98, 11, ThemeTokens.Foreground);
            DrawString(font, new Vector2(392, y + 39), $"联署票 {p.Vote:00}", HorizontalAlignment.Left, 98, 11,
                p.Vote >= 60 ? ThemeTokens.Alert : ThemeTokens.Dim);

            // 4 Domestic Faction mini vertical bars (执政/安全/工商/社会)
            int[] fVals = [p.Factions.Executive, p.Factions.Security, p.Factions.Business, p.Factions.Public];
            Color[] fCols = [ThemeTokens.Gold, ThemeTokens.Alert, ThemeTokens.Mint, ThemeTokens.Dim];
            for (int f = 0; f < 4; f++)
            {
                float fx = 496f + f * 13f;
                float maxH = 28f;
                float h = MathF.Max(2f, maxH * fVals[f] / 100f);
                DrawRect(new Rect2(fx, y + 11, 8, maxH), new Color("08191c"));
                DrawRect(new Rect2(fx, y + 11 + (maxH - h), 8, h), fCols[f]);
            }
        }
    }
}

internal sealed partial class DiplomacyForecastWidget(Font font) : Control
{
    private DiplomacyForecast? fc;
    public void SetForecast(DiplomacyForecast forecast) { fc = forecast; QueueRedraw(); }

    public override void _Draw()
    {
        if (fc == null) return;
        var b = fc.Baseline;
        var d = fc.Draft;

        (string Name, int BVal, int DVal, int Max, bool LowerIsBetter)[] rows =
        [
            ("确认工业国数 (E≥60)", b.ConfirmedIndustryCount, d.ConfirmedIndustryCount, 7, false),
            ("商谈合作国数", b.TradePartnersCount, d.TradePartnersCount, 7, false),
            ("确认军力国数 (M≥60)", b.ConfirmedMilitaryCount, d.ConfirmedMilitaryCount, 7, true),
            ("支持联署国数", b.Coalition.EligiblePowers.Length, d.Coalition.EligiblePowers.Length, 7, true)
        ];

        float rowH = 33f;
        float barX = 148f;
        float barW = 200f;
        for (int i = 0; i < rows.Length; i++)
        {
            var r = rows[i];
            float y = i * rowH + 4f;
            DrawString(font, new Vector2(0, y + 16), r.Name, HorizontalAlignment.Left, 142, 12, ThemeTokens.PaperInk);

            DrawRect(new Rect2(barX, y + 2, barW, 8), new Color("dfd3b5"));
            DrawRect(new Rect2(barX, y + 2, barW * r.BVal / (float)r.Max, 8), new Color("476c68"));

            bool worse = r.LowerIsBetter ? r.DVal > r.BVal : r.DVal < r.BVal;
            bool better = r.LowerIsBetter ? r.DVal < r.BVal : r.DVal > r.BVal;
            Color col = worse ? ThemeTokens.Vermilion : better ? new Color("257a62") : new Color("c18c3c");
            DrawRect(new Rect2(barX, y + 13, barW, 8), new Color("dfd3b5"));
            DrawRect(new Rect2(barX, y + 13, barW * r.DVal / (float)r.Max, 8), col);

            DrawString(font, new Vector2(barX + barW + 10, y + 16), $"{r.BVal} → {r.DVal} 国",
                HorizontalAlignment.Left, 86, 12, worse ? ThemeTokens.Vermilion : better ? new Color("1f6b56") : ThemeTokens.PaperInk);
        }
    }
}
