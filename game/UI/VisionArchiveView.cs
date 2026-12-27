using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Stage 06 (S6-D) Future Historical Archive, Cross-Region Butterfly Effect Lab (GDD 05),
/// 6-Axis Flexible National Vision Composer, and Full Sandbox Mode Console (GDD 08).
/// </summary>
public sealed partial class VisionArchiveView : Panel
{
    private readonly Font font;
    private CampaignSession? session;

    private VictoryMode draftMode = VictoryMode.Adaptive;
    private string draftVisionTitle = "和平崛起";
    private int[] draftWeights = [25, 25, 20, 15, 5, 10];
    private int draftUkChairs = 1;
    private int draftVerifyDay;
    private int draftExtensionDays;

    private readonly Label headerMeta;
    private readonly ArchiveListWidget archiveWidget;
    private readonly ButterflySheetWidget butterflyWidget;
    private readonly AxisMatrixWidget axisWidget;
    private readonly VisionVerdictWidget verdictWidget;
    private readonly Label briefingLabel;
    private readonly Label statusLabel;

    private readonly Button btnModeAdapt, btnModeFixed, btnModeSandbox;
    private readonly Dictionary<string, Button> presetBtns = new();
    private readonly Button btnChair1, btnChair2, btnVerify0, btnVerify34, btnExt0, btnExt30;
    private readonly Button btnCommit;

    public event Action<StrategyDirective>? StrategyCommitted;
    public event Action? CloseRequested;

