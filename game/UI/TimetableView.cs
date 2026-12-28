using Godot;
using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Renders the GDD 09 §6 "Two Oil Trains" timetable on archival parchment:
/// shared bidirectional track load bar + per-train departure -> evening arrival -> next-morning availability.
/// Strictly consumes authoritative ForecastSchedule produced by Tide.Sim.ForecastEngine.
/// </summary>
public sealed partial class TimetableView : Control
{
    private readonly Font font;
    private ForecastComparison? comparison;
    private TrainScheduleEntry[] display = [];
    private readonly Button[] picks = new Button[3];
    private readonly Button earlier, later;
    private readonly Label detail;
    private int offset, selectedIndex = -1;

    public TimetableView(Font font)
    {
        this.font = font;
        MouseFilter = MouseFilterEnum.Ignore;
        for (int i = 0; i < picks.Length; i++)
        {
            int row = i;
            picks[i] = ThemeTokens.MakeButton(this, "", 0, 54 + 25 * i, 108, 23, 11, font, () =>
            {
                selectedIndex = selectedIndex == offset + row ? -1 : offset + row;
                RefreshRows();
            }, onPaper: true);
            picks[i].Name = $"TrainPick{i}";
        }
        detail = ThemeTokens.MakeLabel(this, "", 0, 131, 348, 22, 11, ThemeTokens.PaperInk, font);
        detail.Name = "TrainLoadDetail";
        earlier = ThemeTokens.MakeButton(this, "上页", 352, 130, 57, 23, 11, font, () => Page(-1), onPaper: true);
        later = ThemeTokens.MakeButton(this, "下页", 415, 130, 57, 23, 11, font, () => Page(1), onPaper: true);
        earlier.Name = "TrainPrev";
        later.Name = "TrainNext";
        RefreshRows();
    }

    public void SetComparison(ForecastComparison? cmp)
    {
        if (ReferenceEquals(comparison, cmp)) return;
        comparison = cmp;
        display = cmp?.DraftSchedule?.Trains.OrderBy(t => t.Order == "AG-01" ? 0 : t.Cargo == Cargo.Fuel ? 1 : 2)
            .ThenBy(t => t.DepartedDay).ThenBy(t => t.BatchId).ToArray() ?? [];
        offset = 0;
        selectedIndex = -1;
        RefreshRows();
    }

    private void Page(int direction)
    {
        offset += direction * picks.Length;
        selectedIndex = -1;
        RefreshRows();
    }

