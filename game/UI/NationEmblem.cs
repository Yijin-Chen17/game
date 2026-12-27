using Godot;
using System;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Procedural vector heraldic flag/emblem header banner for 1936 world nations,
/// replacing repeated domestic steamship art when inspecting foreign powers on the World Map.
/// </summary>
public sealed partial class NationEmblemBanner : Control
{
    private readonly Font font;
    private string nationCode = "CHN";
    private string nationName = "现代中国";
    private string capitalName = "上海";
    private string eraLabel = "2025 现代文明";
    private Color accent = ThemeTokens.Gold;
    private WorldDiplomaticStatus status = WorldDiplomaticStatus.Allied;
    private bool isOccupied;
    private string? originalOwnerName;

    public NationEmblemBanner(Font font)
    {
        this.font = font;
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
    }

    public void Bind(WorldNationDef nation, WorldDiplomaticStatus rel, bool occupied = false, string? origOwner = null)
    {
        nationCode = nation.Code;
        nationName = nation.Name;
        capitalName = nation.CapitalName;
        eraLabel = nation.EraLabel;
        accent = new Color(nation.ColorHex);
        status = rel;
        isOccupied = occupied;
        originalOwnerName = origOwner;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, Size);
        // Deep cartographic gradient backdrop tinted by nation color
        Color bgDark = accent.Darkened(0.72f) with { A = 1f };
        Color bgMid = accent.Darkened(0.55f) with { A = 1f };
        DrawRect(rect, bgDark);
        DrawColoredPolygon([new(0, 0), new(Size.X * 0.65f, 0), new(Size.X * 0.45f, Size.Y), new(0, Size.Y)], bgMid);

        // Subtle cartographic gridlines
        for (float x = 24; x < Size.X; x += 28)
            DrawLine(new(x, 0), new(x, Size.Y), new Color("d7b06b14"), 1f);
        DrawLine(new(0, Size.Y * 0.5f), new(Size.X, Size.Y * 0.5f), new Color("d7b06b18"), 1f);

        // Procedural vector flag/emblem card on left
        var flagRect = new Rect2(10, (Size.Y - 38) * 0.5f, 60, 38);
        DrawNationFlag(this, flagRect, nationCode, accent);
        DrawRect(flagRect, ThemeTokens.Brass, false, 1.2f);

        // Nation identity & diplomatic badge on right
        float tx = 82f;
        DrawString(font, new(tx, 23), nationName, HorizontalAlignment.Left, Size.X - tx - 10, 14, ThemeTokens.PaperLight);
        string sub = isOccupied && !string.IsNullOrEmpty(originalOwnerName)
            ? $"原属 {originalOwnerName} · 军事接管"
            : $"首都 {capitalName} · {eraLabel}";
        DrawString(font, new(tx, 41), sub, HorizontalAlignment.Left, Size.X - tx - 10, 10, ThemeTokens.Dim);

