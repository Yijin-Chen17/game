using Godot;
using System;
using System.Collections.Generic;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Split-card narrative telegram modal modeled on GDD 09 §9 (04-telegram.png).
/// Enforces U08: opening and previewing options never mutates authoritative state;
/// only clicking the explicit verb confirmation button submits the chosen command once.
/// </summary>
public sealed partial class EventModal : Control
{
    private readonly Font font;
    private readonly Texture2D portArt;
    private readonly Texture2D trainArt;
    private readonly ImageTexture[] portraits;

    private ScenarioEvent? current;
    private int selectedIndex = -1;

    private TextureRect artView = null!;
    private Label locationLabel = null!, senderLabel = null!, serialLabel = null!, stampLabel = null!;
    private Label titleLabel = null!, bodyLabel = null!;
    private CirclePortrait advisorPortrait = null!;
    private Label advisorHeader = null!, advisorBody = null!;
    private Control optionsHost = null!;
    private readonly List<(Button Btn, Panel RadioDot)> optionWidgets = [];
    private Label previewLabel = null!;
    private Button workbenchBtn = null!, deferBtn = null!, confirmBtn = null!;
    private Panel stampBox = null!;
    private string fullBody = "";
    private float bodyReveal;
    private bool bodyDone = true;

    public event Action<ScenarioEvent, EventOption>? OptionConfirmed;
    public event Action<ScenarioEvent>? Deferred;
    public event Action? OpenWorkbenchRequested;

    public ScenarioEvent? CurrentEvent => current;

    public EventModal(Font font, Texture2D portArt, Texture2D trainArt, ImageTexture[] portraits)
    {
        this.font = font;
        this.portArt = portArt;
        this.trainArt = trainArt;
        this.portraits = portraits;

        SetAnchorsPreset(LayoutPreset.FullRect);
        ZIndex = 55;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        Build();
    }

