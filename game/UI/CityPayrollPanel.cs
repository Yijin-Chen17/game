using Godot;
using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>Optional R1 scenario. The receipt panel above always shows the unmodified draft.</summary>
internal sealed partial class CityPayrollPanel : Control
{
    private readonly Label ledger, jobs, store, total, gap;
    private readonly Button[] delays = new Button[3];
    private readonly Button start, settle, impactButton, compareExit;
    private enum Book { Pay, Impact, Exit }
    private Book book;
    private CityPayrollExit? exits;
    public bool ComparingExits => book == Book.Exit;
    private CityPayrollImpact? impact;
    private static readonly int[] Days = [0, 1, 7];
    private int selected;
    private CityPolicy? basis;
    private CityPayrollTrial? trial;

    internal CityPayrollPanel(Control parent, Font font, Action redraw, Action<int> jump, Action back, Action<CityPurchaseChange> inspect)
    {
        Position = new(14, 176);
        Size = new(479, 174);
        Visible = false;
        parent.AddChild(this);
        Label Line(string name, int y)
        {
            var line = ThemeTokens.MakeLabel(this, "", 0, y, 479, 20, 12, ThemeTokens.PaperInk, font);
            line.Name = "Payroll" + name;
            return line;
        }
        Button Btn(string name, string title, int x, int y, int width, Action pressed)
        {
            var button = ThemeTokens.MakeButton(this, title, x, y, width, 24, 11, font, pressed, onPaper: true);
            button.Name = "Payroll" + name;
            return button;
        }
        for (int i = 0; i < Days.Length; i++)
        {
            int n = i;
            delays[i] = Btn($"Delay{Days[i]}", i == 0 ? "首薪准时" : $"首薪晚 {Days[i]} 日",
                161 * i, 0, 155, () => { selected = n; redraw(); });
        }
        jobs = Line("Jobs", 28);
        ledger = Line("Ledger", 51);
        store = Line("Sales", 74);
        total = Line("Total", 97);
        gap = Line("Gap", 120);
        gap.Size = new(253, 20);
        impactButton = Btn("Impact", "查受影响家庭", 256, 118, 109, () =>
        {
            book = book == Book.Impact ? Book.Pay : Book.Impact;
            redraw();
        });
        compareExit = Btn("CompareExit", "比较停补日", 370, 118, 109, () =>
        {
            book = ComparingExits ? Book.Pay : Book.Exit;
            redraw();
        });
        compareExit.TooltipText = "按原定发薪表，或按实际连续两次领薪，次日退出转岗户补差。补发多日工资只计一次到账。";
        void OpenDay(int day)
        {
            book = Book.Pay;
            jump(day);
        }
        start = Btn("Start", "", 0, 146, 155, () =>
        {
            if (ComparingExits && exits?.Scheduled.ExitDay is int early) OpenDay(early);
            else if (book == Book.Pay && trial != null) jump(trial.FirstWorkDay);
            else if (impact?.Changes.Lost is { Length: > 0 } losses) inspect(losses[0]);
        });
        settle = Btn("Settle", "", 161, 146, 155, () =>
        {
            if (ComparingExits && exits?.Posted.ExitDay is int posted) OpenDay(posted);
            else if (book == Book.Pay && trial != null) jump(trial.FirstPaymentDue);
            else if (impact?.FirstWaitingLoss is { } row) inspect(row);
        });
        Btn("Back", "返回就业名单", 322, 146, 155, back);
    }

    internal void Reset()
    {
        selected = 0;
        book = Book.Pay;
        exits = null;
        impact = null;
        trial = null;
        basis = null;
    }

