using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Stage 06 (S6-C) Global Supply Chain Disruption (GDD 04) &amp;
/// Domestic Livelihood, Bank Clearing, and Harvest Processing Console (GDD 07).
/// </summary>
public sealed partial class GovernanceView : Panel
{
    private readonly Font font;
    private CampaignSession? session;

    private string draftSupplyId = "domestic_early";
    private bool draftRail = true, draftJobs = true, draftDesk = true, draftAid = true, draftCap, draftSaving = true;
    private int draftBudget = 30000;
    private int draftBankRecap = 8;
    private int draftPressCap = 40;

    private readonly Label headerMeta;
    private readonly EquipmentMatrixWidget equipWidget;
    private readonly SupplyReportWidget supplyWidget;
    private readonly SocietyReportWidget societyWidget;
    private readonly Label briefingLabel;
    private readonly Label statusLabel;
    private readonly Button btnCommit;

    private readonly Dictionary<string, Button> supplyBtns = new();
    private readonly Button btnRail, btnJobs, btnDesk, btnAid, btnCap, btnSaving;
    private readonly Button btnBud30k, btnBud12k;
    private readonly Button btnPress40, btnPress12, btnRecap8, btnRecap0;

    public event Action<GovernanceDirective>? DirectiveCommitted;
    public event Action? CloseRequested;

