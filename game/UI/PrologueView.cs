using Godot;
using System;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Full-screen 1936.01.01 Opening Prologue &amp; Title Entry overlay.
/// Introduces the time-slip premise, core 90-day goal, and Six Divine Beasts cabinet
/// with smooth typewriter reveal before handing off to 《第一封回电》.
/// </summary>
public sealed partial class PrologueView : Control
{
    private readonly Font font;
    private readonly Texture2D portArt;
    private readonly Texture2D trainArt;
    private readonly Texture2D terrainArt;
    private readonly ImageTexture[] portraits;

    private int slideIdx;
    private float revealChars;
    private string fullBody = "";
    private bool typingDone;

    private readonly TextureRect bgArt;
    private readonly TextureRect heroArt;
    private readonly Label actTag, timestampLbl, titleLbl, bodyLbl, footnoteLbl, pageDots;
    private readonly Control portraitStrip;
    private readonly Button nextBtn, skipBtn;

    public event Action? Finished;

    public PrologueView(Font font, Texture2D portArt, Texture2D trainArt, Texture2D terrainArt, ImageTexture[] portraits)
    {
        this.font = font;
        this.portArt = portArt;
        this.trainArt = trainArt;
        this.terrainArt = terrainArt;
        this.portraits = portraits;

        SetAnchorsPreset(LayoutPreset.FullRect);
        ZIndex = 90;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;

        bgArt = new TextureRect
        {
            Position = Vector2.Zero,
            Size = new(1600, 900),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Texture = terrainArt,
            Modulate = new Color(0.32f, 0.44f, 0.46f, 1f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(bgArt);
        AddChild(new ColorRect { Position = Vector2.Zero, Size = new(1600, 900), Color = new Color("041418cc"), MouseFilter = MouseFilterEnum.Ignore });

        // Top editorial masthead
        var crest = new CrestWidget(ThemeTokens.GoldBright) { Position = new(80, 44), Size = new(44, 44) };
        AddChild(crest);
        ThemeTokens.MakeLabel(this, "潮  汐  1 9 3 6", 136, 42, 320, 32, 26, ThemeTokens.GoldBright, font);
        ThemeTokens.MakeLabel(this, "架空历史大战略  ·  《第一封回电》序章", 138, 72, 360, 20, 12, ThemeTokens.Dim, font);

        skipBtn = ThemeTokens.MakeButton(this, "跳过序幕，直接执政  →", 1310, 50, 210, 36, 12, font, CompletePrologue);

        // Central archival story card
        var frame = new Panel { Position = new(120, 134), Size = new(1360, 626) };
        frame.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("091f24f2"), ThemeTokens.Gold, 8, 2, 28, new(0, 12)));
        AddChild(frame);

        var heroClip = new Control { Position = new(24, 24), Size = new(560, 578), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        frame.AddChild(heroClip);
        heroArt = new TextureRect
        {
            Position = Vector2.Zero,
            Size = new(560, 578),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        heroClip.AddChild(heroArt);

        var heroFrameBorder = new Panel { Position = new(24, 24), Size = new(560, 578), MouseFilter = MouseFilterEnum.Ignore };
        heroFrameBorder.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(Colors.Transparent, ThemeTokens.Brass, 4, 1));
        frame.AddChild(heroFrameBorder);

        var page = new Panel { Position = new(608, 24), Size = new(728, 578) };
        page.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 1, 10));
        frame.AddChild(page);

        actTag = ThemeTokens.MakeLabel(page, "", 42, 32, 200, 24, 13, ThemeTokens.Vermilion, font);
        timestampLbl = ThemeTokens.MakeLabel(page, "", 240, 32, 446, 24, 13, ThemeTokens.PaperMuted, font, HorizontalAlignment.Right);
        page.AddChild(new ColorRect { Position = new(42, 64), Size = new(644, 1), Color = ThemeTokens.PaperRule, MouseFilter = MouseFilterEnum.Ignore });

