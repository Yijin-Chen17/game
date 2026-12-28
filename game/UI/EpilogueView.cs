using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Day 90 Qilin Epilogue Review (GDD 01 §6.3, GDD 09 §9.3).
/// Displays fact-grounded headline, dual primary objectives, causal findings,
/// April promise separation, Baize retry-from-checkpoint branch trigger, and 90-day chronicle.
/// </summary>
public sealed partial class EpilogueView : Control
{
    private readonly Font font;
    private readonly ImageTexture[] portraits;
    private EpilogueReport? report;

    private Label headlineLabel = null!, verdictLabel = null!;
    private Panel verdictBox = null!;
    private readonly List<Label> kpiVals = [];
    private Label findingsLabel = null!, legacyLabel = null!, promiseLabel = null!, baizeText = null!;
    private Button retryBranchBtn = null!, compareParent = null!;
    private Label findingsTitle = null!;
    private readonly Label[,] comparison = new Label[6, 4];
    private bool comparing;
    public Func<CampaignSession, SeasonBranchReview>? ReadParent { get; set; }
    private Control chronicleList = null!;
    private Label auditDetailLabel = null!;
    private CampaignSession? boundSession;

    public event Action<int, string>? RetryBranchRequested;
    public event Action? ContinueGrandCampaignRequested;
    public event Action? SaveEpilogueRequested;
    public event Action? RestartRequested;
    public event Action? CloseRequested;

    public EpilogueReport? CurrentReport => report;

    public EpilogueView(Font font, ImageTexture[] portraits)
    {
        this.font = font;
        this.portraits = portraits;
        SetAnchorsPreset(LayoutPreset.FullRect);
        ZIndex = 56;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        Build();
    }