    public GovernanceView(Font font, Texture2D jingweiPortrait, Texture2D yinglongPortrait)
    {
        this.font = font;

        Position = new(245, 118);
        Size = new(1130, 656);
        Visible = false;
        ZIndex = 34;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f8"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));

        ThemeTokens.MakeLabel(this, "国家工民治理署  /  供应链断供与民生清算", 22, 12, 320, 18, 11, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "断供恢复与社会治理总控台", 22, 30, 340, 30, 22, ThemeTokens.PaperLight, font);
        headerMeta = ThemeTokens.MakeLabel(this, "", 350, 36, 718, 22, 12, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(this, "×", 1080, 16, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // --- LEFT PANE (GDD 04: 180-day supply chain disruption) ---
        var left = new Panel { Position = new(22, 68), Size = new(536, 496) };
        left.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        AddChild(left);

        var supTip = ThemeTokens.MakeLabel(left, "180 日控制件断供策略《第九十一件》（精卫 · 工业建设）", 14, 10, 508, 18, 11, ThemeTokens.Gold, font);
        supTip.MouseFilter = MouseFilterEnum.Stop;
        supTip.TooltipText = "精密控制件是维持现代机车、机床与舰船大修的核心卡脖子部件。\n订单优先赚取外汇但易透支维修；国产替代早启动可在大战略中彻底摆脱断供。";
        (string Id, string Label)[] spList =
        [
            ("export_first", "订单优先"),
            ("on_demand", "按需维修"),
            ("reserve_18", "保留18件"),
            ("domestic_early", "立即立项替代"),
            ("emergency_salvage", "应急回收重启"),
            ("barter_trade", "旧世界易货")
        ];
        for (int i = 0; i < spList.Length; i++)
        {
            var sp = spList[i];
            int col = i % 3;
            int row = i / 3;
            supplyBtns[sp.Id] = ThemeTokens.MakeButton(left, sp.Label, 14 + col * 172, 34 + row * 30, 164, 24, 11, font, () =>
            {
                draftSupplyId = sp.Id;
                RefreshView();
            });
        }

        equipWidget = new EquipmentMatrixWidget(font) { Position = new(14, 98), Size = new(508, 142) };
        left.AddChild(equipWidget);

        var leftSheet = new Panel { Position = new(14, 248), Size = new(508, 236) };
        leftSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        left.AddChild(leftSheet);
        supplyWidget = new SupplyReportWidget(font) { Position = new(14, 10), Size = new(480, 218) };
        leftSheet.AddChild(supplyWidget);

        // --- RIGHT PANE (GDD 07: 90-day 100-household livelihood + bank + harvest) ---
        var right = new Panel { Position = new(572, 68), Size = new(536, 496) };
        right.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        AddChild(right);

        ThemeTokens.MakeLabel(right, "城区百户 90 日民生治理（应龙 · 农业民生）", 14, 10, 290, 18, 11, ThemeTokens.Gold, font);
        btnBud30k = ThemeTokens.MakeButton(right, "预算 30,000", 316, 7, 100, 22, 10, font, () => { draftBudget = 30000; RefreshView(); });
        btnBud12k = ThemeTokens.MakeButton(right, "紧预算 12,000", 422, 7, 100, 22, 10, font, () => { draftBudget = 12000; RefreshView(); });

        btnRail = ThemeTokens.MakeButton(right, "电运替代 (-3,500)", 14, 34, 164, 24, 11, font, () => { draftRail = !draftRail; RefreshView(); });
        btnJobs = ThemeTokens.MakeButton(right, "转岗培训 (-1,800)", 186, 34, 164, 24, 11, font, () => { draftJobs = !draftJobs; RefreshView(); });
        btnDesk = ThemeTokens.MakeButton(right, "离线柜台 (-400)", 358, 34, 164, 24, 11, font, () => { draftDesk = !draftDesk; RefreshView(); });

        btnAid = ThemeTokens.MakeButton(right, "家庭购买补差", 14, 64, 164, 24, 11, font, () => { draftAid = !draftAid; RefreshView(); });
        btnCap = ThemeTokens.MakeButton(right, "行政限价 (≤10)", 186, 64, 164, 24, 11, font, () => { draftCap = !draftCap; RefreshView(); });
        btnSaving = ThemeTokens.MakeButton(right, "节能改造 (-2,500)", 358, 64, 164, 24, 11, font, () => { draftSaving = !draftSaving; RefreshView(); });

        btnPress40 = ThemeTokens.MakeButton(right, "榨油满产 (40批)", 14, 96, 122, 24, 10, font, () => { draftPressCap = 40; RefreshView(); });
        btnPress12 = ThemeTokens.MakeButton(right, "榨油受限 (12批)", 142, 96, 122, 24, 10, font, () => { draftPressCap = 12; RefreshView(); });
        btnRecap8 = ThemeTokens.MakeButton(right, "银行拆借+注资", 274, 96, 122, 24, 10, font, () => { draftBankRecap = 8; RefreshView(); });
        btnRecap0 = ThemeTokens.MakeButton(right, "仅拆借不注资", 402, 96, 120, 24, 10, font, () => { draftBankRecap = 0; RefreshView(); });

        var rightSheet = new Panel { Position = new(14, 130), Size = new(508, 354) };
        rightSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        right.AddChild(rightSheet);
        societyWidget = new SocietyReportWidget(font) { Position = new(14, 10), Size = new(480, 336) };
        rightSheet.AddChild(societyWidget);

        // --- BOTTOM BRIEFING & COMMIT ROW ---
        var bBox = new Panel { Position = new(22, 574), Size = new(744, 64) };
        bBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.BrassLine, 6, 1));
        AddChild(bBox);
        var jFace = new CirclePortrait { Position = new(10, 8), Size = new(48, 48), RimColor = ThemeTokens.Gold, RimWidth = 1.8f };
        jFace.SetTexture(jingweiPortrait);
        bBox.AddChild(jFace);
        var yFace = new CirclePortrait { Position = new(64, 8), Size = new(48, 48), RimColor = ThemeTokens.Mint, RimWidth = 1.8f };
        yFace.SetTexture(yinglongPortrait);
        bBox.AddChild(yFace);
        ThemeTokens.MakeLabel(bBox, "精卫（工业）· 应龙（民生）联合研判", 122, 6, 260, 18, 11, ThemeTokens.Gold, font);
        briefingLabel = ThemeTokens.MakeLabel(bBox, "", 122, 24, 610, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        btnCommit = ThemeTokens.MakeButton(this, "签发工业与民生治理预案", 778, 574, 330, 38, 14, font, CommitDirective, primary: true);
        statusLabel = ThemeTokens.MakeLabel(this, "", 778, 616, 330, 20, 11, ThemeTokens.Mint, font, HorizontalAlignment.Center);
    }

    public void Bind(CampaignSession session)
    {
        this.session = session;
        var d = session.GovernanceDirective;
        draftSupplyId = d.SupplyPresetId;
        var c = d.EffectiveCity;
        draftRail = c.ElectricTransit;
        draftJobs = c.JobRetraining;
        draftDesk = c.PaymentDesk;
        draftAid = c.PurchaseAid;
        draftCap = c.PriceCap;
        draftSaving = c.PowerSaving;
        draftBudget = c.Budget;
        draftBankRecap = d.BankRecap;
        draftPressCap = d.PressCapacity;
        RefreshView();
    }

    public void SetPreviewState(string supplyId, bool budgetTight, bool powerSaving, int pressCap, int recap)
    {
        draftSupplyId = supplyId;
        draftBudget = budgetTight ? 12000 : 30000;
        draftSaving = powerSaving;
        draftPressCap = pressCap;
        draftBankRecap = recap;
        RefreshView();
    }

    private GovernanceDirective BuildDraft() => new(
        draftSupplyId,
        new CityPolicy(draftRail, draftJobs, draftDesk, draftAid, draftCap, draftSaving, draftBudget),
        BankBridge: 15,
        BankWriteoff: 18,
        BankRecap: draftBankRecap,
        BeanPlots: 25,
        PressCapacity: draftPressCap,
        GrainFirst: true);

    private void CommitDirective()
    {
        if (session == null || (session.World.Complete && session.GrandCampaign is not { Active: true })) return;
        DirectiveCommitted?.Invoke(BuildDraft());
    }

    private void RefreshView()
    {
        if (session == null) return;
        var draft = BuildDraft();
        var snap = IndustrySocietyEngine.EvaluateSession(session, draft);

        headerMeta.Text = $"控制件运输 {snap.Supply.TotalJobs}/540 · 订单 {snap.Supply.DeliveredOrders}/60  |  百户采购 {snap.City.Sold:N0}/9,000 · 在岗 {snap.City.EndPaidJobs}/80";
        headerMeta.AddThemeColorOverride("font_color",
            snap.Supply.FirstJobGapDay == null && snap.City.Sold >= 8500 ? ThemeTokens.Mint : ThemeTokens.Amber);

        foreach (var (id, b) in supplyBtns) ThemeTokens.StyleButton(b, draftSupplyId == id);
        ThemeTokens.StyleButton(btnBud30k, draftBudget == 30000);
        ThemeTokens.StyleButton(btnBud12k, draftBudget == 12000);
        ThemeTokens.StyleButton(btnRail, draftRail);
        ThemeTokens.StyleButton(btnJobs, draftJobs);
        ThemeTokens.StyleButton(btnDesk, draftDesk);
        ThemeTokens.StyleButton(btnAid, draftAid);
        ThemeTokens.StyleButton(btnCap, draftCap);
        ThemeTokens.StyleButton(btnSaving, draftSaving);
        ThemeTokens.StyleButton(btnPress40, draftPressCap == 40);
        ThemeTokens.StyleButton(btnPress12, draftPressCap == 12);
        ThemeTokens.StyleButton(btnRecap8, draftBankRecap > 0);
        ThemeTokens.StyleButton(btnRecap0, draftBankRecap == 0);

        equipWidget.SetEquipment(snap.Equipment);
        supplyWidget.SetData(snap.Supply, snap.Depot);
        societyWidget.SetData(snap.City, snap.BaselineCity, snap.Bank, snap.Harvest);
        briefingLabel.Text = snap.CombinedBriefing;

        bool changed = draft != session.GovernanceDirective;
        bool locked = session.World.Complete && session.GrandCampaign is not { Active: true };
        btnCommit.Disabled = locked;
        btnCommit.Text = changed ? "签发工业与民生治理预案" : "与当前生效治理预案一致";
        statusLabel.Text = $"当前生效：{IndustrySocietyEngine.ResolveSupplyPreset(session.GovernanceDirective.SupplyPresetId).Name} · 预算 {session.GovernanceDirective.EffectiveCity.Budget:N0}";
    }
}

internal sealed partial class EquipmentMatrixWidget(Font font) : Control
{
    private EquipmentCapability[] items = [];
    public void SetEquipment(EquipmentCapability[] list) { items = list; QueueRedraw(); }