        // Status corner ribbon
        Color stCol = status switch
        {
            WorldDiplomaticStatus.AtWar => ThemeTokens.Alert,
            WorldDiplomaticStatus.TradePartner or WorldDiplomaticStatus.Allied => ThemeTokens.Mint,
            WorldDiplomaticStatus.Embargoed => ThemeTokens.Amber,
            _ => ThemeTokens.Gold
        };
        DrawRect(new Rect2(Size.X - 4, 0, 4, Size.Y), stCol);
    }

    public static void DrawNationFlag(CanvasItem canvas, Rect2 r, string code, Color fallback)
    {
        Vector2 p = r.Position;
        Vector2 s = r.Size;
        switch (code)
        {
            case "CHN":
                canvas.DrawRect(r, new Color("b82924"));
                DrawStar(canvas, p + new Vector2(s.X * 0.28f, s.Y * 0.36f), s.Y * 0.22f, new Color("f7d259"));
                DrawStar(canvas, p + new Vector2(s.X * 0.50f, s.Y * 0.20f), s.Y * 0.08f, new Color("f7d259"));
                DrawStar(canvas, p + new Vector2(s.X * 0.58f, s.Y * 0.36f), s.Y * 0.08f, new Color("f7d259"));
                DrawStar(canvas, p + new Vector2(s.X * 0.54f, s.Y * 0.54f), s.Y * 0.08f, new Color("f7d259"));
                DrawStar(canvas, p + new Vector2(s.X * 0.44f, s.Y * 0.64f), s.Y * 0.08f, new Color("f7d259"));
                break;
            case "JPN":
                canvas.DrawRect(r, new Color("ebe5d8"));
                canvas.DrawCircle(p + s * 0.5f, s.Y * 0.29f, new Color("b82428"));
                break;
            case "SOV":
                canvas.DrawRect(r, new Color("a6201c"));
                DrawStar(canvas, p + new Vector2(s.X * 0.26f, s.Y * 0.34f), s.Y * 0.19f, new Color("f2c95c"));
                canvas.DrawRect(new Rect2(p.X + s.X * 0.16f, p.Y + s.Y * 0.62f, s.X * 0.24f, s.Y * 0.09f), new Color("f2c95c"));
                break;
            case "GBR":
                canvas.DrawRect(r, new Color("1c3566"));
                canvas.DrawLine(p, p + s, new Color("ece6da"), 4.2f);
                canvas.DrawLine(new(p.X + s.X, p.Y), new(p.X, p.Y + s.Y), new Color("ece6da"), 4.2f);
                canvas.DrawLine(p, p + s, new Color("b8252a"), 1.8f);
                canvas.DrawLine(new(p.X + s.X, p.Y), new(p.X, p.Y + s.Y), new Color("b8252a"), 1.8f);
                canvas.DrawRect(new Rect2(p.X + s.X * 0.40f, p.Y, s.X * 0.20f, s.Y), new Color("ece6da"));
                canvas.DrawRect(new Rect2(p.X, p.Y + s.Y * 0.36f, s.X, s.Y * 0.28f), new Color("ece6da"));
                canvas.DrawRect(new Rect2(p.X + s.X * 0.44f, p.Y, s.X * 0.12f, s.Y), new Color("b8252a"));
                canvas.DrawRect(new Rect2(p.X, p.Y + s.Y * 0.42f, s.X, s.Y * 0.16f), new Color("b8252a"));
                break;
            case "USA":
                canvas.DrawRect(r, new Color("ece5d8"));
                for (int i = 0; i < 7; i += 2)
                    canvas.DrawRect(new Rect2(p.X, p.Y + s.Y * i / 7f, s.X, s.Y / 7f), new Color("a8282b"));
                canvas.DrawRect(new Rect2(p.X, p.Y, s.X * 0.44f, s.Y * 0.56f), new Color("1f3864"));
                DrawStar(canvas, p + new Vector2(s.X * 0.22f, s.Y * 0.28f), s.Y * 0.13f, new Color("ece5d8"));
                break;
            case "FRA":
                canvas.DrawRect(new Rect2(p.X, p.Y, s.X / 3f, s.Y), new Color("223d73"));
                canvas.DrawRect(new Rect2(p.X + s.X / 3f, p.Y, s.X / 3f, s.Y), new Color("ebe5d8"));
                canvas.DrawRect(new Rect2(p.X + s.X * 2f / 3f, p.Y, s.X / 3f, s.Y), new Color("b52b2a"));
                break;
            case "ITA":
                canvas.DrawRect(new Rect2(p.X, p.Y, s.X / 3f, s.Y), new Color("276e47"));
                canvas.DrawRect(new Rect2(p.X + s.X / 3f, p.Y, s.X / 3f, s.Y), new Color("ebe5d8"));
                canvas.DrawRect(new Rect2(p.X + s.X * 2f / 3f, p.Y, s.X / 3f, s.Y), new Color("b52b2a"));
                break;
            case "GER":
                canvas.DrawRect(new Rect2(p.X, p.Y, s.X, s.Y / 3f), new Color("232629"));
                canvas.DrawRect(new Rect2(p.X, p.Y + s.Y / 3f, s.X, s.Y / 3f), new Color("e6dfd0"));
                canvas.DrawRect(new Rect2(p.X, p.Y + s.Y * 2f / 3f, s.X, s.Y / 3f), new Color("a82524"));
                break;
            case "HOL":
                canvas.DrawRect(new Rect2(p.X, p.Y, s.X, s.Y / 3f), new Color("b53429"));
                canvas.DrawRect(new Rect2(p.X, p.Y + s.Y / 3f, s.X, s.Y / 3f), new Color("ebe5d8"));
                canvas.DrawRect(new Rect2(p.X, p.Y + s.Y * 2f / 3f, s.X, s.Y / 3f), new Color("244a82"));
                break;
            case "POL":
                canvas.DrawRect(new Rect2(p.X, p.Y, s.X, s.Y * 0.5f), new Color("ebe5d8"));
                canvas.DrawRect(new Rect2(p.X, p.Y + s.Y * 0.5f, s.X, s.Y * 0.5f), new Color("b82b34"));
                break;
            case "TUR":
                canvas.DrawRect(r, new Color("b52429"));
                canvas.DrawCircle(p + new Vector2(s.X * 0.42f, s.Y * 0.5f), s.Y * 0.24f, new Color("ebe5d8"));
                canvas.DrawCircle(p + new Vector2(s.X * 0.48f, s.Y * 0.5f), s.Y * 0.19f, new Color("b52429"));
                DrawStar(canvas, p + new Vector2(s.X * 0.65f, s.Y * 0.5f), s.Y * 0.11f, new Color("ebe5d8"));
                break;
            case "BRA":
                canvas.DrawRect(r, new Color("226b42"));
                canvas.DrawColoredPolygon([
                    p + new Vector2(s.X * 0.5f, s.Y * 0.14f),
                    p + new Vector2(s.X * 0.84f, s.Y * 0.5f),
                    p + new Vector2(s.X * 0.5f, s.Y * 0.86f),
                    p + new Vector2(s.X * 0.16f, s.Y * 0.5f)
                ], new Color("e6c245"));
                canvas.DrawCircle(p + s * 0.5f, s.Y * 0.18f, new Color("223d73"));
                break;
            default:
                canvas.DrawRect(r, fallback.Darkened(0.15f));
                canvas.DrawRect(new Rect2(p.X, p.Y + s.Y * 0.36f, s.X, s.Y * 0.28f), fallback.Lightened(0.32f));
                DrawStar(canvas, p + s * 0.5f, s.Y * 0.16f, ThemeTokens.PaperLight);
                break;
        }
    }

    private static void DrawStar(CanvasItem canvas, Vector2 center, float radius, Color col)
    {
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float ang = -MathF.PI / 2f + i * MathF.PI / 5f;
            float r = i % 2 == 0 ? radius : radius * 0.42f;
            pts[i] = center + new Vector2(MathF.Cos(ang) * r, MathF.Sin(ang) * r);
        }
        canvas.DrawColoredPolygon(pts, col);
    }
}