    private void Build()
    {
        // Dimmed backdrop keeping map silhouette visible around the card
        AddChild(new ColorRect
        {
            Position = Vector2.Zero,
            Size = new(1600, 900),
            Color = new Color("031418b8"),
            MouseFilter = MouseFilterEnum.Stop
        });

        var frame = new Panel { Position = new(240, 120), Size = new(1120, 648) };
        frame.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Ink, ThemeTokens.Gold, 6, 2, 24, new(0, 10)));
        AddChild(frame);

        // Left vertical illustration column (420px)
        var artClip = new Control { Position = new(2, 2), Size = new(420, 644), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        frame.AddChild(artClip);
        artView = new TextureRect
        {
            Position = Vector2.Zero,
            Size = new(420, 644),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        artClip.AddChild(artView);

        // Bottom caption scrim over illustration
        var scrim = new ColorRect { Position = new(0, 566), Size = new(420, 78), Color = new Color("04171cc8"), MouseFilter = MouseFilterEnum.Ignore };
        artClip.AddChild(scrim);
        artClip.AddChild(new IconGlyph(IconKind.Ship, ThemeTokens.GoldBright, 18) { Position = new(20, 600) });
        locationLabel = ThemeTokens.MakeLabel(artClip, "", 46, 594, 356, 30, 14, ThemeTokens.PaperLight, font);

        // Right warm archival parchment telegram page (696px)
        var page = new Panel { Position = new(422, 2), Size = new(696, 644) };
        page.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.Paper, ThemeTokens.PaperBorder, 0, 0));
        frame.AddChild(page);

        page.AddChild(new IconGlyph(IconKind.Scroll, new Color("846539"), 18) { Position = new(38, 28) });
        senderLabel = ThemeTokens.MakeLabel(page, "", 64, 24, 380, 26, 14, new Color("745b35"), font);
        serialLabel = ThemeTokens.MakeLabel(page, "", 460, 24, 198, 26, 14, new Color("745b35"), font, HorizontalAlignment.Right);
        page.AddChild(new ColorRect { Position = new(38, 58), Size = new(620, 1), Color = ThemeTokens.PaperRule });

        // Vermilion stamp badge
        stampBox = new Panel { Position = new(564, 76), Size = new(94, 46), MouseFilter = MouseFilterEnum.Ignore };
        stampBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, ThemeTokens.Vermilion, 4, 3));
        page.AddChild(stampBox);
        stampLabel = ThemeTokens.MakeLabel(stampBox, "急电", 0, 0, 94, 46, 22, ThemeTokens.Vermilion, font, HorizontalAlignment.Center);

        titleLabel = ThemeTokens.MakeLabel(page, "", 38, 74, 510, 44, 32, ThemeTokens.PaperInk, font);
        bodyLabel = ThemeTokens.MakeLabel(page, "", 38, 126, 620, 68, 16, new Color("253f40"), font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        page.AddChild(new ColorRect { Position = new(38, 200), Size = new(620, 1), Color = ThemeTokens.PaperRule });

        // Mythological Advisor advice strip
        advisorPortrait = new CirclePortrait { Position = new(38, 214), Size = new(58, 58), RimColor = ThemeTokens.Brass, RimWidth = 2.0f };
        page.AddChild(advisorPortrait);
        advisorHeader = ThemeTokens.MakeLabel(page, "", 112, 212, 546, 22, 14, new Color("1f5b55"), font);
        advisorBody = ThemeTokens.MakeLabel(page, "", 112, 236, 546, 46, 13, new Color("3b4d49"), font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        page.AddChild(new ColorRect { Position = new(38, 288), Size = new(620, 1), Color = ThemeTokens.PaperRule });
        ThemeTokens.MakeLabel(page, "拟定回复", 38, 298, 200, 22, 13, new Color("8a5526"), font);

        optionsHost = new Control { Position = new(38, 326), Size = new(620, 224) };
        page.AddChild(optionsHost);

        // Footer: preview + action buttons
        page.AddChild(new ColorRect { Position = new(38, 560), Size = new(620, 1), Color = ThemeTokens.PaperRule });
        previewLabel = ThemeTokens.MakeLabel(page, "", 38, 568, 620, 22, 13, ThemeTokens.PaperInk, font);
        previewLabel.Name = "TelegramPreview";

        deferBtn = ThemeTokens.MakeButton(page, "暂缓并查看地图", 38, 594, 156, 36, 13, font, () =>
        {
            var ev = current;
            HideModal();
            if (ev != null) Deferred?.Invoke(ev);
        }, onPaper: true);

        workbenchBtn = ThemeTokens.MakeButton(page, "前往调度细调", 206, 594, 140, 36, 13, font, () =>
        {
            HideModal();
            OpenWorkbenchRequested?.Invoke();
        }, onPaper: true);

        confirmBtn = ThemeTokens.MakeButton(page, "请先选择回复方案", 422, 594, 236, 36, 14, font, () =>
        {
            if (current == null || selectedIndex < 0 || selectedIndex >= current.Options.Length) return;
            var opt = current.Options[selectedIndex];
            if (!opt.Enabled) return;
            var ev = current;
            HideModal();
            OptionConfirmed?.Invoke(ev, opt);
        }, active: true, onPaper: true);
        confirmBtn.Name = "TelegramConfirm";
    }

    public void Open(ScenarioEvent ev, int preselectIndex = -1, bool instantReveal = false)
    {
        current = ev;
        selectedIndex = preselectIndex >= 0 && preselectIndex < ev.Options.Length && ev.Options[preselectIndex].Enabled
            ? preselectIndex
            : -1;

        artView.Texture = ev.Art == EventArtKind.Port ? portArt : trainArt;
        // Preserve full locomotive silhouette on landscape train.png; cover cleanly on portrait port.png
        artView.StretchMode = ev.Art == EventArtKind.Train
            ? TextureRect.StretchModeEnum.KeepAspectCentered
            : TextureRect.StretchModeEnum.KeepAspectCovered;
        locationLabel.Text = ev.LocationCaption;
        senderLabel.Text = ev.Sender;
        serialLabel.Text = ev.Serial;
        stampLabel.Text = ev.Stamp;
        titleLabel.Text = ev.Title;
        fullBody = ev.Body;

        if (instantReveal)
        {
            bodyReveal = fullBody.Length;
            bodyDone = true;
            bodyLabel.Text = fullBody;
        }
        else
        {
            bodyReveal = 0f;
            bodyDone = false;
            bodyLabel.Text = "";
        }

        advisorPortrait.SetTexture(portraits[Math.Clamp(ev.AdvisorIndex, 0, portraits.Length - 1)]);
        advisorHeader.Text = $"{ev.AdvisorName}  ·  {ev.AdvisorRole}";
        advisorBody.Text = ev.AdvisorNote;
        workbenchBtn.Visible = ev.CanOpenWorkbench;

        RebuildOptions();
        RefreshSelection();
        Visible = true;

        if (!instantReveal)
        {
            stampBox.Scale = new Vector2(1.22f, 1.22f);
            stampBox.PivotOffset = stampBox.Size * 0.5f;
            var tw = CreateTween();
            tw.TweenProperty(stampBox, "scale", Vector2.One, 0.24f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && !bodyDone)
        {
            RevealAllBody();
            AcceptEvent();
        }
    }

    public override void _Input(InputEvent ev)
    {
        if (!Visible || current == null) return;
        if (ev is not InputEventKey { Pressed: true, Echo: false } key) return;

        if (key.Keycode is >= Key.Key1 and <= Key.Key9)
        {
            int idx = (int)key.Keycode - (int)Key.Key1;
            if (idx < current.Options.Length && current.Options[idx].Enabled)
            {
                RevealAllBody();
                SelectOption(idx);
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (key.Keycode is Key.Enter or Key.KpEnter or Key.Space)
        {
            if (!bodyDone)
            {
                RevealAllBody();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (!confirmBtn.Disabled && selectedIndex >= 0 && selectedIndex < current.Options.Length)
            {
                var chosen = current;
                var opt = chosen.Options[selectedIndex];
                HideModal();
                OptionConfirmed?.Invoke(chosen, opt);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private void RevealAllBody()
    {
        bodyReveal = fullBody.Length;
        bodyDone = true;
        bodyLabel.Text = fullBody;
    }

    public override void _Process(double delta)
    {
        if (!Visible || bodyDone) return;
        bodyReveal += (float)delta * 48f;
        int n = Math.Min(fullBody.Length, (int)bodyReveal);
        bodyLabel.Text = fullBody[..n];
        if (n >= fullBody.Length) bodyDone = true;
    }

    public void HideModal()
    {
        Visible = false;
        current = null;
        selectedIndex = -1;
    }

    public void SelectOption(int idx)
    {
        if (current == null || idx < 0 || idx >= current.Options.Length) return;
        if (!current.Options[idx].Enabled) return;
        selectedIndex = idx;
        RefreshSelection();
    }

    private void RebuildOptions()
    {
        // Two telegrams can open in one frame. Detach the prior controls now so
        // stale clicks and automatic node renames cannot reach the next decision.
        foreach (var child in optionsHost.GetChildren())
        {
            optionsHost.RemoveChild(child);
            child.QueueFree();
        }
        optionWidgets.Clear();
        if (current == null) return;

        int count = current.Options.Length;
        int rowH = count <= 2 ? 84 : 66;
        int gap = count <= 2 ? 14 : 10;

        for (int i = 0; i < count; i++)
        {
            int idx = i;
            var opt = current.Options[i];
            int y = i * (rowH + gap);

            var btn = new Button
            {
                Position = new(0, y),
                Size = new(620, rowH),
                Disabled = !opt.Enabled,
                MouseDefaultCursorShape = opt.Enabled ? CursorShape.PointingHand : CursorShape.Forbidden
            };
            btn.Name = $"TelegramOption{idx}";
            btn.Pressed += () => SelectOption(idx);
            optionsHost.AddChild(btn);

            var radioOuter = new Panel { Position = new(18, rowH / 2 - 9), Size = new(18, 18), MouseFilter = MouseFilterEnum.Ignore };
            radioOuter.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, new Color("6d654d"), 9, 2));
            btn.AddChild(radioOuter);

            var radioDot = new Panel { Position = new(22, rowH / 2 - 5), Size = new(10, 10), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
            radioDot.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("1f5d54"), new Color("1f5d54"), 5, 0));
            btn.AddChild(radioDot);

            string titleText = opt.Enabled ? $"[{i + 1}]  {opt.Title}" : $"[{i + 1}]  {opt.Title}  [不可执行]";
            ThemeTokens.MakeLabel(btn, titleText, 48, 9, 554, 24, 15,
                opt.Enabled ? ThemeTokens.PaperInk : ThemeTokens.Vermilion, font);
            string subText = opt.Enabled ? opt.Summary : $"限制原因：{opt.DisabledReason}";
            ThemeTokens.MakeLabel(btn, subText, 48, 35, 554, rowH - 40, 12,
                opt.Enabled ? ThemeTokens.PaperMuted : new Color("8d493b"), font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

            optionWidgets.Add((btn, radioDot));
        }
    }

    private void RefreshSelection()
    {
        if (current == null) return;
        for (int i = 0; i < optionWidgets.Count; i++)
        {
            var (btn, dot) = optionWidgets[i];
            bool chosen = i == selectedIndex;
            bool enabled = current.Options[i].Enabled;
            dot.Visible = chosen;
            var style = !enabled
                ? ThemeTokens.MakeFlat(new Color("e4dac288"), new Color("a83e2b55"), 4, 1)
                : chosen
                    ? ThemeTokens.MakeFlat(new Color("2261551a"), new Color("225d53"), 4, 2)
                    : ThemeTokens.MakeFlat(new Color("f8f1e0"), ThemeTokens.PaperBorder, 4, 1);
            btn.AddThemeStyleboxOverride("normal", style);
            btn.AddThemeStyleboxOverride("hover", ThemeTokens.MakeFlat(new Color("22615514"), new Color("225d53"), 4, 2));
            btn.AddThemeStyleboxOverride("pressed", style);
            btn.AddThemeStyleboxOverride("disabled", style);
        }

        if (selectedIndex >= 0 && selectedIndex < current.Options.Length)
        {
            var opt = current.Options[selectedIndex];
            previewLabel.Text = opt.PreviewText;
            confirmBtn.Text = $"{opt.ActionVerb} (Enter) →";
            confirmBtn.Disabled = false;
        }
        else
        {
            previewLabel.Text = "请选择上方一项回复以预览后果（尚未修改正式状态）。";
            confirmBtn.Text = "请先选择回复方案";
            confirmBtn.Disabled = true;
        }
    }
}
