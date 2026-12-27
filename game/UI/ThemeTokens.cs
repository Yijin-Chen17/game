using Godot;
using System;

namespace Tide.Client.UI;

public enum IconKind
{
    Globe, Rail, Cabinet, Archive, Scroll,
    Grain, Fuel, Power, Factory, People,
    Anchor, Ship, Shield, Clock, Play, Pause, Step, FastForward,
    Alert, Check, Close, Plus, Minus, Compass, Eye, Branch, Save, Restart, ArrowRight
}

public static class ThemeTokens
{
    // Core Material Palette — Nautical Chart Ink + Brushed Brass + Archival Parchment + Vermilion Seal
    public static readonly Color DeepVoid = new("07171a");
    public static readonly Color Ink = new("0c2327");
    public static readonly Color InkGlass = new("0c2429e8");
    public static readonly Color InkPanel = new("0e282df0");
    public static readonly Color InkCard = new("13343a");
    public static readonly Color Teal = new("19474c");
    public static readonly Color TealHover = new("245d61");

    public static readonly Color Brass = new("d7b06b");
    public static readonly Color BrassDim = new("8e7448");
    public static readonly Color BrassLine = new("d7b06b66");
    public static readonly Color Gold = new("f2cf88");
    public static readonly Color GoldBright = new("ffe2a8");

    public static readonly Color Paper = new("f3e8cf");
    public static readonly Color PaperLight = new("faf3e2");
    public static readonly Color PaperBorder = new("a89062");
    public static readonly Color PaperInk = new("1b3536");
    public static readonly Color PaperMuted = new("5f624e");
    public static readonly Color PaperRule = new("b5a07688");

    public static readonly Color Foreground = new("f5edda");
    public static readonly Color Dim = new("aec4be");
    public static readonly Color Mint = new("8adab9");
    public static readonly Color MintSoft = new("8adab933");
    public static readonly Color Amber = new("f0b765");
    public static readonly Color Alert = new("ef7e62");
    public static readonly Color Vermilion = new("a83e2b");
    public static readonly Color VermilionSoft = new("ef7e622b");
    public static readonly Color Shadow = new("030e1188");