    public VisionArchiveView(Font font, Texture2D baizePortrait, Texture2D qilinPortrait)
    {
        this.font = font;

        Position = new(245, 118);
        Size = new(1130, 656);
        Visible = false;
        ZIndex = 34;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f8"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));

        ThemeTokens.MakeLabel(this, "未来档案馆  /  动态历史演化与国家愿景", 22, 12, 320, 18, 11, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "未来档案馆与自由战略目标", 22, 30, 340, 30, 22, ThemeTokens.PaperLight, font);
        headerMeta = ThemeTokens.MakeLabel(this, "", 350, 36, 718, 22, 12, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(this, "×", 1080, 16, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // --- LEFT PANE: Future Archives + Butterfly Effect (GDD 05) ---
        var left = new Panel { Position = new(22, 68), Size = new(536, 496) };
        left.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        AddChild(left);

        var archTip = ThemeTokens.MakeLabel(left, "未来档案馆逐条有效性核验（不按年份写死，只看本局实际前提）", 14, 10, 508, 18, 11, ThemeTokens.Gold, font);
        archTip.MouseFilter = MouseFilterEnum.Stop;
        archTip.TooltipText = "每条原历史档案保留原始前提，依据当前外交暴露、封锁与军力对比动态重评：\n条件仍在 / 走向未定 / 前提消失 / 情报不足。";
        archiveWidget = new ArchiveListWidget(font) { Position = new(14, 34), Size = new(508, 224) };
        left.AddChild(archiveWidget);

        // Butterfly effect controls (H1 & H2)
        ThemeTokens.MakeLabel(left, "跨区蝴蝶效应参数对照", 14, 266, 150, 22, 11, ThemeTokens.Dim, font);
        btnChair1 = ThemeTokens.MakeButton(left, "英1议席", 164, 264, 56, 22, 10, font, () => { draftUkChairs = 1; RefreshView(); });
        btnChair2 = ThemeTokens.MakeButton(left, "英2议席", 224, 264, 56, 22, 10, font, () => { draftUkChairs = 2; RefreshView(); });
        btnVerify0 = ThemeTokens.MakeButton(left, "无核验", 288, 264, 52, 22, 10, font, () => { draftVerifyDay = 0; RefreshView(); });
        btnVerify34 = ThemeTokens.MakeButton(left, "D34核验", 344, 264, 56, 22, 10, font, () => { draftVerifyDay = 34; RefreshView(); });
        btnExt0 = ThemeTokens.MakeButton(left, "无延期", 408, 264, 52, 22, 10, font, () => { draftExtensionDays = 0; RefreshView(); });
        btnExt30 = ThemeTokens.MakeButton(left, "谈妥30日", 464, 264, 58, 22, 10, font, () => { draftExtensionDays = 30; RefreshView(); });

        var leftSheet = new Panel { Position = new(14, 294), Size = new(508, 190) };
        leftSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        left.AddChild(leftSheet);
        butterflyWidget = new ButterflySheetWidget(font) { Position = new(14, 10), Size = new(480, 172) };
        leftSheet.AddChild(butterflyWidget);

        // --- RIGHT PANE: 6-Axis Flexible Vision & Full Sandbox Mode (GDD 08) ---
        var right = new Panel { Position = new(572, 68), Size = new(536, 496) };
        right.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        AddChild(right);

        ThemeTokens.MakeLabel(right, "战役模式与国家愿景组合（支持中途改订或切入完全自由沙盒）", 14, 10, 508, 18, 11, ThemeTokens.Gold, font);
        btnModeAdapt = ThemeTokens.MakeButton(right, "动态战役（可改订）", 14, 34, 164, 26, 11, font, () => { draftMode = VictoryMode.Adaptive; RefreshView(); });
        btnModeFixed = ThemeTokens.MakeButton(right, "固定愿景（锁定目标）", 186, 34, 164, 26, 11, font, () => { draftMode = VictoryMode.Fixed; RefreshView(); });
        btnModeSandbox = ThemeTokens.MakeButton(right, "完全自由沙盒（无胜负）", 358, 34, 164, 26, 11, font, () => { draftMode = VictoryMode.Sandbox; RefreshView(); });

        ThemeTokens.MakeLabel(right, "愿景预设", 14, 68, 62, 24, 11, ThemeTokens.Dim, font);
        string[] presetNames = ["和平崛起", "守成自立", "工业强国", "经济霸权", "全球秩序"];
        for (int i = 0; i < presetNames.Length; i++)
        {
            string pname = presetNames[i];
            presetBtns[pname] = ThemeTokens.MakeButton(right, pname, 80 + i * 89, 68, 84, 24, 11, font, () =>
            {
                draftVisionTitle = pname;
                draftWeights = [.. HistoryStrategyEngine.VisionWeightPresets[pname]];
                RefreshView();
            });
        }

        axisWidget = new AxisMatrixWidget(font) { Position = new(14, 102), Size = new(508, 212) };
        right.AddChild(axisWidget);

        var rightSheet = new Panel { Position = new(14, 322), Size = new(508, 162) };
        rightSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        right.AddChild(rightSheet);
        verdictWidget = new VisionVerdictWidget(font) { Position = new(14, 10), Size = new(480, 144) };
        rightSheet.AddChild(verdictWidget);

        // --- BOTTOM BRIEFING & COMMIT ROW ---
        var bBox = new Panel { Position = new(22, 574), Size = new(744, 64) };
        bBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.BrassLine, 6, 1));
        AddChild(bBox);
        var bFace = new CirclePortrait { Position = new(10, 8), Size = new(48, 48), RimColor = ThemeTokens.Gold, RimWidth = 1.8f };
        bFace.SetTexture(baizePortrait);
        bBox.AddChild(bFace);
        var qFace = new CirclePortrait { Position = new(64, 8), Size = new(48, 48), RimColor = ThemeTokens.Mint, RimWidth = 1.8f };
        qFace.SetTexture(qilinPortrait);
        bBox.AddChild(qFace);
        ThemeTokens.MakeLabel(bBox, "白泽（未来档案馆）· 麒麟（国家愿景）联合简报", 122, 6, 340, 18, 11, ThemeTokens.Gold, font);
        briefingLabel = ThemeTokens.MakeLabel(bBox, "", 122, 24, 610, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        btnCommit = ThemeTokens.MakeButton(this, "确认国家战略愿景 / 模式", 778, 574, 330, 38, 14, font, CommitDirective, primary: true);
        statusLabel = ThemeTokens.MakeLabel(this, "", 778, 616, 330, 20, 11, ThemeTokens.Mint, font, HorizontalAlignment.Center);
    }

    public void Bind(CampaignSession session)
    {
        this.session = session;
        var d = session.StrategyDirective;
        draftMode = d.Mode;
        draftVisionTitle = d.VisionTitle;
        draftWeights = [.. d.EffectiveWeights];
        draftUkChairs = d.UkChairsOverride;
        draftVerifyDay = d.VerifyDayOverride;
        draftExtensionDays = d.TradeExtensionDays;
        RefreshView();
    }

    private StrategyDirective BuildDraft() => new(
        draftMode,
        draftVisionTitle,
        session?.StrategyDirective.OriginalVisionTitle ?? draftVisionTitle,
        [.. draftWeights],
        draftUkChairs,
        draftVerifyDay,
        draftExtensionDays,
        session?.StrategyDirective.RevisionCount ?? 0);

    private void CommitDirective()
    {
        if (session == null || (session.World.Complete && session.GrandCampaign is not { Active: true })) return;
        StrategyCommitted?.Invoke(BuildDraft());
    }

    private void RefreshView()
    {
        if (session == null) return;
        var draft = BuildDraft();
        var snap = HistoryStrategyEngine.EvaluateSession(session, draft);

        headerMeta.Text = draftMode == VictoryMode.Sandbox
            ? $"完全自由沙盒模式（无胜负限制） · 未来档案失效 {snap.Archives.Count(a => a.Validity == ArchiveValidity.PremiseVanished)}/6"
            : $"{HistoryStrategyEngine.ModeLabel(draftMode)} · 「{draftVisionTitle}」 加权 {snap.WeightedScorePercent}% / 80% · 欧洲{(snap.Butterfly.Decision == "talks" ? "谈判" : snap.Butterfly.Decision == "unilateral" ? "单边" : "观望")}";
        headerMeta.AddThemeColorOverride("font_color",
            draftMode == VictoryMode.Sandbox ? ThemeTokens.GoldBright : snap.OverallPassed == true ? ThemeTokens.Mint : ThemeTokens.Amber);

        ThemeTokens.StyleButton(btnModeAdapt, draftMode == VictoryMode.Adaptive);
        ThemeTokens.StyleButton(btnModeFixed, draftMode == VictoryMode.Fixed);
        ThemeTokens.StyleButton(btnModeSandbox, draftMode == VictoryMode.Sandbox);
        foreach (var (name, b) in presetBtns) ThemeTokens.StyleButton(b, draftVisionTitle == name);

        ThemeTokens.StyleButton(btnChair1, draftUkChairs == 1);
        ThemeTokens.StyleButton(btnChair2, draftUkChairs == 2);
        ThemeTokens.StyleButton(btnVerify0, draftVerifyDay == 0);
        ThemeTokens.StyleButton(btnVerify34, draftVerifyDay == 34);
        ThemeTokens.StyleButton(btnExt0, draftExtensionDays == 0);
        ThemeTokens.StyleButton(btnExt30, draftExtensionDays == 30);

        archiveWidget.SetArchives(snap.Archives);
        butterflyWidget.SetData(snap.Butterfly, snap.TradeReviews, draftUkChairs, draftVerifyDay, draftExtensionDays);
        axisWidget.SetAxes(snap.Axes, draftMode == VictoryMode.Sandbox);
        verdictWidget.SetSnapshot(snap);
        briefingLabel.Text = snap.CombinedBriefing;

        bool changed = draft.Mode != session.StrategyDirective.Mode
            || draft.VisionTitle != session.StrategyDirective.VisionTitle
            || draft.UkChairsOverride != session.StrategyDirective.UkChairsOverride
            || draft.VerifyDayOverride != session.StrategyDirective.VerifyDayOverride
            || draft.TradeExtensionDays != session.StrategyDirective.TradeExtensionDays
            || !draft.EffectiveWeights.SequenceEqual(session.StrategyDirective.EffectiveWeights);
        bool locked = session.World.Complete && session.GrandCampaign is not { Active: true };
        btnCommit.Disabled = locked;
        btnCommit.Text = changed ? "确认并更新战略愿景 / 模式" : "与当前生效愿景配置一致";
        statusLabel.Text = $"原愿景：{session.StrategyDirective.OriginalVisionTitle} · 改订 {session.StrategyDirective.RevisionCount} 次";
    }
}

internal sealed partial class ArchiveListWidget(Font font) : Control
{
    private ArchiveAssessment[] items = [];
    public void SetArchives(ArchiveAssessment[] list) { items = list; QueueRedraw(); }

