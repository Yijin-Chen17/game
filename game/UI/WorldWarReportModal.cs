using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Ceremonial war declaration, multi-phase battle report, and international reaction crisis modal.
/// Matches the nautical-ink + brushed-brass + archival-parchment + vermilion-seal aesthetic.
/// </summary>
public sealed partial class WorldWarReportModal : Control
{
    private readonly Font font;
    private string focusRegionId = "";

    private Label kickerLabel = null!;
    private Label stampLabel = null!;
    private Panel stampBox = null!;
    private Label titleLabel = null!;
    private Label subtitleLabel = null!;
    private Label leftSectionTitle = null!;
    private Label summaryLabel = null!;
    private SegmentBarWidget powerBar = null!;
    private Label barCaption = null!;
    private Control metricsHost = null!;
    private Control phaseLogHost = null!;
    private Control reactionsHost = null!;
    private Label reactionsCountLabel = null!;
    private Button focusBtn = null!;
    private Button closeBtn = null!;

    public event Action<string>? FocusRegionRequested;
    public event Action? Closed;

    public WorldWarReportModal(Font font)
    {
        this.font = font;
        SetAnchorsPreset(LayoutPreset.FullRect);
        ZIndex = 60;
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
            Color = new Color("031418c4"),
            MouseFilter = MouseFilterEnum.Stop
        });

        var frame = new Panel { Position = new(310, 130), Size = new(980, 620) };
        frame.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Ink, ThemeTokens.Gold, 8, 2, 24, new(0, 10)));
        AddChild(frame);

        // Top parchment header strip
        var page = new Panel { Position = new(2, 2), Size = new(976, 128) };
        page.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 0));
        frame.AddChild(page);

        kickerLabel = ThemeTokens.MakeLabel(page, "", 28, 16, 600, 22, 12, new Color("7d5b2d"), font);
        titleLabel = ThemeTokens.MakeLabel(page, "", 28, 38, 720, 44, 30, ThemeTokens.PaperInk, font);
        subtitleLabel = ThemeTokens.MakeLabel(page, "", 28, 86, 760, 28, 14, new Color("3d504c"), font);

        stampBox = new Panel { Position = new(824, 24), Size = new(122, 54), MouseFilter = MouseFilterEnum.Ignore };
        stampBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, ThemeTokens.Vermilion, 4, 3));
        page.AddChild(stampBox);
        stampLabel = ThemeTokens.MakeLabel(stampBox, "宣战布告", 0, 0, 122, 54, 20, ThemeTokens.Vermilion, font, HorizontalAlignment.Center);

        page.AddChild(new ColorRect { Position = new(24, 126), Size = new(928, 2), Color = ThemeTokens.PaperRule });

        // Left dark-ink dossier: force comparison, timing limits, phase log
        var leftPanel = new Panel { Position = new(22, 146), Size = new(476, 396) };
        leftPanel.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        frame.AddChild(leftPanel);

        leftSectionTitle = ThemeTokens.MakeLabel(leftPanel, "战况与时限摘要", 16, 12, 320, 22, 14, ThemeTokens.GoldBright, font);
        summaryLabel = ThemeTokens.MakeLabel(leftPanel, "", 16, 38, 444, 62, 13, ThemeTokens.PaperLight, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        barCaption = ThemeTokens.MakeLabel(leftPanel, "", 16, 106, 444, 20, 11, ThemeTokens.Gold, font);
        powerBar = new SegmentBarWidget { Position = new(16, 128), Size = new(444, 10) };
        leftPanel.AddChild(powerBar);

        metricsHost = new Control { Position = new(16, 148), Size = new(444, 72) };
        leftPanel.AddChild(metricsHost);

        leftPanel.AddChild(new ColorRect { Position = new(16, 226), Size = new(444, 1), Color = ThemeTokens.BrassLine });
        ThemeTokens.MakeLabel(leftPanel, "战报脉络与关键节点", 16, 234, 300, 20, 12, ThemeTokens.Gold, font);
        phaseLogHost = new Control { Position = new(16, 258), Size = new(444, 126) };
        leftPanel.AddChild(phaseLogHost);

        // Right panel: Third-party nation reactions list
        var rightPanel = new Panel { Position = new(512, 146), Size = new(446, 396) };
        rightPanel.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        frame.AddChild(rightPanel);

        ThemeTokens.MakeLabel(rightPanel, "各国判定与国际反应", 16, 12, 260, 22, 14, ThemeTokens.GoldBright, font);
        reactionsCountLabel = ThemeTokens.MakeLabel(rightPanel, "", 280, 14, 150, 20, 11, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        rightPanel.AddChild(new ColorRect { Position = new(16, 38), Size = new(414, 1), Color = ThemeTokens.BrassLine });

        var scroll = new ScrollContainer
        {
            Position = new(12, 46),
            Size = new(422, 338),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rightPanel.AddChild(scroll);
        var vbox = new VBoxContainer { CustomMinimumSize = new(410, 0) };
        vbox.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(vbox);
        reactionsHost = vbox;

        // Bottom action footer
        focusBtn = ThemeTokens.MakeButton(frame, "定位战区", 22, 558, 154, 42, 14, font, () =>
        {
            string target = focusRegionId;
            HideModal();
            if (!string.IsNullOrEmpty(target))
                FocusRegionRequested?.Invoke(target);
        });
        closeBtn = ThemeTokens.MakeButton(frame, "知道了 · 继续指挥", 726, 558, 232, 42, 15, font, HideModal, primary: true);
    }

    public void OpenWarDeclaration(WorldAtlas atlas, WorldMapState state, string targetCode, string regionId, WorldActionResult result)
    {
        var target = atlas.Nation(targetCode);
        int chnStr = state.NationStrength.GetValueOrDefault(WorldMapEngine.PlayerNationCode, 950);
        int enemyStr = state.NationStrength.GetValueOrDefault(targetCode, target.MilitaryPower);
        int readyDay = WorldMapEngine.GetWarReadyDay(state, targetCode);
        int prepLeft = Math.Max(0, readyDay - state.CurrentDay);
        int cdLeft = Math.Max(0, state.NextWarDeclareDay - state.CurrentDay);

        focusRegionId = !string.IsNullOrEmpty(regionId)
            ? regionId
            : atlas.Regions.FirstOrDefault(r => WorldMapEngine.GetRegionController(atlas, state, r.Id) == targetCode)?.Id ?? "";

        SetStamp("宣战布告", ThemeTokens.Vermilion);
        kickerLabel.Text = $"外事战报  /  第 {state.CurrentDay} 日  /  正式进入交战状态";
        titleLabel.Text = $"向{target.Name}宣战";
        subtitleLabel.Text = $"全球紧张度：{state.WorldTension} / 100   ·   联防阵线：{WorldMapEngine.GetCoalitionMembers(state).Length} 国   ·   交战国：{WorldMapEngine.GetAtWarNations(state).Length} 国";

        leftSectionTitle.Text = "战备时限与军力评估";
        summaryLabel.Text = result.Message;
        barCaption.Text = $"双方军力对比：现代中国 {chnStr}  vs  {target.Name} {enemyStr}";
        powerBar.SetValues(chnStr, enemyStr, Math.Max(1, chnStr + enemyStr));

        RenderMetrics([
            ("战前动员展开", prepLeft > 0 ? $"还需 {prepLeft} 日（D{readyDay}）" : "已可进攻", ThemeTokens.Amber),
            ("下次宣战冷却", cdLeft > 0 ? $"还需 {cdLeft} 日（D{state.NextWarDeclareDay}）" : "无冷却", ThemeTokens.GoldBright),
            ("全球紧张度", $"{state.WorldTension} / 100", state.WorldTension >= 50 ? ThemeTokens.Alert : ThemeTokens.Mint),
            ("最大并发战线", $"{WorldMapEngine.GetPlayerActiveOperations(state).Length} / {WorldMapEngine.MaxConcurrentPlayerOps} 条", ThemeTokens.PaperLight)
        ]);

        RenderPhaseLog([
            $"第 {state.CurrentDay} 日：外交照会送达，双方商贸与通航关系立即中断。",
            $"第 {readyDay} 日：我军完成前线展开后，方可下达具体政区进攻指令。",
            $"点「+1日」完成动员，再选目标核对军需。连续断供 3 日会撤退。",
            $"国际警告：频繁宣战与攻占将推高紧张度并催生多国禁运与联防介入。"
        ]);

        RenderReactions(result.Reactions ?? []);
        focusBtn.Visible = !string.IsNullOrEmpty(focusRegionId);
        Visible = true;
    }

    public void OpenBattleReport(WorldAtlas atlas, WorldMapState state, WorldBattleReport report)
    {
        focusRegionId = report.TargetRegionId;
        var attacker = atlas.Nation(report.AttackerCode);
        var defender = atlas.Nation(report.DefenderCode);
        string enemyCode = report.IsPlayerAttack ? report.DefenderCode : report.AttackerCode;
        int enemyStr = state.NationStrength.GetValueOrDefault(enemyCode, 0);
        int chnStr = state.NationStrength.GetValueOrDefault(WorldMapEngine.PlayerNationCode, 950);

        bool goodForPlayer = report.IsPlayerAttack ? report.AttackerWon : !report.AttackerWon;
        SetStamp(goodForPlayer ? (report.IsPlayerAttack ? "捷报" : "守住") : "警报",
            goodForPlayer ? new Color("1f6f58") : ThemeTokens.Vermilion);

        kickerLabel.Text = $"战役结算  /  第 {report.StartDay}–{report.EndDay} 日（历时 {Math.Max(1, report.EndDay - report.StartDay)} 日）";
        titleLabel.Text = report.Headline;
        subtitleLabel.Text = $"作战方式：{report.AssaultMode}   ·   全球紧张度：{state.WorldTension} / 100   ·   {attacker.Name} → {defender.Name}";

        leftSectionTitle.Text = "战果与损耗核验";
        summaryLabel.Text = report.Summary;
        barCaption.Text = $"战后军力余额：现代中国 {chnStr}  vs  {atlas.Nation(enemyCode).Name} {enemyStr}";
        powerBar.SetValues(chnStr, enemyStr, Math.Max(1, chnStr + enemyStr));

        RenderMetrics([
            ("我方累计损耗", report.IsPlayerAttack ? $"-{report.AttackerLoss}" : $"-{report.DefenderLoss}", ThemeTokens.Amber),
            ("敌方累计损耗", report.IsPlayerAttack ? $"-{report.DefenderLoss}" : $"-{report.AttackerLoss}", ThemeTokens.Mint),
            ("紧张度变化", report.TensionDelta >= 0 ? $"+{report.TensionDelta}" : report.TensionDelta.ToString(), report.TensionDelta > 0 ? ThemeTokens.Alert : ThemeTokens.Mint),
            ("战区归属结果", goodForPlayer ? "我方实控" : "敌方控制", goodForPlayer ? ThemeTokens.Mint : ThemeTokens.Alert)
        ]);

        RenderPhaseLog(report.PhaseLog);
        RenderReactions(report.Reactions);
        focusBtn.Visible = !string.IsNullOrEmpty(focusRegionId);
        Visible = true;
    }

    public void OpenForeignCrisis(WorldAtlas atlas, WorldMapState state, WorldReactionEvent[] severeReactions)
    {
        var primary = severeReactions.FirstOrDefault();
        focusRegionId = primary?.Kind == WorldReactionKind.CounterAttack
            ? WorldMapEngine.GetActiveOperations(state).FirstOrDefault(o => o.AttackerCode == primary.NationCode)?.TargetRegionId ?? ""
            : primary != null
            ? atlas.Regions.FirstOrDefault(r => WorldMapEngine.GetRegionController(atlas, state, r.Id) == primary.NationCode)?.Id ?? ""
            : "";

        SetStamp("紧急照会", ThemeTokens.Vermilion);
        kickerLabel.Text = $"国际危机警报  /  第 {state.CurrentDay} 日  /  多国态势升级";
        titleLabel.Text = primary?.Title ?? "多国对华战略态势升级";
        subtitleLabel.Text = $"全球紧张度：{state.WorldTension} / 100   ·   联防阵线：{WorldMapEngine.GetCoalitionMembers(state).Length} 国   ·   交战国：{WorldMapEngine.GetAtWarNations(state).Length} 国";

        int chnStr = state.NationStrength.GetValueOrDefault(WorldMapEngine.PlayerNationCode, 950);
        int coalitionStr = WorldMapEngine.GetCoalitionMembers(state)
            .Sum(c => state.NationStrength.GetValueOrDefault(c, 0));

        leftSectionTitle.Text = "危机态势与应对建议";
        summaryLabel.Text = primary?.Detail ?? "多国对现代中国的军事行动产生强烈警觉，联防与反扑压力正在上升。";
        barCaption.Text = $"全局对照：现代中国 {chnStr}  vs  联防阵线总军力 {coalitionStr}";
        powerBar.SetValues(chnStr, coalitionStr, Math.Max(1, chnStr + coalitionStr));

        RenderMetrics([
            ("当前交战国", $"{WorldMapEngine.GetAtWarNations(state).Length} 国", ThemeTokens.Alert),
            ("联防阵线", $"{WorldMapEngine.GetCoalitionMembers(state).Length} 国", ThemeTokens.Amber),
            ("进行中战役", $"{WorldMapEngine.GetActiveOperations(state).Length} 条", ThemeTokens.GoldBright),
            ("全球紧张度", $"{state.WorldTension} / 100", state.WorldTension >= 65 ? ThemeTokens.Alert : ThemeTokens.Gold)
        ]);

        RenderPhaseLog([
            "1. 停战并归还部分占领区可立刻降低全球紧张度与邻邦威胁值。",
            "2. 在世界地图切换「外交」图层可查看各国禁运、联防与交战状态。",
            "3. 我方同时仅可维持 2 条主力进攻战线，请警惕敌方前沿反扑。"
        ]);

        RenderReactions(severeReactions);
        focusBtn.Visible = !string.IsNullOrEmpty(focusRegionId);
        Visible = true;
    }

    public void HideModal()
    {
        if (!Visible) return;
        Visible = false;
        Closed?.Invoke();
    }

    private void SetStamp(string text, Color borderAndText)
    {
        stampLabel.Text = text;
        stampLabel.AddThemeColorOverride("font_color", borderAndText);
        stampBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, borderAndText, 4, 3));
    }

    private void RenderMetrics((string Label, string Value, Color ValColor)[] items)
    {
        foreach (var child in metricsHost.GetChildren()) child.QueueFree();
        for (int i = 0; i < items.Length && i < 4; i++)
        {
            int col = i % 2;
            int row = i / 2;
            var card = new Panel { Position = new(col * 226, row * 36), Size = new(218, 31) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("13343a"), new Color("d7b06b40"), 4, 1));
            metricsHost.AddChild(card);
            ThemeTokens.MakeLabel(card, items[i].Label, 10, 0, 106, 31, 11, ThemeTokens.Dim, font);
            ThemeTokens.MakeLabel(card, items[i].Value, 112, 0, 98, 31, 12, items[i].ValColor, font, HorizontalAlignment.Right);
        }
    }

    private void RenderPhaseLog(string[] lines)
    {
        foreach (var child in phaseLogHost.GetChildren()) child.QueueFree();
        var shown = lines.Length > 5 ? lines[^5..] : lines;
        for (int i = 0; i < shown.Length; i++)
        {
            ThemeTokens.MakeLabel(phaseLogHost, shown[i], 0, i * 24, 444, 22, 11,
                i == shown.Length - 1 ? ThemeTokens.GoldBright : ThemeTokens.Foreground, font);
        }
    }

    private void RenderReactions(WorldReactionEvent[] reactions)
    {
        foreach (var child in reactionsHost.GetChildren()) child.QueueFree();
        reactionsCountLabel.Text = reactions.Length > 0 ? $"共 {reactions.Length} 项反应" : "暂无激烈反应";

        if (reactions.Length == 0)
        {
            var empty = new Panel { CustomMinimumSize = new(406, 68) };
            empty.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("123136"), new Color("d7b06b30"), 5, 1));
            reactionsHost.AddChild(empty);
            ThemeTokens.MakeLabel(empty, "其余各国暂持观望态度，未采取升级行动。", 14, 10, 378, 48, 12, ThemeTokens.Dim, font,
                HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
            return;
        }

        foreach (var rx in reactions)
        {
            Color badgeCol = rx.Kind switch
            {
                WorldReactionKind.CoalitionWar or WorldReactionKind.CounterAttack => ThemeTokens.Alert,
                WorldReactionKind.JoinCoalition or WorldReactionKind.Embargo or WorldReactionKind.CancelTrade => ThemeTokens.Amber,
                WorldReactionKind.ApproveRestraint or WorldReactionKind.PeaceOverture => ThemeTokens.Mint,
                _ => ThemeTokens.Gold
            };

            var card = new Panel { CustomMinimumSize = new(406, 70) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                rx.IsSevere ? new Color("2f1e1a") : new Color("13343a"),
                new Color(badgeCol.R, badgeCol.G, badgeCol.B, 0.72f), 5, 1));
            reactionsHost.AddChild(card);

            var badge = new Panel { Position = new(10, 9), Size = new(68, 22) };
            badge.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                new Color(badgeCol.R, badgeCol.G, badgeCol.B, 0.18f), badgeCol, 4, 1));
            card.AddChild(badge);
            ThemeTokens.MakeLabel(badge, WorldMapEngine.ReactionKindLabel(rx.Kind), 0, 0, 68, 22, 10, badgeCol, font, HorizontalAlignment.Center);

            ThemeTokens.MakeLabel(card, rx.Title, 86, 8, 232, 22, 12, ThemeTokens.PaperLight, font);
            string deltas = $"{(rx.OpinionDelta != 0 ? $"好感{rx.OpinionDelta:+0;-0;0} " : "")}{(rx.ThreatDelta != 0 ? $"威胁{rx.ThreatDelta:+0;-0;0}" : "")}".Trim();
            ThemeTokens.MakeLabel(card, deltas, 314, 9, 82, 20, 10,
                rx.OpinionDelta < 0 ? ThemeTokens.Alert : rx.OpinionDelta > 0 ? ThemeTokens.Mint : ThemeTokens.Dim,
                font, HorizontalAlignment.Right);

            ThemeTokens.MakeLabel(card, rx.Detail, 10, 34, 386, 32, 10, ThemeTokens.Dim, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        }
    }
}
