using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

public sealed record MinisterProfile(
    int Index,
    string Name,
    string Title,
    string Stamp,
    string Mood,
    Color MoodColor,
    string Headline,
    string Detail,
    string MetricTag,
    string ActionLabel,
    Color Accent);

/// <summary>
/// Interactive 神兽内阁 (Mythological Beast Cabinet) with two distinct modes (GDD 09 §7.4):
/// 1) 晨会咨询 (Morning Briefing): 6 mythological beasts with live moods, citations, and actions.
/// 2) 正式审议 (Formal Council Deliberation): Qilin presides while 5 ministers cast data-backed votes
///    with explicit hard-conflict blocking (U10).
/// </summary>
public sealed partial class CabinetView : Control
{
    public enum CabinetTab { Briefing, Deliberation, Lore }

    private readonly Font font;
    private readonly ImageTexture[] portraits;

    private CampaignSession? boundSession;
    private CabinetTab tab = CabinetTab.Briefing;
    private int selectedMinister = 4; // Default: 应龙
    private string selectedProposalId = "prop_sowing_full";
    private MinisterProfile[] profiles = [];

    private Button tabBriefing = null!, tabDelib = null!, tabLore = null!;
    private Control briefingPane = null!, delibPane = null!, lorePane = null!;
    private Label debateTitleLbl = null!, debateSettingLbl = null!;
    private VBoxContainer debateBox = null!, codexBox = null!;
    private string activeCodexCat = "全部";
    private readonly List<(string Cat, Button Btn)> codexCatBtns = [];

    // Briefing widgets
    private readonly List<Panel> activeRings = [];
    private readonly List<Label> cardNames = [];
    private readonly List<Label> cardRoles = [];
    private readonly List<Label> cardTags = [];
    private readonly List<Label> cardMoods = [];
    private Label stampLabel = null!, ministerTitle = null!, quoteHeading = null!, quoteBody = null!,
        issueTitle = null!, issueMeta = null!;
    private Button actionButton = null!;

    // Deliberation widgets
    private readonly List<(string Id, string ShortLabel, Button Btn)> proposalBtns = [];
    private Label chairHeadline = null!, chairSplit = null!;
    private readonly List<(Panel Card, Label Stance, Label Reason, Label Tag)> voteCards = [];
    private Label tallyLabel = null!, conflictLabel = null!;
    private Button enactBtn = null!;

    public event Action? OpenDispatchRequested;
    public event Action? OpenTimetableRequested;
    public event Action? OpenInboxRequested;
    public event Action<string, string, CommandEnvelope>? ProposalEnactRequested;
    public event Action? CloseRequested;

    public CabinetView(Font font, ImageTexture[] portraits)
    {
        this.font = font;
        this.portraits = portraits;
        Position = new(248, 114);
        Size = new(1124, 654);
        ZIndex = 34;
        Visible = false;
        Build();
    }