    public override void _Draw()
    {
        DrawString(font, new Vector2(4, 12), "现代装备四维状态", HorizontalAlignment.Left, 150, 10, ThemeTokens.Dim);
        DrawString(font, new Vector2(168, 12), "能用   保养   大修   再造", HorizontalAlignment.Left, 170, 10, ThemeTokens.Dim);
        DrawString(font, new Vector2(344, 12), "断供影响说明", HorizontalAlignment.Left, 160, 10, ThemeTokens.Dim);

        float rowH = 31f;
        for (int i = 0; i < items.Length; i++)
        {
            var e = items[i];
            float y = 18f + i * rowH;
            DrawRect(new Rect2(0, y, Size.X, rowH - 3f), new Color("112f35"));
            DrawRect(new Rect2(0, y, Size.X, rowH - 3f), new Color("d7b06b2e"), false, 1f);

            DrawString(font, new Vector2(8, y + 18), e.Name, HorizontalAlignment.Left, 154, 11, ThemeTokens.PaperLight);
            bool[] flags = [e.CanOperate, e.CanMaintain, e.CanOverhaul, e.CanManufacture];
            for (int c = 0; c < 4; c++)
            {
                var p = new Rect2(168 + c * 42, y + 5, 34, 18);
                Color col = flags[c] ? ThemeTokens.Mint : ThemeTokens.Alert;
                DrawRect(p, new Color(col.R, col.G, col.B, 0.22f));
                DrawRect(p, col, false, 1f);
                DrawString(font, p.Position + new Vector2(0, 13), flags[c] ? "✓" : "×", HorizontalAlignment.Center, 34, 11, col);
            }
            DrawString(font, new Vector2(342, y + 18), e.StatusNote, HorizontalAlignment.Left, 162, 10, ThemeTokens.Dim);
        }
    }
}

internal sealed partial class SupplyReportWidget(Font font) : Control
{
    private SupplySummary? s;
    private DepotSummary? depot;
    public void SetData(SupplySummary supply, DepotSummary depotSummary) { s = supply; depot = depotSummary; QueueRedraw(); }

