using Godot;
using System;
using System.Collections.Generic;

namespace Tide.Client.UI;

/// <summary>
/// Global juice &amp; feedback layer (Layer 4):
/// 1) Stacked auto-dismissing Toast notifications (replaces buried single-line drawer feedback)
/// 2) Floating KPI delta popups under top-bar metrics (+5,000 / -2,000 / +2.00)
/// 3) Subtle vermilion crisis vignette pulse on sudden fuel gaps or high-risk alerts
/// 4) Helper AnimateOpen() for smooth drawer/modal transitions
/// </summary>
public sealed partial class FeedbackOverlay : Control
{
    private sealed class ToastEntry
    {
        public Panel Card = null!;
        public float Life;
        public float MaxLife;
    }

    private readonly Font font;
    private readonly List<ToastEntry> toasts = [];
    private readonly ColorRect vignetteTop, vignetteBottom, vignetteLeft, vignetteRight;
    private float crisisPulse;

    public FeedbackOverlay(Font font)
    {
        this.font = font;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 70;

        Color clearRed = new(0.68f, 0.22f, 0.16f, 0f);
        vignetteTop = new ColorRect { Position = new(0, 0), Size = new(1600, 10), Color = clearRed, MouseFilter = MouseFilterEnum.Ignore };
        vignetteBottom = new ColorRect { Position = new(0, 890), Size = new(1600, 10), Color = clearRed, MouseFilter = MouseFilterEnum.Ignore };
        vignetteLeft = new ColorRect { Position = new(0, 0), Size = new(10, 900), Color = clearRed, MouseFilter = MouseFilterEnum.Ignore };
        vignetteRight = new ColorRect { Position = new(1590, 0), Size = new(10, 900), Color = clearRed, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(vignetteTop);
        AddChild(vignetteBottom);
        AddChild(vignetteLeft);
        AddChild(vignetteRight);
    }

    public void PushToast(string message, bool isAlert = false, float duration = 3.8f)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        // Keep at most 3 concurrent stacked toasts
        while (toasts.Count >= 3)
        {
            toasts[0].Card.QueueFree();
            toasts.RemoveAt(0);
        }

        Color bg = isAlert ? new Color("44201bf2") : new Color("0d2d33f2");
        Color border = isAlert ? ThemeTokens.Alert : ThemeTokens.Gold;
        Color txt = isAlert ? new Color("ffd8ce") : ThemeTokens.PaperLight;

        var card = new Panel
        {
            Position = new(896, 114 + toasts.Count * 52),
            Size = new(338, 44),
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1, 1, 1, 0)
        };
        card.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(bg, border, 6, 1, 12, new(0, 4)));
        card.AddChild(new ColorRect
        {
            Position = new(0, 6),
            Size = new(4, 32),
            Color = border,
            MouseFilter = MouseFilterEnum.Ignore
        });
        card.AddChild(new IconGlyph(isAlert ? IconKind.Alert : IconKind.Check, border, 16)
        {
            Position = new(12, 14)
        });
        ThemeTokens.MakeLabel(card, message, 36, 3, 292, 38, 12, txt, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
        AddChild(card);

        var tw = CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(card, "modulate:a", 1f, 0.16f);
        tw.TweenProperty(card, "position:x", 896f, 0.2f).From(924f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);

        toasts.Add(new ToastEntry { Card = card, Life = duration, MaxLife = duration });
        ReflowToasts();
    }

    public void SpawnKpiDelta(int kpiIndex, string text, Color color)
    {
        float x = 188 + kpiIndex * 176 + 88;
        float y = 42;
        var lbl = new Label
        {
            Position = new(x - 50, y),
            Size = new(100, 20),
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        lbl.AddThemeFontOverride("font", font);
        lbl.AddThemeFontSizeOverride("font_size", 13);
        lbl.AddThemeColorOverride("font_color", color);
        lbl.AddThemeColorOverride("font_outline_color", ThemeTokens.DeepVoid);
        lbl.AddThemeConstantOverride("outline_size", 3);
        AddChild(lbl);

        var tw = CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(lbl, "position:y", y - 20f, 1.05f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(lbl, "modulate:a", 0f, 1.05f).SetDelay(0.20f);
        tw.Chain().TweenCallback(Callable.From(() => lbl.QueueFree()));
    }

    public void TriggerCrisisPulse(float strength = 1.0f)
    {
        crisisPulse = Math.Clamp(strength, 0f, 1.5f);
    }

    public static void AnimateOpen(Control target, float slideY = 12f)
    {
        target.Visible = true;
        target.Modulate = new Color(1, 1, 1, 0f);
        Vector2 home = target.Position;
        if (target.HasMeta("home_y")) home.Y = (float)target.GetMeta("home_y");
        else target.SetMeta("home_y", home.Y);

        target.Position = new(home.X, home.Y + slideY);
        var tw = target.CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(target, "modulate:a", 1f, 0.18f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(target, "position:y", home.Y, 0.22f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void ReflowToasts()
    {
        for (int i = 0; i < toasts.Count; i++)
        {
            float targetY = 114 + i * 52;
            var card = toasts[i].Card;
            var tw = CreateTween();
            tw.TweenProperty(card, "position:y", targetY, 0.16f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (crisisPulse > 0f)
        {
            crisisPulse = MathF.Max(0f, crisisPulse - dt * 1.15f);
            float alpha = MathF.Sin(crisisPulse * MathF.PI) * 0.52f;
            var c = new Color(0.78f, 0.25f, 0.18f, Math.Clamp(alpha, 0f, 0.55f));
            vignetteTop.Color = c;
            vignetteBottom.Color = c;
            vignetteLeft.Color = c;
            vignetteRight.Color = c;
        }

        if (toasts.Count == 0) return;
        bool removed = false;
        for (int i = toasts.Count - 1; i >= 0; i--)
        {
            var t = toasts[i];
            t.Life -= dt;
            if (t.Life <= 0.45f && t.Life > 0f)
                t.Card.Modulate = new Color(1, 1, 1, Math.Clamp(t.Life / 0.45f, 0f, 1f));
            else if (t.Life <= 0f)
            {
                t.Card.QueueFree();
                toasts.RemoveAt(i);
                removed = true;
            }
        }
        if (removed) ReflowToasts();
    }
}