    public static MinisterProfile[] BuildLiveProfiles(CampaignSession session)
    {
        var w = session.World;
        var r = session.Scenario.Rules;
        var port = w.Stocks.Single(s => s.Id == "S");
        var farm = w.Stocks.Single(s => s.Id == "A");
        var factory = w.Stocks.Single(s => s.Id == "F");
        int freeFuel = port.Fuel - port.Held;
        int daysLeft = Math.Max(0, r.SowDay - w.Day);
        int gap = w.TotalFuelGap;
        bool electric = w.Latest?.Electric ?? false;
        string eta = w.ExpectedArrival is DateOnly d ? $"{d:MM月dd日}" : "尚未签约";

        // Mood computation strictly driven by live game state (GDD 09 §7.3)
        (string qMood, Color qCol) = gap > 0 ? ("紧急", ThemeTokens.Alert) : w.Won ? ("释然", ThemeTokens.Mint) : ("常态", ThemeTokens.Gold);
        (string jMood, Color jCol) = (session.ActivePolicy.Closed?.Length ?? 0) > 0 ? ("质疑", ThemeTokens.Amber) : electric ? ("释然", ThemeTokens.Mint) : ("常态", ThemeTokens.Gold);
        (string cMood, Color cCol) = w.Crisis >= r.CrisisThreshold ? ("紧急", ThemeTokens.Alert) : w.Trust >= r.SmallTrust ? ("释然", ThemeTokens.Mint) : ("提醒", ThemeTokens.Amber);
        (string bMood, Color bCol) = w.FleetBusyThrough >= w.Day ? ("提醒", ThemeTokens.Amber) : w.Rescued ? ("释然", ThemeTokens.Mint) : ("常态", ThemeTokens.Gold);
        (string yMood, Color yCol) = w.Day >= r.SowDay && w.Planted < r.FarmDemand ? ("紧急", ThemeTokens.Alert)
            : w.Day >= r.SowDay ? ("释然", ThemeTokens.Mint)
            : w.Plan.ExtraGrain > 0 ? ("质疑", ThemeTokens.Alert)
            : daysLeft <= 6 ? ("提醒", ThemeTokens.Amber) : ("常态", ThemeTokens.Mint);
        (string zMood, Color zCol) = gap > 0 || (w.Day >= r.SowDay && w.Planted < r.FarmDemand) ? ("提醒", ThemeTokens.Amber) : ("常态", ThemeTokens.Gold);

        string qilinHead = gap > 0
            ? $"基础交通已短缺 {gap:N0} 份，请优先稳住上海港。"
            : w.Day < r.ContractDay ? "趁库存尚足，先把合同与外交窗口定下来。"
            : w.Day < r.SowDay ? "保住春耕发车窗口，同时看紧基础交通余油。"
            : "春耕节点已过，稳住期末收官与满意度。";
        string qilinBody = $"[依据] 第 {w.Day} 日上海港实存 {port.Fuel:N0} 份（可调拨 {freeFuel:N0} 份），民生满意度 {w.Satisfaction:F2}。重大决议可切至上方「正式审议」查看五席逐一核验。";

        string jingweiHead = electric
            ? "电气化铁路已运行，主干日耗压至低位。"
            : w.Day < r.ContractDay ? "工厂库容与设备足以签下首份基建合同。"
            : "主干铁路双向共用 1,060 份/日，请错峰排车。";
        string jingweiBody = $"[依据] 江淮工厂现有工业品 {factory.Goods:N0} 件，额定日产 {r.Manufacturing} 件，电力余量 {(w.Latest?.PowerMargin ?? (r.Power - r.CivilPower - r.Refining - r.Manufacturing)):+0;-0;0}。若限电可切换「铁路优先」保低耗运行。";

        string qingniaoHead = w.Day < r.ContractDay
            ? "海外客轮消息已传开，信任度决定小单资格。"
            : w.ActiveContract != null ? $"合同「{(w.ActiveContract == "port" ? "油港扩建" : w.ActiveContract == "rail" ? "铁路改造" : "快速小单")}」预计 {eta} 到港。"
            : "当前尚未达成海外燃油合同。";
        string qingniaoBody = $"[依据] 元旦{(w.Plan.Interview ? "已允进港采访（形成目击报道）" : "采用外港接驳")}；当前信任 {w.Trust}、危机 {w.Crisis}。危机 ≥ {r.CrisisThreshold} 时护航油费将升至 {r.CrisisFee:N0} 份。";

        string baihuHead = w.Day < r.SailDay
            ? $"第 {r.SailDay} 日油船启航，需定夺护航或留港。"
            : w.FleetBusyThrough >= w.Day ? $"舰队执行任务中，预计第 {w.FleetBusyThrough} 日返港。"
            : "舰队待命，可随时承担近海救援或护航。";
        string baihuBody = w.Day >= r.RescueDay
            ? $"[依据] 2月10日近海求援已由{(w.Rescued ? "待命舰队完成（满意度 +2.00）" : "民船接力完成")}；舰队最近占期至第 {w.FleetBusyThrough} 日。"
            : w.Plan.Escort
                ? $"[依据] 护航将获 {r.EscortCargo:N0} 份满载燃油，需预付 {(w.Crisis >= r.CrisisThreshold ? r.CrisisFee : r.EscortFee):N0} 份并占用舰队档期。"
                : $"[依据] 留港可省护航费并保留第 {r.RescueDay} 日救援机动能力，合同货量则为 {r.RegularCargo:N0} 份。";

        int farmFree = farm.Fuel - farm.Held;
        string yinglongHead = w.Day >= r.SowDay
            ? $"春耕播种已完成 {100 * w.Planted / r.FarmDemand}%。"
            : farmFree >= r.FarmDemand ? "农区春耕燃油已全部到位，次晨即可播种！"
            : $"距播种仅余 {daysLeft} 日，农区尚缺 {r.FarmDemand - farmFree:N0} 份燃油。";
        string yinglongBody = w.Day < r.SowDay && farm.Held > 0
            ? $"[依据] 农区实存 {farm.Fuel:N0} 份，预留 {farm.Held:N0} 份，播种只能使用自由库存。"
            : w.Plan.ExtraGrain > 0
            ? $"[质疑] 当前计划在发车首日加运 {w.Plan.ExtraGrain:N0} 份粮食，将挤占主干油车导致春耕延期！"
            : $"[依据] 仓内粮食合计 {w.Stocks.Sum(s => s.Grain):N0} 份。油车到站当晚入库、次晨可用，切记留出过夜缓冲。";

        int newsCount = ScenarioEvents.BuildNewsFeed(session).Length;
        string baizeHead = $"已记录 {session.Checkpoints.Count} 个历史回溯节点与 {newsCount} 份局内简报。";
        string baizeBody = $"[档案] 当前位于「{session.BranchLabel}」（指令序号 #{session.Sequence}）。每一笔预留、到货与外电均可按日回查，随时可从关键节点前另开分支。";

        return
        [
            new(0, "麒麟", "国家协调委员会主席", "统筹", qMood, qCol, qilinHead, qilinBody, $"满意度 {w.Satisfaction:F2}", "进入正式审议 →", ThemeTokens.Gold),
            new(1, "精卫", "工业建设主管", "工业", jMood, jCol, jingweiHead, jingweiBody, $"工业品 {factory.Goods:N0}", "核对载量与电网 →", new Color("e59b5c")),
            new(2, "青鸟", "外交事务主管", "外交", cMood, cCol, qingniaoHead, qingniaoBody, $"信任 {w.Trust} / 危机 {w.Crisis}", "查外电与合同 →", new Color("74c3d4")),
            new(3, "白虎", "国防事务主管", "国防", bMood, bCol, baihuHead, baihuBody, w.FleetBusyThrough >= w.Day ? "舰队忙碌" : "舰队待命", "核对舰队档期 →", new Color("9ab2cc")),
            new(4, "应龙", "农业与民生主管", "民生", yMood, yCol, yinglongHead, yinglongBody, w.Day >= r.SowDay ? $"春耕 {100 * w.Planted / r.FarmDemand}%" : $"农区可用 {farmFree:N0}", "查看《两列油车》→", ThemeTokens.Mint),
            new(5, "白泽", "科研教育主管 · 档案", "档案", zMood, zCol, baizeHead, baizeBody, $"{session.Checkpoints.Count} 个节点", "打开收件箱与年表 →", new Color("e6d8ad"))
        ];
    }

