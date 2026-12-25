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

    public TimetableView(Font font)
    {
        this.font = font;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void SetComparison(ForecastComparison? cmp)
    {
        comparison = cmp;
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

        // 1. Shared bidirectional capacity gauge for peak SA day (or first peak day)
        var saPeak = sched.PeakTrackLoads
            .Where(l => l.RouteId == "SA")
            .OrderByDescending(l => l.TotalLoad)
            .ThenBy(l => l.Day)
            .FirstOrDefault();

        if (saPeak != null)
        {
            string head = saPeak.Closed
                ? $"主干铁路 SA ({saPeak.Date:MM/dd}) · 已封闭"
                : $"主干铁路 SA ({saPeak.Date:MM/dd}) 双向共用：{saPeak.TotalLoad:N0} / {saPeak.Capacity:N0} 份";
            DrawString(font, new Vector2(0, y + 13), head, HorizontalAlignment.Left, Size.X - 150, 11, ThemeTokens.PaperInk);

            string legend = $"粮 {saPeak.GrainLoad:N0}  ·  油 {saPeak.FuelLoad:N0}";
            DrawString(font, new Vector2(Size.X - 148, y + 13), legend, HorizontalAlignment.Right, 148, 11, ThemeTokens.PaperMuted);

            float barY = y + 18f;
            float barW = Size.X;
            DrawRect(new Rect2(0, barY, barW, 8), new Color("dfd3b5"));
            if (saPeak.Closed)
            {
                DrawRect(new Rect2(0, barY, barW, 8), ThemeTokens.Vermilion);
            }
            else if (saPeak.Capacity > 0)
            {
                float gFrac = Math.Clamp(saPeak.GrainLoad / (float)saPeak.Capacity, 0f, 1f);
                float fFrac = Math.Clamp(saPeak.FuelLoad / (float)saPeak.Capacity, 0f, 1f - gFrac);
                if (gFrac > 0)
                    DrawRect(new Rect2(0, barY, barW * gFrac, 8), new Color("2f7662"));
                if (fFrac > 0)
                    DrawRect(new Rect2(barW * gFrac, barY, barW * fFrac, 8), new Color("d18f2c"));
            }
            y += 32f;
        }

        // 2. Column headers: Departure | Arrival (Night) | Available (Next Morning)
        DrawString(font, new Vector2(0, y + 11), "班次 / 货种", HorizontalAlignment.Left, 112, 10, ThemeTokens.PaperMuted);
        DrawString(font, new Vector2(114, y + 11), "发车日", HorizontalAlignment.Left, 92, 10, ThemeTokens.PaperMuted);
        DrawString(font, new Vector2(210, y + 11), "到站（晚入库）", HorizontalAlignment.Left, 112, 10, ThemeTokens.PaperMuted);
        DrawString(font, new Vector2(328, y + 11), "首次可用（次晨）", HorizontalAlignment.Left, 142, 10, ThemeTokens.PaperMuted);
        y += 16f;
        DrawLine(new Vector2(0, y), new Vector2(Size.X, y), ThemeTokens.PaperRule, 1f);
        y += 4f;

        // 3. Per-train rows (prioritize AG-01 and manual fuel trains, up to 4 visible cleanly)
        var fuelTrains = sched.Trains.Where(t => t.Cargo == Cargo.Fuel).ToArray();
        var display = fuelTrains.Length > 0 ? fuelTrains : sched.Trains;

        if (display.Length == 0)
        {
            string msg = comparison.Draft.EndDay < 61
                ? "当前预测窗口未抵达第 61 日春耕发车期，请切换「30日」或「至期末」。"
                : "本预测期内暂无已排程的春耕油车或手动专列。";
            DrawString(font, new Vector2(0, y + 36), msg, HorizontalAlignment.Center, Size.X, 12, ThemeTokens.PaperMuted);
            return;
        }

        int maxRows = Math.Min(display.Length, 4);
        float rowH = 26f;
        for (int i = 0; i < maxRows; i++)
        {
            var tr = display[i];
            float ry = y + i * rowH;
            if (tr.LateForSowing)
                DrawRect(new Rect2(0, ry + 1, Size.X, rowH - 3), new Color("a83e2b18"));

            // Index & Cargo
            DrawString(font, new Vector2(0, ry + 17), $"{i + 1:00}", HorizontalAlignment.Left, 24, 13, new Color("9e6b35"));
            string cargoText = $"{tr.From}→{tr.To} {tr.Amount:N0}";
            DrawString(font, new Vector2(24, ry + 17), cargoText, HorizontalAlignment.Left, 88, 11, ThemeTokens.PaperInk);

            // Departure
            DrawString(font, new Vector2(114, ry + 17), $"{tr.DepartedDate:M月d日} (D{tr.DepartedDay})", HorizontalAlignment.Left, 94, 11, ThemeTokens.PaperInk);

            // Evening arrival (left vertical tick)
            DrawLine(new Vector2(208, ry + 5), new Vector2(208, ry + rowH - 5), ThemeTokens.PaperRule, 1f);
            DrawString(font, new Vector2(214, ry + 17), $"{tr.ArrivalDate:M月d日}晚", HorizontalAlignment.Left, 92, 11, ThemeTokens.PaperInk);

            // Next-morning availability (right vertical tick)
            DrawLine(new Vector2(322, ry + 5), new Vector2(322, ry + rowH - 5), tr.LateForSowing ? ThemeTokens.Vermilion : new Color("2f7662"), 1.5f);
            string availText = tr.IsTransferLeg
                ? $"{tr.AvailableDate:M月d日}晨换乘"
                : tr.LateForSowing
                    ? $"{tr.AvailableDate:M月d日}晨 · 晚{tr.DelayDays}天"
                    : $"{tr.AvailableDate:M月d日}晨可用";
            Color availCol = tr.LateForSowing ? ThemeTokens.Vermilion : tr.IsTransferLeg ? new Color("9b6423") : new Color("1f6b56");
            DrawString(font, new Vector2(328, ry + 17), availText, HorizontalAlignment.Left, Size.X - 328, 11, availCol);

            if (i < maxRows - 1)
                DrawLine(new Vector2(0, ry + rowH), new Vector2(Size.X, ry + rowH), new Color("b5a07644"), 1f);
        }

        if (display.Length > maxRows)
        {
            DrawString(font, new Vector2(0, y + maxRows * rowH + 10),
                $"其余 {display.Length - maxRows} 班转运/后续批次已计入期末结果",
                HorizontalAlignment.Right, Size.X, 10, ThemeTokens.PaperMuted);
        }
    }
}
