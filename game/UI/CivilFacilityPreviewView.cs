using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>Isolated, local-only planning demonstration. Never bound to CampaignSession.</summary>
public sealed partial class CivilFacilityPreviewView : ColorRect
{
    private readonly Font font;
    private readonly Dictionary<int, Button> horizonBtns = new(), slotBtns = new(), reserveBtns = new();
    private readonly Button earmarkBtn, prevBtn, nextBtn, firstBtn, lastBtn, slotStopDayBtn, dueDayBtn, supplyStopDayBtn;
    private readonly Label[] selectedValues = new Label[5], baselineValues = new Label[5], differences = new Label[5];
    private readonly Label headline, selectedDayLabel, dayLedger, queueLedger, statusLabel;
    private readonly Label[,] districtCells = new Label[3, 6];
    private int horizon = 90, slots = 2, reserve = 6, day = 90;
    private bool earmark = true;
    private CivilFacilityPilotReport? report;
    public int HorizonDays => horizon;
    public int ObservedDay => day;
    public CivilFacilityRenewalPolicy SelectedPolicy => new(slots, reserve, earmark);

    public CivilFacilityPreviewView(Font font)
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

        ThemeTokens.MakeLabel(sheet, "工民治理署  /  市政检修预演", 30, 12, 700, 22, 13, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(sheet, "民用设施续修 · 服务与工程专款", 30, 36, 1060, 38, 25, ThemeTokens.PaperLight, font);
        var close = ThemeTokens.MakeButton(sheet, "返回治理署", 1090, 22, 120, 36, 13, font, Close);
        close.Name = "PreviewClose";
        ThemeTokens.MakeLabel(sheet, "独立虚构沙盘：正式战局暂停，不签发政策，不改变战役日历、库存或存档。", 30, 78, 1180, 24, 13, ThemeTokens.Mint, font);

        var controls = PanelAt(sheet, 30, 110, 1180, 108);
        ThemeTokens.MakeLabel(controls, "预测窗口", 16, 6, 220, 22, 12, ThemeTokens.Gold, font);
        var horizons = new[] { 7, 30, 90 };
        for (int i = 0; i < horizons.Length; i++)
        {
            int h = horizons[i];
            horizonBtns[h] = MakeNamedButton(controls, $"PreviewHorizon{h}", $"{h} 日", 16+i*70, 31, 64,
                () => { horizon = h; day = h; Recompute(); });
        }
        ThemeTokens.MakeLabel(controls, "每日授权检修上限", 256, 6, 240, 22, 12, ThemeTokens.Gold, font);
        for (int i = 0; i < 3; i++)
        {
            int s = i;
            slotBtns[s] = MakeNamedButton(controls, $"PreviewSlots{s}", $"{s} 槽", 256+i*70, 31, 64,
                () => { slots = s; Recompute(); });
        }
        ThemeTokens.MakeLabel(controls, "基础备件留量", 496, 6, 225, 22, 12, ThemeTokens.Gold, font);
        var reserves = new[] { 0, 6 };
        for (int i = 0; i < reserves.Length; i++)
        {
            int r = reserves[i];
            reserveBtns[r] = MakeNamedButton(controls, $"PreviewReserve{r}", $"{r} 件", 496+i*70, 31, 64,
                () => { reserve = r; Recompute(); });
        }
        ThemeTokens.MakeLabel(controls, "为 D31 工程另保 18 件", 662, 6, 254, 22, 12, ThemeTokens.Gold, font);
        earmarkBtn = MakeNamedButton(controls, "PreviewEarmark", "", 662, 31, 226, () => { earmark = !earmark; Recompute(); });
        var reset = MakeNamedButton(controls, "PreviewReset", "重置试点", 1018, 31, 143, ResetPreview);
        reset.TooltipText = "返回90日、双槽、基础留量6件、另保工程专款。";
        ThemeTokens.MakeLabel(controls, "同一开局 · 固定对照为双槽、基础留量 6 件、不另保 D31 工程；改变选项会重新推演。", 16, 71, 1146, 25, 12, ThemeTokens.Dim, font);

        var comparison = PanelAt(sheet, 30, 230, 1180, 210);
        headline = ThemeTokens.MakeLabel(comparison, "", 18, 8, 1138, 25, 17, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeLabel(comparison, "指标", 20, 36, 350, 22, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(comparison, "所选方案", 385, 36, 245, 22, 12, ThemeTokens.Gold, font, HorizontalAlignment.Center);
        ThemeTokens.MakeLabel(comparison, "固定对照", 650, 36, 245, 22, 12, ThemeTokens.Dim, font, HorizontalAlignment.Center);
        ThemeTokens.MakeLabel(comparison, "两方案差值", 916, 36, 228, 22, 12, ThemeTokens.Dim, font, HorizontalAlignment.Center);
        string[] metrics = ["累计实际服务 / 需求", "设施缺口 / 外部缺口", "检修耗件 / 已恢复工单", "预定工程付款（D31 · 18件）", "刚性缺件 / 期末库存"];
        string[] keys = ["Service", "Gaps", "Repair", "Payment", "Stock"];
        for (int i = 0; i < metrics.Length; i++)
        {
            int y = 61+i*28;
            if (i % 2 == 0)
                comparison.AddChild(new ColorRect { Position = new(13,y), Size = new(1153,27), Color = new Color("19383d"), MouseFilter = MouseFilterEnum.Ignore });
            ThemeTokens.MakeLabel(comparison, metrics[i], 20, y, 355, 27, 13, ThemeTokens.PaperLight, font);
            selectedValues[i] = ThemeTokens.MakeLabel(comparison, "", 385, y, 245, 27, 15, ThemeTokens.Mint, font, HorizontalAlignment.Center);
            selectedValues[i].Name = $"PreviewSelected{keys[i]}";
            baselineValues[i] = ThemeTokens.MakeLabel(comparison, "", 650, y, 245, 27, 14, ThemeTokens.Foreground, font, HorizontalAlignment.Center);
            baselineValues[i].Name = $"PreviewBaseline{keys[i]}";
            differences[i] = ThemeTokens.MakeLabel(comparison, "", 915, y, 230, 27, 13, ThemeTokens.Gold, font, HorizontalAlignment.Center);
        }

        var detail = PanelAt(sheet, 30, 451, 1180, 228);
        selectedDayLabel = ThemeTokens.MakeLabel(detail, "", 18, 9, 360, 30, 16, ThemeTokens.Gold, font);
        selectedDayLabel.Name = "PreviewObservedDay";
        slotStopDayBtn = MakeNamedButton(detail, "PreviewSlotStopDay", "D18 工位停", 404, 7, 126, () => SelectDay(18));
        dueDayBtn = MakeNamedButton(detail, "PreviewDueDay", "D31 付款", 537, 7, 126, () => SelectDay(31));
        supplyStopDayBtn = MakeNamedButton(detail, "PreviewSupplyStopDay", "D45 停产", 670, 7, 126, () => SelectDay(45));
        slotStopDayBtn.TooltipText = "示范区 D18–20 没有合格维修工位。";
        dueDayBtn.TooltipText = "D31 预定工程首次付款，只能使用晨间已到库存。";
        supplyStopDayBtn.TooltipText = "D45–49 外生停产，仍有刚性需求。";
        firstBtn = MakeNamedButton(detail, "PreviewFirstDay", "首日", 835, 7, 72, () => SelectDay(1));
        prevBtn = MakeNamedButton(detail, "PreviewPreviousDay", "前一日", 914, 7, 76, () => SelectDay(day - 1));
        nextBtn = MakeNamedButton(detail, "PreviewNextDay", "后一日", 997, 7, 76, () => SelectDay(day + 1));
        lastBtn = MakeNamedButton(detail, "PreviewLastDay", "期末", 1080, 7, 80, () => SelectDay(horizon));
        dayLedger = ThemeTokens.MakeLabel(detail, "", 18, 42, 1142, 22, 12, ThemeTokens.PaperLight, font);
        dayLedger.Name = "PreviewDailyLedger";
        queueLedger = ThemeTokens.MakeLabel(detail, "", 18, 66, 1142, 22, 12, ThemeTokens.Dim, font);
        queueLedger.Name = "PreviewQueueLedger";
        int[] colX = [18, 188, 380, 530, 695, 925];
        int[] colW = [150, 175, 140, 145, 212, 235];
        string[] headings = ["服务区", "今日服务 / 需求", "设施缺口", "外部缺口", "A 设施（收盘）", "B 设施（收盘）"];
        for (int c = 0; c < headings.Length; c++)
            ThemeTokens.MakeLabel(detail, headings[c], colX[c], 97, colW[c], 21, 11, ThemeTokens.Gold, font);
        for (int row = 0; row < 3; row++)
        {
            int y = 122+row*32;
            if (row % 2 == 0)
                detail.AddChild(new ColorRect { Position = new(14,y), Size = new(1152,30), Color = new Color("19383d"), MouseFilter = MouseFilterEnum.Ignore });
            for (int c = 0; c < headings.Length; c++)
                districtCells[row,c] = ThemeTokens.MakeLabel(detail, "", colX[c], y, colW[c], 30, 13,
                    c is 2 or 3 ? ThemeTokens.Amber : ThemeTokens.Foreground, font);
        }

        statusLabel = ThemeTokens.MakeLabel(sheet, "", 30, 684, 1180, 23, 12, ThemeTokens.Mint, font);
        ThemeTokens.MakeLabel(sheet, "试验设定：6处设施，满载6日寿命，修1件/整日工位，次晨恢复；有外生停产、人员和供电限制。不是正式成本或满意度预测。",
            30, 714, 1180, 25, 12, ThemeTokens.Dim, font, wrap: true);
    }

    private Panel PanelAt(Control parent, int x, int y, int w, int h)
    {
        var pane = new Panel { Position = new(x,y), Size = new(w,h), MouseFilter = MouseFilterEnum.Stop };
        pane.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("112f35"), ThemeTokens.BrassLine, 6, 1));
        parent.AddChild(pane);
        return pane;
    }

