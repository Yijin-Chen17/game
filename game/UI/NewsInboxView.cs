using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Live Telegraph & In-World Newspaper Inbox (GDD 09 §9.2 & §10.1).
/// Shows pending urgent telegrams, fact-grounded newspaper clippings, and the unfolding 90-day chronicle.
/// </summary>
public sealed partial class NewsInboxView : Control
{
    private readonly Font font;
    private CampaignSession? session;

    private Panel pendingCard = null!;
    private Label pendingTitle = null!, pendingSub = null!;
    private Button openPendingBtn = null!, epilogueBtn = null!;
    private Control newsHost = null!, chronicleHost = null!;

    public event Action<ScenarioEvent>? OpenEventRequested;
    public event Action? OpenEpilogueRequested;
    public event Action<int, string>? ForkCheckpointRequested;
    public event Action? CloseRequested;

    public NewsInboxView(Font font)
    {
        this.font = font;
        Position = new(100, 118);
        Size = new(780, 654);
        Visible = false;
        Build();
    }

    private void Build()
    {
        var bg = new Panel { Position = Vector2.Zero, Size = Size };
        bg.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f6"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));
        AddChild(bg);

        ThemeTokens.MakeLabel(this, "通讯与公报中心  /  局内实录", 24, 14, 340, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "急电与本季新闻剪报", 24, 36, 360, 32, 24, ThemeTokens.PaperLight, font);

        epilogueBtn = ThemeTokens.MakeButton(this, "打开执政复盘 →", 522, 24, 162, 34, 13, font,
            () => OpenEpilogueRequested?.Invoke(), primary: true);
        ThemeTokens.MakeButton(this, "×", 726, 24, 34, 34, 18, font, () => CloseRequested?.Invoke());

        // Top urgent pending telegram banner
        pendingCard = new Panel { Position = new(24, 80), Size = new(732, 74) };
        pendingCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("3c211be8"), ThemeTokens.Amber, 6, 1));
        AddChild(pendingCard);

        pendingTitle = ThemeTokens.MakeLabel(pendingCard, "", 16, 10, 520, 26, 16, ThemeTokens.GoldBright, font);
        pendingSub = ThemeTokens.MakeLabel(pendingCard, "", 16, 38, 520, 24, 12, ThemeTokens.Foreground, font);
        openPendingBtn = ThemeTokens.MakeButton(pendingCard, "立即处理急电 →", 554, 18, 162, 38, 13, font, () =>
        {
            if (session != null && ScenarioEvents.GetPendingDecision(session) is { } ev)
                OpenEventRequested?.Invoke(ev);
        }, primary: true);

        // Left warm archival newspaper clippings column
        var newsSheet = new Panel { Position = new(24, 168), Size = new(364, 462) };
        newsSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 10));
        AddChild(newsSheet);
        ThemeTokens.MakeLabel(newsSheet, "本局新闻剪报（仅记已发生事实）", 16, 12, 330, 22, 14, ThemeTokens.PaperInk, font);
        newsSheet.AddChild(new ColorRect { Position = new(16, 38), Size = new(332, 1), Color = ThemeTokens.PaperRule });
        newsHost = new Control { Position = new(14, 46), Size = new(336, 404) };
        newsSheet.AddChild(newsHost);

        // Right decision chronicle column
        var chronCard = new Panel { Position = new(404, 168), Size = new(352, 462) };
        chronCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        AddChild(chronCard);
        ThemeTokens.MakeLabel(chronCard, "大事记与回溯入口", 16, 12, 320, 22, 14, ThemeTokens.GoldBright, font);
        chronCard.AddChild(new ColorRect { Position = new(16, 38), Size = new(320, 1), Color = ThemeTokens.BrassLine });
        chronicleHost = new Control { Position = new(12, 46), Size = new(328, 404) };
        chronCard.AddChild(chronicleHost);
    }

    public void Bind(CampaignSession s)
    {
        session = s;
        var pending = ScenarioEvents.GetPendingDecision(s);
        if (pending != null)
        {
            pendingCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("44241de8"), ThemeTokens.Amber, 6, 1));
            pendingTitle.Text = $"待批急电：{pending.Title}  ({pending.Sender} · {pending.Serial})";
            pendingSub.Text = $"{pending.AdvisorName} 候复 · {pending.TargetDate:yyyy年M月d日} 关键窗口";
            openPendingBtn.Disabled = false;
            openPendingBtn.Text = "立即回复急电 →";
        }
        else
        {
            pendingCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113036"), ThemeTokens.BrassLine, 6, 1));
            pendingTitle.Text = s.World.Complete ? "本季 90 天模拟已封账" : "当前暂无待批急电";
            pendingSub.Text = s.World.Complete
                ? "点击右上「打开执政复盘」查看麒麟主持的终局核验与白泽回溯分支。"
                : $"当前第 {s.World.Day} 日，继续推进时间将在下个关键节点自动送达新电报。";
            openPendingBtn.Disabled = true;
            openPendingBtn.Text = "暂无急电";
        }
        epilogueBtn.Text = s.World.Complete ? "打开执政复盘 →" : "查看实时简报 →";

        // Populate newspaper clippings
        foreach (var child in newsHost.GetChildren()) child.QueueFree();
        var news = ScenarioEvents.BuildNewsFeed(s);
        if (news.Length == 0)
        {
            ThemeTokens.MakeLabel(newsHost, "1936 年 1 月 1 日晨，尚无公开见报消息。\n请先处理《第一封回电》。", 8, 24, 320, 60, 13, ThemeTokens.PaperMuted, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        }
        else
        {
            int max = Math.Min(news.Length, 5);
            for (int i = 0; i < max; i++)
            {
                var n = news[i];
                var item = new Panel { Position = new(0, i * 80), Size = new(336, 74) };
                item.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                    n.IsAlert ? new Color("f0ddd1") : new Color("faf3e2"),
                    n.IsAlert ? ThemeTokens.Vermilion : ThemeTokens.PaperRule, 4, 1));
                newsHost.AddChild(item);

                ThemeTokens.MakeLabel(item, $"{n.PaperName}  ·  {n.Date:M月d日}", 10, 4, 316, 16, 10,
                    n.IsAlert ? ThemeTokens.Vermilion : new Color("7d5b2d"), font);
                ThemeTokens.MakeLabel(item, n.Headline, 10, 20, 316, 24, 12, ThemeTokens.PaperInk, font);
                ThemeTokens.MakeLabel(item, n.Subhead, 10, 44, 316, 26, 10, ThemeTokens.PaperMuted, font,
                    HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
            }
        }

        // Populate chronicle entries with clickable retry fork buttons where checkpoint exists
        foreach (var child in chronicleHost.GetChildren()) child.QueueFree();
        var chron = ScenarioEvents.BuildChronicle(s);
        if (chron.Length == 0)
        {
            ThemeTokens.MakeLabel(chronicleHost, "推进首日后，所有决策、到货与预警将按时间顺序登记在此。", 8, 24, 310, 60, 12, ThemeTokens.Dim, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        }
        else
        {
            int max = Math.Min(chron.Length, 7);
            for (int i = 0; i < max; i++)
            {
                var c = chron[i];
                var row = new Panel { Position = new(0, i * 56), Size = new(328, 50) };
                row.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                    c.IsWarning ? new Color("3b1e1b") : new Color("14363c"),
                    c.IsWarning ? new Color("ef7e6288") : new Color("d7b06b30"), 4, 1));
                chronicleHost.AddChild(row);

                var titleLbl = ThemeTokens.MakeLabel(row, $"D{c.Day:00} · {c.Title}", 10, 4, 240, 20, 12,
                    c.IsWarning ? ThemeTokens.Alert : ThemeTokens.GoldBright, font);
                titleLbl.ClipText = true;
                titleLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;

                var detLbl = ThemeTokens.MakeLabel(row, c.Detail, 10, 24, 242, 22, 10, ThemeTokens.Foreground, font);
                detLbl.ClipText = true;
                detLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                detLbl.TooltipText = c.Detail;

                if (c.RetryCheckpointDay is int cpDay && s.Checkpoints.Any(cp => cp.Day == cpDay))
                {
                    int targetDay = cpDay;
                    string lbl = c.Title;
                    ThemeTokens.MakeButton(row, $"回D{cpDay}", 260, 11, 58, 28, 10, font,
                        () => ForkCheckpointRequested?.Invoke(targetDay, $"{lbl}前"));
                }
            }
        }
    }
}