    public override void _Draw()
    {
        float rowH = 37f;
        for (int i = 0; i < items.Length; i++)
        {
            var a = items[i];
            float y = i * rowH;
            DrawRect(new Rect2(0, y, Size.X, rowH - 4f), new Color("112f35"));
            DrawRect(new Rect2(0, y, Size.X, rowH - 4f), new Color("d7b06b2e"), false, 1f);

            Color badgeCol = a.Validity switch
            {
                ArchiveValidity.ContextSimilar => ThemeTokens.Mint,
                ArchiveValidity.ConditionsIncomplete => ThemeTokens.Gold,
                ArchiveValidity.InsufficientIntel => ThemeTokens.Amber,
                ArchiveValidity.PremiseVanished => ThemeTokens.Alert,
                _ => ThemeTokens.Dim
            };
            var pill = new Rect2(6, y + 6, 98, 20);
            DrawRect(pill, new Color(badgeCol.R, badgeCol.G, badgeCol.B, 0.20f));
            DrawRect(pill, badgeCol, false, 1f);
            DrawString(font, pill.Position + new Vector2(0, 14), a.ValidityLabel, HorizontalAlignment.Center, 98, 10, badgeCol);

            DrawString(font, new Vector2(112, y + 14), $"{a.Title} ({a.OriginalDate})", HorizontalAlignment.Left, 180, 11, ThemeTokens.PaperLight);
            string match = a.MinMatchPercent is int lo && a.MaxMatchPercent is int hi ? $"吻合 {lo}%–{hi}%" : "历史轨脱钩";
            DrawString(font, new Vector2(300, y + 14), match, HorizontalAlignment.Right, 200, 10, badgeCol);
            string expText = a.Explanation.Length > 35 ? a.Explanation[..34] + "…" : a.Explanation;
            DrawString(font, new Vector2(112, y + 29), expText, HorizontalAlignment.Left, 388, 10, ThemeTokens.Dim);
        }
    }
}

internal sealed partial class ButterflySheetWidget(Font font) : Control
{
    private ButterflyResult? bf;
    private TradeReviewEvent[] reviews = [];
    private int chairs, verifyDay, extDays;