    private Button MakeNamedButton(Control parent, string name, string text, int x, int y, int w, Action action)
    {
        var btn = ThemeTokens.MakeButton(parent, text, x, y, w, 30, 12, font, action);
        btn.Name = name;
        return btn;
    }

    public void Open()
    {
        Visible = true;
        ResetPreview();
    }

    public void Close()
    {
        Visible = false;
        report = null;
    }

    private void ResetPreview()
    {
        horizon = 90;
        day = 90;
        slots = 2;
        reserve = 6;
        earmark = true;
        Recompute();
    }

    private void Recompute()
    {
        report = CivilFacilityRenewalPilot.Compare(SelectedPolicy, horizon);
        foreach (var (value, btn) in horizonBtns) ThemeTokens.StyleButton(btn, active: horizon == value);
        foreach (var (value, btn) in slotBtns) ThemeTokens.StyleButton(btn, active: slots == value);
        foreach (var (value, btn) in reserveBtns) ThemeTokens.StyleButton(btn, active: reserve == value);
        earmarkBtn.Text = earmark ? "已启用工程专款" : "不另保工程专款";
        ThemeTokens.StyleButton(earmarkBtn, active: earmark);
        if (!report.Passed)
        {
            headline.Text = "试点核对失败：不显示无效结果";
            statusLabel.Text = "请重置；本预演未修改任何正式战役状态。";
            foreach (var label in selectedValues.Concat(baselineValues).Concat(differences)) label.Text = "—";
            selectedDayLabel.Text = "日明细不可用";
            dayLedger.Text = queueLedger.Text = "—";
            foreach (var label in districtCells) label.Text = "—";
            firstBtn.Disabled = lastBtn.Disabled = prevBtn.Disabled = nextBtn.Disabled = slotStopDayBtn.Disabled = dueDayBtn.Disabled = supplyStopDayBtn.Disabled = true;
            return;
        }

        var selected = report.Routes[0];
        var baseline = report.Routes[1];
        headline.Text = $"{horizon} 日累计结果 · 以服务、资源和承诺分别比较";
        SetSummary(selectedValues, selected);
        SetSummary(baselineValues, baseline);
        differences[0].Text = $"服务 {Signed(selected.Days.Sum(x => x.Delivered) - baseline.Days.Sum(x => x.Delivered))}";
        differences[1].Text = $"设施 {Signed(selected.Days.Sum(x => x.FacilityGap) - baseline.Days.Sum(x => x.FacilityGap))}";
        differences[2].Text = $"耗件 {Signed(selected.Days.Sum(x => x.RepairPartsUsed) - baseline.Days.Sum(x => x.RepairPartsUsed))}";
        differences[3].Text = PaymentDifference(selected, baseline);
        differences[4].Text = $"缺件 {Signed(selected.Days.Sum(x => x.MandatoryPartsUnmet) - baseline.Days.Sum(x => x.MandatoryPartsUnmet))}";
        statusLabel.Text = $"已核对服务与物料守恒、工单生命周期。固定对照与所选方案均从 D0 重算。";
        SelectDay(Math.Clamp(day, 1, horizon));
    }

