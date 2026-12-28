using Godot;
using System;
using System.Collections.Generic;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Compact collapsible Mission & Actionable Alert card anchored in the upper-left map clearing.
/// Continuously answers: What phase am I in? What are my goals? What urgent issue needs my click NOW?
/// </summary>
public sealed partial class ObjectiveHudWidget : Panel
{
    private readonly Font font;
    private bool collapsed;

    private readonly Panel bodyPanel;
    private readonly Button toggleBtn;
    private readonly Label actLabel;
    private readonly Label deadlineBadge;
    private readonly Label chapterLabel;
    private readonly Label directiveLabel;
    private readonly (Label Title, Label Progress, ColorRect Fill, ColorRect Bg)[] goalRows = new (Label, Label, ColorRect, ColorRect)[2];
    private readonly List<Panel> alertCards = [];
    private SituationBrief? lastBrief;

    public event Action<StrategicAlert>? AlertClicked;

    public ObjectiveHudWidget(Font font)
    {
        this.font = font;
        Position = new(100, 114);
        Size = new(300, 296);
        ZIndex = 12;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("091e22e6"), ThemeTokens.BrassLine, 8, 1, 14, new(0, 4)));

        // Top header strip (always visible even when collapsed)
        actLabel = ThemeTokens.MakeLabel(this, "第一幕 · 惊蛰电报", 12, 8, 162, 18, 11, ThemeTokens.GoldBright, font);
        var dlPill = new Panel { Position = new(176, 6), Size = new(82, 22), MouseFilter = MouseFilterEnum.Ignore };
        dlPill.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("d7b06b24"), ThemeTokens.BrassLine, 4, 1));
        AddChild(dlPill);
        deadlineBadge = ThemeTokens.MakeLabel(dlPill, "D1 · 回电", 0, 0, 82, 22, 10, ThemeTokens.GoldBright, font, HorizontalAlignment.Center);

        toggleBtn = ThemeTokens.MakeButton(this, "−", 264, 6, 26, 22, 12, font, () =>
        {
            collapsed = !collapsed;
            ApplyCollapsed();
        });

        bodyPanel = new Panel { Position = new(0, 32), Size = new(300, 264) };
        bodyPanel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        AddChild(bodyPanel);

        bodyPanel.AddChild(new ColorRect { Position = new(12, 0), Size = new(276, 1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });

        chapterLabel = ThemeTokens.MakeLabel(bodyPanel, "", 12, 6, 276, 22, 14, ThemeTokens.PaperLight, font);
        directiveLabel = ThemeTokens.MakeLabel(bodyPanel, "", 12, 28, 276, 36, 11, ThemeTokens.Dim, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        // Two compact goal progress bars
        for (int i = 0; i < 2; i++)
        {
            int y = 68 + i * 36;
            var t = ThemeTokens.MakeLabel(bodyPanel, "", 12, y, 146, 16, 11, ThemeTokens.Foreground, font);
            var p = ThemeTokens.MakeLabel(bodyPanel, "", 158, y, 130, 16, 10, ThemeTokens.Mint, font, HorizontalAlignment.Right);
            var bg = new ColorRect { Position = new(12, y + 20), Size = new(276, 6), Color = new Color("183b40"), MouseFilter = MouseFilterEnum.Ignore };
            var fill = new ColorRect { Position = new(12, y + 20), Size = new(100, 6), Color = ThemeTokens.Mint, MouseFilter = MouseFilterEnum.Ignore };
            bodyPanel.AddChild(bg);
            bodyPanel.AddChild(fill);
            goalRows[i] = (t, p, fill, bg);
        }

        bodyPanel.AddChild(new ColorRect { Position = new(12, 142), Size = new(276, 1), Color = new Color("d7b06b33"), MouseFilter = MouseFilterEnum.Ignore });
        ThemeTokens.MakeLabel(bodyPanel, "当前待办与预警（点击直达）", 12, 146, 240, 16, 10, ThemeTokens.Brass, font);

        // Pre-allocate up to 3 reusable alert card slots (avoids GC churn on Refresh)
        for (int i = 0; i < 3; i++)
        {
            int slot = i;
            var card = new Panel { Position = new(12, 166 + i * 44), Size = new(276, 39), Visible = false, ClipContents = true };
            card.SetMeta("title", ThemeTokens.MakeLabel(card, "", 9, 2, 194, 17, 11, ThemeTokens.PaperLight, font));
            card.SetMeta("reason", ThemeTokens.MakeLabel(card, "", 9, 19, 194, 16, 10, ThemeTokens.Dim, font));
            var actBtn = ThemeTokens.MakeButton(card, "查看", 206, 7, 62, 25, 10, font, () =>
            {
                if (lastBrief != null && slot < lastBrief.Alerts.Length)
                    AlertClicked?.Invoke(lastBrief.Alerts[slot]);
            });
            card.SetMeta("btn", actBtn);
            bodyPanel.AddChild(card);
            alertCards.Add(card);
        }
    }

    public void Bind(SituationBrief brief)
    {
        lastBrief = brief;
        actLabel.Text = brief.ActLabel;
        deadlineBadge.Text = brief.DaysToDeadline == 0 ? brief.NextDeadlineLabel : $"距{brief.NextDeadlineLabel} {brief.DaysToDeadline}日";
        chapterLabel.Text = brief.ChapterTitle;
        directiveLabel.Text = brief.OneLineDirective;

        for (int i = 0; i < 2; i++)
        {
            if (i < brief.Goals.Length)
            {
                var g = brief.Goals[i];
                goalRows[i].Title.Text = g.Title;
                goalRows[i].Progress.Text = g.ProgressText;
                goalRows[i].Progress.Name = $"ObjectiveProgress{i}";
                goalRows[i].Progress.MouseFilter = MouseFilterEnum.Pass;
                goalRows[i].Progress.TooltipText = g.Hint;
                Color c = g.Completed ? ThemeTokens.Mint : g.AtRisk ? ThemeTokens.Alert : ThemeTokens.Gold;
                goalRows[i].Progress.AddThemeColorOverride("font_color", c);
                goalRows[i].Fill.Color = c;
                goalRows[i].Fill.Size = new(Math.Max(6, 276 * g.ProgressPercent / 100f), 6);
            }
        }

        int shown = Math.Min(3, brief.Alerts.Length);
        for (int i = 0; i < 3; i++)
        {
            var card = alertCards[i];
            if (i >= shown)
            {
                card.Visible = false;
                continue;
            }
            card.Visible = true;
            var a = brief.Alerts[i];
            (Color bg, Color border, Color titleCol, bool isPrimary) = a.Severity switch
            {
                AlertSeverity.Critical => (new Color("44201ae8"), ThemeTokens.Alert, new Color("ffd4c7"), true),
                AlertSeverity.Warning => (new Color("3a2b1ae8"), ThemeTokens.Amber, ThemeTokens.GoldBright, false),
                AlertSeverity.ActionNeeded => (new Color("193e40ee"), ThemeTokens.Gold, ThemeTokens.GoldBright, true),
                _ => (new Color("102c32cc"), ThemeTokens.BrassLine, ThemeTokens.Mint, false)
            };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(bg, border, 5, 1));
            var tLbl = (Label)card.GetMeta("title");
            var rLbl = (Label)card.GetMeta("reason");
            var btn = (Button)card.GetMeta("btn");
            tLbl.Text = a.Title;
            tLbl.AddThemeColorOverride("font_color", titleCol);
            rLbl.Text = a.Reason;
            btn.Text = a.ActionLabel;
            ThemeTokens.StyleButton(btn, active: isPrimary && a.Severity != AlertSeverity.Critical,
                primary: a.Severity == AlertSeverity.ActionNeeded,
                danger: a.Severity == AlertSeverity.Critical);
        }

        ApplyCollapsed(shown);
    }

    private void ApplyCollapsed(int alertCount = -1)
    {
        if (alertCount < 0) alertCount = lastBrief?.Alerts.Length ?? 1;
        alertCount = Math.Clamp(alertCount, 1, 3);
        bodyPanel.Visible = !collapsed;
        toggleBtn.Text = collapsed ? "+" : "−";
        Size = collapsed ? new(300, 34) : new(300, 32 + 166 + alertCount * 44 + 8);
    }
}
