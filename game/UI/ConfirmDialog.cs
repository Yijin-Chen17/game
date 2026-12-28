using System;
using Godot;

namespace Tide.Client.UI;

/// <summary>
/// Unified centered confirmation dialog for destructive, irreversible, or session-leaving actions.
/// Supports both standard 2-button confirmation (Confirm / Cancel) and 3-button Save-Before-Leave flows.
/// </summary>
public sealed partial class ConfirmDialog : ColorRect
{
    private readonly Panel card;
    private readonly Label kickerLabel, titleLabel, bodyLabel, hintLabel;
    private readonly Button btnSaveAndProceed, btnConfirm, btnCancel;

    private Action? onConfirm;
    private Action? onSaveAndProceed;

    public ConfirmDialog(Font font)
    {
        Size = new(1600, 900);
        Position = Vector2.Zero;
        Color = new Color("020c10c8");
        Visible = false;
        ZIndex = 88;
        MouseFilter = MouseFilterEnum.Stop;

        card = new Panel { Position = new(510, 268), Size = new(580, 326) };
        card.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0b2228fa"), ThemeTokens.Gold, 8, 2, 24, new(0, 8)));
        AddChild(card);

        kickerLabel = ThemeTokens.MakeLabel(card, "操作确认  /  防误触保护", 28, 18, 460, 20, 12, ThemeTokens.Gold, font);
        titleLabel = ThemeTokens.MakeLabel(card, "", 28, 44, 490, 34, 24, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeButton(card, "×", 522, 18, 36, 34, 18, font, Close);

        card.AddChild(new ColorRect { Position = new(28, 88), Size = new(524, 1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });

        bodyLabel = ThemeTokens.MakeLabel(card, "", 28, 102, 524, 92, 14, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        var hintBox = new Panel { Position = new(28, 198), Size = new(524, 44) };
        hintBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("112f35"), ThemeTokens.BrassLine, 5, 1));
        card.AddChild(hintBox);
        hintLabel = ThemeTokens.MakeLabel(hintBox, "", 12, 4, 500, 36, 12, ThemeTokens.Amber, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        btnSaveAndProceed = ThemeTokens.MakeButton(card, "先快存再继续", 28, 260, 186, 44, 14, font, () =>
        {
            var cb = onSaveAndProceed;
            Close();
            cb?.Invoke();
        }, primary: true);
        btnSaveAndProceed.Visible = false;

        btnConfirm = ThemeTokens.MakeButton(card, "确认执行", 224, 260, 192, 44, 14, font, () =>
        {
            var cb = onConfirm;
            Close();
            cb?.Invoke();
        }, danger: true);

        btnCancel = ThemeTokens.MakeButton(card, "取消 (Esc)", 426, 260, 126, 44, 14, font, Close);
    }

    public void Open(
        string title,
        string body,
        string confirmText,
        Action onConfirmAction,
        bool isDanger = true,
        string? warningHint = null,
        string? saveAndProceedText = null,
        Action? onSaveAndProceedAction = null)
    {
        btnConfirm.Disabled = btnSaveAndProceed.Disabled = false;
        btnCancel.Text = "取消 (Esc)";
        kickerLabel.Text = isDanger ? "高危操作确认  /  请核对当前进度" : "操作确认  /  状态变更提示";
        kickerLabel.AddThemeColorOverride("font_color", isDanger ? ThemeTokens.Alert : ThemeTokens.Gold);
        titleLabel.Text = title;
        bodyLabel.Text = body;

        var hintBox = hintLabel.GetParent<Panel>();
        if (string.IsNullOrWhiteSpace(warningHint))
        {
            hintBox.Visible = false;
        }
        else
        {
            hintBox.Visible = true;
            hintLabel.Text = warningHint;
            hintLabel.AddThemeColorOverride("font_color", isDanger ? ThemeTokens.Amber : ThemeTokens.Mint);
        }

        onConfirm = onConfirmAction;
        onSaveAndProceed = onSaveAndProceedAction;

        bool threeBtn = !string.IsNullOrWhiteSpace(saveAndProceedText) && onSaveAndProceedAction != null;
        btnSaveAndProceed.Visible = threeBtn;
        if (threeBtn)
        {
            btnSaveAndProceed.Text = saveAndProceedText!;
            btnSaveAndProceed.Position = new(28, 260);
            btnSaveAndProceed.Size = new(184, 44);
            btnConfirm.Text = confirmText;
            btnConfirm.Position = new(222, 260);
            btnConfirm.Size = new(192, 44);
            btnCancel.Position = new(424, 260);
            btnCancel.Size = new(128, 44);
        }
        else
        {
            btnConfirm.Text = confirmText;
            btnConfirm.Position = new(216, 260);
            btnConfirm.Size = new(198, 44);
            btnCancel.Position = new(424, 260);
            btnCancel.Size = new(128, 44);
        }

        ThemeTokens.StyleButton(btnConfirm, primary: !isDanger, danger: isDanger);
        Visible = true;
    }

    public void OpenRecord(string title, string body, string hint, int index, int count, Action<int> select)
    {
        if (index < 0 || index >= count) throw new ArgumentOutOfRangeException(nameof(index));
        Open(title, body, "后一笔", () => select(index + 1), isDanger: false, warningHint: hint,
            saveAndProceedText: "前一笔", onSaveAndProceedAction: () => select(index - 1));
        kickerLabel.Text = $"已签回执  /  只读核对     {index + 1} / {count}";
        btnSaveAndProceed.Disabled = index == 0;
        btnConfirm.Disabled = index + 1 == count;
        btnCancel.Text = "核对完毕";
    }

    public void Close()
    {
        Visible = false;
        onConfirm = null;
        onSaveAndProceed = null;
    }
}
