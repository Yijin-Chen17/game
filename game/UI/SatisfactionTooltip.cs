using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

internal static class SatisfactionTooltip
{
    public static TooltipContent Grand(GrandCampaignState state)
    {
        string Score(int n) => (n / 100m).ToString("F2");
        var lines = new List<TooltipLine>
        {
            new("当前评分", $"{Score(state.SatisfactionPermille)} / 100", ThemeTokens.Gold),
            new("覆盖 / 就业", $"{state.HouseholdCoveragePct}% / {state.EmploymentPct}%")
        };
        if (GrandSatisfaction.Read(state) is not { } result)
            return new("续局民生满意度", "暂无连续评分明细", lines, "点击查看民生政策与续局试算。", IconKind.People);
        void Delta(string name, int change) => lines.Add(new(name, (change / 100m).ToString("+0.00;-0.00;0.00"),
            change > 0 ? ThemeTokens.Mint : change < 0 ? ThemeTokens.Alert : ThemeTokens.Dim));
        lines.Add(new("期初 → 当前", $"{Score(result.Opening)} → {Score(state.SatisfactionPermille)}"));
        if (result.Construction != 0) Delta("百城工程竣工", result.Construction);
        if (result.Review is { } w)
        {
            var ledger = state.RecentCivilLedger?.LastOrDefault(p => p.Day == w.Day);
            if (w.Target is int target) lines.Add(new($"D{w.Day} 周结目标", Score(target)));
            else lines.Add(new($"D{w.Day} 周结受限", w is { ShortFuel: true, EmptyControl: true }
                ? "燃油与控制件" : w.ShortFuel ? "燃油" : "控制件", ThemeTokens.Alert));
            if (ledger != null)
            {
                void Delivery(string name, int closing, int planned, int stored, bool limited)
                {
                    int gap = GrandStorageMovement.Unmet(planned, stored);
                    if (gap > 0) lines.Add(new(name, $"未交付 {gap:N0}", ThemeTokens.Alert));
                    else if (closing == 0) lines.Add(new(name, limited ? "旧记录 · 见底受限" : "足额交付 · 空仓",
                        limited ? ThemeTokens.Dim : ThemeTokens.Gold));
                }
                Delivery("当日燃油", ledger.Fuel, ledger.PlannedFuel, ledger.StoredFuel, w.ShortFuel);
                Delivery("当日控制件", ledger.Control, ledger.PlannedControl, ledger.StoredControl, w.EmptyControl);
            }
            Delta("周结调整", result.Weekly);
        }
        else lines.Add(new("本段周结", "未到结算日"));
        if (result.BetweenDays != 0) Delta("日结外净变化", result.BetweenDays);
        Delta($"近 {result.Count} 日净变化", state.SatisfactionPermille - result.Opening);
        Delta($"D{state.Day} 日结变化", result.LatestNet);
        return new("续局民生满意度", $"D{result.StartDay}–D{state.Day} · 实际入账", lines,
            "日结外的即时变化单列。点击查看民生政策与续局试算。", IconKind.People);
    }

    public static TooltipContent Season(Campaign world)
    {
        var days = world.RecentSatisfaction();
        var lines = new List<TooltipLine> { new("当前评分", $"{world.Satisfaction:F2} / 100", ThemeTokens.Gold) };
        const string link = "点击查工民治理。百户试算独立于首季评分。";
        if (days.Length == 0)
            return new("民生满意度", world.Day == 0 ? "等待首日日结" : "旧档缺少逐日来源，次日起记录", lines, link, IconKind.People);

        decimal shown = 0;
        void Add(string label, decimal value)
        {
            if (value == 0) return;
            decimal rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
            shown += rounded;
            lines.Add(new(label, rounded.ToString("+0.00;-0.00;0.00"), value > 0 ? ThemeTokens.Mint : ThemeTokens.Alert));
        }
        decimal net = world.Satisfaction - days[0].Before;
        lines.Add(new("期初 → 当前", $"{days[0].Before:F2} → {world.Satisfaction:F2}"));
        Add("基础供应足额", days.Sum(x => x.Supply));
        Add("口粮缺口", days.Sum(x => x.Grain));
        Add("民电缺口", days.Sum(x => x.CivilPower));
        Add("基础交通缺油", days.Sum(x => x.Traffic));
        Add("春播不足", days.Sum(x => x.Sowing));
        Add("救援返港", days.Sum(x => x.Rescue));
        Add("地方建设", days.Sum(x => x.Development));
        Add("政策", days.Sum(x => x.Policy));
        Add("每日取整与限幅", net - shown);
        lines.Add(new($"近 {days.Length} 日净变化", net.ToString("+0.00;-0.00;0.00"), ThemeTokens.GoldBright));
        var last = days[^1];
        lines.Add(new($"D{last.Day} 当日净变化", (last.After - last.Before).ToString("+0.00;-0.00;0.00")));
        string missing = days.Length < Math.Min(world.Day, 7) ? " · 仅含可核实日结" : "";
        return new("民生满意度", $"D{days[0].Day}–D{last.Day} · 已结算来源{missing}", lines, link, IconKind.People);
    }
}
