using Godot;
using Tide.Sim;

namespace Tide.Client.UI;

internal sealed partial class PowerPriorityView : Control
{
    private readonly Label title, impact;
    private readonly Label[,] cells = new Label[4, 8];

    public PowerPriorityView(Font font)
    {
        Size = new(474, 154);
        title = ThemeTokens.MakeLabel(this, "", 0, 0, 474, 20, 12, ThemeTokens.PaperInk, font);
        string[] labels = ["供电顺序", "总电", "民用", "炼化", "铁路", "开工", "交通需油", "缺油"];
        int[] edges = [0, 99, 145, 191, 237, 283, 344, 423, 474];
        for (int col = 0; col < labels.Length; col++)
        {
            int x = edges[col], width = edges[col+1] - x;
            var align = col == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            ThemeTokens.MakeLabel(this, labels[col], x, 20, width, 18, 11, ThemeTokens.PaperMuted, font, align);
            for (int row = 0; row < 4; row++)
                cells[row, col] = ThemeTokens.MakeLabel(this, "", x, 39 + row * 21, width, 20, 12, ThemeTokens.PaperInk, font, align);
        }
        impact = ThemeTokens.MakeLabel(this, "", 0, 127, 474, 22, 11, ThemeTokens.PaperInk, font);
    }

    internal string Message => impact.Text;

    public void Display(PowerPriorityTrial? study)
    {
        title.Text = study == null ? "等待次日供电对照" :
            $"D{study.Day} 供电  /  草案选{(study.FactoryFirst ? "工厂" : "铁路")}优先    ·    下两行仅试算基数 160 电";
        impact.Text = "";
        for (int i = 0; i < 4; i++)
        {
            var row = i switch { 0 => study?.Rail, 1 => study?.Factory, 2 => study?.LimitedRail, _ => study?.LimitedFactory };
            bool factory = i % 2 == 1;
            string name = (i < 2 ? "现案" : "试算") + (factory ? " · 工厂先" : " · 铁路先");
            string[] values = row == null ? [] : [name, $"{row.Supply}", $"{row.Civil}", $"{row.Refining}",
                $"{row.Rail}", $"{row.FactoryPercent}%", $"{row.FuelDemand}", $"{row.FuelGap}"];
            for (int j = 0; j < 8; j++)
            {
                cells[i, j].Text = row == null ? "" : values[j];
                cells[i, j].AddThemeColorOverride("font_color", j == 7 && row?.FuelGap > 0 ? ThemeTokens.Vermilion :
                    i < 2 && study?.FactoryFirst == factory ? new Color("175c4c") : ThemeTokens.PaperInk);
            }
        }
        if (study == null) return;
        var rail = study.LimitedRail;
        var fac = study.LimitedFactory;
        impact.Text = $"160 电试算 · 工厂先相较铁路先    生产 {fac.Goods - rail.Goods:+0;-0;0} 件    交通需油 {fac.FuelDemand - rail.FuelDemand:+0;-0;0} 份";
    }
}