    public static int SuggestMinisterIndex(CampaignSession session)
    {
        var w = session.World;
        var r = session.Scenario.Rules;
        if ((w.Latest?.FuelGap ?? 0) > 0) return 0;
        if (w.Crisis >= r.CrisisThreshold) return 2;
        if (w.Day < 7) return 2;
        if (w.Day < r.ContractDay) return 1;
        if (w.Day < r.SailDay) return 3;
        if (w.Day < r.SowDay) return 4;
        if (w.Complete) return 5;
        return 1;
    }

    public void SetTab(CabinetTab target, string? proposalId = null)
    {
        tab = target;
        if (proposalId != null) selectedProposalId = proposalId;
        RefreshVisuals();
    }

    private void Build()
    {
        var bg = new Panel { Position = Vector2.Zero, Size = Size };
        bg.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f6"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));
        AddChild(bg);

        ThemeTokens.MakeLabel(this, "国家协调委员会  /  神兽内阁", 28, 16, 300, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "内阁议事厅", 28, 36, 220, 34, 26, ThemeTokens.PaperLight, font);

        tabBriefing = ThemeTokens.MakeButton(this, "晨会咨询（六席）", 272, 28, 152, 36, 13, font, () => SetTab(CabinetTab.Briefing));
        tabDelib = ThemeTokens.MakeButton(this, "正式审议（五席表决）", 434, 28, 174, 36, 13, font, () => SetTab(CabinetTab.Deliberation));
        tabLore = ThemeTokens.MakeButton(this, "议事录与时代百科", 618, 28, 156, 36, 13, font, () => SetTab(CabinetTab.Lore));
        ThemeTokens.MakeButton(this, "关闭", 1018, 26, 78, 36, 14, font, () => CloseRequested?.Invoke());

        BuildBriefingPane();
        BuildDeliberationPane();
        BuildLorePane();
    }

