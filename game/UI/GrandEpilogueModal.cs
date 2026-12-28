using Godot;
using System;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Full-screen ceremonial 1936–1949 Grand Campaign Epilogue modal (《时代终章史册》).
/// Celebrates 14 years of rewritten history with KPI cards, 4 archival chapters,
/// and personalized farewell lines from all Six Divine Beasts.
/// </summary>
public sealed partial class GrandEpilogueModal : Control
{
    private readonly Font font;
    private readonly ImageTexture[] portraits;

    private readonly Label headlineLbl, verdictLbl;
    private readonly Panel verdictBox;
    private readonly Label[] kpiVals = new Label[4];
    private readonly Label chaptersLbl, outlookLbl;
    private readonly ScrollContainer chaptersScroll;
    private readonly VBoxContainer beastsBox;

    public event Action? SaveRequested;
    public event Action? EnterSandboxRequested;
    public event Action? CloseRequested;

    public GrandEpilogueModal(Font font, ImageTexture[] portraits)
    {
        this.font = font;
        this.portraits = portraits;
        SetAnchorsPreset(LayoutPreset.FullRect);
        ZIndex = 58;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;

        AddChild(new ColorRect { Position = Vector2.Zero, Size = new(1600, 900), Color = new Color("031216d4"), MouseFilter = MouseFilterEnum.Stop });

        var frame = new Panel { Position = new(200, 96), Size = new(1200, 704) };
        frame.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("091e23fa"), ThemeTokens.Gold, 8, 2, 26, new(0, 10)));
        AddChild(frame);

        var qFace = new CirclePortrait { Position = new(26, 20), Size = new(74, 74), RimColor = ThemeTokens.GoldBright, RimWidth = 2.4f };
        qFace.SetTexture(portraits[0]);
        frame.AddChild(qFace);

        ThemeTokens.MakeLabel(frame, "潮汐十四载 · 时代终章史册（1936 — 1949+）", 116, 18, 760, 22, 13, ThemeTokens.Gold, font);
        headlineLbl = ThemeTokens.MakeLabel(frame, "", 116, 42, 850, 44, 24, ThemeTokens.PaperLight, font);

        verdictBox = new Panel { Position = new(992, 26), Size = new(134, 46) };
        verdictBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, ThemeTokens.Mint, 5, 2));
        frame.AddChild(verdictBox);
        verdictLbl = ThemeTokens.MakeLabel(verdictBox, "", 0, 0, 134, 46, 18, ThemeTokens.Mint, font, HorizontalAlignment.Center);

        ThemeTokens.MakeButton(frame, "×", 1142, 22, 34, 34, 18, font, () => { Visible = false; CloseRequested?.Invoke(); });

        string[] kTitles = ["终局世界秩序", "战略燃油 / 备件", "财政结余", "民生满意度 / 断供"];
        for (int i = 0; i < 4; i++)
        {
            var card = new Panel { Position = new(26 + i * 291, 108), Size = new(275, 68) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.BrassLine, 6, 1));
            frame.AddChild(card);
            ThemeTokens.MakeLabel(card, kTitles[i], 14, 8, 247, 18, 12, ThemeTokens.Dim, font);
            kpiVals[i] = ThemeTokens.MakeLabel(card, "", 14, 29, 247, 30, i == 0 ? 15 : 20, ThemeTokens.GoldBright, font);
        }

        // Left warm archival chronicle sheet
        var sheet = new Panel { Position = new(26, 192), Size = new(618, 434) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 10));
        frame.AddChild(sheet);

        ThemeTokens.MakeLabel(sheet, "本局《潮汐史册》摘要", 22, 14, 300, 24, 16, ThemeTokens.PaperInk, font);
        sheet.AddChild(new ColorRect { Position = new(22, 42), Size = new(574, 1), Color = ThemeTokens.PaperRule });

        chaptersScroll = new ScrollContainer
        {
            Name = "GrandChapters", Position = new(22, 54), Size = new(574, 312),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        sheet.AddChild(chaptersScroll);
        chaptersLbl = ThemeTokens.MakeLabel(chaptersScroll, "", 0, 0, 554, 312, 14, new Color("223d3e"), font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        chaptersLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        sheet.AddChild(new ColorRect { Position = new(22, 376), Size = new(574, 1), Color = ThemeTokens.PaperRule });
        outlookLbl = ThemeTokens.MakeLabel(sheet, "", 22, 386, 574, 38, 12, ThemeTokens.Vermilion, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        // Right Six-Beast Farewell Column
        var rightCard = new Panel { Position = new(662, 192), Size = new(512, 434) };
        rightCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0e292e"), ThemeTokens.BrassLine, 6, 1));
        frame.AddChild(rightCard);
        ThemeTokens.MakeLabel(rightCard, "神兽内阁六席 · 时代终章寄语", 16, 12, 360, 22, 14, ThemeTokens.GoldBright, font);
        rightCard.AddChild(new ColorRect { Position = new(16, 38), Size = new(480, 1), Color = ThemeTokens.BrassLine });

        beastsBox = new VBoxContainer { Position = new(14, 48), Size = new(484, 376) };
        beastsBox.AddThemeConstantOverride("separation", 6);
        rightCard.AddChild(beastsBox);

        // Footer
        ThemeTokens.MakeButton(frame, "返回大战略总览", 26, 644, 180, 40, 13, font, () => { Visible = false; CloseRequested?.Invoke(); });
        ThemeTokens.MakeButton(frame, "保存终章档案", 220, 644, 160, 40, 13, font, () => SaveRequested?.Invoke());
        ThemeTokens.MakeButton(frame, "步入 1950+ 无限沙盒 →", 880, 644, 294, 40, 14, font, () =>
        {
            Visible = false;
            EnterSandboxRequested?.Invoke();
        }, primary: true);
    }

    public void Open(GrandEpilogueReport ep)
    {
        headlineLbl.Text = ep.Headline;
        verdictLbl.Text = ep.EraVerdict;
        Color vc = ep.ShortageDays == 0 ? ThemeTokens.Mint : ThemeTokens.GoldBright;
        verdictLbl.AddThemeColorOverride("font_color", vc);
        verdictBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, vc, 5, 2));

        kpiVals[0].Text = ep.WorldOrderTitle;
        kpiVals[1].Text = $"{ep.EndFuel:N0} / {ep.EndControlUnits:N0}";
        kpiVals[2].Text = $"{ep.EndTreasury:N0}";
        kpiVals[3].Name = "GrandSupplyDays";
        kpiVals[3].Text = $"{ep.FinalSatisfaction:F2} · {GrandSupplyRecord.Name(ep.ShortageDays)}";
        kpiVals[3].AddThemeColorOverride("font_color", ep.ShortageDays == 0 ? ThemeTokens.Mint : ThemeTokens.Amber);

        chaptersLbl.Text = string.Join("\n\n", ep.Chapters);
        chaptersScroll.ScrollVertical = 0;
        outlookLbl.Text = ep.Outlook1950s;

        foreach (var child in beastsBox.GetChildren()) child.QueueFree();
        foreach (var b in ep.BeastFarewells)
        {
            var row = new Panel { CustomMinimumSize = new(482, 56) };
            row.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("13343a"), new Color("d7b06b40"), 5, 1));
            beastsBox.AddChild(row);

            var av = new CirclePortrait { Position = new(8, 7), Size = new(42, 42), RimColor = ThemeTokens.Gold, RimWidth = 1.6f };
            av.SetTexture(portraits[Math.Clamp(b.AdvisorIndex, 0, portraits.Length - 1)]);
            row.AddChild(av);

            ThemeTokens.MakeLabel(row, $"{b.Name}  ·  {b.Role}", 60, 4, 412, 18, 12, ThemeTokens.GoldBright, font);
            ThemeTokens.MakeLabel(row, $"“{b.Farewell}”", 60, 22, 412, 30, 11, ThemeTokens.Foreground, font,
                HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
        }

        FeedbackOverlay.AnimateOpen(this, 10f);
    }
}
