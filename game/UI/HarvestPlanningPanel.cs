using Godot;
using System;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>GDD 07 R3. The six reference choices share one supply projection and press limit.</summary>
internal sealed partial class HarvestPlanningPanel : Panel
{
    private readonly Button[] choices = new Button[6];
    private readonly Label[,] rows = new Label[6, 5];
    private readonly Label basis, timing, selected, processing, limits;
    public event Action<int, bool>? Pick;

    public HarvestPlanningPanel(Font font)
    {
        Position = new(14, 98);
        Size = new(508, 386);
        Visible = false;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        Label Line(string name, int y, int size)
        {
            var label = ThemeTokens.MakeLabel(this, "", 14, y, 480, 21, size, ThemeTokens.PaperInk, font);
            label.Name = $"Harvest{name}";
            return label;
        }
        basis = Line("Basis", 10, 14);
        timing = Line("Timing", 35, 11);
        ThemeTokens.MakeLabel(this, "豆田  /  农机优先", 14, 64, 133, 20, 11, ThemeTokens.PaperMuted, font);
        string[] headers = ["作业粮 / 豆", "净主粮", "食用油", "饲料", "余豆"];
        for (int j = 0; j < headers.Length; j++)
        {
            int x = 150 + 69 * j;
            ThemeTokens.MakeLabel(this, headers[j], x, 64, 66, 20, 11, ThemeTokens.PaperMuted, font, HorizontalAlignment.Right);
            for (int i = 0; i < 6; i++)
            {
                var label = ThemeTokens.MakeLabel(this, "", x, 87 + 29 * i, 66, 24, 12, ThemeTokens.PaperInk, font, HorizontalAlignment.Right);
                label.Name = $"HarvestValue{i}_{j}";
                rows[i,j] = label;
            }
        }
        for (int i = 0; i < choices.Length; i++)
        {
            int plots = 20 + i / 2 * 5;
            bool grain = i % 2 == 0;
            choices[i] = ThemeTokens.MakeButton(this, $"{plots} 块 · {(grain ? "主粮" : "大豆")}优先", 14, 87 + i * 29,
                133, 24, 11, font, () => Pick?.Invoke(plots, grain), onPaper: true);
            choices[i].Name = $"HarvestPick{i}";
        }
        selected = Line("Selected", 266, 12);
        processing = Line("Processing", 290, 11);
        limits = Line("Limits", 314, 11);
        var note = Line("Scope", 347, 11);
        note.Text = "每 20 燃料完成一块农机作业。收获试算不会提前入库，也不改变春耕运单。";
        note.AddThemeColorOverride("font_color", ThemeTokens.PaperMuted);
    }

    public void Display(HarvestFuelBasis supply, GovernanceDirective draft)
    {
        bool editable = !supply.Settled && supply.Fuel.HasValue;
        basis.Text = $"D{supply.SowDay}   /   {(supply.Settled ? "已用" : "预计可用")}燃料 {supply.Fuel?.ToString("N0") ?? "—"} / {supply.Demand:N0}    ·    压榨上限 {draft.PressCapacity} 批";
        timing.Text = editable ? "按当前调度推进副本至播种日。点选调整草案，右侧切换压榨能力，另行签发。"
            : supply.Settled ? "已播种。按实扣燃料复核六种分配，不追改田块和农机顺序。" : "无可用播种日记录。";
        for (int i = 0; i < choices.Length; i++)
        {
            var option = draft with { BeanPlots = 20 + i / 2 * 5, GrainFirst = i % 2 == 0 };
            bool active = option == draft;
            choices[i].Disabled = !editable;
            ThemeTokens.StyleButton(choices[i], active, onPaper: true);
            if (supply.Fuel == null)
            {
                for (int j = 0; j < 5; j++) rows[i,j].Text = "—";
                continue;
            }
            var h = supply.Evaluate(option);
            string[] fields = [$"{h.PoweredGrainPlots} / {h.PoweredBeanPlots}", $"{h.GrainFood}", $"{h.OilBatches}", $"{h.FeedMeal}", $"{h.UnpressedBeans}"];
            for (int j = 0; j < fields.Length; j++)
            {
                rows[i,j].Text = fields[j];
                rows[i,j].AddThemeColorOverride("font_color", j == 4 && h.PressLimited ? ThemeTokens.Vermilion :
                    active ? new Color("146556") : ThemeTokens.PaperInk);
            }
        }
        if (supply.Fuel == null) { selected.Text = processing.Text = limits.Text = ""; return; }
        var pick = supply.Evaluate(draft);
        selected.Text = $"{(editable ? "草案" : "当前")}   主粮 {100 - pick.BeanPlots} 块 · 大豆 {pick.BeanPlots} 块 · {(pick.GrainFirst ? "主粮" : "大豆")}优先    /    作业余油 {pick.LeftFuel}";
        processing.Text = $"留种 100 份   ·   投豆 {5 * pick.OilBatches}   ＝   食用油 {pick.OilBatches} ＋ 饲料 {pick.FeedMeal} ＋ 损耗 {pick.PressLoss}";
        limits.Text = pick.PressLimited ? $"尚有 {pick.UnpressedBeans} 份豆未加工。压榨已满，再增种无法提高本期食用油。"
            : pick.UnpressedBeans > 0 ? $"余豆 {pick.UnpressedBeans} 份，不足一批。增加压榨能力无效。" : "可加工大豆已用完。当前没有压榨积压。";
    }
}