    private void BuildLorePane()
    {
        lorePane = new Control { Position = Vector2.Zero, Size = Size, Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(lorePane);

        // Left: Live Six-Beast Roundtable Debate script
        var leftCard = new Panel { Position = new(28, 86), Size = new(540, 540) };
        leftCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 10));
        lorePane.AddChild(leftCard);

        ThemeTokens.MakeLabel(leftCard, "内阁圆桌实录 · 随当前局势动态生成", 18, 12, 360, 18, 11, ThemeTokens.Vermilion, font);
        debateTitleLbl = ThemeTokens.MakeLabel(leftCard, "", 18, 30, 504, 30, 22, ThemeTokens.PaperInk, font);
        debateSettingLbl = ThemeTokens.MakeLabel(leftCard, "", 18, 60, 504, 18, 11, ThemeTokens.PaperMuted, font);
        leftCard.AddChild(new ColorRect { Position = new(18, 84), Size = new(504, 1), Color = ThemeTokens.PaperRule, MouseFilter = MouseFilterEnum.Ignore });

        var dScroll = new ScrollContainer { Position = new(18, 94), Size = new(504, 430) };
        leftCard.AddChild(dScroll);
        debateBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        debateBox.AddThemeConstantOverride("separation", 12);
        dScroll.AddChild(debateBox);

        // Right: Worldbuilding Codex with category filters
        var rightCard = new Panel { Position = new(584, 86), Size = new(512, 540) };
        rightCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        lorePane.AddChild(rightCard);

        ThemeTokens.MakeLabel(rightCard, "《潮汐 1936》世界观与时代设定档案", 16, 12, 360, 20, 13, ThemeTokens.GoldBright, font);
        string[] cats = ["全部", "穿越边界", "神兽内阁", "代差图鉴", "列强棋局"];
        for (int i = 0; i < cats.Length; i++)
        {
            string cat = cats[i];
            var cb = ThemeTokens.MakeButton(rightCard, cat, 16 + i * 96, 38, 88, 26, 11, font, () =>
            {
                activeCodexCat = cat;
                RefreshLorePane();
            });
            codexCatBtns.Add((cat, cb));
        }
        rightCard.AddChild(new ColorRect { Position = new(16, 72), Size = new(480, 1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });

        var cScroll = new ScrollContainer { Position = new(16, 82), Size = new(480, 444) };
        rightCard.AddChild(cScroll);
        codexBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        codexBox.AddThemeConstantOverride("separation", 8);
        cScroll.AddChild(codexBox);
    }

    private void RefreshLorePane()
    {
        foreach (var child in debateBox.GetChildren()) child.QueueFree();
        if (boundSession != null)
        {
            var scene = NarrativeLore.BuildCabinetDebate(boundSession);
            debateTitleLbl.Text = scene.Title;
            debateSettingLbl.Text = scene.Setting;
            foreach (var ln in scene.Lines)
            {
                var row = new Panel { CustomMinimumSize = new(484, 92) };
                row.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("faf3e2"), ThemeTokens.PaperBorder, 5, 1));
                debateBox.AddChild(row);

                var face = new CirclePortrait { Position = new(12, 16), Size = new(56, 56), RimColor = ThemeTokens.Brass, RimWidth = 1.8f };
                face.SetTexture(portraits[Math.Clamp(ln.AdvisorIndex, 0, portraits.Length - 1)]);
                row.AddChild(face);

                ThemeTokens.MakeLabel(row, $"{ln.Name}  ·  {ln.Role}", 80, 8, 280, 20, 12, ThemeTokens.PaperInk, font);
                if (!string.IsNullOrEmpty(ln.DataTag))
                {
                    ThemeTokens.MakeLabel(row, ln.DataTag, 350, 8, 122, 20, 10, ThemeTokens.Vermilion, font, HorizontalAlignment.Right);
                }
                ThemeTokens.MakeLabel(row, $"“{ln.Line}”", 80, 30, 392, 54, 12, new Color("2a4242"), font,
                    HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
            }
        }

        foreach (var (cat, btn) in codexCatBtns)
            ThemeTokens.StyleButton(btn, cat == activeCodexCat);

        foreach (var child in codexBox.GetChildren()) child.QueueFree();
        var items = activeCodexCat == "全部"
            ? NarrativeLore.WorldCodexEntries
            : NarrativeLore.WorldCodexEntries.Where(e => e.Category == activeCodexCat).ToArray();
        foreach (var e in items)
        {
            var card = new Panel { CustomMinimumSize = new(460, 78) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("12343a"), new Color("d7b06b40"), 5, 1));
            codexBox.AddChild(card);

