using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

public sealed record SearchHit(string Kind, string Id, string Title, string Subtitle, Action OnSelect);

/// <summary>
/// Quick search command palette (Ctrl/Cmd+F or /). Searches sites, routes, ministers,
/// contracts, and active freight orders within the player's current visibility (GDD 09 §5.1).
/// </summary>
public sealed partial class SearchOverlay : Control
{
    private readonly Font font;
    private readonly LineEdit input;
    private readonly List<(Button Btn, Label Title, Label Sub)> rows = [];
    private List<SearchHit> allHits = [];
    private List<SearchHit> filtered = [];

    public event Action? Closed;

    public SearchOverlay(Font font)
    {
        this.font = font;
        Position = new(530, 128);
        Size = new(540, 384);
        ZIndex = 50;
        Visible = false;

        var bg = new Panel { Position = Vector2.Zero, Size = Size };
        bg.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("091e22fa"), ThemeTokens.Gold, 8, 2, 20, new(0, 8)));
        AddChild(bg);

        ThemeTokens.MakeLabel(this, "快速定位与检索  (Ctrl/Cmd+F)", 18, 12, 320, 22, 13, ThemeTokens.Gold, font);
        ThemeTokens.MakeButton(this, "×", 494, 10, 32, 26, 16, font, Close);

        input = new LineEdit
        {
            Position = new(18, 42),
            Size = new(504, 36),
            PlaceholderText = "搜索节点、线路、神兽、合同或运单号（如：上海、SA、应龙、油港）"
        };
        input.AddThemeFontOverride("font", font);
        input.AddThemeFontSizeOverride("font_size", 14);
        input.AddThemeColorOverride("font_color", ThemeTokens.PaperLight);
        input.AddThemeColorOverride("font_placeholder_color", ThemeTokens.Dim);
        input.AddThemeStyleboxOverride("normal", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.BrassLine, 5, 1));
        input.AddThemeStyleboxOverride("focus", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.GoldBright, 5, 1));
        input.TextChanged += _ => ApplyFilter();
        input.TextSubmitted += _ => Activate(0);
        AddChild(input);

        for (int i = 0; i < 6; i++)
        {
            int idx = i;
            int y = 90 + i * 46;
            var btn = ThemeTokens.MakeButton(this, "", 18, y, 504, 40, 13, font, () => Activate(idx));
            var t = ThemeTokens.MakeLabel(btn, "", 14, 3, 280, 20, 13, ThemeTokens.PaperLight, font);
            var s = ThemeTokens.MakeLabel(btn, "", 14, 21, 476, 16, 11, ThemeTokens.Dim, font);
            rows.Add((btn, t, s));
        }
    }

    public bool IsEditing => Visible && input.HasFocus();

    public void Open(List<SearchHit> entries)
    {
        allHits = entries;
        input.Text = "";
        Visible = true;
        ApplyFilter();
        input.GrabFocus();
    }

    public void Close()
    {
        Visible = false;
        input.ReleaseFocus();
        Closed?.Invoke();
    }

    public List<SearchHit> Query(string text, List<SearchHit> entries)
    {
        string q = (text ?? "").Trim();
        if (string.IsNullOrEmpty(q)) return entries.Take(6).ToList();
        return entries
            .Where(e => e.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Kind.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(6)
            .ToList();
    }

    private void ApplyFilter()
    {
        filtered = Query(input.Text, allHits);
        for (int i = 0; i < rows.Count; i++)
        {
            var (btn, title, sub) = rows[i];
            if (i < filtered.Count)
            {
                var h = filtered[i];
                btn.Visible = true;
                title.Text = $"[{h.Kind}]  {h.Title}";
                sub.Text = h.Subtitle;
            }
            else
            {
                btn.Visible = false;
            }
        }
    }

    private void Activate(int index)
    {
        if (index < 0 || index >= filtered.Count) return;
        var hit = filtered[index];
        Close();
        hit.OnSelect();
    }
}
