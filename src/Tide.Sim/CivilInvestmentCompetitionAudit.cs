using System.Text;

namespace Tide.Sim;

/// <summary>Real same-opening, individually legal competing civilian decisions.</summary>
public static class CivilInvestmentCompetitionAudit
{
    public static (bool Passed, string Markdown) Run(Scenario scenario, TheaterTopology topology, WorldAtlas atlas, string planId)
    {
        var b = new StringBuilder();
        var errors = new List<string>();
        CampaignSession Opening(string? existing)
        {
            var session = new CampaignSession(scenario,scenario.Select(planId));
            session.EnsureWorldMap(atlas);
            session.StepTo(scenario.Duration);
            session.EnterGrandCampaignMode(topology,"civil-competition-audit");
            if (existing != null && session.StartNationalProject(existing,"civil-competition-audit").Status != ReceiptStatus.Accepted)
                errors.Add($"真实测试源无法开始已有工程 {existing}。");
            return session;
        }
        CivilInvestmentOpportunityResult Read(CampaignSession s,string a,string d,int days)
        {
            var snapshot = s.CaptureSessionSnapshot();
            string Fingerprint() => System.Text.Json.JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
            string before = Fingerprint();
            int slots = CivilInvestmentEndpoint.From(s.GrandCampaign!).FreeSlots;
            b.AppendLine($"当前共享施工空槽 {slots}/{NationalProjectCatalog.MaxConcurrentProjects}；原在建：{string.Join("、", (s.GrandCampaign!.ActiveProjects ?? []).Select(p=>p.Name))}。");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = CivilInvestmentOpportunity.CompareChoices(scenario,snapshot,s.PackOrder,topology,atlas,a,d,days);
            sw.Stop();
            b.AppendLine(CivilInvestmentOpportunity.FormatMarkdown(r));
            b.AppendLine($"同步参考耗时 {sw.Elapsed.TotalMilliseconds:F1} ms（UI 后台运行，可取消）。");
            if (before != Fingerprint()) errors.Add("竞争预演改变正式状态。");
            if (r.Available && (r.Baseline!.Date != r.Draft!.Date || r.Baseline.Day != r.Draft.Day ||
                r.BaselineQuote?.Before != r.Quote?.Before || r.Quote?.Before != NationalProjectBalances.From(s.GrandCampaign!)))
                errors.Add("两案非同真实日期/余额起点。");
            return r;
        }

        // True competition: rail occupies one of the only two slots. A and B each independently
        // start on the remaining slot. Neither branch issues any additional purchase.
        var rail = Opening("proj_elec_rail");
        var t = Read(rail,"proj_control_line","proj_urban_grid",30);
        if (!t.Available || t.Baseline!.FreeSlots != 0 || t.Draft!.FreeSlots != 0 ||
            t.Draft.Goods-t.Baseline.Goods != 100 || t.Draft.Treasury-t.Baseline.Treasury != -1000 ||
            t.Draft.Control != t.Baseline.Control)
            errors.Add("真正争用末槽的两案30日差额未符合实际扣费和同日结算。");
        var oppControl = t.Alternatives.SingleOrDefault(p=>p.ProjectId=="proj_control_line");
        var oppUrban = t.Alternatives.SingleOrDefault(p=>p.ProjectId=="proj_urban_grid");
        if (oppControl is not { BaselineSelected:true,DraftSelected:false,DraftFirstEligible:null,BaselineFirstEligible:null } ||
            oppUrban is not { BaselineSelected:false,DraftSelected:true,BaselineFirstEligible:null,DraftFirstEligible:null })
            errors.Add("本案已发的订单被误算成下次可开工机会，或末槽不存在仍给出虚构日期。");
        var longR = Read(rail,"proj_control_line","proj_urban_grid",90);
        if (!longR.Available || longR.BaselineCompletion != longR.BaseDate.AddDays(90) ||
            longR.DraftCompletion != longR.BaseDate.AddDays(90) ||
            longR.Alternatives.Single(p=>p.ProjectId=="proj_control_line").DraftFirstEligible!=longR.DraftCompletion ||
            longR.Alternatives.Single(p=>p.ProjectId=="proj_urban_grid").BaselineFirstEligible!=longR.BaselineCompletion)
            errors.Add("两案实际释放同一末槽的日期未对应另一项合法机会。");

        var extended = Read(rail,"proj_control_line","proj_urban_grid",120);
        if (extended.Daily.Length != extended.ComparedDays ||
            extended.Daily.LastOrDefault()?.A != extended.BaselineLedger || extended.Daily.LastOrDefault()?.B != extended.DraftLedger)
            errors.Add("投资逐日记录与实际共同窗口不一致。");

        // Different duration: existing urban project releases an independent slot after 90 days.
        // It is incorrect to always use the newly selected project's own completion as the
        // next legal date: the rail branch can legally start the other project at day 90.
        var urban = Opening("proj_urban_grid");
        var asym = Read(urban,"proj_control_line","proj_elec_rail",120);
        if (!asym.Available || asym.BaselineCompletion != asym.BaseDate.AddDays(90) ||
            asym.DraftCompletion != asym.BaseDate.AddDays(120) ||
            asym.Alternatives.Single(p=>p.ProjectId=="proj_control_line").DraftFirstEligible!=asym.BaseDate.AddDays(90) ||
            asym.Alternatives.Single(p=>p.ProjectId=="proj_elec_rail").BaselineFirstEligible!=asym.BaseDate.AddDays(90))
            errors.Add("异工期两案没有识别另一项原在建工程释放的真实槽。");

        var two = Opening(null);
        var open = Read(two,"proj_control_line","proj_urban_grid",7);
        if (!open.Available ||
            open.Alternatives.Single(p=>p.ProjectId=="proj_control_line").DraftFirstEligible!=open.BaseDate ||
            open.Alternatives.Single(p=>p.ProjectId=="proj_urban_grid").BaselineFirstEligible!=open.BaseDate)
            errors.Add("两槽可用时错误宣称两个方案互斥。");

        var bad = Read(rail,"proj_elec_rail","proj_urban_grid",30);
        if (bad.Available || bad.BaselineQuote is not { CanStart:false } || bad.Quote is not { CanStart:true })
            errors.Add("一侧被阻塞时错误输出不公平端点或修改可行动的一侧。");

        // Real calendar prompt boundary for both legal competing projects.
        var near = Opening(null);
        var boundary = new DateOnly(1936,9,14);
        near.AdvanceGrandCampaignDays(topology,boundary.DayNumber-near.GrandCampaign!.Date.DayNumber,
            false,"civil-competition-audit",pauseForDecision:true);
        var stop = Read(near,"proj_control_line","proj_urban_grid",30);
        if (!stop.Available || stop.ComparedDays!=1 || stop.StopReason?.Contains("待批复")!=true ||
            stop.BaselineCompletion!=null || stop.DraftCompletion!=null)
            errors.Add("竞争预演未在首个真实待批复提案共同停止。");
        return (errors.Count==0,$"# 正式同开局民用工程竞争预演\n\n门禁：**{(errors.Count==0?"PASS":"FAIL")}**\n\n"
            + string.Join("\n",errors.Select(e=>"- "+e)) + "\n\n两案各自由同一真实版本仅立项一份合法民用草案；不串行扣款、无后续自动指令，共用实际规则、逐日共同截止。\n\n"+b);
    }
}