    private void Build()
    {
        AddChild(new ColorRect
        {
            Position = Vector2.Zero,
            Size = new(1600, 900),
            Color = new Color("031418c8"),
            MouseFilter = MouseFilterEnum.Stop
        });

        var frame = new Panel { Position = new(220, 108), Size = new(1160, 678) };
        frame.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024fa"), ThemeTokens.Gold, 8, 2, 24, new(0, 10)));
        AddChild(frame);

        // Header: Qilin chairing epilogue + dynamic newspaper headline
        var qilinPortrait = new CirclePortrait { Position = new(24, 18), Size = new(74, 74), RimColor = ThemeTokens.GoldBright, RimWidth = 2.2f };
        qilinPortrait.SetTexture(portraits[0]);
        frame.AddChild(qilinPortrait);

        ThemeTokens.MakeLabel(frame, "麒麟主持  ·  《第一封回电》首季执政复盘（1936.01.01 — 1936.03.30）", 114, 16, 760, 22, 13, ThemeTokens.Gold, font);
        headlineLabel = ThemeTokens.MakeLabel(frame, "", 114, 42, 820, 44, 24, ThemeTokens.PaperLight, font);

        verdictBox = new Panel { Position = new(966, 22), Size = new(124, 44) };
        verdictBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, ThemeTokens.Mint, 5, 2));
        frame.AddChild(verdictBox);
        verdictLabel = ThemeTokens.MakeLabel(verdictBox, "", 0, 0, 124, 44, 18, ThemeTokens.Mint, font, HorizontalAlignment.Center);

        ThemeTokens.MakeButton(frame, "×", 1106, 22, 34, 34, 18, font, () => { Visible = false; CloseRequested?.Invoke(); });

        // 4 KPI summary cards
        string[] kpiTitles = ["基础供应达标", "春耕播种保障", "期末港口余油", "终局民生满意度"];
        for (int i = 0; i < 4; i++)
        {
            int x = 24 + i * 282;
            var card = new Panel { Position = new(x, 106), Size = new(266, 68) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.BrassLine, 6, 1));
            frame.AddChild(card);
            ThemeTokens.MakeLabel(card, kpiTitles[i], 16, 8, 234, 18, 12, ThemeTokens.Dim, font);
            kpiVals.Add(ThemeTokens.MakeLabel(card, "", 16, 30, 234, 30, 22, ThemeTokens.GoldBright, font));
        }

        // Left archival parchment sheet: causal trace + legacy + Baize retry
        var leftSheet = new Panel { Position = new(24, 190), Size = new(610, 418) };
        leftSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 10));
        frame.AddChild(leftSheet);

        findingsTitle = ThemeTokens.MakeLabel(leftSheet, "因果追溯与关键核验", 22, 14, 364, 24, 16, ThemeTokens.PaperInk, font);
        compareParent = ThemeTokens.MakeButton(leftSheet, "", 390, 9, 198, 28, 12, font, ToggleParent, onPaper: true);
        compareParent.Name = "CompareParent";
        compareParent.TooltipText = "只读分支时保存的原局。比较首季同日实绩，差额为本分支减原局，无法据此归因于单项决策。";
        for (int i = 0; i < 6; i++)
        for (int j = 0; j < 4; j++)
        {
            var cell = ThemeTokens.MakeLabel(leftSheet, "", 22 + j * 144, 48 + i * 24, 134, 22, i == 0 ? 12 : 14,
                i == 0 ? ThemeTokens.PaperMuted : j == 3 ? new Color("175c4c") : ThemeTokens.PaperInk,
                font, j == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right);
            cell.Name = $"SeasonCompare{i}_{j}";
            comparison[i,j] = cell;
        }
        leftSheet.AddChild(new ColorRect { Position = new(22, 42), Size = new(566, 1), Color = ThemeTokens.PaperRule });

        findingsLabel = ThemeTokens.MakeLabel(leftSheet, "", 22, 50, 566, 144, 13, new Color("253f40"), font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        leftSheet.AddChild(new ColorRect { Position = new(22, 198), Size = new(566, 1), Color = ThemeTokens.PaperRule });
        ThemeTokens.MakeLabel(leftSheet, "带入下季的现实遗产与远期承诺", 22, 206, 320, 20, 12, new Color("7d5b2d"), font);
        legacyLabel = ThemeTokens.MakeLabel(leftSheet, "", 22, 228, 566, 46, 12, ThemeTokens.PaperInk, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        promiseLabel = ThemeTokens.MakeLabel(leftSheet, "", 22, 274, 566, 34, 11, ThemeTokens.Vermilion, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        // Baize retry box inside parchment
        var baizeCard = new Panel { Position = new(18, 314), Size = new(574, 90) };
        baizeCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("e8dec4"), ThemeTokens.PaperBorder, 5, 1));
        leftSheet.AddChild(baizeCard);

        var baizeAvatar = new CirclePortrait { Position = new(12, 16), Size = new(56, 56), RimColor = ThemeTokens.Brass, RimWidth = 2.0f };
        baizeAvatar.SetTexture(portraits[5]);
        baizeCard.AddChild(baizeAvatar);

        baizeText = ThemeTokens.MakeLabel(baizeCard, "", 80, 10, 314, 70, 12, ThemeTokens.PaperInk, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
        retryBranchBtn = ThemeTokens.MakeButton(baizeCard, "从该节点开分支 →", 402, 24, 160, 42, 12, font, () =>
        {
            if (report?.RecommendedRetryDay is int day)
            {
                string lbl = report.RecommendedRetryLabel;
                Visible = false;
                RetryBranchRequested?.Invoke(day, lbl);
            }
        }, active: true, onPaper: true);

        // Right chronicle card + interactive click-to-audit day ledger strip (GDD 01 §6.3)
        var rightCard = new Panel { Position = new(652, 190), Size = new(484, 418) };
        rightCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        frame.AddChild(rightCard);

        ThemeTokens.MakeLabel(rightCard, "90 日大事记与决策年表（点击条目核查当日账本）", 18, 14, 448, 24, 14, ThemeTokens.GoldBright, font);
        rightCard.AddChild(new ColorRect { Position = new(18, 42), Size = new(448, 1), Color = ThemeTokens.BrassLine });
        var chronScroll = new ScrollContainer { Position = new(14, 48), Size = new(456, 304) };
        rightCard.AddChild(chronScroll);
        var chronVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        chronVBox.AddThemeConstantOverride("separation", 5);
        chronScroll.AddChild(chronVBox);
        chronicleList = chronVBox;

        var auditBox = new Panel { Position = new(14, 358), Size = new(456, 50) };
        auditBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("091e22"), ThemeTokens.BrassLine, 4, 1));
        rightCard.AddChild(auditBox);
        auditDetailLabel = ThemeTokens.MakeLabel(auditBox, "点击上方任一事件条目，可即时核查该日库存、缺口与回溯节点。", 10, 4, 436, 42, 11, ThemeTokens.Mint, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        // Footer controls
        ThemeTokens.MakeButton(frame, "返回当前地图查账", 24, 622, 174, 38, 13, font, () => { Visible = false; CloseRequested?.Invoke(); });
        ThemeTokens.MakeButton(frame, "保存复盘档案", 210, 622, 146, 38, 13, font, () => SaveEpilogueRequested?.Invoke());
        ThemeTokens.MakeButton(frame, "转入 1936–1949 大战略续局 →", 666, 622, 274, 38, 14, font, () => { Visible = false; ContinueGrandCampaignRequested?.Invoke(); }, primary: true);
        ThemeTokens.MakeButton(frame, "开启新一局试玩", 956, 622, 180, 38, 13, font, () => { Visible = false; RestartRequested?.Invoke(); });
    }

    private void ToggleParent()
    {
        if (boundSession == null || report == null || ReadParent == null) return;
        ShowParent(comparing ? null : ReadParent(boundSession));
    }

    private void ShowParent(SeasonBranchReview? review)
    {
        comparing = review != null;
        var parent = review?.Parent;
        foreach (var cell in comparison) cell.Visible = parent != null;
        findingsLabel.Visible = parent == null;
        findingsLabel.Text = review?.Status ?? string.Join("\n\n", report!.CausalFindings);
        findingsTitle.Text = comparing ? $"白泽对照   ·   D{report!.TotalDays} 结算" : "因果追溯与关键核验";
        compareParent.Text = comparing ? "返回因果追溯" : "与原局比较";
        if (parent == null || report == null || boundSession == null) return;
        void Row(int index, string name, string left, string right, string delta)
        {
            comparison[index, 0].Text = name;
            comparison[index, 1].Text = left;
            comparison[index, 2].Text = right;
            comparison[index, 3].Text = delta;
        }
        static string Diff(int? amount) => amount?.ToString("+#,0;-#,0;0") ?? "—";
        Row(0, boundSession.ForkDay is int d ? $"D{d} 分支" : "首季实绩",
            $"原局 #{boundSession.ParentBranchId}", $"本局 #{boundSession.BranchId}", "本局 − 原局");
        Row(1, "保供达标天数", parent.SuppliedDays?.ToString() ?? "缺记录", report.SuppliedDays?.ToString() ?? "缺记录",
            Diff(report.SuppliedDays - parent.SuppliedDays));
        Row(2, "累计缺油", $"{parent.TotalFuelGap:N0}", $"{report.TotalFuelGap:N0}", Diff(report.TotalFuelGap - parent.TotalFuelGap));
        Row(3, "春耕保障", $"{parent.SowingPercent}%", $"{report.SowingPercent}%", Diff(report.SowingPercent - parent.SowingPercent) + " 个百分点");
        Row(4, "港口余油", $"{parent.EndPortFuel:N0}", $"{report.EndPortFuel:N0}", Diff(report.EndPortFuel - parent.EndPortFuel));
        Row(5, "满意度", $"{parent.FinalSatisfaction:F2}", $"{report.FinalSatisfaction:F2}",
            (report.FinalSatisfaction - parent.FinalSatisfaction).ToString("+0.00;-0.00;0.00"));
    }

    public void Open(EpilogueReport ep, CampaignSession? session = null)
    {
        report = ep;
        boundSession = session;
        headlineLabel.Text = ep.Headline;
        verdictLabel.Text = ep.VerdictStamp;
        Color vc = ep.Won ? ThemeTokens.Mint : ThemeTokens.Alert;
        verdictLabel.AddThemeColorOverride("font_color", vc);
        verdictBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, vc, 5, 2));

        kpiVals[0].Name = "SeasonSupplyDays";
        kpiVals[0].Text = ep.SuppliedDays is int supplied ? $"{supplied} / {ep.TotalDays} 天" : "旧档缺少天数";
        kpiVals[0].AddThemeColorOverride("font_color", ep.FirstSupplyGapDay == 0 ? ThemeTokens.Mint : ThemeTokens.Alert);
        kpiVals[1].Text = $"{ep.SowingPercent}% ({ep.PlantedFuel:N0})";
        kpiVals[1].AddThemeColorOverride("font_color", ep.SowingPercent == 100 ? ThemeTokens.Mint : ThemeTokens.Alert);
        kpiVals[2].Text = $"{ep.EndPortFuel:N0} 份";
        kpiVals[3].Text = $"{ep.FinalSatisfaction:F2}";

        compareParent.Visible = ReadParent != null && session is { ParentBranchId: not null, InContinuation: false };
        ShowParent(null);
        legacyLabel.Text = ep.LegacyCarryOvers.Length > 0
            ? "• " + string.Join("   ·   ", ep.LegacyCarryOvers)
            : "本季无额外基建遗留。";
        promiseLabel.Text = ep.PromisedFutureNote ?? "本季无跨季待交海外船期承诺。";

        baizeText.Text = ep.BaizeAdvice;
        retryBranchBtn.Disabled = ep.RecommendedRetryDay == null;
        retryBranchBtn.Text = ep.RecommendedRetryDay is int d ? $"从 D{d} 开分支 →" : "暂无回溯节点";

        auditDetailLabel.Name = "ChronicleLedger";
        foreach (var child in chronicleList.GetChildren())
        {
            chronicleList.RemoveChild(child);
            child.QueueFree();
        }
        var scroll = chronicleList.GetParent<ScrollContainer>();
        scroll.ScrollVertical = 0;
        var focus = ep.FirstSupplyGapDay != 0 ? Array.Find(ep.Chronicle, c => c.Day == ep.FirstSupplyGapDay && c.Category == "预警")
            : Array.Find(ep.Chronicle, c => c.IsWarning && c.Category == "调度") ?? Array.Find(ep.Chronicle, c => c.IsWarning);
        for (int i = 0; i < ep.Chronicle.Length; i++)
        {
            var entry = ep.Chronicle[i];
            var row = new Button
            {
                CustomMinimumSize = new(436, 40),
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            var st = ThemeTokens.MakeFlat(
                entry.IsWarning ? new Color("3b1e1b") : new Color("14363c"),
                entry.IsWarning ? new Color("ef7e6288") : new Color("d7b06b30"), 4, 1);
            row.AddThemeStyleboxOverride("normal", st);
            row.AddThemeStyleboxOverride("hover", ThemeTokens.MakeFlat(entry.IsWarning ? new Color("532924") : new Color("1d4a52"), ThemeTokens.Gold, 4, 1));
            row.AddThemeStyleboxOverride("pressed", st);
            row.Name = $"Chronicle{i}";
            row.Pressed += () => InspectChronicleDay(entry);
            if (entry == focus) scroll.CallDeferred(ScrollContainer.MethodName.EnsureControlVisible, row);
            chronicleList.AddChild(row);

            ThemeTokens.MakeLabel(row, $"D{entry.Day:00}", 8, 3, 38, 16, 11, entry.IsWarning ? ThemeTokens.Alert : ThemeTokens.Gold, font);
            ThemeTokens.MakeLabel(row, entry.Category, 8, 20, 38, 15, 10, ThemeTokens.Dim, font);
            ThemeTokens.MakeLabel(row, entry.Title, 52, 3, 180, 17, 12, ThemeTokens.PaperLight, font);
            ThemeTokens.MakeLabel(row, entry.Detail, 52, 20, 376, 16, 10, entry.IsWarning ? new Color("ffc9b9") : ThemeTokens.Dim, font);
        }

        if (focus != null) InspectChronicleDay(focus);
        else auditDetailLabel.Text = "全季无异常警讯。点击任一条目可核查对应日期的只读账本摘要。";

        Visible = true;
    }

    private void InspectChronicleDay(ChronicleEntry entry)
    {
        if (boundSession is { } session && session.World.Sowing is { } trace)
        {
            var rules = session.Scenario.Rules;
            if (entry.Category == "调度" && entry.Day == rules.ReserveDay)
            {
                auditDetailLabel.Text = $"D{entry.Day} · 实际预留 {trace.Reserved:N0} · {trace.TrackSummary()} · 港发农区油 {trace.PortSent:N0}\n{trace.ArrivalSummary()}";
                return;
            }
            if (entry.Category == "民生" && entry.Day == rules.SowDay)
            {
                auditDetailLabel.Text = $"D{entry.Day} · 自 D{rules.ReserveDay} 按时卸油 {trace.ReadyBySowing:N0} · 预留 {trace.FarmHeldAtSowing:N0} · 实播 {session.World.Planted:N0} · 迟到 {trace.Late:N0}\n{trace.ArrivalSummary()}";
                return;
            }
        }
        var dayRep = boundSession?.History.FirstOrDefault(h => h.Day == entry.Day);
        if (dayRep != null)
        {
            auditDetailLabel.Text =
                $"[第 {entry.Day} 日账本 · {dayRep.Date:M月d日}] 上海港油 {dayRep.At("S").Fuel:N0}（预留 {dayRep.At("S").Held:N0}）· 农区油 {dayRep.At("A").Fuel:N0} · 当日缺油 {dayRep.FuelGap:N0} · 满意度 {dayRep.Satisfaction:F2}";
        }
        else
        {
            auditDetailLabel.Text = $"[第 {entry.Day} 日 · {entry.Title}] {entry.Detail}";
        }
    }
}
