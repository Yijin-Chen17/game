using System.Text;

namespace Tide.Sim;

public sealed record CivilInvestmentPoint(
    int ElapsedDays, int ActualDay, int ControlUnits, int Goods, int Treasury,
    int Fuel, int HouseholdCoveragePct, int EmploymentPct, int SatisfactionPermille,
    int? ProjectProgressPct, bool Completed);

public sealed record CivilInvestmentRoute(
    string Name, string? ProjectId, bool StartAccepted, string Receipt,
    int DebitedControl, int DebitedGoods, int DebitedTreasury, CivilInvestmentPoint[] Points);

public sealed record CivilInvestmentReport(string PlanId, int OpeningDay,
    int OpeningControl, int OpeningGoods, int OpeningTreasury, CivilInvestmentRoute[] Routes, bool Passed);

/// <summary>Controlled comparison of fictional civilian investment choices from one opening.
/// No ranking or claims of an optimal strategy; the report enumerates costs and observed outcomes.</summary>
public static class CivilInvestmentAuditor
{
    public static CivilInvestmentReport RunAudit(Scenario scenario, TheaterTopology map, string planId)
    {
        var choices = new (string Name, string? ProjectId)[]
        {
            ("保留储备", null), ("工业自主", "proj_control_line"),
            ("能源交通", "proj_elec_rail"), ("社会民生", "proj_urban_grid")
        };
        var routes = new List<CivilInvestmentRoute>();
        int startDay = -1, openingControl = -1, openingGoods = -1, openingTreasury = -1;
        bool passed = true;

        foreach (var (name, projectId) in choices)
        {
            var session = new CampaignSession(scenario, scenario.Select(planId));
            session.StepTo(scenario.Duration);
            var entered = session.EnterGrandCampaignMode(map, "civil-audit");
            if (entered.Status == ReceiptStatus.Rejected)
                throw new InvalidOperationException(entered.Message);
            var opening = session.GrandCampaign ?? throw new InvalidOperationException("缺少续局初始状态");
            if (startDay < 0)
            {
                startDay = opening.Day;
                openingControl = opening.ControlUnits;
                openingGoods = opening.Goods;
                openingTreasury = opening.Treasury;
            }
            else if ((opening.Day, opening.ControlUnits, opening.Goods, opening.Treasury) !=
                     (startDay, openingControl, openingGoods, openingTreasury))
                throw new InvalidOperationException("对照路线起点不同");

            var receipt = projectId == null ? null : session.StartNationalProject(projectId, "civil-audit");
            bool accepted = receipt != null && receipt.Status != ReceiptStatus.Rejected;
            var after = session.GrandCampaign!;
            var debited = (opening.ControlUnits-after.ControlUnits, opening.Goods-after.Goods, opening.Treasury-after.Treasury);
            if (accepted)
            {
                var def = NationalProjectCatalog.Find(projectId!)!;
                passed &= debited == (def.ControlCost, def.GoodsCost, def.TreasuryCost);
            }
            else passed &= debited == (0, 0, 0); // rejection is a valid affordability outcome
            var points = new List<CivilInvestmentPoint>();
            foreach (int elapsed in new[] { 0, 30, 120, 365 })
            {
                int remaining = startDay + elapsed - session.GrandCampaign!.Day;
                if (remaining > 0)
                {
                    var step = session.AdvanceGrandCampaignDays(map, remaining, false, "civil-audit", false);
                    passed &= step.Status != ReceiptStatus.Rejected;
                }
                var state = session.GrandCampaign!;
                bool completed = projectId != null && state.HasProject(projectId);
                int? progress = completed ? 100 : state.ActiveProjects?.FirstOrDefault(p => p.Id == projectId)?.ProgressPct;
                passed &= state.Day == startDay + elapsed;
                passed &= state.ControlUnits >= 0 && state.Goods >= 0 && state.Treasury >= 0;
                points.Add(new(elapsed, state.Day, state.ControlUnits, state.Goods, state.Treasury, state.Fuel,
                    state.HouseholdCoveragePct, state.EmploymentPct, state.SatisfactionPermille, progress, completed));
            }
            routes.Add(new(name, projectId, accepted, receipt?.Message ?? "未立项", debited.Item1, debited.Item2, debited.Item3, points.ToArray()));
        }
        return new(planId, startDay, openingControl, openingGoods, openingTreasury, routes.ToArray(), passed);
    }

    public static string FormatMarkdown(CivilInvestmentReport r)
    {
        var b = new StringBuilder();
        b.AppendLine("# 民用投资同起点对照");
        b.AppendLine($"\n开局：`{r.PlanId}`，第 {r.OpeningDay} 日，控制件 {r.OpeningControl}、工业品 {r.OpeningGoods}、财政 {r.OpeningTreasury}。");
        b.AppendLine("只在第0日尝试立项一次；其余命令为空。比较0/30/120/365日实际状态，不以单指标加权排名；拒绝立项也是有效结果。");
        b.AppendLine($"\n结算与同日门禁：**{(r.Passed ? "PASS" : "FAIL")}**");
        b.AppendLine("\n|路线|立项结果|扣控制件|扣工业品|扣财政|");
        b.AppendLine("|---|---|---:|---:|---:|");
        foreach (var route in r.Routes)
            b.AppendLine($"|{route.Name}|{route.Receipt}|{route.DebitedControl}|{route.DebitedGoods}|{route.DebitedTreasury}|");
        b.AppendLine("\n|路线|经过日|进度|控制件|工业品|财政|燃油|民生%|就业%|满意度|");
        b.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var route in r.Routes)
            foreach (var p in route.Points)
                b.AppendLine($"|{route.Name}|{p.ElapsedDays}|{(p.ProjectProgressPct?.ToString() ?? "—")}|{p.ControlUnits}|{p.Goods}|{p.Treasury}|{p.Fuel}|{p.HouseholdCoveragePct}|{p.EmploymentPct}|{p.SatisfactionPermille/100.0:F2}|");
        return b.ToString();
    }
}