            ThemeTokens.MakeLabel(card, e.Title, 12, 6, 330, 20, 13, ThemeTokens.GoldBright, font);
            ThemeTokens.MakeLabel(card, $"{e.Category} · {e.Tag}", 320, 7, 128, 18, 10, ThemeTokens.Mint, font, HorizontalAlignment.Right);
            ThemeTokens.MakeLabel(card, e.Summary, 12, 28, 436, 44, 11, ThemeTokens.Foreground, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        }
    }

    private void BuildBriefingPane()
    {
        briefingPane = new Control { Position = Vector2.Zero, Size = Size, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(briefingPane);

        for (int i = 0; i < 6; i++)
        {
            int idx = i;
            int x = 28 + i * 181;
            int y = 88;

            var card = new Panel { Position = new(x, y), Size = new(163, 250), MouseFilter = MouseFilterEnum.Ignore };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.InkCard, ThemeTokens.BrassLine, 6, 1, 8));
            briefingPane.AddChild(card);

            var clipFrame = new Control { Position = new(x + 6, y + 6), Size = new(151, 151), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
            briefingPane.AddChild(clipFrame);
            clipFrame.AddChild(new FramedPortrait(portraits[i]) { Position = Vector2.Zero, Size = new(151, 151) });

            // Dynamic mood pill on top-right of portrait
            var moodBg = new Panel { Position = new(x + 108, y + 12), Size = new(44, 20), MouseFilter = MouseFilterEnum.Ignore };
            moodBg.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("091e22dc"), ThemeTokens.BrassLine, 4, 1));
            briefingPane.AddChild(moodBg);
            cardMoods.Add(ThemeTokens.MakeLabel(moodBg, "常态", 0, 0, 44, 20, 10, ThemeTokens.Gold, font, HorizontalAlignment.Center));

            cardNames.Add(ThemeTokens.MakeLabel(briefingPane, "", x + 8, y + 162, 147, 26, 19, ThemeTokens.GoldBright, font, HorizontalAlignment.Center));
            cardRoles.Add(ThemeTokens.MakeLabel(briefingPane, "", x + 8, y + 188, 147, 20, 11, ThemeTokens.Dim, font, HorizontalAlignment.Center));
            cardTags.Add(ThemeTokens.MakeLabel(briefingPane, "", x + 10, y + 214, 143, 24, 12, ThemeTokens.Mint, font, HorizontalAlignment.Center));

            var ring = new Panel { Position = new(x - 2, y - 2), Size = new(167, 254), MouseFilter = MouseFilterEnum.Ignore };
            ring.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, ThemeTokens.GoldBright, 7, 3));
            ring.Visible = i == selectedMinister;
            briefingPane.AddChild(ring);
            activeRings.Add(ring);

            var btn = new Button
            {
                Text = "",
                Position = new(x, y),
                Size = new(163, 250),
                Flat = true,
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            btn.Pressed += () => { selectedMinister = idx; RefreshVisuals(); };
            briefingPane.AddChild(btn);
        }

        // Archival parchment briefing sheet
        var memo = new Panel { Position = new(28, 364), Size = new(1068, 260) };
        memo.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 12));
        briefingPane.AddChild(memo);

        var sealBox = new Panel { Position = new(26, 48), Size = new(96, 62), MouseFilter = MouseFilterEnum.Ignore };
        sealBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, ThemeTokens.Vermilion, 4, 3));
        memo.AddChild(sealBox);
        stampLabel = ThemeTokens.MakeLabel(memo, "民生", 26, 48, 96, 62, 26, ThemeTokens.Vermilion, font, HorizontalAlignment.Center);
        ThemeTokens.MakeLabel(memo, "内阁会报摘录", 18, 128, 114, 24, 13, ThemeTokens.PaperMuted, font, HorizontalAlignment.Center);
        ThemeTokens.MakeLabel(memo, "一九三六年", 18, 154, 114, 22, 13, ThemeTokens.PaperMuted, font, HorizontalAlignment.Center);

        memo.AddChild(new ColorRect { Position = new(152, 28), Size = new(1, 204), Color = ThemeTokens.PaperRule, MouseFilter = MouseFilterEnum.Ignore });

        ministerTitle = ThemeTokens.MakeLabel(memo, "", 182, 32, 540, 24, 14, ThemeTokens.PaperMuted, font);
        quoteHeading = ThemeTokens.MakeLabel(memo, "", 182, 64, 560, 40, 22, ThemeTokens.PaperInk, font);
        quoteBody = ThemeTokens.MakeLabel(memo, "", 182, 114, 558, 114, 15, new Color("354846"), font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        memo.AddChild(new ColorRect { Position = new(764, 28), Size = new(1, 204), Color = ThemeTokens.PaperRule, MouseFilter = MouseFilterEnum.Ignore });

        ThemeTokens.MakeLabel(memo, "关 键 实 证", 792, 38, 240, 22, 13, ThemeTokens.PaperMuted, font);
        issueTitle = ThemeTokens.MakeLabel(memo, "", 792, 68, 246, 36, 21, ThemeTokens.PaperInk, font);
        issueMeta = ThemeTokens.MakeLabel(memo, "", 792, 108, 246, 48, 13, ThemeTokens.PaperMuted, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        actionButton = ThemeTokens.MakeButton(memo, "前往调度比较 →", 792, 174, 246, 44, 14, font, OnMinisterAction, active: true, onPaper: true);
    }

    private void BuildDeliberationPane()
    {
        delibPane = new Control { Position = Vector2.Zero, Size = Size, Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(delibPane);

        // Proposal selector strip
        string[] propIds = ["prop_port", "prop_rail", "prop_escort", "prop_sowing_full", "prop_grain_first"];
        string[] propShort = ["油港扩建合同", "铁路电气化改造", "舰队全程护航", "全额春耕直达", "首日加运1000粮"];
        for (int i = 0; i < propIds.Length; i++)
        {
            string pid = propIds[i];
            string shortLabel = propShort[i];
            var btn = ThemeTokens.MakeButton(delibPane, shortLabel, 28 + i * 216, 86, 204, 36, 13, font, () =>
            {
                selectedProposalId = pid;
                RefreshDeliberation();
            });
            proposalBtns.Add((pid, shortLabel, btn));
        }

        // Qilin Chair Banner (non-voting chair per GDD 09 §7.4)
        var chairCard = new Panel { Position = new(28, 134), Size = new(1068, 86) };
        chairCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.Brass, 6, 1));
        delibPane.AddChild(chairCard);

        var qilinAvatar = new CirclePortrait { Position = new(16, 13), Size = new(60, 60), RimColor = ThemeTokens.GoldBright, RimWidth = 2.0f };
        qilinAvatar.SetTexture(portraits[0]);
        chairCard.AddChild(qilinAvatar);

        ThemeTokens.MakeLabel(chairCard, "麒麟  ·  主持审议（不计入五席表决票数）", 92, 10, 420, 20, 12, ThemeTokens.Gold, font);
        chairHeadline = ThemeTokens.MakeLabel(chairCard, "", 92, 32, 954, 24, 15, ThemeTokens.PaperLight, font);
        chairSplit = ThemeTokens.MakeLabel(chairCard, "", 92, 58, 954, 20, 12, ThemeTokens.Mint, font);

        // 5 Voting Ministers Row (Jingwei, Qingniao, Baihu, Yinglong, Baize)
        for (int i = 0; i < 5; i++)
        {
            int x = 28 + i * 216;
            int y = 234;
            var card = new Panel { Position = new(x, y), Size = new(204, 242) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.InkCard, ThemeTokens.BrassLine, 6, 1, 8));
            delibPane.AddChild(card);

            var av = new CirclePortrait { Position = new(14, 14), Size = new(56, 56), RimColor = ThemeTokens.Brass, RimWidth = 1.8f };
            av.SetTexture(portraits[i + 1]);
            card.AddChild(av);

            string[] mNames = ["精卫", "青鸟", "白虎", "应龙", "白泽"];
            string[] mRoles = ["工业建设", "外交事务", "国防事务", "农业民生", "科研档案"];
            ThemeTokens.MakeLabel(card, mNames[i], 80, 14, 110, 24, 17, ThemeTokens.PaperLight, font);
            ThemeTokens.MakeLabel(card, mRoles[i], 80, 38, 110, 18, 11, ThemeTokens.Dim, font);

            var stance = ThemeTokens.MakeLabel(card, "赞成", 14, 82, 176, 28, 14, ThemeTokens.Mint, font, HorizontalAlignment.Center);
            card.AddChild(new ColorRect { Position = new(14, 114), Size = new(176, 1), Color = ThemeTokens.BrassLine });
            var reason = ThemeTokens.MakeLabel(card, "", 14, 122, 176, 86, 12, ThemeTokens.Foreground, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
            var tag = ThemeTokens.MakeLabel(card, "", 14, 212, 176, 20, 11, ThemeTokens.Gold, font, HorizontalAlignment.Center);

            voteCards.Add((card, stance, reason, tag));
        }

        // Bottom Archival Resolution Bar (Tally + Hard Conflict Gate + Enact button)
        var resBar = new Panel { Position = new(28, 492), Size = new(1068, 132) };
        resBar.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 10));
        delibPane.AddChild(resBar);

        tallyLabel = ThemeTokens.MakeLabel(resBar, "", 24, 16, 680, 32, 20, ThemeTokens.PaperInk, font);
        conflictLabel = ThemeTokens.MakeLabel(resBar, "", 24, 56, 690, 62, 13, ThemeTokens.Vermilion, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        enactBtn = ThemeTokens.MakeButton(resBar, "按审议决议颁布 →", 748, 42, 294, 48, 15, font, OnEnactClicked, active: true, onPaper: true);
    }

    private void OnMinisterAction()
    {
        switch (selectedMinister)
        {
            case 0: SetTab(CabinetTab.Deliberation); break;
            case 4: OpenTimetableRequested?.Invoke(); break;
            case 5: OpenInboxRequested?.Invoke(); break;
            default: OpenDispatchRequested?.Invoke(); break;
        }
    }

    private void OnEnactClicked()
    {
        if (boundSession == null) return;
        var delib = ScenarioEvents.Deliberate(boundSession, selectedProposalId);
        if (!delib.CanSubmit || delib.Command == null) return;
        ProposalEnactRequested?.Invoke(delib.ProposalId, delib.Title, delib.Command);
    }

    public void Bind(CampaignSession session)
    {
        boundSession = session;
        profiles = BuildLiveProfiles(session);
        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        ThemeTokens.StyleButton(tabBriefing, tab == CabinetTab.Briefing);
        ThemeTokens.StyleButton(tabDelib, tab == CabinetTab.Deliberation);
        ThemeTokens.StyleButton(tabLore, tab == CabinetTab.Lore);
        briefingPane.Visible = tab == CabinetTab.Briefing;
        delibPane.Visible = tab == CabinetTab.Deliberation;
        lorePane.Visible = tab == CabinetTab.Lore;

        if (profiles.Length == 6 && briefingPane.Visible)
        {
            for (int i = 0; i < 6; i++)
            {
                var p = profiles[i];
                bool chosen = i == selectedMinister;
                activeRings[i].Visible = chosen;
                cardNames[i].Text = p.Name;
                cardNames[i].AddThemeColorOverride("font_color", chosen ? ThemeTokens.GoldBright : ThemeTokens.PaperLight);
                cardRoles[i].Text = p.Title;
                cardTags[i].Text = p.MetricTag;
                cardTags[i].AddThemeColorOverride("font_color", p.Accent);
                cardMoods[i].Text = p.Mood;
                cardMoods[i].AddThemeColorOverride("font_color", p.MoodColor);
            }

            var cur = profiles[Math.Clamp(selectedMinister, 0, 5)];
            stampLabel.Text = cur.Stamp;
            ministerTitle.Text = $"{cur.Name}  ·  {cur.Title}  ·  [{cur.Mood}]";
            quoteHeading.Text = cur.Headline;
            quoteBody.Text = cur.Detail;
            issueTitle.Text = cur.MetricTag;
            issueMeta.Text = $"由 {cur.Name} 结合本局实际库存、合同与历史记录核验生成。";
            actionButton.Text = cur.ActionLabel;
        }

        if (delibPane.Visible && boundSession != null)
            RefreshDeliberation();

        if (lorePane.Visible && boundSession != null)
            RefreshLorePane();
    }

    private void RefreshDeliberation()
    {
        if (boundSession == null) return;
        foreach (var (id, shortLabel, btn) in proposalBtns)
        {
            bool activeProp = ScenarioEvents.IsProposalActive(boundSession, id);
            btn.Text = activeProp ? $"{shortLabel} ✓" : shortLabel;
            ThemeTokens.StyleButton(btn, id == selectedProposalId);
        }

        var delib = ScenarioEvents.Deliberate(boundSession, selectedProposalId);
        chairHeadline.Text = delib.ChairSummary;
        chairSplit.Text = delib.SplitSuggestion;

        for (int i = 0; i < Math.Min(5, delib.Votes.Length); i++)
        {
            var v = delib.Votes[i];
            var (card, stanceLbl, reasonLbl, tagLbl) = voteCards[i];
            (string stText, Color stCol, Color borderCol) = v.Stance switch
            {
                VoteStance.Support => ("✓  赞成", ThemeTokens.Mint, new Color("8adab966")),
                VoteStance.Reserve => ("○  保留", ThemeTokens.Amber, new Color("f0b76566")),
                VoteStance.Oppose => ("×  反对", ThemeTokens.Alert, new Color("ef7e6288")),
                _ => ("!  硬冲突否决", ThemeTokens.Alert, ThemeTokens.Alert)
            };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.InkCard, borderCol, 6, v.Stance == VoteStance.HardBlock ? 2 : 1, 8));
            stanceLbl.Text = stText;
            stanceLbl.AddThemeColorOverride("font_color", stCol);
            reasonLbl.Text = v.Reason;
            tagLbl.Text = $"[依据] {v.EvidenceTag}";
        }

        bool dispatched = boundSession.World.Day >= delib.ExecutionDay;
        bool executed = delib.AlreadyActive && dispatched;
        bool currentPlan = delib.AlreadyActive && delib.HardConflicts.Length == 0;
        string statusWord = executed ? $"已过第 {delib.ExecutionDay} 日执行窗口"
            : delib.HardConflicts.Length > 0 ? "存在硬冲突，不能颁布"
            : currentPlan ? $"当前预案（第 {delib.ExecutionDay} 日执行）"
            : delib.SupportCount >= delib.RequiredVotes ? "审议通过，可正式颁布" : "赞成票未达 3 票，建议暂缓或改议";
        tallyLabel.Text = $"表决统计：赞成 {delib.SupportCount} / 5（需 ≥ {delib.RequiredVotes} 票）  ·  {statusWord}";

        if (executed)
        {
            conflictLabel.Text = $"第 {delib.ExecutionDay} 日执行窗口已关闭。实际完成量以日账为准，不可追改。";
            conflictLabel.AddThemeColorOverride("font_color", new Color("1f6b56"));
        }
        else if (currentPlan)
        {
            conflictLabel.Text = $"该决议已是当前生效预案（将于第 {delib.ExecutionDay} 日正式执行，无需重复颁布；截止前如需改判，可切换其他方案重新审议）。";
            conflictLabel.AddThemeColorOverride("font_color", new Color("1f6b56"));
        }
        else if (delib.HardConflicts.Length > 0)
        {
            conflictLabel.Text = "硬冲突阻断项：" + string.Join("；", delib.HardConflicts);
            conflictLabel.AddThemeColorOverride("font_color", ThemeTokens.Vermilion);
        }
        else if (delib.SupportCount < delib.RequiredVotes)
        {
            conflictLabel.Text = "多数主管提出异议，请先在调度工作台核验影响或参考麒麟拆解建议。";
            conflictLabel.AddThemeColorOverride("font_color", new Color("855320"));
        }
        else
        {
            conflictLabel.Text = $"五席权限、库存与时间窗核验无硬冲突，颁布后将替换当前对应预案（第 {delib.ExecutionDay} 日前仍可改议）。";
            conflictLabel.AddThemeColorOverride("font_color", new Color("1f6b56"));
        }

        ThemeTokens.StyleButton(enactBtn, active: true, onPaper: true);
        if (currentPlan || executed)
        {
            enactBtn.AddThemeStyleboxOverride("disabled", ThemeTokens.MakeButtonBox(new Color("dcebe3"), new Color("1f6b5688"), 4, 1));
            enactBtn.AddThemeColorOverride("font_disabled_color", new Color("1f6b56"));
        }
        enactBtn.Disabled = !delib.CanSubmit;
        enactBtn.Text = executed
            ? "执行窗口已关闭"
            : currentPlan
                ? "已采纳 · 当前生效 ✓"
                : delib.CanEnact
                    ? $"颁布：{delib.Title} →"
                    : delib.HardConflicts.Length > 0 ? "硬冲突阻断，不可颁布" : "赞成票不足 (需≥3票)";
    }
}

internal sealed partial class FramedPortrait(Texture2D texture) : Control
{
    public override void _Draw()
    {
        DrawTextureRect(texture, new Rect2(Vector2.Zero, Size), false);
    }
}