    public override void _Draw()
    {
        if (s == null || depot == null) return;
        DrawString(font, new Vector2(0, 14), $"180 日断供推演：{s.PlanName}（初始 90 件控制件 · 本地日产 2 件）", HorizontalAlignment.Left, Size.X, 12, ThemeTokens.PaperInk);
        DrawLine(new(0, 22), new(Size.X, 22), ThemeTokens.PaperRule, 1f);

        (string Name, int Val, int Max, string Txt, bool Good)[] bars =
        [
            ("运输任务出勤", s.TotalJobs, 540, $"{s.TotalJobs} / 540", s.TotalJobs == 540),
            ("工业订单交付", s.DeliveredOrders, 60, $"{s.DeliveredOrders} / 60（迟交 {s.LateOrders}）", s.DeliveredOrders == 60),
            ("期末备件余量", Math.Min(s.EndStock, 90), 90, $"{s.EndStock} 件（待修 {s.EndWaiting} 队）", s.EndStock >= 18)
        ];
        for (int i = 0; i < bars.Length; i++)
        {
            var b = bars[i];
            float y = 32f + i * 32f;
            DrawString(font, new Vector2(0, y + 14), b.Name, HorizontalAlignment.Left, 98, 11, ThemeTokens.PaperInk);
            DrawRect(new Rect2(102, y + 4, 214, 12), new Color("dfd3b5"));
            DrawRect(new Rect2(102, y + 4, 214 * Math.Clamp(b.Val / (float)b.Max, 0f, 1f), 12), b.Good ? new Color("257a62") : ThemeTokens.Vermilion);
            DrawString(font, new Vector2(324, y + 14), b.Txt, HorizontalAlignment.Left, 156, 11, b.Good ? new Color("1f6b56") : ThemeTokens.Vermilion);
        }

        string gapNote = s.FirstJobGapDay is int gd
            ? $"首次运输缺勤：第 {gd} 日（未达 3 队/日） · 民用保障 {s.TotalCivil}/360"
            : $"全期运输无缺勤（540/540） · 民用保障 {s.TotalCivil}/360 · 最低库存 {s.MinStock} 件";
        DrawString(font, new Vector2(0, 144), gapNote, HorizontalAlignment.Left, Size.X, 11,
            s.FirstJobGapDay == null ? new Color("1f6b56") : ThemeTokens.Vermilion);

        DrawLine(new(0, 156), new(Size.X, 156), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, 174), "后方装备大修周期（受损编队完好 57% · 第 6 日晚补件到厂）", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperInk);
        DrawString(font, new Vector2(0, 194), $"• 最早可提前接令：第 {depot.EarliestReadyMorning} 日晨（组织≥60、完好≥70）", HorizontalAlignment.Left, Size.X, 11, new Color("1f6b56"));
        DrawString(font, new Vector2(0, 212), $"• 留厂修满出厂：第 {depot.FullRepairEvening} 日晚（完好 100% · 总修费 {depot.TotalRepairCost} 工业品）", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperMuted);
    }
}