    internal void ShowTrial(CityPolicy policy, CityHouseholdTrace original, int day)
    {
        if (basis != policy || trial == null || trial.FirstPaymentDue - trial.FirstWorkDay != Days[selected])
        {
            basis = policy;
            exits = null;
            impact = null;
            trial = IndustrySocietyEngine.TrialFirstPayment(policy, Days[selected])
                ?? throw new InvalidOperationException("请先启用转岗并核对预算。");
        }
        for (int i = 0; i < delays.Length; i++) ThemeTokens.StyleButton(delays[i], selected == i, onPaper: true);
        if (!policy.PurchaseAid && ComparingExits) book = Book.Pay;
        compareExit.Disabled = !policy.PurchaseAid;
        compareExit.Text = ComparingExits ? "返回工资账" : policy.PurchaseAid ? "比较停补日" : "需先开补差";
        impactButton.Text = book == Book.Impact ? "返回工资账" : "查受影响家庭";
        if (ComparingExits)
        {
            exits ??= IndustrySocietyEngine.ComparePayrollExits(policy, Days[selected])
                ?? throw new InvalidOperationException("当前方案无法比较停补日。");
            var scheduled = exits.Scheduled;
            var posted = exits.Posted;
            static string Date(int? n) => n is int hit ? $"D{hit}" : "期内无";
            jobs.Text = $"转岗户停补    原定两薪 {Date(scheduled.ExitDay)} → 实收两薪 {Date(posted.ExitDay)}    ·    90 日试算";
            ledger.Text = $"成交 {scheduled.Sales:N0} → {posted.Sales:N0}    实发补差 {scheduled.Aid:N0} → {posted.Aid:N0}";
            store.Text = $"转岗成交 {scheduled.PlacedSales:N0} → {posted.PlacedSales:N0}    待岗成交 {scheduled.WaitingSales:N0} → {posted.WaitingSales:N0}";
            total.Text = $"其他户成交 {scheduled.OtherSales:N0} → {posted.OtherSales:N0}    缺款 {scheduled.CashGaps} → {posted.CashGaps}    售罄 {scheduled.SoldOut} → {posted.SoldOut}";
            gap.Text = "第二次领薪次日停补，补发只算一次。";
            start.Text = $"查原定日工资 · {Date(scheduled.ExitDay)}";
            settle.Text = $"查实际日工资 · {Date(posted.ExitDay)}";
            start.Disabled = scheduled.ExitDay == null;
            settle.Disabled = posted.ExitDay == null;
            return;
        }
        if (book == Book.Impact)
        {
            impact ??= CityPayrollImpact.Read(original, trial);
            var changes = impact.Changes;
            var money = changes.Movement;
            jobs.Text = $"90 日同户比较   转未购 {changes.Lost.Length} 户次    转购得 {changes.Gained.Length} 户次";
            ledger.Text = $"转未购按到岗日名单分组    转岗 {impact.GraduatesLost}    待岗 {impact.WaitingLost}    其他 {changes.Lost.Length - impact.GraduatesLost - impact.WaitingLost}";
            store.Text = $"补差变化    仍成交 {money.Continuing:+#,0;-#,0;0}    转未购 {money.Lost:+#,0;-#,0;0}    转购得 {money.Gained:+#,0;-#,0;0}";
            total.Text = $"实付补差合计变化 {money.Net:+#,0;-#,0;0}    ·    同一户不同日期分别计次";
            gap.Text = "点首笔对照同户小票。";
            start.Disabled = changes.Lost.Length == 0;
            settle.Disabled = impact.FirstWaitingLoss == null;
            start.Text = changes.Lost.Length > 0 ? $"首笔 D{changes.Lost[0].With.Day} / {changes.Lost[0].With.Household:000} 户" : "无人转未购";
            settle.Text = impact.FirstWaitingLoss is { } waiting ? $"待岗 D{waiting.With.Day} / {waiting.With.Household:000} 户" : "待岗无减少";
            return;
        }
        var row = trial.Payroll[day - 1];
        var a = original.History[day - 1];
        var b = trial.Trace.History[day - 1];
        jobs.Text = $"试算 D{day}    转岗到岗 {row.Positions}    当日领薪 {row.PaidJobs}    全市领薪 {a.PaidJobs} → {b.PaidJobs}";
        ledger.Text = $"前欠 {row.OpeningDue:N0} ＋ 应发 {row.Earned:N0} − 到账 {row.Posted:N0} ＝ 仍欠 {row.ClosingDue:N0}";
        store.Text = $"当日    补差 {a.DayAid} → {b.DayAid}    成交 {a.Sold} → {b.Sold}    缺款 {a.Gap} → {b.Gap} 户";
        total.Text = $"90 日    补差 {original.History.Sum(x => x.DayAid):N0} → {trial.Trace.History.Sum(x => x.DayAid):N0}    成交 {original.Summary.Sold:N0} → {trial.Trace.Summary.Sold:N0}";
        static string First(CityHouseholdTrace t) => t.History.FirstOrDefault(x => x.Gap > 0) is { } d ? $"D{d.Day}" : "无";
        gap.Text = $"首次缺款 {First(original)} → {First(trial.Trace)}    共 {original.Summary.Gap} → {trial.Trace.Summary.Gap} 户次";
        start.Text = $"到岗 · D{trial.FirstWorkDay}";
        settle.Text = $"首薪结清 · D{trial.FirstPaymentDue}";
        start.Disabled = day == trial.FirstWorkDay || trial.FirstWorkDay > trial.Payroll.Length;
        settle.Disabled = day == trial.FirstPaymentDue || trial.FirstPaymentDue > trial.Payroll.Length;
    }
}
