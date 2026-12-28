using System.Collections.Generic;
using Tide.Sim;

namespace Tide.Client.UI;

internal static class GrandStockTooltip
{
    public static TooltipContent Read(GrandCampaignState state, int index, string title)
    {
        var r = GrandStockReading.Read(state)[index];
        var lines = new List<TooltipLine> { new("当前实存 / 仓容", $"{r.Current:N0} / {r.Capacity:N0}", ThemeTokens.Gold) };
        if (r.Settlement is not { } l)
            return new(title, $"D{state.Day} · 今日暂无完整日结", lines, "点击查看已记录的库存与趋势。");
        string Signed(int x) => x.ToString("+#,0;-#,0;0");
        lines.Add(new("晨间实存", $"{l.Opening:N0}"));
        lines.Add(new("计划净额", Signed(l.Plan)));
        if (r.Resource == "控制件" && state.RecentCivilLedger is { Length: > 0 } series && series[^1] is { } p &&
            p.Day == state.Day && p.Date == state.Date)
            lines.Add(new("自产 ＋ 补入 − 需求", $"{p.LocalControlOutput} ＋ {p.ControlImports} − {p.CombinedControlDemand}"));
        lines.Add(new("实际入账", Signed(l.Stored)));
        lines.Add(new("日结收盘", $"{l.Closing:N0}"));
        if (l.Unmet > 0) lines.Add(new("未满足净额", $"{l.Unmet:N0}", ThemeTokens.Alert));
        else if (l.Closing == 0) lines.Add(new("交付状态", "足额交付 · 空仓", ThemeTokens.Gold));
        else if (l.Overflow > 0) lines.Add(new("超仓净额", $"{l.Overflow:N0}", ThemeTokens.Amber));
        if (r.SinceClose is int delta && delta != 0) lines.Add(new("收盘后变化", Signed(delta), ThemeTokens.Amber));
        return new(title, $"D{state.Day} · 全国库存日结", lines, "点击暂停并查同日五项账目。库存缺额不等于未购户数。",
            index switch { 0 => IconKind.Grain, 1 => IconKind.Fuel, _ => IconKind.Factory });
    }
}
