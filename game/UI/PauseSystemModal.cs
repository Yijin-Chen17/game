using System;
using Godot;

namespace Tide.Client.UI;

/// <summary>
/// Centered in-game Pause &amp; System modal (ZIndex 72).
/// Clicking "系统" or pressing Esc pauses the game over a dimmed live map instead of
/// abruptly returning to the full-screen title menu. Houses low-frequency system tools
/// (Settings, Saves, Guide, Mods) and confirmation-gated session exits (Restart, Return to Title, Quit).
/// </summary>
public sealed partial class PauseSystemModal : ColorRect
{
    private readonly Panel sheet;
    private readonly Label metaLabel;
    private readonly Label soundBadge;

    public event Action? ResumeRequested;
    public event Action? QuickSaveRequested;
    public event Action? SettingsRequested;
    public event Action? ArchiveRequested;
    public event Action? GuideRequested;
    public event Action? ModsRequested;
    public event Action? TutorialRequested;
    public event Action? RestartRequested;
    public event Action? ReturnToTitleRequested;
    public event Action? QuitRequested;

    public PauseSystemModal(Font font)
    {
        Size = new(1600, 900);
        Position = Vector2.Zero;
        Color = new Color("031014b8");
        Visible = false;
        ZIndex = 72;
        MouseFilter = MouseFilterEnum.Stop;

        sheet = new Panel { Position = new(530, 146), Size = new(540, 608) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0b2228f8"), ThemeTokens.Brass, 8, 2, 24, new(0, 8)));
        AddChild(sheet);

        ThemeTokens.MakeLabel(sheet, "战局已暂停  /  系统中枢", 28, 18, 340, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(sheet, "系统与设置菜单", 28, 42, 340, 36, 26, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeButton(sheet, "×", 478, 20, 36, 36, 18, font, () => { Visible = false; ResumeRequested?.Invoke(); });

        var statusCard = new Panel { Position = new(28, 88), Size = new(484, 52) };
        statusCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("112f35"), ThemeTokens.BrassLine, 5, 1));
        sheet.AddChild(statusCard);
        metaLabel = ThemeTokens.MakeLabel(statusCard, "", 14, 6, 456, 20, 13, ThemeTokens.GoldBright, font);
        soundBadge = ThemeTokens.MakeLabel(statusCard, "", 14, 27, 456, 18, 11, ThemeTokens.Dim, font);

        // Primary safe action: return directly to active campaign
        ThemeTokens.MakeButton(sheet, "继续当前战局    (Esc)", 28, 154, 484, 46, 16, font,
            () => { Visible = false; ResumeRequested?.Invoke(); }, primary: true);

        // Section 1: In-game system utilities (2-column grid, safe)
        ThemeTokens.MakeLabel(sheet, "战局工具与设置窗口", 28, 214, 300, 20, 12, ThemeTokens.Gold, font);

        ThemeTokens.MakeButton(sheet, "快速保存当前进度", 28, 240, 236, 42, 14, font,
            () => { QuickSaveRequested?.Invoke(); });
        ThemeTokens.MakeButton(sheet, "声音与系统设置", 276, 240, 236, 42, 14, font,
            () => { Visible = false; SettingsRequested?.Invoke(); });

        ThemeTokens.MakeButton(sheet, "国家档案与分支 (L)", 28, 292, 236, 42, 14, font,
            () => { Visible = false; ArchiveRequested?.Invoke(); });
        ThemeTokens.MakeButton(sheet, "行动指南与帮助 (F1)", 276, 292, 236, 42, 14, font,
            () => { Visible = false; GuideRequested?.Invoke(); });

        ThemeTokens.MakeButton(sheet, "扩展包管理 / MOD (M)", 28, 344, 236, 42, 14, font,
            () => { Visible = false; ModsRequested?.Invoke(); });
        ThemeTokens.MakeButton(sheet, "新手交互演练（独立）", 276, 344, 236, 42, 14, font,
            () => { Visible = false; TutorialRequested?.Invoke(); });

        // Divider before destructive / session-exit section
        sheet.AddChild(new ColorRect { Position = new(28, 404), Size = new(484, 1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });
        ThemeTokens.MakeLabel(sheet, "战局重置与离开（以下操作均需二次确认）", 28, 414, 484, 20, 12, ThemeTokens.Amber, font);

        ThemeTokens.MakeButton(sheet, "重新开始本局（重置至开局）", 28, 442, 484, 42, 14, font,
            () => RestartRequested?.Invoke(), danger: true);

        ThemeTokens.MakeButton(sheet, "返回标题主菜单", 28, 494, 236, 44, 14, font,
            () => ReturnToTitleRequested?.Invoke(), danger: true);
        ThemeTokens.MakeButton(sheet, "退出游戏", 276, 494, 236, 44, 14, font,
            () => QuitRequested?.Invoke(), danger: true);

        ThemeTokens.MakeLabel(sheet, "提示：音频、音量、自动暂停与画面选项已统一归入「声音与系统设置」。",
            28, 554, 484, 36, 11, ThemeTokens.Dim, font, HorizontalAlignment.Center, VerticalAlignment.Center, wrap: true);
    }

    public void Open(string campaignMeta, UserSettings settings)
    {
        metaLabel.Text = campaignMeta;
        string audioState = settings.SoundEnabled
            ? $"音频：开启（氛围 {Mathf.RoundToInt(settings.MusicVolume * 100)}% · 拟音 {Mathf.RoundToInt(settings.SfxVolume * 100)}%）"
            : "音频：已静音";
        soundBadge.Text = $"{audioState}   ·   {(settings.Fullscreen ? "全屏" : "窗口")}模式   ·   按 Esc 直接返回战局";
        Visible = true;
    }

    public void Close() => Visible = false;
}