    private void SetSummary(Label[] rows, CivilFacilityPilotRoute route)
    {
        rows[0].Text = $"{route.Days.Sum(x => x.Delivered):N0} / {route.Days.Sum(x => x.TotalDemand):N0}";
        rows[1].Text = $"{route.Days.Sum(x => x.FacilityGap):N0} / {route.Days.Sum(x => x.ExternalGap):N0}";
        rows[2].Text = $"{route.Days.Sum(x => x.RepairPartsUsed):N0} / {route.OrdersRestored:N0}";
        rows[3].Text = PaymentLabel(route);
        rows[4].Text = $"{route.Days.Sum(x => x.MandatoryPartsUnmet):N0} / {route.Days[^1].NextState.PartsStock:N0}";
    }

    private string PaymentLabel(CivilFacilityPilotRoute route)
    {
        if (horizon < CivilFacilityRenewalPilot.ProjectDueDay) return "未到期（D31）";
        if (route.ProjectPaidDay is not int paid) return $"D{horizon}仍未支付";
        int delayed = paid - CivilFacilityRenewalPilot.ProjectDueDay;
        return delayed == 0 ? $"D{paid} 按期" : $"D{paid} 延迟 {delayed} 日";
    }

    private string PaymentDifference(CivilFacilityPilotRoute selected, CivilFacilityPilotRoute baseline)
    {
        if (horizon < CivilFacilityRenewalPilot.ProjectDueDay) return "尚未到期";
        if (selected.ProjectPaidDay is not int a)
            return baseline.ProjectPaidDay.HasValue ? "所选尚未支付" : "均未支付";
        if (baseline.ProjectPaidDay is not int b) return "对照尚未支付";
        int delta = a - b;
        return delta == 0 ? "同日支付" : delta > 0 ? $"晚 {delta} 日" : $"早 {-delta} 日";
    }