internal sealed partial class SocietyReportWidget(Font font) : Control
{
    private CitySummary? c, b;
    private BankClearingResult? bank;
    private HarvestResult? h;

    public void SetData(CitySummary city, CitySummary baseline, BankClearingResult bankRes, HarvestResult harvestRes)
    {
        c = city; b = baseline; bank = bankRes; h = harvestRes;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (c == null || b == null || bank == null || h == null) return;

        DrawString(font, new Vector2(0, 14), "百户 90 日民生采购账单（外贸 30 户 · 在岗 50 户 · 固定给付 20 户）", HorizontalAlignment.Left, Size.X, 12, ThemeTokens.PaperInk);
        DrawLine(new(0, 22), new(Size.X, 22), ThemeTokens.PaperRule, 1f);

        // Dual comparison bar: baseline vs active policy
        DrawString(font, new Vector2(0, 44), "成功采购", HorizontalAlignment.Left, 68, 11, ThemeTokens.PaperInk);
        DrawRect(new Rect2(74, 30, 260, 9), new Color("dfd3b5"));
        DrawRect(new Rect2(74, 30, 260 * b.Sold / 9000f, 9), new Color("476c68"));
        DrawRect(new Rect2(74, 42, 260, 10), new Color("dfd3b5"));
        DrawRect(new Rect2(74, 42, 260 * c.Sold / 9000f, 10), c.Sold >= 8500 ? new Color("257a62") : new Color("c18c3c"));
        DrawString(font, new Vector2(342, 46), $"{b.Sold:N0} → {c.Sold:N0} / 9,000", HorizontalAlignment.Left, 138, 11,
            c.Sold > b.Sold ? new Color("1f6b56") : ThemeTokens.PaperInk);

        DrawString(font, new Vector2(0, 74), $"期末有薪岗位：{c.EndPaidJobs}/80   ·   最高米价：{c.PeakPrice}   ·   加工电损：{c.PowerLoss}",
            HorizontalAlignment.Left, Size.X, 11, c.PowerLoss > 0 ? ThemeTokens.Vermilion : ThemeTokens.PaperInk);
        DrawString(font, new Vector2(0, 94), $"财政已支出：{c.Spent:N0}   ·   剩余预算：{c.RemainingCash:N0}   ·   最长连续未购：{c.LongestUnserved} 日",
            HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperMuted);

        // 3 household groups missed purchases
        var box = new Rect2(0, 108, Size.X, 46);
        DrawRect(box, new Color("ebe0c6"));
        DrawRect(box, ThemeTokens.PaperRule, false, 1f);
        DrawString(font, new Vector2(10, 126), $"未购原因分解：支付受理失败 {c.Blocked}  ·  家庭资金不足 {c.Gap}  ·  门店售罄 {c.Lack}", HorizontalAlignment.Left, Size.X - 20, 11, ThemeTokens.PaperInk);
        DrawString(font, new Vector2(10, 145), $"三类代表家庭未购户次：外贸停工组 {c.MissedByGroup[0]}  |  正常在岗组 {c.MissedByGroup[1]}  |  固定给付组 {c.MissedByGroup[2]}", HorizontalAlignment.Left, Size.X - 20, 11, ThemeTokens.PaperMuted);

        // Bank liquidity vs capital section
        DrawLine(new(0, 168), new(Size.X, 168), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, 186), "金融清算与资本充足分离核算（拆借 15 · 坏账核销 18）", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperInk);
        var bankBox = new Rect2(0, 196, Size.X, 46);
        bool bankOk = bank.PendingSettlement == 0 && bank.FinalState.Capital >= 0;
        DrawRect(bankBox, bankOk ? new Color("dfece3") : new Color("f4dfd6"));
        DrawRect(bankBox, bankOk ? new Color("257a62") : ThemeTokens.Vermilion, false, 1f);
        DrawString(font, new Vector2(10, 214), $"待结算缺口：{bank.PendingSettlement}   ·   最终净资本：{bank.FinalState.Capital}   ·   准备金：{bank.FinalState.Reserve}",
            HorizontalAlignment.Left, Size.X - 20, 11, bankOk ? new Color("1f6b56") : ThemeTokens.Vermilion);
        DrawString(font, new Vector2(10, 233), bank.Verdict, HorizontalAlignment.Left, Size.X - 20, 10, ThemeTokens.PaperInk);

