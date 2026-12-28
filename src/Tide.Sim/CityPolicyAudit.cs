using System.Text;

namespace Tide.Sim;

public static class CityPolicyAudit
{
    public static (bool Passed, string Markdown) Forecast(Scenario scenario, TheaterTopology theater, WorldAtlas atlas, string planId)
    {
        var s = new CampaignSession(scenario, scenario.Select(planId));
        s.EnsureWorldMap(atlas);
        var city = s.GovernanceDirective.EffectiveCity with { Budget = 12000 };
        var signed = s.Submit(CommandEnvelope.GovernanceOrder(s.NextRequestId("city-audit"), new(City: city)), s.CurrentRevision);
        s.StepTo(scenario.Duration);
        if (signed.Status != ReceiptStatus.Accepted || s.EnterGrandCampaignMode(theater).Status != ReceiptStatus.Accepted)
            throw new InvalidOperationException("未能初始化紧预算路线。");
        string State() => System.Text.Json.JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var before = State();
        var b = new StringBuilder();
        b.AppendLine($"# 续局政策预演 · {planId} · {s.GrandCampaign!.Date:yyyy-MM-dd}");
        b.AppendLine("以紧预算联合节能为原案。差额均为草案减原案，各项财政影响按对余额的贡献计。就业税收取自工程竣工之后、每周就业调整之前的当日计税记录。");
        b.AppendLine("|草案|日数|原财政|草案财政|差额|费用影响|银行|就业税收|其余净收支|上下限|覆盖差|就业差|");
        b.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        bool pass = true;
        foreach (var choice in CityPolicyComparison.Compare(city).Where(c => c.Policy != city))
        {
            var draft = s.GovernanceDirective with { City = choice.Policy };
            var r = GovernanceForecast.Compare(scenario, s.CaptureSessionSnapshot(), s.PackOrder, theater, atlas, draft, 90);
            pass &= r.Days.Length == 90 && r.Days.All(d => d.Reconciles);
            foreach (int n in new[] { 7, 30, 90 }.Where(n => n <= r.Days.Length))
            {
                var d = r.Days[n - 1];
                var a = d.Current;
                var p = d.Proposed;
                b.AppendLine($"|{choice.Name}|{n}|{a.Treasury}|{p.Treasury}|{p.Treasury-a.Treasury}|{d.FeeEffect}|{d.BankEffect}|{d.EmploymentRevenueEffect}|{d.ResidualEffect}|{d.LimitEffect}|{p.Coverage-a.Coverage}|{p.Employment-a.Employment}|");
            }
        }
        var timing = GovernanceForecast.Compare(scenario, s.CaptureSessionSnapshot(), s.PackOrder, theater, atlas,
            s.GovernanceDirective with { City = city with { JobRetraining = false } }, 90, compareTiming: true);
        b.AppendLine($"\n仅关闭转岗。比较立即签发与 {timing.DeferredOn:yyyy-MM-dd} 周结后签发。差额按立即减延后计算。");
        b.AppendLine("|日数|计划费用影响|就业税收影响|财政差|就业差（百分点）|");
        b.AppendLine("|---:|---:|---:|---:|---:|");
        foreach (var n in new[] { 7, 30, 90 }.Where(n => n <= timing.Days.Length))
        {
            var d = timing.Days[n-1];
            b.AppendLine($"|{n}|{d.FeeEffect}|{d.EmploymentRevenueEffect}|{d.Proposed.Treasury - d.Current.Treasury}|{d.Proposed.Employment - d.Current.Employment}|");
        }
        if (timing.FirstTreasuryReversal is { } reversal)
        {
            var day = timing.Days.Single(d => d.Date == reversal);
            b.AppendLine($"首次财政差反向 {reversal:yyyy-MM-dd}，累计 {day.TreasuryDifference}，费用 {day.FeeEffect}，就业税收 {day.EmploymentRevenueEffect}。");
        }
        else b.AppendLine("窗口内财政差未反向。");
        pass &= timing.DeferredOn != null && timing.Days.Length == 90 && timing.Days.All(d => d.Reconciles);
        pass &= State() == before;
        var urban = CampaignSession.FromSessionSnapshot(scenario, s.CaptureSessionSnapshot(), s.PackOrder);
        urban.AttachWorldAtlas(atlas);
        if (urban.StartNationalProject("proj_urban_grid").Status != ReceiptStatus.Accepted)
            throw new InvalidOperationException("民生工程未能立项");
        var opening = GovernanceForecast.CompareAgainst(scenario, urban.CaptureSessionSnapshot(), urban.PackOrder,
            theater, atlas, urban.GovernanceDirective with { City = city with { JobRetraining = false } },
            90, GovernanceBaseline.UrbanCompletion);
        pass &= opening.Days.Length == 90 && opening.UrbanCompletedOn == opening.End?.Date && opening.DeferredOn == null;
        b.AppendLine($"开工当日预演 90 日，{opening.UrbanCompletedOn:yyyy-MM-dd} 竣工，左案未试签。");
        urban.AdvanceGrandCampaignDays(theater, 30, pauseForDecision: true);
        var handover = GovernanceForecast.CompareAgainst(scenario, urban.CaptureSessionSnapshot(), urban.PackOrder,
            theater, atlas, urban.GovernanceDirective with { City = city with { JobRetraining = false } },
            90, GovernanceBaseline.UrbanCompletion);
        pass &= handover.DeferredOn != null && handover.Days.Length == 90 && handover.Days.All(d => d.Reconciles);
        b.AppendLine($"民生工程在建 · D120 立即关闭转岗与竣工后签相比，后者于 {handover.DeferredOn:yyyy-MM-dd} 结算后试签。");
        b.AppendLine("|日数|费用影响|就业税收影响|财政差|就业差（百分点）|");
        b.AppendLine("|---:|---:|---:|---:|---:|");
        foreach (int n in new[] { 30, 60, 61, 90 }.Where(n => n <= handover.Days.Length))
        {
            var d = handover.Days[n - 1];
            b.AppendLine($"|{n}|{d.FeeEffect}|{d.EmploymentRevenueEffect}|{d.TreasuryDifference}|{d.Proposed.Employment - d.Current.Employment}|");
        }
        var gap = handover.Employment;
        b.AppendLine($"全窗就业率 · 立即签较高 {gap.HigherDays} 日，较低 {gap.LowerDays} 日，首次最大绝对差 {gap.PeakOn:yyyy-MM-dd}（{gap.PeakPoints:+0;-0;0} 个百分点），分化后首次持平 {gap.FirstTieAfterGap?.ToString("yyyy-MM-dd") ?? "未见"}。");
        pass &= gap.HigherDays + gap.LowerDays == handover.Days.Count(d => d.Current.Employment != d.Proposed.Employment);
        var boundary = new DateOnly(1936, 9, 14);
        s.AdvanceGrandCampaignDays(theater, boundary.DayNumber - s.GrandCampaign.Date.DayNumber, pauseForDecision: true);
        var stop = GovernanceForecast.Compare(scenario, s.CaptureSessionSnapshot(), s.PackOrder, theater, atlas,
            new(City: city with { JobRetraining = false }), 30);
        pass &= stop.Days.Length == 1 && stop.Status.Contains("待批复");
        b.AppendLine($"另从 {s.GrandCampaign.Date:yyyy-MM-dd} 请求 30 日，实际 {stop.Days.Length} 日。{stop.Status}。");
        b.AppendLine(pass ? "**PASS**" : "**FAIL**");
        return (pass, b.ToString());
    }