    private static string Signed(int delta) => delta > 0 ? $"+{delta:N0}" : delta < 0 ? $"−{-delta:N0}" : "0";

    private void SelectDay(int selectedDay)
    {
        if (report is not { Passed: true }) return;
        day = Math.Clamp(selectedDay, 1, horizon);
        var daily = report.Routes[0].Days[day - 1];
        selectedDayLabel.Text = $"所选方案 · D{day} / {horizon}";
        firstBtn.Disabled = prevBtn.Disabled = day <= 1;
        lastBtn.Disabled = nextBtn.Disabled = day >= horizon;
        slotStopDayBtn.Disabled = horizon < 18;
        dueDayBtn.Disabled = horizon < 31;
        supplyStopDayBtn.Disabled = horizon < 45;
        dayLedger.Text = $"晨库存 {daily.OpeningStock} +自产 {daily.ProducedParts} −工程 {daily.ProjectPaid} −刚性 {daily.MandatoryPartsUsed} −维修 {daily.RepairPartsUsed} −溢出 {daily.Overflow} = 收盘 {daily.NextState.PartsStock} · 有效保留 {daily.EffectiveReserve} · 当日未付工程 {daily.ProjectPaymentDue - daily.ProjectPaid}";
        queueLedger.Text = $"实修 {daily.RepairsStarted}/{daily.EffectiveSlots} 有效槽 · 晨归还 {daily.OrderEvents.Count(x => x.Transition == CivilFacilityOrderTransition.Restored)} · 待修 {daily.PendingOrders} / 修中 {daily.InRepairOrders} · 最老待修 {daily.LargestPendingAge} 日 · 旧单槽/件不足 {daily.OlderOrdersWaitingForSlot}/{daily.OlderOrdersWaitingForParts} · 刚性缺 {daily.MandatoryPartsUnmet}";
        string[] ids = ["water", "payment", "cold"];
        string[] names = ["社区供水", "公共支付", "社区冷链"];
        for (int row = 0; row < ids.Length; row++)
        {
            string id = ids[row];
            var service = daily.Services.Single(x => x.DistrictId == id);
            districtCells[row,0].Text = names[row];
            districtCells[row,1].Text = $"{service.Delivered} / {service.Requested}";
            districtCells[row,2].Text = service.FacilityGap.ToString();
            districtCells[row,3].Text = service.ExternalGap.ToString();
            districtCells[row,4].Text = Status(daily.NextState.Facilities.Single(x => x.Id == $"{id}-a"), day);
            districtCells[row,5].Text = Status(daily.NextState.Facilities.Single(x => x.Id == $"{id}-b"), day);
        }
    }

    private static string Status(CivilFacilityStatus f, int day) => f.Order switch
    {
        null => $"余 {f.RemainingServiceUnits} 服务单位",
        { RepairDay: not null } order => $"检修中 · D{order.RestoresOn}晨归还",
        { } order => $"待修 · 等 {day-order.QueuedDay} 日"
    };
}