        // Harvest & oilseed crushing section
        DrawLine(new(0, 256), new(Size.X, 256), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, 274), $"农季产出与压榨瓶颈（豆田 {h.BeanPlots}% · 春耕油 {h.FarmFuel:N0} · 榨油产能 {h.PressCapacity} 批）", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperInk);
        var hBox = new Rect2(0, 284, Size.X, 46);
        bool bottleneck = h.UnpressedBeans > 0;
        DrawRect(hBox, bottleneck ? new Color("f4dfd6") : new Color("dfece3"));
        DrawRect(hBox, bottleneck ? ThemeTokens.Vermilion : new Color("257a62"), false, 1f);
        DrawString(font, new Vector2(10, 302), $"净主粮 {h.GrainFood}  ·  食用油 {h.OilBatches} 批  ·  蛋白饲料 {h.FeedMeal}  ·  待加工积压 {h.UnpressedBeans}",
            HorizontalAlignment.Left, Size.X - 20, 11, bottleneck ? ThemeTokens.Vermilion : new Color("1f6b56"));
        DrawString(font, new Vector2(10, 321),
            bottleneck ? "压榨瓶颈：油料丰收但加工产能不足，仓内积压原料而餐桌食用油与饲料偏紧。" : "压榨匹配：油料全额加工为食用油与饲料，无仓内积压。",
            HorizontalAlignment.Left, Size.X - 20, 10, ThemeTokens.PaperInk);
    }
}