    private void RefreshRows()
    {
        earlier.Visible = later.Visible = display.Length > picks.Length;
        earlier.Disabled = offset == 0;
        later.Disabled = offset + picks.Length >= display.Length;
        for (int i = 0; i < picks.Length; i++)
        {
            var button = picks[i];
            button.Visible = offset + i < display.Length;
            if (!button.Visible) continue;
            var t = display[offset + i];
            string cargo = t.Cargo == Cargo.Fuel ? "油" : t.Cargo == Cargo.Grain ? "粮" : "工";
            button.Text = $"{t.From}→{t.To} {cargo} {t.Amount:N0}";
            string unloads = string.Join("；", t.Unloads.Select(x => $"D{x.Evening} 晚入库 {x.Amount:N0}，D{x.Evening + 1} 晨可用"));
            if (t.Pending > 0) unloads += $"  窗口末待卸 {t.Pending:N0}，最早 D{t.EarliestPendingMorning} 晨可用";
            button.TooltipText = $"批次 #{t.BatchId} · {t.Order} · 点击查看当日双向运力\n预计 {unloads}" +
                (t.LateForSowing ? $"\n其中 {t.LateAmount:N0} 份赶不上春耕" : "");
            ThemeTokens.StyleButton(button, offset + i == selectedIndex, onPaper: true);
        }
        detail.Text = display.Length == 0 ? "" :
            $"第 {offset + 1}–{Math.Min(offset + picks.Length, display.Length)} 班 / 共 {display.Length} 班    点数量查同日双向运力";
        if (selectedIndex >= 0)
        {
            var t = display[selectedIndex];
            detail.Text = t.DepartureLoad is { } load
                ? $"D{load.Day} · {load.RouteId}    反向 {t.To}→{t.From} 运粮 {t.OppositeGrain}    余量 {load.Capacity - load.TotalLoad}    再点还原"
                : $"D{t.DepartedDay} · 同日运量未知    再点还原";
            if (t.LateForSowing || t.Pending > 0)
                detail.Text = detail.Text.Replace("再点还原", t.LateForSowing
                    ? $"晚到 {t.LateAmount:N0} · 再点还原" : $"待卸 {t.Pending:N0} · 再点还原");
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (comparison?.DraftSchedule is not { } sched)
        {
            DrawString(font, new Vector2(0, 68), "暂无推演车次数据（点击上方时间窗刷新）",
                HorizontalAlignment.Center, Size.X, 13, ThemeTokens.PaperMuted);
            return;
        }

        float y = 2f;

        // The default is the peak; selecting a batch switches to its exact route and date.
        {
            var selected = selectedIndex >= 0 ? display[selectedIndex] : null;
            var load = selected == null
                ? sched.PeakTrackLoads.Where(l => l.RouteId == "SA").OrderByDescending(l => l.TotalLoad)
                    .ThenBy(l => l.Day).FirstOrDefault()
                : selected.DepartureLoad;
            if (load == null)
            {
                DrawString(font, new Vector2(0, y + 15), selected == null ? "窗口内无主干线发运记录" :
                    $"批次 #{selected.BatchId} 已在途 · 发车日在窗口前，同日运量未知",
                    HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperMuted);
            }
            else
            {
                string prefix = selected == null ? "峰值" : $"#{selected.BatchId}";
                string head = load.Closed ? $"{load.RouteId} D{load.Day} · 已封闭"
                    : $"{prefix}  {load.RouteId} D{load.Day}   共用 {load.TotalLoad:N0} / {load.Capacity:N0}";
                string legend = $"粮 {load.GrainLoad:N0}   油 {load.FuelLoad:N0}" +
                    (load.OtherLoad > 0 ? $"   其他 {load.OtherLoad}" : "");
                DrawString(font, new Vector2(0, y + 13), head, HorizontalAlignment.Left, 270, 11, ThemeTokens.PaperInk);
                DrawString(font, new Vector2(270, y + 13), legend, HorizontalAlignment.Right, Size.X - 270, 11, ThemeTokens.PaperMuted);
                float barY = y + 18;
                DrawRect(new Rect2(0, barY, Size.X, 8), load.Closed ? ThemeTokens.Vermilion : new Color("dfd3b5"));
                if (!load.Closed && load.Capacity > 0)
                {
                    float start = 0;
                    void Segment(int units, Color color)
                    {
                        float width = Math.Clamp(Size.X * units / load.Capacity, 0, Math.Max(0, Size.X - start));
                        if (width > 0) DrawRect(new Rect2(start, barY, width, 8), color);
                        start += width;
                    }
                    Segment(load.GrainLoad, new Color("2f7662"));
                    Segment(load.FuelLoad, new Color("d18f2c"));
                    Segment(load.OtherLoad, new Color("806854"));
                }
            }
        }
        y += 32f;

        // 2. Column headers: Departure | Arrival (Night) | Available (Next Morning)
        DrawString(font, new Vector2(0, y + 11), "班次 / 货种", HorizontalAlignment.Left, 112, 10, ThemeTokens.PaperMuted);
        DrawString(font, new Vector2(114, y + 11), "发车日", HorizontalAlignment.Left, 92, 10, ThemeTokens.PaperMuted);
        DrawString(font, new Vector2(210, y + 11), "预计到站", HorizontalAlignment.Left, 112, 10, ThemeTokens.PaperMuted);
        DrawString(font, new Vector2(328, y + 11), "预计可用（卸后次晨）", HorizontalAlignment.Left, 142, 10, ThemeTokens.PaperMuted);
        y += 16f;
        DrawLine(new Vector2(0, y), new Vector2(Size.X, y), ThemeTokens.PaperRule, 1f);
        y += 4f;

        if (display.Length == 0)
        {
            string msg = comparison.Draft.EndDay < 61
                ? "当前预测窗口未抵达第 61 日春耕发车期，请切换「30日」或「至期末」。"
                : "本预测期内暂无已排程的春耕油车或手动专列。";
            DrawString(font, new Vector2(0, y + 36), msg, HorizontalAlignment.Center, Size.X, 12, ThemeTokens.PaperMuted);
            return;
        }

        int maxRows = Math.Min(display.Length - offset, picks.Length);
        float rowH = 25f;
        for (int i = 0; i < maxRows; i++)
        {
            var tr = display[offset + i];
            float ry = y + i * rowH;
            if (tr.LateForSowing)
                DrawRect(new Rect2(0, ry + 1, Size.X, rowH - 3), new Color("a83e2b18"));

            // Departure
            DrawString(font, new Vector2(114, ry + 17), $"{tr.DepartedDate:M月d日} (D{tr.DepartedDay})", HorizontalAlignment.Left, 94, 11, ThemeTokens.PaperInk);

            // Evening arrival (left vertical tick)
            DrawLine(new Vector2(208, ry + 5), new Vector2(208, ry + rowH - 5), ThemeTokens.PaperRule, 1f);
            DrawString(font, new Vector2(214, ry + 17), $"{tr.ArrivalDate:M月d日}晚", HorizontalAlignment.Left, 92, 11, ThemeTokens.PaperInk);

            // Next-morning availability (right vertical tick)
            DrawLine(new Vector2(322, ry + 5), new Vector2(322, ry + rowH - 5), tr.LateForSowing ? ThemeTokens.Vermilion : new Color("2f7662"), 1.5f);
            string availText = tr.Unloads.Length == 0
                ? $"待卸 · 最早 D{tr.AvailableDay} 晨"
                : tr.Unloads.Length > 1 || tr.Pending > 0
                    ? $"D{tr.AvailableDay} 晨首批 {tr.Unloads[0].Amount:N0}"
                    : tr.IsTransferLeg ? $"{tr.AvailableDate:M月d日}晨换乘"
                    : tr.LateForSowing ? $"{tr.AvailableDate:M月d日}晨 · 晚{tr.DelayDays}天"
                    : $"{tr.AvailableDate:M月d日}晨可用";
            Color availCol = tr.LateForSowing ? ThemeTokens.Vermilion : tr.IsTransferLeg ? new Color("9b6423") : new Color("1f6b56");
            DrawString(font, new Vector2(328, ry + 17), availText, HorizontalAlignment.Left, Size.X - 328, 11, availCol);

            if (i < maxRows - 1)
                DrawLine(new Vector2(0, ry + rowH), new Vector2(Size.X, ry + rowH), new Color("b5a07644"), 1f);
        }

    }
}
