using Godot;
using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>Read-only, phase-aware real-game account. The separate municipal pilot is not live data.</summary>
public sealed partial class CivilEconomyOverviewView : ColorRect
{
    private readonly Font font;
    private readonly Label phaseLabel, stocksLabel, societyLabel, governanceLabel;
    private readonly Label flowEvidence, flowSecondary, flowTertiary, flowCaveat;
    private readonly Label nationalLabel, contractLabel, contractMissing;
    private readonly VBoxContainer regionRows;
    public event Action? PreviewRequested;
    public event Action? PlanningRequested;

    public CivilEconomyOverviewView(Font font)
    {
        this.font = font;
        Size = new(1600, 900);
        Color = new Color("020c11d8");
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        ZIndex = 68;

        var sheet = new Panel { Position = new(180, 72), Size = new(1240, 756), MouseFilter = MouseFilterEnum.Stop };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2228"), ThemeTokens.Brass, 8, 2, 22));
        AddChild(sheet);
        ThemeTokens.MakeLabel(sheet, "工民治理署  /  正式战役实账", 30, 10, 700, 24, 13, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(sheet, "民用经济实况 · 资源与区域建设", 30, 35, 930, 38, 25, ThemeTokens.PaperLight, font);
        var close = ThemeTokens.MakeButton(sheet, "返回治理署", 1080, 20, 130, 38, 13, font, Close);
        close.Name = "CloseCivilEconomy";
        var plan = ThemeTokens.MakeButton(sheet, "趋势与投资", 730, 20, 154, 38, 13, font, () => PlanningRequested?.Invoke(), primary: true);
        plan.Name = "CivilEconomyToPlanning";
        var preview = ThemeTokens.MakeButton(sheet, "打开独立检修预演", 895, 20, 174, 38, 13, font, () => PreviewRequested?.Invoke());
        preview.Name = "CivilEconomyToPilot";
        preview.TooltipText = "虚构试点与正式账本分开；不是当前地区的维修与服务数据。";
        phaseLabel = ThemeTokens.MakeLabel(sheet, "", 30, 78, 1180, 23, 13, ThemeTokens.Mint, font);
        phaseLabel.Name = "LivePhase";

        var stock = Card(sheet, 30, 109, 1180, 112);
        ThemeTokens.MakeLabel(stock, "当前账面实存（非预演）", 18, 6, 1138, 24, 16, ThemeTokens.Gold, font);
        stocksLabel = ThemeTokens.MakeLabel(stock, "", 18, 32, 1138, 26, 17, ThemeTokens.PaperLight, font);
        stocksLabel.Name = "LiveActualStocks";
        societyLabel = ThemeTokens.MakeLabel(stock, "", 18, 59, 1138, 21, 12, ThemeTokens.Foreground, font);
        governanceLabel = ThemeTokens.MakeLabel(stock, "", 18, 82, 1138, 21, 12, ThemeTokens.Dim, font);

        var flow = Card(sheet, 30, 232, 1180, 146);
        ThemeTokens.MakeLabel(flow, "最近本阶段已结算日 · 记录的规则输入与实际入库", 18, 6, 1138, 24, 16, ThemeTokens.Gold, font);
        flowEvidence = ThemeTokens.MakeLabel(flow, "", 18, 32, 1138, 23, 14, ThemeTokens.PaperLight, font);
        flowEvidence.Name = "LiveFlowEvidence";
        flowSecondary = ThemeTokens.MakeLabel(flow, "", 18, 57, 1138, 21, 13, ThemeTokens.Mint, font);
        flowTertiary = ThemeTokens.MakeLabel(flow, "", 18, 81, 1138, 21, 12, ThemeTokens.Dim, font);
        flowCaveat = ThemeTokens.MakeLabel(flow, "", 18, 105, 1138, 30, 12, ThemeTokens.Amber, font, wrap: true);

        var regions = Card(sheet, 30, 389, 1180, 238);
        ThemeTokens.MakeLabel(regions, "当前我方实控区域的已建级数与在建项目", 18, 5, 1138, 24, 16, ThemeTokens.Gold, font);
        nationalLabel = ThemeTokens.MakeLabel(regions, "", 18, 31, 1138, 24, 13, ThemeTokens.PaperLight, font);
        nationalLabel.Name = "LiveRegionSummary";
        ThemeTokens.MakeLabel(regions, "区域", 20, 59, 228, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(regions, "油/工/电/农 级数", 248, 59, 166, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(regions, "原始日规则输入 油/工/粮/电/财", 420, 59, 364, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(regions, "民用在建（已支付，非当前产能）", 800, 59, 354, 20, 12, ThemeTokens.Gold, font);
        var scroll = new ScrollContainer { Position = new(16, 83), Size = new(1146, 118),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        regions.AddChild(scroll);
        regionRows = new VBoxContainer { CustomMinimumSize = new(1130, 0), Size = new(1130, 0) };
        regionRows.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(regionRows);
        ThemeTokens.MakeLabel(regions, "各区为政策前名义规则输入；全国汇总才应用政策和整数取整。电力增量仅首季直接使用；财政增量仅续局计入。",
            18, 210, 1138, 21, 12, ThemeTokens.Dim, font);

        var contract = Card(sheet, 30, 638, 1180, 98);
        contractLabel = ThemeTokens.MakeLabel(contract, "", 18, 7, 1138, 25, 15, ThemeTokens.Amber, font);
        contractLabel.Name = "LiveContractStatus";
        contractMissing = ThemeTokens.MakeLabel(contract, "", 18, 34, 1138, 53, 12, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
    }

    private Panel Card(Control parent, int x, int y, int w, int h)
    {
        var p = new Panel { Position = new(x,y), Size = new(w,h), MouseFilter = MouseFilterEnum.Stop };
        p.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("112f35"), ThemeTokens.BrassLine, 6, 1));
        parent.AddChild(p);
        return p;
    }

    public void Open(CivilEconomyOverview snapshot)
    {
        Visible = true;
        phaseLabel.Text = $"只读打开时快照 · {(snapshot.InContinuation ? "正式续局" : "首季")} D{snapshot.Day} · {snapshot.Date:yyyy-MM-dd} · 不签发政策，不推进战役";
        string Show(int? n) => n?.ToString("N0") ?? "未建实账";
        var stocks = snapshot.Stocks;
        stocksLabel.Text = $"燃油 {stocks.Fuel:N0}  ·  工业品 {stocks.Goods:N0}  ·  主粮 {stocks.Grain:N0}  ·  控制件 {Show(stocks.Control)}  ·  财政 {Show(stocks.Treasury)}";
        societyLabel.Text = snapshot.InContinuation
            ? $"满意度 {snapshot.Satisfaction:F2} · 民生覆盖 {snapshot.CoveragePct}% · 就业 {snapshot.EmploymentPct}%（全国指标；初始控件/财政/覆盖/就业由独立工民试算种入）"
            : $"实际满意度 {snapshot.Satisfaction:F2} · 首季仓内实存含锁定量；当前未建全国控件、财政、覆盖和就业实账。";
        governanceLabel.Text = $"生效治理：{snapshot.GovernancePreset} · 购买补差{(snapshot.AidEnabled ? "开" : "关")} · 转岗培训{(snapshot.RetrainingEnabled ? "开" : "关")}；独立180/90日试算不是实存或地区服务。";

        if (snapshot.SeasonSettlement is { } first)
        {
            flowEvidence.Text = $"首季实际供给缺口：口粮 {first.GrainGap} · 基础燃油 {first.FuelGap} · 民用电 {first.CivilPowerGap}；实际电力余量 {first.PowerMargin}";
            flowSecondary.Text = $"已结算日 DEV 实入仓：燃油 +{first.DevFuelStored} · 工业品 +{first.DevGoodsStored} · 主粮 +{first.DevGrainStored}";
            flowTertiary.Text = "来源：首季真实日结的仓储流水与供给缺口。";
            flowCaveat.Text = "首季记录为全国/节点供给，不包含逐个市政设施身份、寿命、维修工单。";
        }
        else if (snapshot.GrandSettlement is { } grand)
        {
            var d = grand.Details;
            flowEvidence.Text = d == null
                ? $"控件自产 {grand.LocalControlOutput} · 计划净额 {Signed(grand.PlannedControlNet)}（旧账未保存补入及合计需求）"
                : $"控件自产 {grand.LocalControlOutput} + 补入 {d.ControlImports} − 合计需求 {d.CombinedControlDemand} = 计划净额 {Signed(grand.PlannedControlNet)}（未拆分民用）";
            flowSecondary.Text = grand.StoredControlNet is int stored
                ? $"实际存量变动 {Signed(stored)} · 超仓 {GrandStorageMovement.Overflow(grand.PlannedControlNet, stored)} · 未满足净额 {GrandStorageMovement.Unmet(grand.PlannedControlNet, stored)}"
                : "旧存档无实际存量变动；计划净值不能代替实存。";
            flowTertiary.Text = d == null ? "地区结算输入和民生计划费用未保存，不根据当前建造级数反推。"
                : $"结算规则输入 油/工/粮/财 {d.RegionalFuelInput}/{d.RegionalGoodsInput}/{d.RegionalGrainInput}/{d.RegionalTreasuryInput} · 购买补差/转岗计划费用 {d.PurchaseAidPlannedExpense}/{d.RetrainingPlannedExpense}"
                    + (d.EmploymentRevenue is int income ? $" · 就业税收 {Signed(income)}" : " · 就业税收未记录");
            flowCaveat.Text = "规则输入不是独立实付或实际居民服务；当前余额可能含日结之后的立项/决策扣拨，不能据净额倒推晨库存。";
        }
        else
        {
            flowEvidence.Text = "尚无本阶段已结算日。";
            flowSecondary.Text = "未记录实入仓/长局控制件日变动，不以试算结果替代。";
            flowTertiary.Text = snapshot.InContinuation ? "续局开始时为初始种入账面数据。" : "首季首日晨间仓储尚未日结。";
            flowCaveat.Text = "国策或设施级数并不等于已实际提供的居民服务。";
        }

        if (snapshot.NationalRuleInput is { } national)
            nationalLabel.Text = $"全国当前规则输入：油 +{national.Fuel} · 工 +{national.Goods} · 粮 +{national.Grain} · 首季电 +{national.PowerMw} · 续局财 +{national.Treasury}（政策 {Signed(snapshot.RegionalYieldModifierPct ?? 0)}%）";
        else nationalLabel.Text = "世界地图实账未初始化，不推造区域级数或规则输入。";
        foreach (Node old in regionRows.GetChildren()) { regionRows.RemoveChild(old); old.QueueFree(); }
        foreach (var row in snapshot.Regions)
        {
            var card = new Panel { CustomMinimumSize = new(1130, 28), Size = new(1130, 28) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("19383d"), ThemeTokens.BrassLine, 3, 1));
            regionRows.AddChild(card);
            ThemeTokens.MakeLabel(card, row.Name, 4, 2, 224, 24, 12, ThemeTokens.Foreground, font);
            ThemeTokens.MakeLabel(card, $"{row.OilLevel}/{row.IndustryLevel}/{row.PowerLevel}/{row.GranaryLevel}", 232, 2, 166, 24, 13, ThemeTokens.PaperLight, font);
            var y = row.RawRuleInput;
            ThemeTokens.MakeLabel(card, $"{y.Fuel}/{y.Goods}/{y.Grain}/{y.PowerMw}/{y.Treasury}", 404, 2, 335, 24, 13, ThemeTokens.Mint, font);
            string active = row.ActiveBuildings.Length == 0 ? "—" : string.Join("、", row.ActiveBuildings.Select(b => $"{b.Name} Lv{b.TargetLevel} 剩{b.DaysRemaining}日"));
            var activeLabel = ThemeTokens.MakeLabel(card, active, 784, 2, 340, 24, 11, ThemeTokens.Dim, font);
            activeLabel.MouseFilter = MouseFilterEnum.Stop;
            activeLabel.TooltipText = row.ActiveBuildings.Length == 0 ? "" : string.Join("\n", row.ActiveBuildings.Select(b =>
                $"{b.Name} Lv{b.TargetLevel}：剩{b.DaysRemaining}日，已付工业品{b.GoodsPaid}、燃油{b.FuelPaid}"));
        }

        var c = snapshot.MaintenanceContract;
        contractLabel.Text = $"正式检修接入资格：{(c.CanIntegratePilot ? "已核对" : "未具备")} · 区域级数{(c.RegionalLevelsPresent ? "有" : "无")} · 合计控件日账{(c.CombinedControlLedgerPresent ? "有" : "无")}";
        contractMissing.Text = c.CanIntegratePilot
            ? "接入数据项已齐备，仍须验证守恒、兼容性和真实界面。"
            : $"缺：{string.Join("、", c.MissingRequirements)}。独立市政检修预演不会扣全国库存或虚构覆盖改善。";
    }

    public void Close() => Visible = false;
    private static string Signed(int n) => n > 0 ? $"+{n:N0}" : n < 0 ? $"−{-n:N0}" : "0";
}
