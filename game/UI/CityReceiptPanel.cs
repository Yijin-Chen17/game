using Godot;
using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>GDD 07 R1 receipts only. Keep day and household stable across policy changes.</summary>
internal sealed partial class CityReceiptPanel : Panel
{
    private readonly Label delivery, counts, jobs, balance, family, queue, purse, price, result, payment, reason;
    private readonly Button aid, earlier, later, nextMiss, pressure, restock, shipment, full;
    private readonly Label without, with, upcoming, recovery;
    private readonly Button shortDelivery, emptyClose, firstLack;
    private readonly Control[] householdRows, supplyRows;
    private CityRestock? supplies;
    private CityEmployment? employment;
    private enum Detail { Household, Supply, Employment, Rail, Pricing, Review, Access, Account, Payroll }
    private readonly Button showPayroll;
    private readonly CityPayrollPanel payroll;
    private readonly Button showAccount, accountBack, accountToday;
    private readonly Label accountTitle, accountCash, accountSales, accountFailures, accountTodayLine;
    private readonly Button[] accountJumps = new Button[4];
    private readonly Control[] accountRows;
    private readonly int?[] accountDates = new int?[4];
    private CityWorkAccess? access;
    private readonly Button compareAccess, firstGain, firstLoss;
    private readonly Label accessSales, accessMoney, accessQueue, accessGroup, accessGroupLoss;
    private readonly Control[] accessRows;
    private readonly Button review, lostReceipt, gainedReceipt, waiting;
    private bool waitingOnly;
    private readonly Button[] exits = new Button[4];
    private readonly Label shifts;
    private CityAidReview[]? reviews;
    private int pick = 2;
    private readonly Button inspectPrice, quoteBasis, nextQuote, backToReceipt;
    private readonly Label formula, store, difference, wholePeriod;
    private readonly Control[] pricingRows;
    private readonly Label coverage;
    private readonly Button newlyServed, displaced, compareCap, capSales, capAid;
    private CityPriceContrast? priceContrast;
    private bool comparingCap;
    private Detail mode;
    private readonly Button rail;
    private readonly Button[] dates = new Button[3];
    private readonly Label railTitle, railDay, railEffect, scope;
    private CityRailTrial[]? trials;
    private int selected;
    private readonly Button roster, stopped, resumed, followUp;
    private readonly Label workTitle, workTotal;
    private readonly Button[] groups = new Button[3];
    private int? originDay;
    private readonly Button[] jump = new Button[3];
    private readonly Button[] landmarks = new Button[4];
    private static readonly int[] Days = [10, 15, 18, 22];
    private static readonly PurchaseOutcome[] Causes =
        [PurchaseOutcome.PaymentBlocked, PurchaseOutcome.Unaffordable, PurchaseOutcome.SoldOut];
    private CityHouseholdTrace? trace;
    private CityPolicy? policy;
    private int day = 10, household = 1;