    public static (bool Passed, string Markdown) Run(Scenario scenario, TheaterTopology theater, WorldAtlas atlas, string planId)
    {
        var b = new StringBuilder();
        var pass = true;
        b.AppendLine($"# 城区百户与正式交接 · {planId}");
        b.AppendLine("各案独立签发，推进首季，核验真实续局初值和首个日结的计划费用。每日计划不等于财政净额。");
        b.AppendLine("|预算|选择|固定|实补|结余|成交|缺款|售罄|首缺日|让电|岗位|交接财政|覆盖%|就业%|次日补差/培训计划|");
        b.AppendLine("|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|");
        foreach (var budget in new[] { 30000, 12000 })
        {
            var city = new GovernanceDirective().EffectiveCity with { Budget = budget };
            var options = CityPolicyComparison.Compare(city);
            foreach (var choice in options)
            {
                var session = new CampaignSession(scenario, scenario.Select(planId));
                session.EnsureWorldMap(atlas);
                var directive = session.GovernanceDirective with { City = choice.Policy };
                var rc = session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId("city-audit"), directive), session.CurrentRevision);
                if (rc.Status != ReceiptStatus.Accepted) throw new InvalidOperationException(rc.Message);
                session.StepTo(scenario.Duration);
                if (session.EnterGrandCampaignMode(theater).Status != ReceiptStatus.Accepted)
                    throw new InvalidOperationException("未能进入正式续局");
                var g = session.GrandCampaign!;
                var s = choice.Summary!;
                if (session.AdvanceGrandCampaignDays(theater, 1, pauseForDecision: true).Status != ReceiptStatus.Accepted)
                    throw new InvalidOperationException("未能取得续局日结");
                var flow = session.GrandCampaign!.LastFlow.CivilDetails!;
                pass &= choice.Handover == new CityHandover(g.Treasury, g.HouseholdCoveragePct, g.EmploymentPct)
                    && choice.Setup + choice.AidPaid + s.RemainingCash == budget
                    && s.Sold + s.Blocked + s.Gap + s.Lack == 9000
                    && flow.PurchaseAidPlannedExpense == (choice.Policy.PurchaseAid ? 34 : 0)
                    && flow.RetrainingPlannedExpense == (choice.Policy.JobRetraining ? 14 : 0);
                b.AppendLine($"|{budget}|{choice.Name}|{choice.Setup}|{choice.AidPaid}|{s.RemainingCash}|{s.Sold}|{s.Gap}|{s.Lack}|{choice.FirstGapDay?.ToString() ?? "—"}|{s.PowerLoss}|{s.EndPaidJobs}|{g.Treasury}|{g.HouseholdCoveragePct}|{g.EmploymentPct}|{flow.PurchaseAidPlannedExpense}/{flow.RetrainingPlannedExpense}|");
            }
            pass &= options[3].Summary!.Sold == (budget == 12000 ? 8300 : 8832)
                && options[4].Summary!.Sold == (budget == 12000 ? 8550 : 8832);
        }
        b.AppendLine("限价减不限价 · 门店实收变化等于家庭实付变化加财政补差变化，参考价差另列。");
        b.AppendLine("|预算|补差|成交差|家庭差|补差变化|实收差|参考价差|缺款差|售罄差|首次成交变化|首次补差变化|");
        b.AppendLine("|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (int budget in new[] { 12000, 30000 })
        foreach (bool aid in new[] { true, false })
        {
            var impact = CityPriceContrast.Compare(new GovernanceDirective().EffectiveCity with { Budget = budget, PurchaseAid = aid });
            var t = impact.Total;
            b.AppendLine($"|{budget}|{aid}|{t.Sales}|{t.Household}|{t.Aid}|{t.Revenue}|{t.ReferenceDiscount}|{t.Unaffordable}|{t.SoldOut}|{impact.FirstSales}|{impact.FirstAid}|");
            pass &= t.Household + t.Aid == t.Revenue && t.Sales + t.Unaffordable + t.SoldOut == 0;
        }
        b.AppendLine("百户核资 · 为避免缺款拒付所需的期初预算。售罄与渠道受阻仍可能发生。");
        b.AppendLine("|方案|日数|预算门槛|固定|实补|核资留余|成交|售罄|受阻|");
        b.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");
        var fullCity = new GovernanceDirective().EffectiveCity;
        foreach (var (name, plan, days) in new[] { ("先建", fullCity, 15), ("先建", fullCity, 90),
            ("缓建", fullCity with { PowerSaving = false }, 90), ("单补", new CityPolicy(PurchaseAid: true), 90) })
        {
            var x = CityAidBudget.Measure(plan, days)!;
            b.AppendLine($"|{name}|{days}|{x.Required}|{x.Setup}|{x.Aid}|{x.VerificationBalance}|{x.Sold}|{x.SoldOut}|{x.Blocked}|");
            pass &= IndustrySocietyEngine.SimulateCityLivelihood(plan with { Budget = x.Required }, days).Summary.Gap == 0
                && IndustrySocietyEngine.SimulateCityLivelihood(plan with { Budget = x.Required - 1 }, days).Summary.Gap > 0;
        }
        b.AppendLine("S06 · 缓建节能相对先建。按日期和户号比较同户成交。");
        b.AppendLine("|预算|新增户次|减少户次|新增涉及户|实补差额|让电差额|首日|首户|末日|末户|");
        b.AppendLine("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var budget in new[] { 30000, 12000 })
        {
            var city = new GovernanceDirective().EffectiveCity with { Budget = budget };
            var x = CitySavingTradeoff.Compare(city, IndustrySocietyEngine.TraceCity(city))!;
            b.AppendLine($"|{budget}|{x.Gained}|{x.Lost}|{x.Beneficiaries}|{x.ExtraAid}|{x.DivertedPower}|{x.First?.Day}|{x.First?.Household}|{x.Last?.Day}|{x.Last?.Household}|");
            pass &= x.Gained - x.Lost == (budget == 12000 ? 250 : 0) && x.DivertedPower == 552;
        }
        b.AppendLine("江海市 · 转岗首薪延期试算，到款前累计应收，结清后每日照常发放。");
        b.AppendLine("|预算|补差|延期天数|首日补差|首日全市领薪|结清日|结清到账|全期成交|实补|缺款|首次缺款|转岗少购|待岗少购|仍成交补差变化|少购补差变化|新增补差变化|首失日待岗|首失户待岗|");
        b.AppendLine("|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (int budget in new[] { 30000, 12000 })
        foreach (bool aidEnabled in new[] { false, true })
        foreach (int delay in new[] { 0, 1, 7 })
        {
            var p = new GovernanceDirective().EffectiveCity with { Budget = budget, PurchaseAid = aidEnabled };
            var x = IndustrySocietyEngine.TrialFirstPayment(p, delay)!;
            var impact = CityPayrollImpact.Read(IndustrySocietyEngine.TraceCity(p), x);
            var move = impact.Changes.Movement;
            var initial = x.Trace.History[x.FirstWorkDay - 1];
            var due = x.Payroll[x.FirstPaymentDue - 1];
            var firstGap = x.Trace.History.FirstOrDefault(h => h.Gap > 0)?.Day;
            b.AppendLine($"|{budget}|{aidEnabled}|{delay}|{initial.DayAid}|{initial.PaidJobs}|{due.Day}|{due.Posted}|{x.Trace.Summary.Sold}|{x.Trace.History.Sum(h => h.DayAid)}|{x.Trace.Summary.Gap}|{firstGap}|{impact.GraduatesLost}|{impact.WaitingLost}|{move.Continuing}|{move.Lost}|{move.Gained}|{impact.FirstWaitingLoss?.With.Day}|{impact.FirstWaitingLoss?.With.Household}|");
            pass &= x.Payroll.Sum(d => d.Earned) == x.Payroll.Sum(d => d.Posted);
        }
        b.AppendLine("按原定日程与实际两次领薪停补。两案使用同一首薪日，列出 90 日全期户次。");
        b.AppendLine("|预算|延期|停补依据|停补日|成交|实补|缺款|售罄|转岗成交|待岗成交|其他成交|");
        b.AppendLine("|---:|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (int budget in new[] { 30000, 12000 })
        foreach (int delay in new[] { 0, 1, 7 })
        {
            var city = new GovernanceDirective().EffectiveCity with { Budget = budget };
            var options = IndustrySocietyEngine.ComparePayrollExits(city, delay)!;
            foreach (var (label, option) in new[] { ("原定", options.Scheduled), ("实收", options.Posted) })
            {
                b.AppendLine($"|{budget}|{delay}|{label}|{option.ExitDay}|{option.Sales}|{option.Aid}|{option.CashGaps}|{option.SoldOut}|{option.PlacedSales}|{option.WaitingSales}|{option.OtherSales}|");
                pass &= option.Sales + option.SoldOut + option.CashGaps == 9000;
            }
        }
        b.AppendLine("江海市 R1 · 转岗与支付窗口同时关闭和同时开启，电运和补差开启，其他选择不变。");
        b.AppendLine("|预算|节能|原成交|新成交|原支出|新支出|原有薪|新有薪|转购得|转未购|首增日|首增户|首减日|首减户|");
        b.AppendLine("|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (int budget in new[] { 30000, 12000 })
        foreach (bool saving in new[] { false, true })
        {
            var x = CityWorkAccess.Compare(new(ElectricTransit: true, PurchaseAid: true, PowerSaving: saving, Budget: budget))!;
            var left = x.Without;
            var right = x.With;
            var gain = x.Gained.First().With;
            var loss = x.Lost.First().With;
            b.AppendLine($"|{budget}|{saving}|{left.Sold}|{right.Sold}|{left.Spent}|{right.Spent}|{left.EndPaidJobs}|{right.EndPaidJobs}|{x.Gained.Length}|{x.Lost.Length}|{gain.Day}|{gain.Household}|{loss.Day}|{loss.Household}|");
            pass &= right.Sold - left.Sold == x.Gained.Length - x.Lost.Length;
        }
        b.AppendLine("江海市 R1 · 培训结束后第 30 日回访。工资、补差和未购为同一批家庭在这 30 日内的合计。");
        b.AppendLine("|预算|回访日|结业户|当日有薪|连续有薪|工资|实补|未购户次|");
        b.AppendLine("|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var budget in new[] { 30000, 12000 })
        {
            var trace = IndustrySocietyEngine.TraceCity(new GovernanceDirective().EffectiveCity with { Budget = budget });
            var f = CityWorkFollowUp.Read(trace);
            pass &= f is { Day: 47, Graduates: 20, PaidToday: 20, PaidThroughout: 20, Wages: 7800 };
            if (f != null) b.AppendLine($"|{budget}|{f.Day}|{f.Graduates}|{f.PaidToday}|{f.PaidThroughout}|{f.Wages}|{f.Aid}|{f.Missed}|");
        }
        b.AppendLine("江海市 R1 · 当天按原顺序补足至售罄，渠道受阻仍不能付款，不改前后日。");
        b.AppendLine("|开补差|当日|原成交|试算成交|试算补差|需增拨|新购得|转未购|");
        b.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var day in new[] { 13, 15, 37 })
        {
            var city = new GovernanceDirective().EffectiveCity with { PurchaseAid = day == 37, Budget = day == 37 ? 12000 : 30000 };
            var trace = IndustrySocietyEngine.TraceCity(city, day);
            var c = CityAidCoverage.Read(trace, day);
            var row = trace.History[^1];
            pass &= c.Sales == row.Sold + c.Gained.Length - c.Displaced.Length;
            b.AppendLine($"|{city.PurchaseAid}|{day}|{row.Sold}|{c.Sales}|{c.Aid}|{c.ExtraBudget}|{c.Gained.Length}|{c.Displaced.Length}|");
        }
        b.AppendLine(pass ? "**PASS**" : "**FAIL**");
        return (pass, b.ToString());
    }
}
