using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>Shared by the world map and the isolated tutorial. Only the owner can submit orders.</summary>
public sealed partial class TradeDesk : ColorRect
{
    private static readonly (string Kind, string Name)[] Actions =
    [
        ("trade", "工业互惠"), ("trade_oil", "石油易货"), ("trade_grain", "粮贸互换"),
        ("diplomatic_charm", "外交斡旋"), ("form_alliance", "缔结同盟"), ("cancel_trade", "中止商路")
    ];

    private readonly WorldAtlas atlas;
    private readonly Font font;
    private readonly Panel sheet;
    private readonly ScrollContainer scroll;
    private readonly Control list;
    private readonly NationEmblemBanner emblem;
    private readonly Label routes, balance, conditions, current, title, description, forecast, hint;
    private readonly Label[] before = new Label[4], after = new Label[4];
    private readonly Button[] actions = new Button[Actions.Length];
    private readonly Button confirm;
    private CampaignSession session = null!;
    private WorldMapState state = null!;
    private EconomicOutlook outlook = null!;
    private string[] order = [];
    private readonly bool[] available = new bool[Actions.Length];
    private string target = "";
    private string? pending;
    private bool drill;
    public event Action<string, string>? Confirmed;

    public TradeDesk(Font font, WorldAtlas atlas)
    {
        this.font = font;
        this.atlas = atlas;
        Size = new(1600, 900);
        Color = new Color("020c11bf");
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 67;
        Visible = false;
        sheet = new Panel { Position = new(212, 94), Size = new(1176, 712) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0b2228"), ThemeTokens.Brass, 8, 2, 22));
        AddChild(sheet);
        TextAt("外事委员会   /   双边协定", 30, 18, 350, 21, 13, ThemeTokens.Gold);
        TextAt("商路与交涉", 29, 42, 300, 42, 27, ThemeTokens.PaperLight);
        balance = TextAt("", 315, 33, 768, 32, 16, ThemeTokens.Mint, true);
        ThemeTokens.MakeButton(sheet, "×", 1109, 24, 38, 38, 20, font, Close);
        Rule(28, 95, 1120);
        routes = TextAt("", 30, 108, 356, 32, 17, ThemeTokens.GoldBright);
        TextAt("已签商路按列表顺序结算，缺货时跳过该条", 30, 143, 360, 23, 13, ThemeTokens.Dim);
        scroll = new ScrollContainer { Position = new(28, 181), Size = new(362, 495),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        sheet.AddChild(scroll);
        list = new Control { CustomMinimumSize = new(342, 0) };
        scroll.AddChild(list);

        emblem = new NationEmblemBanner(font) { Position = new(416, 115), Size = new(313, 66) };
        sheet.AddChild(emblem);
        conditions = TextAt("", 746, 117, 399, 27, 16, ThemeTokens.GoldBright, true);
        current = TextAt("", 735, 152, 410, 25, 14, ThemeTokens.Foreground, true);
        for (int i = 0; i < Actions.Length; i++)
        {
            int slot = i;
            actions[i] = ThemeTokens.MakeButton(sheet, Actions[i].Name, 416 + i % 3 * 248, 202 + i / 3 * 54,
                234, 43, 16, font, () => Preview(slot));
        }
        var paper = new Panel { Position = new(416, 321), Size = new(730, 260), MouseFilter = MouseFilterEnum.Ignore };
        paper.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.Paper, ThemeTokens.Brass, 4));
        sheet.AddChild(paper);
        title = TextAt("", 439, 335, 680, 30, 19, ThemeTokens.PaperInk);
        description = ThemeTokens.MakeLabel(sheet, "", 439, 371, 684, 49, 15, ThemeTokens.PaperInk,
            font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        string[] names = ["燃油进口", "主粮进口", "工业品支出", "双边好感"];
        for (int i = 0; i < 4; i++)
        {
            int x = 620 + i * 128;
            TextAt(names[i], x, 419, 106, 22, 13, ThemeTokens.PaperMuted, true);
            before[i] = TextAt("", x, 446, 106, 26, 16, ThemeTokens.PaperInk, true);
            after[i] = TextAt("", x, 480, 106, 26, 17, ThemeTokens.PaperInk, true);
        }
        TextAt("全国商路  /  每日", 439, 419, 170, 22, 13, ThemeTokens.PaperMuted);
        TextAt("维持现状", 439, 446, 156, 26, 15, ThemeTokens.PaperMuted);
        TextAt("执行后", 439, 480, 156, 26, 16, ThemeTokens.PaperInk);
        Rule(439, 514, 683, ThemeTokens.PaperRule);
        forecast = ThemeTokens.MakeLabel(sheet, "", 439, 521, 684, 52, 14, ThemeTokens.PaperInk,
            font, HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
        hint = ThemeTokens.MakeLabel(sheet, "", 416, 596, 730, 38, 14, ThemeTokens.Mint,
            font, HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
        ThemeTokens.MakeButton(sheet, "取消    Esc", 782, 642, 136, 43, 15, font, Close);
        confirm = ThemeTokens.MakeButton(sheet, "选择方案", 931, 642, 215, 43, 16, font, Commit, primary: true);
        TextAt("签约后从次日开始结算", 416, 646, 340, 34, 14, ThemeTokens.Dim);
    }

    private Label TextAt(string text, int x, int y, int w, int h, int size, Color color, bool right = false) =>
        ThemeTokens.MakeLabel(sheet, text, x, y, w, h, size, color, font,
            right ? HorizontalAlignment.Right : HorizontalAlignment.Left);

    private void Rule(int x, int y, int w, Color? color = null) => sheet.AddChild(new ColorRect
    {
        Position = new(x, y), Size = new(w, 1), Color = color ?? ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore
    });

    public void Open(CampaignSession source, string code, bool practice = false)
    {
        session = source;
        state = source.EnsureWorldMap(atlas);
        drill = practice;
        Visible = true;
        outlook = ForecastEngine.ProjectEconomy(session, atlas, state);
        var deals = WorldMapEngine.GetActiveTradeDeals(state);
        routes.Text = $"在用商路    {deals.Length} / {WorldMapEngine.GetMaxActiveTradeDeals(state)}";
        var stock = source.AvailableWorldSupply;
        balance.Text = $"{(drill ? "独立演练" : $"第 {source.StrategicDay} 日")}      可用工业品  {stock.Goods:N0}       自由燃油  {stock.Fuel:N0}";
        if (code == "CHN") code = deals.FirstOrDefault()?.NationCode ?? atlas.Nations.First(n => n.Code != "CHN").Code;
        order = outlook.Deliveries.Select(d => d.Deal.NationCode).Append(code)
            .Concat(atlas.Nations.Where(n => n.Code != "CHN").OrderByDescending(n => n.OilOutput)
                .Select(n => n.Code)).Distinct().ToArray();
        Select(code);
        scroll.ScrollVertical = 0;
    }

    private void Select(string code)
    {
        target = code;
        pending = null;
        confirm.Disabled = true;
        confirm.Text = "请选择方案";
        var nation = atlas.Nation(code);
        var relation = state.NationRelations[code];
        emblem.Bind(nation, relation);
        conditions.Text = $"{WorldMapCanvas.StatusLabel(relation)}    ·    好感 {state.NationOpinions[code]}    ·    威胁 {WorldMapEngine.GetNationThreat(state, code)}";
        var deal = WorldMapEngine.FindTradeDeal(state, code);
        current.Text = deal == null ? "尚未签署双边商路" :
            $"{WorldMapEngine.TradeDealKindLabel(deal.Kind)}   ·   {(deal.IsTimed ? $"剩 {deal.DaysRemaining(state.CurrentDay)} 日" : $"已交货 {deal.SettledDays} 日")}";
        foreach (var child in list.GetChildren()) { list.RemoveChild(child); child.QueueFree(); }
        list.CustomMinimumSize = new(342, order.Length * 65);
        for (int i = 0; i < order.Length; i++)
        {
            var key = order[i];
            var n = atlas.Nation(key);
            bool selected = key == target;
            var row = ThemeTokens.MakeButton(list, "", 0, i * 65, 342, 59, 14, font, () => Select(key));
            var style = ThemeTokens.MakeButtonBox(new Color(selected ? "214544" : "102e34"),
                selected ? ThemeTokens.Gold : ThemeTokens.BrassLine, 4, selected ? 2 : 1);
            row.AddThemeStyleboxOverride("normal", style);
            row.Disabled = drill || selected;
            row.AddThemeStyleboxOverride("disabled", style);
            row.AddChild(new ColorRect { Position = new(10, 11), Size = new(4, 36),
                Color = new Color(n.ColorHex), MouseFilter = MouseFilterEnum.Ignore });
            ThemeTokens.MakeLabel(row, n.Name, 24, 6, 178, 24, 15, ThemeTokens.PaperLight, font);
            string tag = WorldMapCanvas.StatusLabel(state.NationRelations[key]);
            string line = $"好感 {state.NationOpinions[key]}     ·     威胁 {WorldMapEngine.GetNationThreat(state, key)}";
            var tint = ThemeTokens.Dim;
            if (i < outlook.Deliveries.Length)
            {
                var delivery = outlook.Deliveries[i];
                var f = delivery.Flow;
                tag = WorldMapEngine.TradeDealKindLabel(delivery.Deal.Kind);
                line = delivery.PausedReason ?? $"油 +{f.FuelIn}    粮 +{f.GrainIn}    工 −{f.GoodsOut}" + (delivery.Reduced ? "    海路受阻" : "");
                tint = delivery.PausedReason == null ? ThemeTokens.Mint : ThemeTokens.Amber;
            }
            ThemeTokens.MakeLabel(row, tag, 197, 6, 131, 24, 13, selected ? ThemeTokens.GoldBright : tint, font, HorizontalAlignment.Right);
            ThemeTokens.MakeLabel(row, line, 24, 31, 304, 20, 13, tint, font);
        }
        for (int i = 0; i < actions.Length; i++)
        {
            var action = Actions[i];
            var result = Simulate(action.Kind);
            actions[i].Disabled = drill && i != 0;
            available[i] = result.Success;
            actions[i].TooltipText = result.Message;
            ThemeTokens.StyleButton(actions[i], primary: drill && i == 0, danger: i == 5 && deal != null);
            if (!result.Success) actions[i].AddThemeColorOverride("font_color", ThemeTokens.Dim);
        }
        title.Text = drill ? "演练  ·  选择工业互惠" : "选择一项方案，查看执行后果";
        description.Text = "工业互惠可获得主粮。石油易货和粮贸互换每天支付工业品。每国只保留一条商路，改签会替换原协定。";
        ShowComparison(outlook, state, false);
        hint.Text = drill ? "点击「工业互惠」，查看进口和好感变化，再确认签约。" :
            "普通商路每交货 10 日，好感 +1。灰字方案可点选查看原因。按 Esc 返回地图。";
        hint.AddThemeColorOverride("font_color", ThemeTokens.Mint);
    }

    private WorldActionResult Simulate(string kind) =>
        WorldMapEngine.ApplyAction(atlas, state, state.CurrentDay, kind, target);

    internal void Preview(int index)
    {
        if (drill && index != 0) return;
        var (kind, name) = Actions[index];
        var result = Simulate(kind);
        pending = result.Success ? kind : null;
        for (int i = 0; i < actions.Length; i++)
        {
            ThemeTokens.StyleButton(actions[i], active: i == index, danger: i == 5 && available[i]);
            if (!available[i]) actions[i].AddThemeColorOverride("font_color", ThemeTokens.Dim);
        }
        confirm.Disabled = !result.Success;
        confirm.Text = !result.Success ? "暂不可执行" : kind switch
        {
            "cancel_trade" => "确认中止商路", "form_alliance" => "确认缔结同盟",
            "diplomatic_charm" => "确认派出使团", _ => "确认签约"
        };
        ThemeTokens.StyleButton(confirm, primary: result.Success && kind != "cancel_trade", danger: kind == "cancel_trade");
        var old = WorldMapEngine.FindTradeDeal(state, target);
        bool replacing = old != null && kind is "trade" or "trade_oil" or "trade_grain";
        title.Text = !result.Success ? $"{name}  ·  暂不可用" :
            replacing ? $"改签    {WorldMapEngine.TradeDealKindLabel(old!.Kind)}  →  {name}" : $"{atlas.Nation(target).Name}   /   {name}";
        description.Text = result.Success ? $"确认后 · {result.Message}" : result.Message;
        var next = result.Success ? ForecastEngine.ProjectEconomy(session, atlas, result.State) : outlook;
        ShowComparison(next, result.State, result.Success);
        var paused = next.Deliveries.FirstOrDefault(d => d.PausedReason != null);
        bool losesContract = outlook.ContractSigned && !next.ContractSigned;
        hint.Text = !result.Success ? "未下令。选择其他方案或切换交涉对象。" :
            losesContract ? "这项方案会使燃油合同落空。可改选工业互惠，或等签完合同再开始易货。" :
            paused.PausedReason != null ? $"{atlas.Nation(paused.Deal.NationCode).Name}商路将暂停，{paused.PausedReason}，当天不扣工业品。" :
            replacing ? "确认后原商路会被替换，保留结算顺序。新协定重新累计交货天数。" :
            kind == "cancel_trade" ? "中止会释放一个名额，保留外交关系，双边好感下降 4。" :
            "预估按当前计划推演。改变生产、合同、封锁或战局都会影响结果。";
        hint.AddThemeColorOverride("font_color", !result.Success || losesContract || replacing || paused.PausedReason != null ? ThemeTokens.Amber : ThemeTokens.Mint);
    }

    internal static string ContractStatus(CampaignSession session, EconomicOutlook forecast)
    {
        int day = session.Scenario.Rules.ContractDay;
        if (session.World.Day >= day) return forecast.ContractSigned ? "合同已签" : "已错过签约";
        if (forecast.ContractSigned) return $"第 {day} 日可签约";
        return forecast.ContractGoodsShortfall > 0
            ? $"第 {day} 日签约缺 {forecast.ContractGoodsShortfall:N0} 件工业品"
            : $"第 {day} 日信任不足，无法签约";
    }

    private void ShowComparison(EconomicOutlook next, WorldMapState proposed, bool comparing)
    {
        int[] Values(EconomicOutlook o, WorldMapState map) =>
            [o.Deliveries.Sum(d => d.Flow.FuelIn), o.Deliveries.Sum(d => d.Flow.GrainIn),
             o.Deliveries.Sum(d => d.Flow.GoodsOut), map.NationOpinions[target]];
        var left = Values(outlook, state);
        var right = Values(next, proposed);
        for (int i = 0; i < 4; i++)
        {
            before[i].Text = left[i].ToString();
            after[i].Text = comparing ? right[i].ToString() : "—";
            int delta = (right[i] - left[i]) * (i == 2 ? -1 : 1);
            after[i].AddThemeColorOverride("font_color", new Color(delta < 0 ? "a33b2b" : delta > 0 ? "116453" : "254447"));
        }
        if (session.InContinuation || session.World.Complete)
            forecast.Text = $"每日商路财政    {outlook.Deliveries.Sum(d => d.Flow.TreasuryIn)} → {next.Deliveries.Sum(d => d.Flow.TreasuryIn)}    ·    按当前库存与封锁估算，另计工业品出口。";
        else
            forecast.Text = $"首季末预测    港油 {outlook.Fuel:N0} → {next.Fuel:N0}     工业品 {outlook.Goods:N0} → {next.Goods:N0}     缺油 {outlook.FuelGap:N0} → {next.FuelGap:N0}\n" +
                $"春耕 {next.Planted:N0} / {session.Scenario.Rules.FarmDemand:N0}     ·     燃油合同    {ContractStatus(session, next)}";
    }

    private void Commit()
    {
        if (pending == null || confirm.Disabled) return;
        var kind = pending;
        Close();
        Confirmed?.Invoke(kind, target);
    }

    public void Close()
    {
        pending = null;
        Visible = false;
    }
}
