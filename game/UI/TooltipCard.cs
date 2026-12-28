using Godot;
using System;
using System.Collections.Generic;

namespace Tide.Client.UI;

public sealed record TooltipLine(string Key, string Value, Color? ValueColor = null);

public sealed record TooltipContent(
    string Title,
    string? Subtitle,
    IReadOnlyList<TooltipLine> Lines,
    string? Note = null,
    IconKind? Icon = null);

/// <summary>
/// Paradox-style contextual breakdown tooltip card with automatic viewport edge clamping.
/// Shows multi-line causal formulas on hover without polluting the base HUD (Shneiderman / Tufte).
/// </summary>
public sealed partial class TooltipCard : Control
{
    private readonly Font font;
    private TooltipContent? content;
    internal TooltipContent? Displayed => content;
    private Vector2 targetPos;
    private float fade;

    public TooltipCard(Font font)
    {
        this.font = font;
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 60;
        Visible = false;
    }

    public void ShowAt(TooltipContent data, Vector2 anchorGlobal)
    {
        content = data;
        targetPos = anchorGlobal;
        Visible = true;
        QueueRedraw();
    }

    public void HideCard()
    {
        content = null;
        fade = 0;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (content == null || fade >= 1f) return;
        fade = MathF.Min(1f, fade + (float)delta * 9f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (content == null) return;

        float width = 324f;
        float yCursor = 14f;
        float titleH = 26f;
        float subH = string.IsNullOrEmpty(content.Subtitle) ? 0f : 18f;
        float lineH = 22f;
        float noteH = 0f;
        if (!string.IsNullOrEmpty(content.Note))
        {
            int lines = Math.Max(1, (int)Math.Ceiling(content.Note.Length / 21.0));
            noteH = 14f + lines * 18f;
        }
        float height = yCursor + titleH + subH + 10f + content.Lines.Count * lineH + noteH + 14f;

        Vector2 pos = targetPos + new Vector2(18, 18);
        Vector2 vp = GetViewportRect().Size;
        if (pos.X + width + 14 > vp.X) pos.X = MathF.Max(12, targetPos.X - width - 16);
        if (pos.Y + height + 14 > vp.Y) pos.Y = MathF.Max(12, vp.Y - height - 14);
        pos.X = MathF.Max(12, pos.X);
        pos.Y = MathF.Max(12, pos.Y);

        var rect = new Rect2(pos, new Vector2(width, height));
        // Soft drop shadow
        DrawRect(new Rect2(pos + new Vector2(0, 5), rect.Size), new Color(0, 0, 0, 0.45f * fade));
        // Main bevel card
        DrawRect(rect, new Color(ThemeTokens.Ink.R, ThemeTokens.Ink.G, ThemeTokens.Ink.B, 0.96f * fade));
        DrawRect(rect, new Color(ThemeTokens.Brass.R, ThemeTokens.Brass.G, ThemeTokens.Brass.B, 0.78f * fade), false, 1.4f);
        DrawRect(new Rect2(pos + new Vector2(1, 1), new Vector2(width - 2, 2)), new Color(ThemeTokens.Gold.R, ThemeTokens.Gold.G, ThemeTokens.Gold.B, 0.65f * fade));

        float x = pos.X + 14;
        float y = pos.Y + 12;

        if (content.Icon is IconKind icon)
        {
            ThemeTokens.DrawIcon(this, icon, new Vector2(x + 9, y + 11), 18, ThemeTokens.Gold * new Color(1, 1, 1, fade), 1.8f);
            x += 24;
        }

        DrawString(font, new Vector2(x, y + 18), content.Title, HorizontalAlignment.Left, width - 38, 17,
            ThemeTokens.Gold * new Color(1, 1, 1, fade));
        y += titleH;

        if (!string.IsNullOrEmpty(content.Subtitle))
        {
            DrawString(font, new Vector2(pos.X + 14, y + 12), content.Subtitle, HorizontalAlignment.Left, width - 28, 12,
                ThemeTokens.Dim * new Color(1, 1, 1, fade));
            y += subH;
        }

        y += 3;
        DrawLine(new Vector2(pos.X + 14, y), new Vector2(pos.X + width - 14, y), ThemeTokens.BrassLine * new Color(1, 1, 1, fade), 1);
        y += 7;

        foreach (var line in content.Lines)
        {
            DrawString(font, new Vector2(pos.X + 14, y + 15), line.Key, HorizontalAlignment.Left, width * 0.58f, 13,
                ThemeTokens.Dim * new Color(1, 1, 1, fade));
            Color vc = (line.ValueColor ?? ThemeTokens.Foreground) * new Color(1, 1, 1, fade);
            DrawString(font, new Vector2(pos.X + 14, y + 15), line.Value, HorizontalAlignment.Right, width - 28, 13, vc);
            y += lineH;
        }

        if (!string.IsNullOrEmpty(content.Note))
        {
            y += 4;
            DrawLine(new Vector2(pos.X + 14, y), new Vector2(pos.X + width - 14, y), new Color(ThemeTokens.Brass.R, ThemeTokens.Brass.G, ThemeTokens.Brass.B, 0.25f * fade), 1);
            y += 8;
            DrawMultilineString(font, new Vector2(pos.X + 14, y + 12), content.Note, HorizontalAlignment.Left, width - 28, 12, 3,
                ThemeTokens.Mint * new Color(1, 1, 1, fade));
        }
    }
}