    public static StyleBoxFlat MakePanel(Color bg, Color border, int radius = 6, int borderWidth = 1,
        int shadowSize = 10, Vector2? shadowOffset = null)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            ShadowColor = Shadow,
            ShadowSize = shadowSize,
            ShadowOffset = shadowOffset ?? new Vector2(0, 4)
        };
        box.SetBorderWidthAll(borderWidth);
        box.SetCornerRadiusAll(radius);
        return box;
    }

    public static StyleBoxFlat MakeFlat(Color bg, Color border, int radius = 5, int borderWidth = 1)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border
        };
        box.SetBorderWidthAll(borderWidth);
        box.SetCornerRadiusAll(radius);
        return box;
    }

    public static StyleBoxFlat MakeButtonBox(Color bg, Color border, int radius = 5, int borderWidth = 1,
        bool shadow = false, int shadowSize = 6, Vector2? shadowOffset = null)
    {
        var box = shadow
            ? MakePanel(bg, border, radius, borderWidth, shadowSize, shadowOffset)
            : MakeFlat(bg, border, radius, borderWidth);
        box.SetContentMargin(Side.Left, 4);
        box.SetContentMargin(Side.Right, 4);
        box.SetContentMargin(Side.Top, 0);
        box.SetContentMargin(Side.Bottom, 0);
        return box;
    }

    public static void StyleButton(Button b, bool active = false, bool primary = false, bool onPaper = false, bool danger = false)
    {
        if (onPaper)
        {
            var normal = active
                ? MakeButtonBox(PaperInk, PaperInk, 4, 1)
                : MakeButtonBox(new Color("eae0c5"), PaperBorder, 4, 1);
            var hover = active
                ? MakeButtonBox(new Color("264e4f"), Brass, 4, 1)
                : MakeButtonBox(PaperLight, PaperInk, 4, 1);
            b.AddThemeStyleboxOverride("normal", normal);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("pressed", MakeButtonBox(Ink, Gold, 4, 1));
            b.AddThemeStyleboxOverride("disabled", MakeButtonBox(new Color("e2d8be88"), new Color("a8906244"), 4, 1));
            b.AddThemeStyleboxOverride("focus", MakeButtonBox(Colors.Transparent, PaperInk, 4, 1));
            b.AddThemeColorOverride("font_color", active ? PaperLight : PaperInk);
            b.AddThemeColorOverride("font_hover_color", active ? GoldBright : PaperInk);
            b.AddThemeColorOverride("font_pressed_color", PaperLight);
            b.AddThemeColorOverride("font_disabled_color", new Color("8c8671"));
            return;
        }

        if (primary)
        {
            b.AddThemeStyleboxOverride("normal", MakeButtonBox(Gold, GoldBright, 5, 1, true, 6, new(0, 2)));
            b.AddThemeStyleboxOverride("hover", MakeButtonBox(GoldBright, PaperLight, 5, 1, true, 8, new(0, 2)));
            b.AddThemeStyleboxOverride("pressed", MakeButtonBox(Brass, PaperLight, 5, 1));
            b.AddThemeStyleboxOverride("disabled", MakeButtonBox(new Color("223a3c"), new Color("47605f"), 5, 1));
            b.AddThemeStyleboxOverride("focus", MakeButtonBox(Colors.Transparent, GoldBright, 5, 1));
            b.AddThemeColorOverride("font_color", Ink);
            b.AddThemeColorOverride("font_hover_color", Ink);
            b.AddThemeColorOverride("font_pressed_color", Ink);
            b.AddThemeColorOverride("font_disabled_color", new Color("6a807c"));
            return;
        }

        if (danger)
        {
            b.AddThemeStyleboxOverride("normal", MakeButtonBox(new Color("46231e"), new Color("a8533f"), 4, 1));
            b.AddThemeStyleboxOverride("hover", MakeButtonBox(new Color("612e26"), Alert, 4, 1));
            b.AddThemeStyleboxOverride("pressed", MakeButtonBox(new Color("321814"), Alert, 4, 1));
            b.AddThemeStyleboxOverride("disabled", MakeButtonBox(new Color("152427"), new Color("304444"), 4, 1));
            b.AddThemeStyleboxOverride("focus", MakeButtonBox(Colors.Transparent, Alert, 4, 1));
            b.AddThemeColorOverride("font_color", new Color("ffd4c7"));
            b.AddThemeColorOverride("font_hover_color", PaperLight);
            b.AddThemeColorOverride("font_pressed_color", PaperLight);
            b.AddThemeColorOverride("font_disabled_color", new Color("5a6f6b"));
            return;
        }

        b.AddThemeStyleboxOverride("normal", MakeButtonBox(active ? new Color("e7c381") : InkCard, active ? GoldBright : new Color("4a6e6b")));
        b.AddThemeStyleboxOverride("hover", MakeButtonBox(active ? GoldBright : TealHover, Gold, 4, 2));
        b.AddThemeStyleboxOverride("pressed", MakeButtonBox(new Color("26555c"), GoldBright, 4, 2));
        b.AddThemeStyleboxOverride("disabled", MakeButtonBox(new Color("0e2124"), new Color("2a4242")));
        b.AddThemeStyleboxOverride("focus", MakeButtonBox(Colors.Transparent, Gold, 5, 1));
        b.AddThemeColorOverride("font_color", active ? Ink : Foreground);
        b.AddThemeColorOverride("font_hover_color", active ? Ink : GoldBright);
        b.AddThemeColorOverride("font_pressed_color", GoldBright);
        b.AddThemeColorOverride("font_disabled_color", new Color("5b736f"));
    }

    public static void StyleGhostTab(Button b, bool active)
    {
        b.AddThemeStyleboxOverride("normal", MakeButtonBox(active ? Gold : Colors.Transparent, active ? GoldBright : Colors.Transparent, 6, active ? 1 : 0));
        b.AddThemeStyleboxOverride("hover", MakeButtonBox(active ? GoldBright : new Color("ffffff16"), active ? PaperLight : BrassLine, 6, 1));
        b.AddThemeStyleboxOverride("pressed", MakeButtonBox(active ? Brass : InkCard, Gold, 6, 1));
        b.AddThemeStyleboxOverride("focus", MakeButtonBox(Colors.Transparent, Gold, 6, 1));
        b.AddThemeColorOverride("font_color", active ? Ink : Foreground);
        b.AddThemeColorOverride("font_hover_color", active ? Ink : GoldBright);
        b.AddThemeColorOverride("font_pressed_color", active ? Ink : Gold);
    }

    /// <summary>Crop one of the 6 mythological beast portraits from the 3x2 cabinet.png atlas into a standalone ImageTexture.</summary>
    public static ImageTexture[] SliceCabinetPortraits(Image atlasImage)
    {
        int pw = atlasImage.GetWidth() / 3;
        int ph = atlasImage.GetHeight() / 2;
        var list = new ImageTexture[6];
        for (int i = 0; i < 6; i++)
        {
            int col = i % 3;
            int row = i / 3;
            var rect = new Rect2I(col * pw, row * ph, pw, ph);
            using var sub = atlasImage.GetRegion(rect);
            sub.GenerateMipmaps();
            list[i] = ImageTexture.CreateFromImage(sub);
        }
        return list;
    }

    public static AtlasTexture PortraitRegion(Texture2D atlas, int index)
    {
        int col = index % 3;
        int row = index / 3;
        float w = atlas.GetWidth() / 3f;
        float h = atlas.GetHeight() / 2f;
        return new AtlasTexture
        {
            Atlas = atlas,
            Region = new Rect2(col * w, row * h, w, h)
        };
    }

    public static Label MakeLabel(Control parent, string text, int x, int y, int w, int h,
        int fontSize, Color color, Font font,
        HorizontalAlignment align = HorizontalAlignment.Left,
        VerticalAlignment valign = VerticalAlignment.Center,
        bool wrap = false)
    {
        var lbl = new Label
        {
            HorizontalAlignment = align,
            VerticalAlignment = valign,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipText = !wrap,
            AutowrapMode = wrap ? TextServer.AutowrapMode.Arbitrary : TextServer.AutowrapMode.Off,
            Position = new(x, y),
            Size = new(w, h),
            Text = text
        };
        lbl.AddThemeFontOverride("font", font);
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", color);
        parent.AddChild(lbl);
        lbl.Size = new(w, h);
        return lbl;
    }

    /// <summary>Global hook invoked whenever any ThemeTokens button is clicked (for subtle tactile click audio/telemetry).</summary>
    public static event Action<Button>? AnyButtonPressed;

    public static Button MakeButton(Control parent, string text, int x, int y, int w, int h,
        int fontSize, Font font, Action onClick, bool active = false, bool primary = false,
        bool onPaper = false, bool danger = false)
    {
        var btn = new Button
        {
            Position = new(x, y),
            Size = new(w, h),
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        btn.AddThemeFontOverride("font", font);
        btn.AddThemeFontSizeOverride("font_size", fontSize);
        StyleButton(btn, active, primary, onPaper, danger);
        btn.Text = text;
        btn.Pressed += () =>
        {
            AnyButtonPressed?.Invoke(btn);
            onClick();
        };
        parent.AddChild(btn);
        btn.Size = new(w, h);
        return btn;
    }

    /// <summary>Draws crisp antialiased vector glyphs scaled cleanly to any square center/size.</summary>
    public static void DrawIcon(CanvasItem canvas, IconKind kind, Vector2 center, float size, Color color, float stroke = 1.9f)
    {
        float r = size * 0.42f;
        Vector2 P(float dx, float dy) => center + new Vector2(dx * r, dy * r);

        switch (kind)
        {
            case IconKind.Grain:
                canvas.DrawLine(P(0, 1.0f), P(0, -0.85f), color, stroke, true);
                canvas.DrawLine(P(0, -0.55f), P(-0.55f, -0.88f), color, stroke, true);
                canvas.DrawLine(P(0, -0.55f), P(0.55f, -0.88f), color, stroke, true);
                canvas.DrawLine(P(0, -0.05f), P(-0.68f, -0.45f), color, stroke, true);
                canvas.DrawLine(P(0, -0.05f), P(0.68f, -0.45f), color, stroke, true);
                canvas.DrawLine(P(0, 0.45f), P(-0.62f, 0.08f), color, stroke, true);
                canvas.DrawLine(P(0, 0.45f), P(0.62f, 0.08f), color, stroke, true);
                break;

            case IconKind.Fuel:
                canvas.DrawPolyline([P(0, -1.0f), P(-0.72f, 0.15f), P(-0.65f, 0.65f), P(0, 0.98f), P(0.65f, 0.65f), P(0.72f, 0.15f), P(0, -1.0f)], color, stroke, true);
                canvas.DrawArc(P(0, 0.28f), r * 0.36f, MathF.PI * 0.25f, MathF.PI * 0.85f, 10, color, stroke * 0.85f, true);
                break;

            case IconKind.Power:
                canvas.DrawColoredPolygon([P(0.22f, -1.0f), P(-0.68f, 0.12f), P(-0.02f, 0.12f), P(-0.22f, 1.0f), P(0.68f, -0.15f), P(0.02f, -0.15f)], color);
                break;

            case IconKind.Factory:
                canvas.DrawPolyline([P(-0.92f, 0.85f), P(-0.92f, -0.15f), P(-0.28f, -0.5f), P(-0.28f, -0.05f), P(0.32f, -0.5f), P(0.32f, -0.05f), P(0.45f, -0.92f), P(0.92f, -0.92f), P(0.92f, 0.85f), P(-0.92f, 0.85f)], color, stroke, true);
                canvas.DrawRect(new Rect2(P(-0.65f, 0.28f), new Vector2(r * 0.32f, r * 0.28f)), color);
                canvas.DrawRect(new Rect2(P(-0.12f, 0.28f), new Vector2(r * 0.32f, r * 0.28f)), color);
                break;

            case IconKind.People:
                canvas.DrawArc(P(0, -0.45f), r * 0.36f, 0, MathF.Tau, 16, color, stroke, true);
                canvas.DrawArc(P(0, 0.82f), r * 0.72f, MathF.PI, MathF.Tau, 16, color, stroke, true);
                break;

            case IconKind.Anchor:
                canvas.DrawArc(P(0, -0.68f), r * 0.22f, 0, MathF.Tau, 14, color, stroke, true);
                canvas.DrawLine(P(0, -0.46f), P(0, 0.88f), color, stroke, true);
                canvas.DrawLine(P(-0.48f, -0.15f), P(0.48f, -0.15f), color, stroke, true);
                canvas.DrawArc(P(0, 0.2f), r * 0.72f, MathF.PI * 0.1f, MathF.PI * 0.9f, 16, color, stroke, true);
                break;

            case IconKind.Ship:
                canvas.DrawPolyline([P(-0.92f, 0.35f), P(0.92f, 0.35f), P(0.62f, 0.86f), P(-0.62f, 0.86f), P(-0.92f, 0.35f)], color, stroke, true);
                canvas.DrawPolyline([P(-0.48f, 0.35f), P(-0.48f, -0.25f), P(0.48f, -0.25f), P(0.48f, 0.35f)], color, stroke, true);
                canvas.DrawRect(new Rect2(P(-0.18f, -0.82f), new Vector2(r * 0.36f, r * 0.56f)), color, false, stroke);
                break;

            case IconKind.Rail:
                canvas.DrawRect(new Rect2(P(-0.62f, -0.82f), new Vector2(r * 1.24f, r * 1.22f)), color, false, stroke);
                canvas.DrawLine(P(-0.62f, -0.05f), P(0.62f, -0.05f), color, stroke, true);
                canvas.DrawCircle(P(-0.32f, 0.2f), r * 0.1f, color);
                canvas.DrawCircle(P(0.32f, 0.2f), r * 0.1f, color);
                canvas.DrawLine(P(-0.45f, 0.42f), P(-0.78f, 0.92f), color, stroke, true);
                canvas.DrawLine(P(0.45f, 0.42f), P(0.78f, 0.92f), color, stroke, true);
                break;

            case IconKind.Globe:
                canvas.DrawArc(center, r * 0.92f, 0, MathF.Tau, 24, color, stroke, true);
                canvas.DrawLine(P(-0.92f, 0), P(0.92f, 0), color, stroke * 0.85f, true);
                canvas.DrawLine(P(0, -0.92f), P(0, 0.92f), color, stroke * 0.85f, true);
                canvas.DrawArc(P(-0.35f, 0), r * 0.85f, -MathF.PI * 0.35f, MathF.PI * 0.35f, 14, color, stroke * 0.75f, true);
                canvas.DrawArc(P(0.35f, 0), r * 0.85f, MathF.PI * 0.65f, MathF.PI * 1.35f, 14, color, stroke * 0.75f, true);
                break;

            case IconKind.Cabinet:
                canvas.DrawPolyline([P(-0.92f, -0.25f), P(0, -0.92f), P(0.92f, -0.25f), P(-0.92f, -0.25f)], color, stroke, true);
                canvas.DrawLine(P(-0.62f, -0.25f), P(-0.62f, 0.68f), color, stroke, true);
                canvas.DrawLine(P(0, -0.25f), P(0, 0.68f), color, stroke, true);
                canvas.DrawLine(P(0.62f, -0.25f), P(0.62f, 0.68f), color, stroke, true);
                canvas.DrawLine(P(-0.96f, 0.82f), P(0.96f, 0.82f), color, stroke, true);
                break;

            case IconKind.Archive:
                canvas.DrawRect(new Rect2(P(-0.85f, -0.68f), new Vector2(r * 1.7f, r * 0.45f)), color, false, stroke);
                canvas.DrawRect(new Rect2(P(-0.72f, -0.22f), new Vector2(r * 1.44f, r * 1.02f)), color, false, stroke);
                canvas.DrawLine(P(-0.28f, 0.25f), P(0.28f, 0.25f), color, stroke, true);
                break;

            case IconKind.Scroll:
                canvas.DrawRect(new Rect2(P(-0.68f, -0.78f), new Vector2(r * 1.36f, r * 1.56f)), color, false, stroke);
                canvas.DrawLine(P(-0.4f, -0.35f), P(0.4f, -0.35f), color, stroke * 0.85f, true);
                canvas.DrawLine(P(-0.4f, 0.05f), P(0.4f, 0.05f), color, stroke * 0.85f, true);
                canvas.DrawLine(P(-0.4f, 0.45f), P(0.18f, 0.45f), color, stroke * 0.85f, true);
                break;

            case IconKind.Shield:
                canvas.DrawPolyline([P(0, -0.95f), P(0.78f, -0.58f), P(0.72f, 0.25f), P(0, 0.96f), P(-0.72f, 0.25f), P(-0.78f, -0.58f), P(0, -0.95f)], color, stroke, true);
                canvas.DrawLine(P(0, -0.45f), P(0, 0.45f), color, stroke * 0.8f, true);
                break;

            case IconKind.Clock:
                canvas.DrawArc(center, r * 0.9f, 0, MathF.Tau, 20, color, stroke, true);
                canvas.DrawLine(P(0, 0), P(0, -0.55f), color, stroke, true);
                canvas.DrawLine(P(0, 0), P(0.45f, 0.22f), color, stroke, true);
                break;

            case IconKind.Play:
                canvas.DrawColoredPolygon([P(-0.42f, -0.75f), P(0.72f, 0), P(-0.42f, 0.75f)], color);
                break;

            case IconKind.Pause:
                canvas.DrawRect(new Rect2(P(-0.55f, -0.72f), new Vector2(r * 0.38f, r * 1.44f)), color);
                canvas.DrawRect(new Rect2(P(0.18f, -0.72f), new Vector2(r * 0.38f, r * 1.44f)), color);
                break;

            case IconKind.Step:
                canvas.DrawColoredPolygon([P(-0.68f, -0.68f), P(0.28f, 0), P(-0.68f, 0.68f)], color);
                canvas.DrawRect(new Rect2(P(0.38f, -0.68f), new Vector2(r * 0.28f, r * 1.36f)), color);
                break;

            case IconKind.FastForward:
                canvas.DrawColoredPolygon([P(-0.82f, -0.62f), P(-0.02f, 0), P(-0.82f, 0.62f)], color);
                canvas.DrawColoredPolygon([P(0.02f, -0.62f), P(0.82f, 0), P(0.02f, 0.62f)], color);
                break;

            case IconKind.Alert:
                canvas.DrawPolyline([P(0, -0.9f), P(0.88f, 0.78f), P(-0.88f, 0.78f), P(0, -0.9f)], color, stroke, true);
                canvas.DrawLine(P(0, -0.25f), P(0, 0.28f), color, stroke, true);
                canvas.DrawCircle(P(0, 0.52f), r * 0.1f, color);
                break;

            case IconKind.Check:
                canvas.DrawPolyline([P(-0.78f, 0.05f), P(-0.22f, 0.62f), P(0.82f, -0.58f)], color, stroke * 1.15f, true);
                break;

            case IconKind.Close:
                canvas.DrawLine(P(-0.62f, -0.62f), P(0.62f, 0.62f), color, stroke, true);
                canvas.DrawLine(P(0.62f, -0.62f), P(-0.62f, 0.62f), color, stroke, true);
                break;

            case IconKind.Plus:
                canvas.DrawLine(P(-0.7f, 0), P(0.7f, 0), color, stroke, true);
                canvas.DrawLine(P(0, -0.7f), P(0, 0.7f), color, stroke, true);
                break;

            case IconKind.Minus:
                canvas.DrawLine(P(-0.7f, 0), P(0.7f, 0), color, stroke, true);
                break;

            case IconKind.Compass:
                canvas.DrawArc(center, r * 0.9f, 0, MathF.Tau, 20, color, stroke, true);
                canvas.DrawColoredPolygon([P(0.42f, -0.42f), P(0.16f, 0.16f), P(-0.42f, 0.42f), P(-0.16f, -0.16f)], color);
                break;

            case IconKind.Eye:
                canvas.DrawArc(P(0, 0.62f), r * 1.1f, -MathF.PI * 0.78f, -MathF.PI * 0.22f, 14, color, stroke, true);
                canvas.DrawArc(P(0, -0.62f), r * 1.1f, MathF.PI * 0.22f, MathF.PI * 0.78f, 14, color, stroke, true);
                canvas.DrawCircle(center, r * 0.24f, color);
                break;

            case IconKind.Branch:
                canvas.DrawLine(P(-0.48f, -0.75f), P(-0.48f, 0.75f), color, stroke, true);
                canvas.DrawPolyline([P(-0.48f, 0.18f), P(0.32f, -0.15f), P(0.45f, -0.55f)], color, stroke, true);
                canvas.DrawCircle(P(-0.48f, -0.75f), r * 0.2f, color);
                canvas.DrawCircle(P(-0.48f, 0.75f), r * 0.2f, color);
                canvas.DrawCircle(P(0.45f, -0.62f), r * 0.2f, color);
                break;

            case IconKind.Save:
                canvas.DrawRect(new Rect2(P(-0.8f, -0.8f), new Vector2(r * 1.6f, r * 1.6f)), color, false, stroke);
                canvas.DrawRect(new Rect2(P(-0.42f, -0.8f), new Vector2(r * 0.84f, r * 0.52f)), color, false, stroke * 0.9f);
                canvas.DrawRect(new Rect2(P(-0.48f, 0.18f), new Vector2(r * 0.96f, r * 0.62f)), color, false, stroke * 0.9f);
                break;

            case IconKind.Restart:
                canvas.DrawArc(center, r * 0.78f, MathF.PI * 0.15f, MathF.PI * 1.75f, 18, color, stroke, true);
                canvas.DrawColoredPolygon([P(0.45f, -0.88f), P(0.95f, -0.35f), P(0.28f, -0.25f)], color);
                break;

            case IconKind.ArrowRight:
                canvas.DrawLine(P(-0.78f, 0), P(0.72f, 0), color, stroke, true);
                canvas.DrawPolyline([P(0.22f, -0.52f), P(0.78f, 0), P(0.22f, 0.52f)], color, stroke, true);
                break;
        }
    }

    public static void DrawSunWaveCrest(CanvasItem canvas, Vector2 center, float radius, Color gold)
    {
        canvas.DrawArc(center, radius, 0, MathF.Tau, 32, gold, 1.8f, true);
        canvas.DrawArc(center, radius * 0.84f, 0, MathF.Tau, 28, new Color(gold.R, gold.G, gold.B, 0.45f), 1.0f, true);
        // Rising sun semicircle
        canvas.DrawArc(center + new Vector2(0, radius * 0.12f), radius * 0.42f, MathF.PI, MathF.Tau, 20, gold, 2.2f, true);
        // Two gentle tide waves
        for (int row = 0; row < 2; row++)
        {
            float y = center.Y + radius * (0.24f + row * 0.24f);
            float span = radius * (row == 0 ? 0.68f : 0.52f);
            canvas.DrawPolyline([
                new(center.X - span, y),
                new(center.X - span * 0.35f, y - 3.5f),
                new(center.X + span * 0.28f, y + 3.0f),
                new(center.X + span, y - 1.0f)
            ], gold, 1.6f, true);
        }
    }
}