        titleLbl = ThemeTokens.MakeLabel(page, "", 42, 86, 644, 48, 30, ThemeTokens.PaperInk, font);
        bodyLbl = ThemeTokens.MakeLabel(page, "", 42, 154, 644, 224, 18, new Color("1f3b3c"), font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        // Cabinet 6-beast portrait showcase strip (shown on slide 3)
        portraitStrip = new Control { Position = new(42, 342), Size = new(644, 88), Visible = false };
        page.AddChild(portraitStrip);
        string[] names = ["麒麟·主席", "精卫·工交", "青鸟·外事", "白虎·军务", "应龙·农时", "白泽·档案"];
        for (int i = 0; i < 6; i++)
        {
            int x = i * 108;
            var face = new CirclePortrait { Position = new(x + 20, 4), Size = new(56, 56), RimColor = ThemeTokens.Brass, RimWidth = 2f };
            face.SetTexture(portraits[i]);
            portraitStrip.AddChild(face);
            ThemeTokens.MakeLabel(portraitStrip, names[i], x, 64, 96, 18, 11, ThemeTokens.PaperInk, font, HorizontalAlignment.Center);
        }

        // Footnote card
        var footBox = new Panel { Position = new(42, 444), Size = new(644, 52) };
        footBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("e7dcc0"), ThemeTokens.PaperRule, 4, 1));
        page.AddChild(footBox);
        footnoteLbl = ThemeTokens.MakeLabel(footBox, "", 16, 4, 612, 44, 13, new Color("4d5240"), font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        pageDots = ThemeTokens.MakeLabel(page, "●  ○  ○", 42, 514, 160, 36, 16, ThemeTokens.BrassDim, font);
        nextBtn = ThemeTokens.MakeButton(page, "继续  →", 448, 512, 238, 42, 15, font, OnNextClicked, active: true, onPaper: true);

        ThemeTokens.MakeLabel(this, "提示：点击卡片任意位置可立即显示全文，或按 Esc 跳过序幕", 120, 780, 600, 22, 12, ThemeTokens.Dim, font);
    }

    public void Open(bool instantReveal = false)
    {
        slideIdx = 0;
        ShowSlide(0, instantReveal);
        FeedbackOverlay.AnimateOpen(this, 0f);
    }

    public void JumpToSlide(int index, bool instantReveal = false)
    {
        slideIdx = Math.Clamp(index, 0, NarrativeLore.PrologueSlides.Length - 1);
        ShowSlide(slideIdx, instantReveal);
    }

    private void ShowSlide(int idx, bool instant)
    {
        var s = NarrativeLore.PrologueSlides[idx];
        actTag.Text = s.ActTag;
        timestampLbl.Text = s.Timestamp;
        titleLbl.Text = s.Title;
        fullBody = s.Body;
        footnoteLbl.Text = s.Footnote;

        // Smart aspect framing: train.png is wide 16:9, frame nicely inside the lower band when shown
        if (s.Art == EventArtKind.Train)
        {
            heroArt.Texture = trainArt;
            heroArt.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
        }
        else
        {
            heroArt.Texture = portArt;
            heroArt.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
        }

        portraitStrip.Visible = idx == 2;
        if (idx == 2)
        {
            bodyLbl.Size = new(644, 178);
            footnoteLbl.GetParent<Panel>().Position = new(42, 444);
            footnoteLbl.GetParent<Panel>().Size = new(644, 46);
            footnoteLbl.Size = new(612, 38);
        }
        else
        {
            bodyLbl.Size = new(644, 254);
            footnoteLbl.GetParent<Panel>().Position = new(42, 434);
            footnoteLbl.GetParent<Panel>().Size = new(644, 58);
            footnoteLbl.Size = new(612, 50);
        }

        string d = "";
        for (int i = 0; i < NarrativeLore.PrologueSlides.Length; i++)
            d += (i == idx ? "●" : "○") + (i < NarrativeLore.PrologueSlides.Length - 1 ? "   " : "");
        pageDots.Text = d;
        nextBtn.Text = idx == NarrativeLore.PrologueSlides.Length - 1 ? "拆阅《第一封回电》 →" : "下一幕  →";

        if (instant)
        {
            revealChars = fullBody.Length;
            typingDone = true;
            bodyLbl.Text = fullBody;
        }
        else
        {
            revealChars = 0;
            typingDone = false;
            bodyLbl.Text = "";
        }
    }

    private void OnNextClicked()
    {
        if (!typingDone)
        {
            revealChars = fullBody.Length;
            typingDone = true;
            bodyLbl.Text = fullBody;
            return;
        }
        if (slideIdx < NarrativeLore.PrologueSlides.Length - 1)
        {
            slideIdx++;
            ShowSlide(slideIdx, false);
        }
        else
        {
            CompletePrologue();
        }
    }

    public void CompletePrologue()
    {
        if (!Visible) return;
        Visible = false;
        Finished?.Invoke();
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && !typingDone)
        {
            revealChars = fullBody.Length;
            typingDone = true;
            bodyLbl.Text = fullBody;
            AcceptEvent();
        }
    }

    public override void _Input(InputEvent ev)
    {
        if (!Visible) return;
        if (ev is InputEventKey { Pressed: true, Echo: false } key
            && key.Keycode is Key.Space or Key.Enter or Key.KpEnter or Key.Right)
        {
            OnNextClicked();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || typingDone) return;
        revealChars += (float)delta * 42f;
        int n = Math.Min(fullBody.Length, (int)revealChars);
        bodyLbl.Text = fullBody[..n];
        if (n >= fullBody.Length) typingDone = true;
    }
}