    public void SetData(ButterflyResult result, TradeReviewEvent[] tradeReviews, int ukChairs, int vDay, int ext)
    {
        bf = result; reviews = tradeReviews; chairs = ukChairs; verifyDay = vDay; extDays = ext;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (bf == null) return;
        DrawString(font, new Vector2(0, 14), $"H1 跨区蝴蝶效应传导（英国议席 {chairs} · 核验日 {(verifyDay > 0 ? $"D{verifyDay}" : "无")}）", HorizontalAlignment.Left, Size.X, 12, ThemeTokens.PaperInk);
        DrawLine(new(0, 22), new(Size.X, 22), ThemeTokens.PaperRule, 1f);

        bool eurBad = bf.Decision == "unilateral";
        var box1 = new Rect2(0, 30, Size.X, 64);
        DrawRect(box1, eurBad ? new Color("f4dfd6") : new Color("dfece3"));
        DrawRect(box1, eurBad ? ThemeTokens.Vermilion : new Color("257a62"), false, 1f);
        DrawString(font, new Vector2(10, 48), $"东亚问询：{(bf.AsiaInquiryDay is int ad ? $"第 {ad} 日" : "未触发")}   ·   英欧承诺：{(bf.BritishGuaranteeDay is int bd ? $"第 {bd} 日" : "无")}   ·   欧陆结论：{(eurBad ? "单边行动" : bf.Decision == "talks" ? "条约谈判" : "观望")}",
            HorizontalAlignment.Left, Size.X - 20, 11, eurBad ? ThemeTokens.Vermilion : new Color("1f6b56"));
        DrawString(font, new Vector2(10, 68), bf.CausalSummary, HorizontalAlignment.Left, Size.X - 20, 10, ThemeTokens.PaperInk);

        DrawLine(new(0, 104), new(Size.X, 104), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, 122), $"H2 工业履约与外交核验联动（协商延期 {extDays} 日）", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperInk);
        string revText = reviews.Length == 0
            ? "未触发三国共同核验：提前协商延期或履约顺畅，成功避免外事质询。"
            : "核验事件链：" + string.Join(" → ", reviews.Select(r => $"第 {r.Day} 日 {r.Action}"));
        var box2 = new Rect2(0, 130, Size.X, 36);
        DrawRect(box2, reviews.Length == 0 ? new Color("dfece3") : new Color("ebe0c6"));
        DrawRect(box2, reviews.Length == 0 ? new Color("257a62") : ThemeTokens.PaperBorder, false, 1f);
        DrawString(font, new Vector2(10, 152), revText, HorizontalAlignment.Left, Size.X - 20, 11,
            reviews.Length == 0 ? new Color("1f6b56") : ThemeTokens.Vermilion);
    }
}

internal sealed partial class AxisMatrixWidget(Font font) : Control
{
    private AxisStanding[] axes = [];
    private bool sandbox;
    public void SetAxes(AxisStanding[] items, bool isSandbox) { axes = items; sandbox = isSandbox; QueueRedraw(); }