public sealed partial class IconGlyph : Control
{
    public IconKind Kind { get; set; }
    public Color Tint { get; set; } = ThemeTokens.Gold;
    public float Stroke { get; set; } = 1.9f;

    public IconGlyph(IconKind kind, Color tint, float size = 22)
    {
        Kind = kind;
        Tint = tint;
        Size = new Vector2(size, size);
        CustomMinimumSize = Size;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        float side = MathF.Min(Size.X, Size.Y);
        ThemeTokens.DrawIcon(this, Kind, Size * 0.5f, side, Tint, Stroke);
    }
}

/// <summary>Draws a portrait cleanly cropped to a circle with an optional brass rim.</summary>
public sealed partial class CirclePortrait : Control
{
    private Texture2D? texture;
    public Color RimColor { get; set; } = ThemeTokens.Gold;
    public float RimWidth { get; set; } = 2.0f;

    public CirclePortrait()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    public void SetTexture(Texture2D tex)
    {
        texture = tex;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 c = Size * 0.5f;
        float r = MathF.Min(Size.X, Size.Y) * 0.5f - RimWidth * 0.5f;
        if (texture != null)
        {
            const int segs = 36;
            var pts = new Vector2[segs];
            var uvs = new Vector2[segs];
            var cols = new Color[segs];
            for (int i = 0; i < segs; i++)
            {
                float ang = i * MathF.Tau / segs;
                Vector2 dir = new(MathF.Cos(ang), MathF.Sin(ang));
                pts[i] = c + dir * r;
                uvs[i] = new Vector2(0.5f, 0.5f) + dir * 0.48f;
                cols[i] = Colors.White;
            }
            DrawPolygon(pts, cols, uvs, texture);
        }
        else
        {
            DrawCircle(c, r, ThemeTokens.DeepVoid);
        }
        DrawArc(c, r, 0, MathF.Tau, 40, RimColor, RimWidth, true);
    }
}