    public CityReceiptPanel(Font font)
    {
        Position = new(14, 98);
        Size = new(508, 386);
        Visible = false;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        Label Line(string name, int y, int size = 12)
        {
            var label = ThemeTokens.MakeLabel(this, "", 14, y, 480, 21, size, ThemeTokens.PaperInk, font);
            label.Name = "Receipt" + name;
            return label;
        }
        Button ActionButton(string name, string text, int x, int y, int width, Action run)
        {
            var button = ThemeTokens.MakeButton(this, text, x, y, width, 24, 11, font, run, onPaper: true);
            button.Name = "Receipt" + name;
            return button;
        }
        ThemeTokens.MakeLabel(this, "百户试算  /  采购日账", 14, 10, 150, 24, 13, ThemeTokens.PaperInk, font);
        for (int i = 0; i < Days.Length; i++)
        {
            int n = Days[i];
            landmarks[i] = ActionButton($"Day{n}", $"{n}日", 162 + i * 55, 10, 50, () => { day = n; Render(); });
        }
        earlier = ActionButton("Earlier", "前日", 382, 10, 52, () => { day--; Render(); });
        later = ActionButton("Later", "次日", 440, 10, 53, () => { day++; Render(); });
        delivery = Line("Delivery", 41);
        counts = Line("Counts", 64);
        counts.Size = new(365, 21);
        restock = ActionButton("Restock", "查下一班补货", 382, 62, 111, () => Toggle(Detail.Supply));
        jobs = Line("Jobs", 87);
        jobs.Size = new(365, 21);
        roster = ActionButton("Roster", "查就业名单", 382, 89, 111, () => Toggle(Detail.Employment));
        aid = ActionButton("Aid", "", 14, 116, 164, () => Locate(CityAidLedger.Read(trace!, day).Next(household)));
        balance = Line("Balance", 116, 11);
        balance.Position = new(184, 116);
        balance.Size = new(193, 21);
        rail = ActionButton("Rail", "比较通车日", 382, 116, 111, () => Toggle(Detail.Rail));
        string[] names = ["首笔受阻", "首笔缺款", "首笔售罄"];
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            jump[i] = ActionButton($"Jump{i}", names[i], 14 + i * 92, 146, 87,
                () => Locate(trace!.First(Causes[index])));
        }
        nextMiss = ActionButton("NextMiss", "下笔未购", 290, 146, 87,
            () => Locate(trace!.NextMiss(trace.For(day, household))));
        pressure = ActionButton("Pressure", "", 382, 146, 111, () => Locate(CityPressure.Read(trace!, day).Priority));
        family = ThemeTokens.MakeLabel(this, "", 14, 177, 292, 24, 14, ThemeTokens.PaperInk, font);
        family.Name = "ReceiptFamily";
        var prevHome = ActionButton("PrevHome", "上一户", 311, 177, 88, () => { household = household == 1 ? 100 : household - 1; Render(); });
        var nextHome = ActionButton("NextHome", "下一户", 405, 177, 88, () => { household = household % 100 + 1; Render(); });
        queue = Line("Queue", 208);
        purse = Line("Funds", 231);
        price = Line("Price", 254);
        price.Size = new(360, 21);
        inspectPrice = ActionButton("InspectPrice", "查报价与收款", 382, 252, 111, () => Toggle(Detail.Pricing));
        quoteBasis = ActionButton("QuoteBasis", "", 14, 177, 150, () =>
        {
            day = CityPriceLedger.Read(policy!, trace!, day).QuoteDay;
            Render();
        });
        nextQuote = ActionButton("NextQuote", "", 172, 177, 150, () =>
        {
            if (CityPriceLedger.Read(policy!, trace!, day).NextQuote is int next) { day = next; Render(); }
        });
        backToReceipt = ActionButton("BackPrice", "返回原小票", 330, 177, 163, () => Toggle(Detail.Pricing));
        formula = Line("QuoteFormula", 207);
        store = Line("StoreBalance", 230, 13);
        difference = Line("Difference", 253);
        wholePeriod = Line("EntirePrice", 276, 11);
        wholePeriod.Size = new(358, 21);
        compareCap = ActionButton("CompareCap", "比较限价", 382, 274, 111, () =>
        {
            comparingCap = !comparingCap;
            Render();
        });
        compareCap.TooltipText = "只切换行政限价，从首日重算两案。门店实收不等于利润，参考价差不从财政支出。";
        capSales = ActionButton("CapSales", "", 14, 324, 236, () =>
        {
            if (priceContrast?.FirstSales is int hit) { day = hit; Render(); }
        });
        capAid = ActionButton("CapAid", "", 256, 324, 237, () =>
        {
            if (priceContrast?.FirstAid is int hit) { day = hit; Render(); }
        });
        coverage = Line("Coverage", 300);
        newlyServed = ActionButton("Gained", "", 14, 324, 236, () => InspectCoverage(true));
        displaced = ActionButton("Displaced", "", 256, 324, 237, () => InspectCoverage(false));
        pricingRows = [quoteBasis, nextQuote, backToReceipt, formula, store, difference, wholePeriod,
            coverage, newlyServed, displaced, compareCap, capSales, capAid];
        result = Line("Outcome", 280, 13);
        result.Size = new(360, 21);
        showAccount = ActionButton("Account", "查本户收支", 382, 280, 111, () => Toggle(Detail.Account));
        accountTitle = Line("AccountTitle", 177, 13);
        accountTitle.Size = new(295, 21);
        accountBack = ActionButton("AccountBack", "返回原小票", 330, 177, 163, () => Toggle(Detail.Account));
        accountCash = Line("AccountCash", 202);
        accountSales = Line("AccountSales", 225);
        accountFailures = Line("AccountFailures", 248);
        for (int i = 0; i < accountJumps.Length; i++)
        {
            int n = i;
            accountJumps[i] = ActionButton($"AccountJump{i}", "", 14 + i * 121, 274, 116, () =>
            {
                if (accountDates[n] is int target) { day = target; Render(); }
            });
        }
        accountTodayLine = Line("AccountTodayLine", 312);
        accountTodayLine.Size = new(355, 21);
        accountToday = ActionButton("AccountToday", "查当日小票", 382, 310, 111, () => Locate(trace!.For(day, household)));
        accountRows = [accountTitle, accountBack, accountCash, accountSales, accountFailures, .. accountJumps, accountTodayLine, accountToday];
        payment = Line("Payment", 305);
        reason = Line("Reason", 328, 11);
        householdRows = [family, prevHome, nextHome, queue, purse, price, inspectPrice, result, showAccount, payment, reason];
        upcoming = Line("Upcoming", 177, 13);
        recovery = Line("Recovery", 202);
        shipment = ActionButton("Shipment", "查看下一班", 14, 229, 228, () =>
        {
            if (supplies?.After(day).NextShipment is { } row) { day = row.Day; Render(); }
        });
        full = ActionButton("FullLoad", "查看足量到货", 250, 229, 243, () =>
        {
            if (supplies?.After(day).FullShipmentDay is int next) { day = next; Render(); }
        });
        without = Line("WithoutAid", 261);
        with = Line("WithAid", 286);
        Button Milestone(string name, int x, Func<CityRestock, int?> select) =>
            ActionButton(name, "", x, 316, 155, () =>
            {
                if (supplies != null && select(supplies) is int target) { day = target; Render(); }
            });
        shortDelivery = Milestone("ShortDelivery", 14, s => s.FirstShortDelivery);
        emptyClose = Milestone("EmptyClose", 176, s => s.FirstEmptyClose);
        firstLack = Milestone("FirstLack", 338, s => s.FirstTurnedAway);
        supplyRows = [upcoming, recovery, shipment, full, without, with, shortDelivery, emptyClose, firstLack];
        workTitle = Line("WorkTitle", 178, 13);
        workTitle.Size = new(364, 21);
        review = ActionButton("Review", "复审补差", 382, 176, 111, () =>
        {
            mode = mode == Detail.Review ? Detail.Employment : Detail.Review;
            Render();
        });
        waiting = ActionButton("Waiting", "", 255, 176, 121, () =>
        {
            waitingOnly = !waitingOnly;
            reviews = null;
            Render();
        });
        waiting.TooltipText = "只统计复审当日停工、无薪且未入培训的外贸家庭。所有家庭仍按原队列购买，共用同一预算。";
        for (int i = 0; i < exits.Length; i++)
        {
            int index = i;
            exits[i] = ActionButton($"Exit{i}", "", 14, 201 + i * 25, 479, () => { pick = index; Render(); });
        }
        shifts = Line("Shifts", 303, 11);
        lostReceipt = ActionButton("LostReceipt", "", 14, 326, 236, () => OpenOriginal(reviews![pick].FirstLost));
        gainedReceipt = ActionButton("GainedReceipt", "", 256, 326, 237, () => OpenOriginal(reviews![pick].FirstGained));
        stopped = ActionButton("Stopped", "", 14, 205, 145, () =>
        {
            if (employment?.FirstUnpaid is int d) { day = d; Render(); }
        });
        resumed = ActionButton("Resumed", "", 165, 205, 154, () =>
        {
            if (employment?.FirstNewWage is int d) { day = d; Render(); }
        });
        followUp = ActionButton("FollowUp", "", 325, 205, 168, () =>
        {
            if (employment?.FollowUp is { } f) { day = f.Day; Render(); }
        });
        followUp.TooltipText = "查同一批结业户在培训结束后第 30 日的工资，以及这 30 天内的实收与未购。按实际收入统计，未购也可能有工资。";
        for (int i = 0; i < groups.Length; i++)
        {
            int index = i;
            groups[i] = ActionButton($"Work{i}", "", 14, 235 + i * 30, 479, () =>
            {
                var d = employment!.At(day);
                var group = index == 0 ? d.Paid : index == 1 ? d.Training : d.Waiting;
                Locate(group.Next(household));
            });
        }
        workTotal = Line("WorkTotal", 326, 11);
        workTotal.Size = new(223, 21);
        payroll = new CityPayrollPanel(this, font, Render,
            target => { day = target; Render(); }, () => { mode = Detail.Employment; Render(); },
            InspectPayrollLoss);
        showPayroll = ActionButton("Payroll", "试算首薪", 242, 325, 117, () =>
        {
            if (policy?.JobRetraining != true || employment?.FirstNewWage is not int first) return;
            payroll.Reset();
            mode = Detail.Payroll;
            day = first;
            Render();
        });
        compareAccess = ActionButton("CompareAccess", "转岗与窗口", 365, 325, 128, () =>
        {
            mode = mode == Detail.Access ? Detail.Employment : Detail.Access;
            Render();
        });
        compareAccess.TooltipText = "固定电运、补差、节能、限价和预算。从首日分别试算转岗与支付窗口同时关闭、同时开启。";
        accessSales = Line("AccessSales", 178, 13);
        accessMoney = Line("AccessMoney", 202);
        accessQueue = Line("AccessQueue", 226);
        accessGroup = Line("AccessGroup", 250);
        accessGroupLoss = Line("AccessGroupLoss", 274);
        firstGain = ActionButton("AccessGain", "", 14, 298, 239, () => InspectAccess(access?.Gained));
        firstLoss = ActionButton("AccessLoss", "", 259, 298, 234, () => InspectAccess(access?.Lost));
        accessRows = [accessSales, accessMoney, accessQueue, accessGroup, accessGroupLoss, firstGain, firstLoss];
        railTitle = Line("RailTitle", 176, 12);
        for (int i = 0; i < dates.Length; i++)
        {
            int index = i;
            dates[i] = ActionButton($"Rail{i}", "", 14, 201 + 30 * i, 479, () => { selected = index; Render(); });
        }
        railDay = Line("RailDay", 295);
        railEffect = Line("RailEffect", 321, 11);
        scope = Line("Scope", 353, 11);
        scope.AddThemeColorOverride("font_color", ThemeTokens.PaperMuted);
    }

    private void Toggle(Detail panel)
    {
        if (mode == panel) { day = originDay ?? day; originDay = null; mode = Detail.Household; }
        else { originDay ??= day; mode = panel; }
        Render();
    }

    public CityAidBudget? Funding { get; private set; }
    public CitySavingTradeoff? Saving { get; private set; }
    public void ShowSavingChange(bool first) => Locate(first ? Saving?.First : Saving?.Last);

    public CityMissRun? TrialRun { get; private set; }
    public void ShowFirstMissOfRun() => Locate(TrialRun?.First);

    public void ShowDraft(CityPolicy draft)
    {
        if (trace == null || draft != policy)
        {
            access = null;
            supplies = new CityRestock(draft);
            trace = supplies.Trace;
            TrialRun = trace.LongestRun();
            Saving = CitySavingTradeoff.Compare(draft, trace);
            Funding = CityAidBudget.Measure(draft);
            priceContrast = null;
            employment = null;
            trials = null;
            reviews = null;
            if (mode == Detail.Review && !draft.PurchaseAid) mode = Detail.Employment;
            if (mode == Detail.Payroll && !draft.JobRetraining) mode = Detail.Employment;
            policy = draft;
            if (!draft.ElectricTransit && mode == Detail.Rail)
            {
                day = originDay ?? day;
                originDay = null;
                mode = Detail.Household;
            }
        }
        Visible = true;
        Render();
    }

    public void ResetSelection()
    {
        day = 10;
        household = 1;
        policy = null;
        trace = null;
        TrialRun = null;
        access = null;
        Saving = null;
        Funding = null;
        priceContrast = null;
        comparingCap = false;
        supplies = null;
        employment = null;
        mode = Detail.Household;
        selected = 0;
        reviews = null;
        pick = 2;
        waitingOnly = false;
        trials = null;
        originDay = null;
        Visible = false;
    }

    private void Locate(CityReceipt? receipt)
    {
        if (receipt is not { } r) return;
        originDay = null;
        mode = Detail.Household;
        day = r.Day;
        household = r.Household;
        Render();
    }

    private void RenderSupply(CityRestockDay info, CityPolicy draft)
    {
        static string Date(int? n) => n is int hit ? $"D{hit}" : "期内无";
        static string Row(string label, CityDayRow r) =>
            $"{label}    到货 {r.Received}    可售 {r.Available}    成交 {r.Sold}    缺款 {r.Gap}    售罄 {r.Lack}    补差 {r.DayAid:N0}";
        upcoming.Text = info.NextShipment is { } next
            ? $"下一班  /  D{next.Day} 到货 {next.Received} 份    ·    昨余 {next.Available - next.Received}    可售 {next.Available}    成交 {next.Sold}"
            : "本次试算内已无后续到货记录";
        recovery.Text = $"此后首次满百    到货 {Date(info.FullShipmentDay)}    可售 {Date(info.FullShelfDay)}    成交 {Date(info.FullSalesDay)}";
        shipment.Disabled = info.NextShipment == null;
        full.Disabled = info.FullShipmentDay == null;
        shipment.Text = $"查下一班 · {Date(info.NextShipment?.Day)}";
        full.Text = $"查足量到货 · {Date(info.FullShipmentDay)}";
        without.Text = Row("关补差", info.WithoutAid);
        with.Text = Row("开补差", info.WithAid);
        without.AddThemeColorOverride("font_color", !draft.PurchaseAid ? new Color("175c4c") : ThemeTokens.PaperInk);
        with.AddThemeColorOverride("font_color", draft.PurchaseAid ? new Color("175c4c") : ThemeTokens.PaperInk);
        string transit = draft.ElectricTransit ? $"电运 D{draft.RailDay} 启用" : "可在右侧试开电运";
        var study = supplies!;
        var receipt = study.Delivery(day);
        scope.Text = $"前夜配送取最小值    产地 {receipt.Origin:N0}    运力 {receipt.RouteLimit}    货架空位 {receipt.ShelfRoom}    → 到货 {receipt.Delivered}    ·    {transit}";
        void Mark(Button target, string title, int? first, string hint)
        {
            target.Text = $"{title} · {Date(first)}";
            target.Disabled = first == null || first == day;
            target.TooltipText = hint + " 开店日对应前一晚到货。补差不增加运力，前期成交会改变今日余货。";
        }
        Mark(shortDelivery, "首次到货不足百份", study.FirstShortDelivery, "当晚少到货仍可由店余补足。");
        Mark(emptyClose, "首次店余为零", study.FirstEmptyClose, "当天最后一份售出后可能已无人排队。");
        Mark(firstLack, "首次因售罄未购", study.FirstTurnedAway, "只计有支付渠道和足额资金、轮到时无货的家庭。");
    }

    private void RenderWork(CityDayRow row)
    {
        employment ??= new CityEmployment(trace!);
        var d = employment.At(day);
        workTitle.Text = $"D{day} 外贸组 30 户    /    点一组查工资与小票";
        stopped.Disabled = employment.FirstUnpaid == null;
        resumed.Disabled = employment.FirstNewWage == null;
        stopped.Text = employment.FirstUnpaid is int a ? $"首日停薪 · D{a}" : "期内无停薪";
        resumed.Text = employment.FirstNewWage is int b ? $"转岗首薪 · D{b}" : "期内无转岗工资";
        var follow = employment.FollowUp;
        followUp.Disabled = follow == null || day == follow.Day;
        followUp.Text = follow != null ? $"结业 30 日回访 · D{follow.Day}" :
            policy!.JobRetraining ? "回访未满 30 日" : "无适用人群";
        if (follow != null && day == follow.Day)
        {
            workTitle.Text = $"D{day} 回访    领薪 {follow.PaidToday}/{follow.Graduates} 户    连续 30 日领薪 {follow.PaidThroughout} 户";
            scope.Text = $"结业户 D{day - CityWorkFollowUp.Window + 1}–{day} 累计    工资 {follow.Wages:N0}    补差 {follow.Aid:N0}    未购 {follow.Missed} 户次";
        }
        void Group(int i, string text, CityWorkGroup group)
        {
            groups[i].Disabled = group.Members.Length == 0;
            string next = group.Next(household) is { } r ? $"查 {r.Household:000} 户" : "无名单";
            groups[i].Text = $"{text} {group.Members.Length} 户    工资 {group.Wages}    补差 {group.Aid}    未购 {group.Missed} 户    ·    {next}";
        }
        Group(0, "有薪", d.Paid);
        Group(1, "培训", d.Training);
        Group(2, "停工", d.Waiting);
        showPayroll.Disabled = employment.FirstNewWage == null;
        showPayroll.Text = showPayroll.Disabled ? "需先开转岗" : "试算首薪";
        workTotal.Text = $"补差 外贸 {d.Paid.Aid + d.Training.Aid + d.Waiting.Aid} ＋ 其他 {d.OtherAid} ＝ 全市 {row.DayAid}";
    }

    private void RenderAccount(CityReceipt row)
    {
        var x = CityHouseholdAccount.Read(trace!, household, day);
        accountTitle.Text = $"{row.Group}组 {household:000} 户    第 1 至 {day} 日收支";
        accountBack.Text = $"返回第 {originDay} 日小票";
        accountCash.Text = $"期初 {x.Opening} ＋ 工资 {x.Wages:N0} ＋ 给付 {x.Transfers:N0} − 家庭实付 {x.Paid:N0} ＝ 户余 {x.Closing:N0}";
        accountSales.Text = $"成交 {x.Bought} 次    门店收款 {x.Paid + x.Aid:N0}    其中实际补差 {x.Aid:N0}";
        accountFailures.Text = $"未购 {day - x.Bought} 次    渠道受阻 {x.Blocked}    资金不足 {x.ShortOfCash}    售罄 {x.SoldOut}";
        void Jump(int i, string label, int? target)
        {
            accountDates[i] = target;
            accountJumps[i].Text = label + (target is int d ? $" · D{d}" : " · 无");
            accountJumps[i].Disabled = target == null || day == target;
        }
        Jump(0, "最近领薪", x.LastWage);
        Jump(1, "首次无薪", x.FirstUnpaid);
        Jump(2, "首次补差", x.FirstAid);
        Jump(3, "首次缺款", x.FirstGap);
        string source = household > 80 ? "给付" : row.InTraining ? "培训无薪" : row.Income == 0 ? "停工无薪" : "工资";
        accountTodayLine.Text = $"D{day}    {source} {row.Income}    实付 {row.Paid}    补差 {row.Aid}    户余 {row.Remaining}";
        scope.Text = "只查至所选日。固定给付不算工资，补差按成交直接付给门店，无薪不等于欠薪。";
    }

    private void InspectPayrollLoss(CityPurchaseChange pair)
    {
        Locate(pair.Without);
        var delayed = pair.With;
        string cause = delayed.Outcome == PurchaseOutcome.Unaffordable ? "缺款" :
            delayed.Outcome == PurchaseOutcome.SoldOut ? "售罄" : "渠道受阻";
        scope.Text = $"上方为准时小票。延期后同日同户{cause}，到账 {delayed.Income}，需补 {delayed.Need}，轮到时预算 {delayed.BudgetBefore}。";
    }

    private void InspectAccess(CityPurchaseChange[]? changes)
    {
        if (changes is not { Length: > 0 }) return;
        var pair = changes[0];
        static string Result(CityReceipt r) => r.Outcome switch
        {
            PurchaseOutcome.Purchased => $"购得，实付 {r.Paid} 补差 {r.Aid}",
            PurchaseOutcome.PaymentBlocked => "渠道受阻",
            PurchaseOutcome.Unaffordable => "缺款",
            _ => "售罄"
        };
        Locate(trace!.For(pair.With.Day, pair.With.Household));
        scope.Text = $"上方为草案小票 · 同日同户，同关 {Result(pair.Without)} → 同开 {Result(pair.With)}";
    }

    private void RenderAccess()
    {
        access ??= CityWorkAccess.Compare(policy!);
        compareAccess.Text = "返回就业名单";
        if (access is not { } x)
        {
            accessSales.Text = "两项同开超出预算，请调整后再比较。";
            foreach (var control in accessRows) control.Visible = control == accessSales;
            return;
        }
        var a = x.Without;
        var b = x.With;
        accessSales.Text = $"转岗与窗口  关 → 开    90 日成交 {a.Sold:N0} → {b.Sold:N0}    期末有薪 {a.EndPaidJobs} → {b.EndPaidJobs}";
        accessMoney.Text = $"总支出 {a.Spent:N0} → {b.Spent:N0}    差额 {b.Spent-a.Spent:+#,0;-#,0;0}    含固定投入与实际补差";
        accessQueue.Text = $"渠道受阻 {a.Blocked} → {b.Blocked}    缺款 {a.Gap} → {b.Gap}    售罄 {a.Lack} → {b.Lack} 户次";
        static string Count(string name, CityPurchaseChange[] list) =>
            $"{name} {list.Length:N0} 户次    外贸 {list.Count(c => c.With.Household <= 30)}    在岗 {list.Count(c => c.With.Household is > 30 and <= 80)}    给付 {list.Count(c => c.With.Household > 80)}";
        accessGroup.Text = Count("转购得", x.Gained);
        accessGroupLoss.Text = Count("转未购", x.Lost);
        static void Link(Button button, CityPurchaseChange[] list, string text)
        {
            button.Disabled = list.Length == 0;
            button.Text = list.Length == 0 ? $"无{text}" : $"首笔{text} · D{list[0].With.Day} / {list[0].With.Household:000} 户";
        }
        Link(firstGain, x.Gained, "转购得");
        Link(firstLoss, x.Lost, "转未购");
        scope.Text = "上方日账沿用草案。两案仅同时切换转岗与支付窗口，按同日同户比较，未签发。";
    }

    private void OpenOriginal(CityReceipt? alternate)
    {
        if (alternate is not { } r) return;
        Locate(trace!.For(r.Day, r.Household));
        scope.Text = $"上方为延续小票 · 复审后同户当日{(r.Outcome == PurchaseOutcome.Purchased ? "购得" : "未购")}，实付 {r.Paid}，补差 {r.Aid}。";
    }

    private void RenderReview()
    {
        employment ??= new CityEmployment(trace!);
        int count = employment.At(day).Waiting.Members.Length;
        waiting.Disabled = count == 0;
        if (waiting.Disabled) waitingOnly = false;
        waiting.Text = waitingOnly ? "返回全市 100 户" : count > 0 ? $"只看待岗 {count} 户" : "当日无待岗户";
        ThemeTokens.StyleButton(waiting, waitingOnly, onPaper: true);
        if (reviews == null || reviews[0].FromDay != day)
            reviews = IndustrySocietyEngine.ReviewCityAid(policy!, day, waitingOnly);
        workTitle.Text = $"D{day}–90 复审  /  " + (waitingOnly ? $"待岗 {count} 户" : "全市 100 户");
        string[] names = ["延续补差", "仅无薪户", "全部停发", "转岗两薪后退出"];
        for (int i = 0; i < reviews.Length; i++)
        {
            var r = reviews[i];
            exits[i].Text = $"{names[i]}    当天 {r.Today}    累计 {r.Sold:N0}    补差 {r.Aid:N0}    全市余 {r.Remaining:N0}";
            exits[i].TooltipText = $"复审期缺款 {r.Gap:N0} 户次，售罄 {r.Lack:N0} 户次。下方按钮可查延续方案原始小票。";
            ThemeTokens.StyleButton(exits[i], i == pick, onPaper: true);
        }
        var row = reviews[pick];
        static string Change(int n) => n.ToString("+#,0;-#,0;0");
        var m = row.Movement;
        shifts.Text = $"补差   转未购 {row.Lost} 户次 {Change(m.Lost)}   转购得 {row.Gained} 户次 {Change(m.Gained)}   两案均购 {Change(m.Continuing)}   合计 {Change(m.Net)}";
        lostReceipt.Disabled = row.FirstLost == null;
        if (row.FirstLost is { } missed)
        {
            string cause = missed.Outcome == PurchaseOutcome.Unaffordable ? "缺款" :
                missed.Outcome == PurchaseOutcome.SoldOut ? "售罄" : "渠道受阻";
            lostReceipt.Text = $"查转未购 · D{missed.Day} 第 {missed.Household:000} 户 · {cause}";
        }
        else lostReceipt.Text = "无转未购记录";
        gainedReceipt.Disabled = row.FirstGained == null;
        gainedReceipt.Text = row.FirstGained is { } gain
            ? $"查转购得 · D{gain.Day} 第 {gain.Household:000} 户 · 补差 {gain.Aid}" : "无转购得记录";
        scope.Text = waitingOnly
            ? $"D{day} 待岗名单 · 至 D90 共 {count * (91 - day)} 户次，缺款 {row.Gap}，售罄 {row.Lack}。上方日账和期末余款为全市。"
            : row.Scope != AidScope.AfterTwoWages
            ? "仅试算。无薪指停工或培训无收入户，按日核定。上方保留原草案日账。"
            : row.FirstExitDay is int exit
                ? $"试算 · 转岗户连收两日新工资，D{exit} 起退出 {row.ExitingHouseholds} 户。较延续补差 {row.Aid - reviews[0].Aid:+#,0;-#,0;0}。"
                : "试算 · 未见转岗后连收两次新工资并继续领薪的家庭。固定给付不算工资。";
    }

    private void InspectCoverage(bool gained)
    {
        var trial = CityAidCoverage.Read(trace!, day);
        var list = gained ? trial.Gained : trial.Displaced;
        if (list.Length == 0) return;
        Locate(list[0]);
        scope.Text = gained ? $"上方为原小票 · 当天按队补足后，本户可购得 1 份，补差 {list[0].Need}。"
            : "上方为原小票 · 当天按队补足后，轮到本户时已售罄。";
    }

    private void RenderPricing(CityDayRow row)
    {
        var p = CityPriceLedger.Read(policy!, trace!, day);
        quoteBasis.Text = $"本次调价 D{p.QuoteDay}";
        quoteBasis.Disabled = p.QuoteDay == day;
        nextQuote.Text = p.NextQuote is int n ? $"下次调价 D{n}" : "期内不再调价";
        nextQuote.Disabled = p.NextQuote == null;
        backToReceipt.Text = $"返回第 {originDay} 日小票";
        compareCap.Text = comparingCap ? "返回收款账" : "比较限价";
        newlyServed.Visible = displaced.Visible = !comparingCap;
        capSales.Visible = capAid.Visible = comparingCap;
        if (comparingCap)
        {
            priceContrast ??= CityPriceContrast.Compare(policy!);
            var t = priceContrast.Total;
            var d = priceContrast.Days[day - 1];
            static string S(int n) => n.ToString("+#,0;-#,0;0");
            static string Payments(CityPriceEffect e) =>
                $"家庭 {S(e.Household)} ＋ 补差 {S(e.Aid)} ＝ 门店 {S(e.Revenue)}";
            formula.Text = $"限价减不限价 · D{day} 成交 {S(d.Sales)} · 缺款 {S(d.Unaffordable)} · 售罄 {S(d.SoldOut)}";
            store.Text = $"D{day}    {Payments(d)}";
            difference.Text = $"90 日    {Payments(t)}";
            wholePeriod.Text = $"全期成交 {S(t.Sales)}    缺款 {S(t.Unaffordable)}    售罄 {S(t.SoldOut)}";
            coverage.Text = $"限价案参考价差    当日 {d.ReferenceDiscount:N0}    全期 {t.ReferenceDiscount:N0}    ·    不计作财政补差";
            void Jump(Button btn, string label, int? hit)
            {
                btn.Text = hit == null ? $"{label} · 无" : $"{label} · D{hit}";
                btn.Disabled = hit == null || hit == day;
            }
            Jump(capSales, "成交首次变化", priceContrast.FirstSales);
            Jump(capAid, "补差首次变化", priceContrast.FirstAid);
            scope.Text = "上方日账沿用草案。下方从首日分别试算两案，门店为实际收款，未计算利润或后续退出。";
            return;
        }
        formula.Text = $"D{p.QuoteDay} 可售 {p.QuotedStock} 份    基价 {p.Base} ＋ 缺货加价 {p.Scarcity} ＝ 参考价 {row.ReferencePrice}    ·    售价 {row.AskPrice}";
        store.Text = $"D{day} 家庭自付 {p.HouseholdPaid:N0} ＋ 财政补差 {p.Aid:N0} ＝ 门店实收 {p.Revenue:N0}";
        difference.Text = $"按成交 {p.Sales} 份计    （参考价 {row.ReferencePrice} − 售价 {row.AskPrice}）× {p.Sales} ＝ 当日价差 {p.Difference:N0}";
        var summary = trace!.Summary;
        wholePeriod.Text = $"全期价差 {summary.Discount:N0}    ·    实付补差 {summary.Spent - CityPolicyComparison.SetupCost(policy!):N0}    ·    财政余款 {summary.RemainingCash:N0}";
        var trial = CityAidCoverage.Read(trace, day);
        coverage.Text = $"仅今天按队补足    成交 {row.Sold} → {trial.Sales}    补差 {p.Aid} → {trial.Aid}    需增拨 {trial.ExtraBudget}";
        static void Link(Button button, string title, CityReceipt[] list)
        {
            button.Disabled = list.Length == 0;
            button.Text = list.Length == 0 ? $"{title} 0 户" : $"{title} {list.Length} 户 · 查首户 {list[0].Household:000}";
        }
        Link(newlyServed, "新购得", trial.Gained);
        Link(displaced, "转未购", trial.Displaced);
        scope.Text = row.Gap > 0 ? "试算沿用开市余额、原队列与库存，补到售罄为止。渠道受阻仍未购，未拨款。"
            : "价差只按成交量统计。财政没有赔付价差，试算也未核算门店利润。";
    }

    private void RenderRail(CityPolicy draft, CityHouseholdTrace basis)
    {
        trials ??= CityRailTrial.Compare(draft);
        railTitle.Text = $"90 日试算  /  草案 D{draft.RailDay} 通车    ·    点选一行看相对草案的变化";
        for (int i = 0; i < dates.Length; i++)
        {
            var t = trials[i];
            var s = t.Summary;
            string gap = t.FirstGap is int first ? $"D{first}" : "无";
            dates[i].Text = $"D{t.Opening}    成交 {s.Sold:N0}    首次缺款 {gap}    补差 {t.Aid:N0}    让电 {s.PowerLoss}    耗油 {s.FuelUsed:N0}";
            ThemeTokens.StyleButton(dates[i], selected == i, onPaper: true);
        }
        var pick = trials[selected];
        var r = pick.Days[day - 1];
        var before = basis.Summary;
        var after = pick.Summary;
        railDay.Text = $"D{pick.Opening} 通车案 · 第 {day} 日    到货 {r.Received}    单价 {r.AskPrice}    成交 {r.Sold}    缺款 {r.Gap}    补差 {r.DayAid}";
        railEffect.Text = $"全期较草案    成交 {after.Sold - before.Sold:+0;-0;0}    缺款 {after.Gap - before.Gap:+0;-0;0}    售罄 {after.Lack - before.Lack:+0;-0;0}    结余 {after.RemainingCash - before.RemainingCash:+0;-0;0}    让电 {after.PowerLoss - before.PowerLoss:+0;-0;0}";
    }

    private void Render()
    {
        if (trace == null || policy == null) return;
        if (mode != Detail.Pricing) comparingCap = false;
        earlier.Disabled = day == 1;
        later.Disabled = day == trace.History.Length;
        for (int i = 0; i < Days.Length; i++) ThemeTokens.StyleButton(landmarks[i], Days[i] == day, onPaper: true);
        for (int i = 0; i < Causes.Length; i++) jump[i].Disabled = trace.First(Causes[i]) == null;
        var d = trace.History[day - 1];
        var r = trace.For(day, household);
        nextMiss.Disabled = trace.NextMiss(r) == null;
        var week = CityPressure.Read(trace, day);
        pressure.Disabled = week.Priority == null;
        pressure.Text = week.Consecutive > 0 ? $"查连缺 {week.Consecutive} 户" :
            week.Recheck > 0 ? $"复查 {week.Recheck} 户" : "无连缺待查";
        string window = $"D{week.StartDay}–{day} · 连缺 {week.Consecutive} 户，待复查 {week.Recheck} 户，已复查 {week.Cleared} 户";
        pressure.TooltipText = window + "\n同一户连续两日未购即提醒，连续购得两次后结案。仅看试算小票，不扣全国满意度。";
        delivery.Text = $"第 {day} 日    昨余 {d.Available - d.Received} ＋ 到货 {d.Received} ＝ 可售 {d.Available}    ·    成交 {d.Sold}    店余 {d.StoreStock}    产地余 {d.FarmStock:N0}";
        counts.Text = $"未购 {100 - d.Sold} 户    /    渠道受阻 {d.Blocked}    缺款 {d.Gap}    售罄 {d.Lack}    ·    单价 {d.AskPrice}";
        jobs.Text = $"有薪 {d.PaidJobs}  培训 {d.Trainees}  ·  外贸 / 在岗 / 给付未购  {d.MissedByGroup[0]} / {d.MissedByGroup[1]} / {d.MissedByGroup[2]} 户";
        inspectPrice.Text = d.Gap > 0 ? "查补足与收款" : "查报价与收款";
        var ledger = CityAidLedger.Read(trace, day);
        aid.Text = $"今日补差 {d.DayAid:N0} · 查 {ledger.Entries.Length} 户";
        aid.Disabled = ledger.Entries.Length == 0;
        aid.TooltipText = ledger.Next(household) is { } next
            ? $"按成交顺序查下一笔 · {next.Group}组 {next.Household:000} 户，补差 {next.Aid}。末笔后返回首笔。"
            : "今日没有实际发放的补差。";
        balance.Text = $"余款 {d.Cash:N0}   让电 {d.PowerLoss}   耗油 {d.FuelUsed}";
        void ModeButton(Button button, Detail panel, string title)
        {
            button.Disabled = mode != Detail.Household && mode != panel;
            button.Text = mode == panel ? $"返回第 {originDay} 日小票" : title;
        }
        ModeButton(restock, Detail.Supply, "查下一班补货");
        ModeButton(roster, Detail.Employment, "查就业名单");
        ModeButton(rail, Detail.Rail, policy.ElectricTransit ? "比较通车日" : "需先开电运");
        if (!policy.ElectricTransit) rail.Disabled = true;
        foreach (var control in householdRows) control.Visible = mode == Detail.Household;
        foreach (var control in pricingRows) control.Visible = mode == Detail.Pricing;
        foreach (var control in supplyRows) control.Visible = mode == Detail.Supply;
        foreach (var control in accountRows) control.Visible = mode == Detail.Account;
        foreach (var control in accessRows) control.Visible = mode == Detail.Access;
        showPayroll.Visible = mode == Detail.Employment;
        payroll.Visible = mode == Detail.Payroll;
        compareAccess.Visible = mode is Detail.Employment or Detail.Access;
        compareAccess.Text = "转岗与窗口";
        foreach (var control in groups) control.Visible = mode == Detail.Employment;
        foreach (var control in dates) control.Visible = mode == Detail.Rail;
        stopped.Visible = resumed.Visible = followUp.Visible = workTotal.Visible = mode == Detail.Employment;
        workTitle.Visible = review.Visible = mode is Detail.Employment or Detail.Review;
        waiting.Visible = mode == Detail.Review;
        workTitle.Size = new(waiting.Visible ? 236 : 364, 21);
        if (mode != Detail.Review && waitingOnly) { waitingOnly = false; reviews = null; }
        review.Disabled = !policy.PurchaseAid;
        review.Text = mode == Detail.Review ? "返回就业名单" : policy.PurchaseAid ? "复审补差" : "需先开补差";
        shifts.Visible = lostReceipt.Visible = gainedReceipt.Visible = mode == Detail.Review;
        foreach (var button in exits) button.Visible = mode == Detail.Review;
        railTitle.Visible = railDay.Visible = railEffect.Visible = mode == Detail.Rail;
        scope.Text = mode == Detail.Rail
            ? "只比较通车日期，节能工程同步调整。上方仍为草案日账，点选试算不会改令。"
            : "江海市独立样例 · 从第 1 日重算。切换右侧政策可追踪同一户同一天。";
        if (mode == Detail.Review) { RenderReview(); return; }
        if (mode == Detail.Pricing) { RenderPricing(d); return; }
        if (mode == Detail.Payroll)
        {
            payroll.ShowTrial(policy, trace, day);
            scope.Text = payroll.ComparingExits
                ? "两案均按所选首薪日发放工资，只改转岗户退出补差的日期。上方为原草案。"
                : "上方为草案。下方比较准时与所选日期，首薪到账时结清前欠，未签发。";
            return;
        }
        if (mode == Detail.Account) { RenderAccount(r); return; }
        if (mode == Detail.Access) { RenderAccess(); return; }
        if (mode == Detail.Employment) { RenderWork(d); return; }
        if (mode == Detail.Rail) { RenderRail(policy, trace); return; }
        if (mode == Detail.Supply) { RenderSupply(supplies!.After(day), policy); return; }
        if (week.Priority is { } focus)
            scope.Text = week.Consecutive > 0
                ? $"江海市试算 · {window} · 最长 {focus.Group} {focus.Household:000} 户 {week.Longest} 日"
                : $"江海市试算 · {window} · 连续购得两次后结案";
        else if (week.Cleared > 0) scope.Text = $"江海市试算 · {window} · 已连续购得两次";
        family.Text = $"第 {day} 日    /    {r.Group}组    第 {household:000} 户";
        queue.Text = $"排队第 {r.QueuePosition} 位    ·    此前连续未购 {r.PreviousMisses} 日    ·    轮到本户时仍可售 {r.AvailableGoods} 份";
        string income = r.Household > 80 ? "给付" : r.InTraining ? "培训无薪" : r.Income == 0 ? "停工无薪" : "工资";
        purse.Text = $"昨日余额 {r.AvailableFunds - r.Income:N0} ＋ {income} {r.Income} ＝ 可用 {r.AvailableFunds:N0}    ·    需补 {r.Need}";
        price.Text = $"本笔报价 {r.Price}    ·    补差{(policy.PurchaseAid ? "已开" : "未开")}    ·    排到本户时预算 {r.BudgetBefore:N0}";
        (result.Text, reason.Text) = r.Outcome switch
        {
            PurchaseOutcome.PaymentBlocked => ("未购  /  支付渠道受阻", "柜台未开，给付账户无法受理。此笔不再重复计入缺款或售罄。"),
            PurchaseOutcome.Unaffordable => ("未购  /  资金不足", policy.PurchaseAid
                ? $"剩余预算不足以补齐本笔 {r.Need}，未发放部分补差。" : "未启用购买补差，家庭可用余额低于报价。"),
            PurchaseOutcome.SoldOut => ("未购  /  门店售罄", "本户轮到时已没有现货。补差只随实际成交发放。"),
            _ => ("成交  /  购得 1 份", "本户付款和当笔补差合计等于报价。明日起连续未购天数归零。")
        };
        if (r.Aid > 0)
            reason.Text = $"今日补差第 {ledger.Position(household)} / {ledger.Entries.Length} 笔    ·    家庭 {r.Paid} ＋ 补差 {r.Aid} ＝ 报价 {r.Price}    ·    点今日补差查下一笔";
        result.AddThemeColorOverride("font_color", r.Outcome == PurchaseOutcome.Purchased ? new Color("175c4c") : ThemeTokens.Vermilion);
        payment.Text = $"家庭实付 {r.Paid}    ·    本笔补差 {r.Aid}    ·    户余 {r.Remaining:N0}    ·    本笔后预算 {r.BudgetBefore - r.Aid:N0}";
    }
}