    public override void _Draw()
    {
        float rowH = 34.5f;
        for (int i = 0; i < axes.Length; i++)
        {
            var a = axes[i];
            float y = i * rowH;
            DrawRect(new Rect2(0, y, Size.X, rowH - 4f), new Color("112f35"));
            DrawRect(new Rect2(0, y, Size.X, rowH - 4f), a.Weight > 0 ? ThemeTokens.BrassLine : new Color("d7b06b20"), false, 1f);

            DrawString(font, new Vector2(10, y + 18), a.Name, HorizontalAlignment.Left, 104, 12, ThemeTokens.PaperLight);
            string wTxt = sandbox ? "沙盒自由" : $"权重 {a.Weight}%";
            DrawString(font, new Vector2(116, y + 18), wTxt, HorizontalAlignment.Left, 64, 10, a.Weight > 0 && !sandbox ? ThemeTokens.Gold : ThemeTokens.Dim);

            // Progress bar with 50% floor & 80% target markers
            float bx = 186f, bw = 136f;
            DrawRect(new Rect2(bx, y + 10, bw, 10), new Color("08191c"));
            Color col = a.ScorePercent >= 80 ? ThemeTokens.Mint : a.ScorePercent >= 50 ? ThemeTokens.Gold : ThemeTokens.Alert;
            DrawRect(new Rect2(bx, y + 10, bw * a.ScorePercent / 100f, 10), col);
            DrawLine(new(bx + bw * 0.5f, y + 8), new(bx + bw * 0.5f, y + 22), new Color("ffffff66"), 1f);
            DrawLine(new(bx + bw * 0.8f, y + 8), new(bx + bw * 0.8f, y + 22), new Color("8adab9aa"), 1f);

            DrawString(font, new Vector2(328, y + 18), $"{a.ScorePercent}%", HorizontalAlignment.Left, 36, 11, col);
            DrawString(font, new Vector2(368, y + 18), a.Evidence, HorizontalAlignment.Left, 134, 10, ThemeTokens.Dim);
        }
    }
}

internal sealed partial class VisionVerdictWidget(Font font) : Control
{
    private StrategySnapshot? snap;
    public void SetSnapshot(StrategySnapshot s) { snap = s; QueueRedraw(); }

    public override void _Draw()
    {
        if (snap == null) return;
        bool isSandbox = snap.Directive.Mode == VictoryMode.Sandbox;
        DrawString(font, new Vector2(0, 14),
            isSandbox ? "自由沙盒总评（已解除胜负条件与强制失败）" : $"国家愿景评定：{snap.Directive.VisionTitle}（加权目标 80% · 单项底线 50%）",
            HorizontalAlignment.Left, Size.X, 12, ThemeTokens.PaperInk);
        DrawLine(new(0, 22), new(Size.X, 22), ThemeTokens.PaperRule, 1f);

        // Overall weighted score gauge
        DrawRect(new Rect2(0, 32, Size.X, 14), new Color("dfd3b5"));
        Color gaugeCol = isSandbox ? new Color("476c68") : snap.OverallPassed == true ? new Color("257a62") : new Color("c18c3c");
        DrawRect(new Rect2(0, 32, Size.X * snap.WeightedScorePercent / 100f, 14), gaugeCol);
        DrawLine(new(Size.X * 0.8f, 29), new(Size.X * 0.8f, 49), ThemeTokens.Vermilion, 1.5f);

        DrawString(font, new Vector2(0, 68), snap.VerdictSummary, HorizontalAlignment.Left, Size.X, 11,
            isSandbox || snap.OverallPassed == true ? new Color("1f6b56") : ThemeTokens.Vermilion);
        DrawString(font, new Vector2(0, 92), $"愿景沿革：开局愿景「{snap.Directive.OriginalVisionTitle}」 → 当前「{snap.Directive.VisionTitle}」（历史改订 {snap.Directive.RevisionCount} 次，旧承诺完整留档）",
            HorizontalAlignment.Left, Size.X, 10, ThemeTokens.PaperMuted);
        DrawString(font, new Vector2(0, 114), "规则说明：支持「全满足 / 任选 K 项 / 加权评定」组合，且同一成果不重复记分；切换沙盒随时关闭胜负。",
            HorizontalAlignment.Left, Size.X, 10, ThemeTokens.PaperInk);
    }
}
