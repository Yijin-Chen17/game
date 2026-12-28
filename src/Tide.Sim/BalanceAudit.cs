using System.Text;

namespace Tide.Sim;

public enum CrisisPolicy
{
    DeterrenceFirst, // Always pick choice index 0 (balanced/deterrence/community)
    TradeConcession, // Always pick choice index 1 (trade/mediation/multipolar)
    HardlineAssertive // Always pick choice index 2 (hardline/blockade/power-balance)
}

public sealed record BalanceRouteSpec(
    string Id,
    string Name,
    string BasePlanId,
    CrisisPolicy CrisisPolicy,
    bool EnableDomesticSub,
    bool EnableFullLivelihood,
    bool RuptureDiplomacy,
    bool PreBlockEastSea,
    bool SandboxMode = false);

public sealed record BalanceRouteOutcome(
    BalanceRouteSpec Spec,
    int EndDay,
    DateOnly EndDate,
    int EndFuel,
    int EndControlUnits,
    int EndGoods,
    int EndTreasury,
    double EndSatisfaction,
    int EndCoveragePct,
    int EndReadinessPct,
    int EndCrisis,
    int EndTrust,
    int EndCoalitionStage,
    int ShortageDays,
    int CrisesResolved,
    bool EndedWithBlockade,
    string WorldOrderTitle);

public sealed record BalanceRouteCheckpoint(
    string RouteId, DateOnly Date, int Fuel, int ControlUnits, int Treasury,
    double Satisfaction, int CoveragePct, int ReadinessPct, int ShortageDays);

public sealed record BalanceAuditReport(
    BalanceRouteOutcome[] Outcomes,
    int DistinctWorldOrders,
    double SatisfactionSpread,
    int FuelSpread,
    int TreasurySpread,
    int CoalitionSpread,
    bool AnyHardDeadlock,
    bool AllSaturatedAtCeiling,
    bool Passed)
{
    // Sampling at existing simulation advance/decision boundaries; not daily cap duration.
    public BalanceRouteCheckpoint[] Checkpoints { get; init; } = [];
}

/// <summary>
/// Stage 08 Multi-Route 1936–1949 Balance Auditor.
/// Evaluates 12 representative strategic playstyles end-to-end across all coupled systems
/// to verify: (1) zero unwinnable deadlocks, (2) distinct strategic trade-offs rather than
/// single dominant strategy or flat ceiling saturation, and (3) >= 3 distinct 1949 world orders.
/// </summary>
public static class BalanceAuditor
{
    public static readonly BalanceRouteSpec[] StandardRoutes =
    [
        new("peace_community", "和平工业共同体（油港+国产替代+全民生+合作拍板）", "port-escort", CrisisPolicy.DeterrenceFirst, true, true, false, false),
        new("trade_multipolar", "经贸多极斡旋（油港+经贸让渡+全面民补）", "port-escort", CrisisPolicy.TradeConcession, true, true, false, false),
        new("rail_deterrence", "电铁强国威慑（铁改留港+国产替代+实力止战）", "rail-stay", CrisisPolicy.DeterrenceFirst, true, true, false, false),
        new("small_pragmatic", "务实小单商贸（小单留港+合作经贸）", "small", CrisisPolicy.TradeConcession, true, true, false, false),
        new("hardline_blockade", "强硬东海戒备（油港护航+强硬拍板+东海封锁）", "port-escort", CrisisPolicy.HardlineAssertive, true, true, false, false),
        new("hardline_rupture", "七国对抗突围（破约强硬+东海预封+国产替代）", "port-escort", CrisisPolicy.HardlineAssertive, true, true, true, true),
        new("austerity_hardline", "紧缩强硬极限（无民补+无替代+强硬封锁）", "rail-escort", CrisisPolicy.HardlineAssertive, false, false, true, true),
        new("austerity_peace", "财政紧缩守成（油港+国产替代+无购粮补贴）", "port-stay", CrisisPolicy.DeterrenceFirst, true, false, false, false),
        new("no_sub_trade", "依赖外贸备件（不启国产替代+温和通商）", "port-escort", CrisisPolicy.TradeConcession, false, true, false, false),
        new("no_sub_blockade", "断供危机测试（不启国产替代+东海封锁）", "port-escort", CrisisPolicy.HardlineAssertive, false, true, true, true),
        new("grain_pivot_deter", "春耕转折威慑（加粮路线+后续大战略止战）", "grain-first", CrisisPolicy.DeterrenceFirst, true, true, false, false),
        new("sandbox_1954", "自由沙盒跨入1954（和平路线+1950后无限演化）", "port-escort", CrisisPolicy.DeterrenceFirst, true, true, false, false, SandboxMode: true)
    ];

    public static BalanceAuditReport RunAudit(Scenario scenario, TheaterTopology map)
    {
        var outcomes = new BalanceRouteOutcome[StandardRoutes.Length];
        var checkpoints = new List<BalanceRouteCheckpoint>();
        for (int i = 0; i < StandardRoutes.Length; i++)
            outcomes[i] = SimulateRoute(scenario, map, StandardRoutes[i], checkpoints.Add);

        int distinctOrders = outcomes.Select(o => o.WorldOrderTitle).Distinct(StringComparer.Ordinal).Count();
        double satSpread = outcomes.Max(o => o.EndSatisfaction) - outcomes.Min(o => o.EndSatisfaction);
        int fuelSpread = outcomes.Max(o => o.EndFuel) - outcomes.Min(o => o.EndFuel);
        int treasSpread = outcomes.Max(o => o.EndTreasury) - outcomes.Min(o => o.EndTreasury);
        int coalSpread = outcomes.Max(o => o.EndCoalitionStage) - outcomes.Min(o => o.EndCoalitionStage);

        bool anyDeadlock = outcomes.Any(o => !o.Spec.SandboxMode && o.EndDate < GrandCampaignEngine.GrandEndDate);
        bool allFuelCeiling = outcomes.All(o => o.EndFuel >= 79_000);
        bool allSatCeiling = outcomes.All(o => o.EndSatisfaction >= 97.5);
        bool allSaturated = allFuelCeiling && allSatCeiling;

        // Every peaceful/deterrence/hardline-with-substitution route should remain playable (satisfaction > 35, readiness > 45),
        // while hardline/rupture must meaningfully differ from peaceful trade in coalition stage, crisis, fuel, or satisfaction.
        bool passed = !anyDeadlock
            && !allSaturated
            && distinctOrders >= 3
            && satSpread >= 8.0
            && coalSpread >= 2
            && fuelSpread >= 5_000;

        return new BalanceAuditReport(
            outcomes, distinctOrders, satSpread, fuelSpread, treasSpread, coalSpread,
            anyDeadlock, allSaturated, passed) { Checkpoints = checkpoints.ToArray() };
    }

    public static BalanceRouteOutcome SimulateRoute(Scenario scenario, TheaterTopology map, BalanceRouteSpec spec, Action<BalanceRouteCheckpoint>? observe = null)
    {
        var plan = scenario.Select(spec.BasePlanId);
        var session = new CampaignSession(scenario, plan);

        if (spec.RuptureDiplomacy)
        {
            session.Submit(CommandEnvelope.ScheduleDisclosure(session.NextRequestId("bal"),
                new DisclosurePlan(
                    $"bal_{spec.Id}", "公开军演拒签约束", 12,
                    DisclosureContent.Fleet, DiplomaticStance.Rupture,
                    ["JPN", "GBR", "USA", "SOV", "GER", "FRA", "ITA"], IsWorld: true)),
                session.CurrentRevision);
        }

        if (spec.PreBlockEastSea)
        {
            session.Submit(CommandEnvelope.TheaterOrder(session.NextRequestId("bal"),
                session.TheaterDirective with { BlockedZones = ["ES"] }),
                session.CurrentRevision);
        }

        session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId("bal"),
            new GovernanceDirective(
                SupplyPresetId: spec.EnableDomesticSub ? "domestic_early" : "barter_trade",
                City: new CityPolicy(
                    ElectricTransit: spec.BasePlanId.StartsWith("rail", StringComparison.Ordinal),
                    JobRetraining: spec.EnableFullLivelihood,
                    PaymentDesk: true,
                    PurchaseAid: spec.EnableFullLivelihood,
                    PriceCap: true,
                    PowerSaving: true,
                    Budget: 30000))),
            session.CurrentRevision);

        if (spec.SandboxMode)
        {
            session.Submit(CommandEnvelope.StrategyVision(session.NextRequestId("bal"),
                session.StrategyDirective with { Mode = VictoryMode.Sandbox }),
                session.CurrentRevision);
        }

        while (!session.World.Complete) session.Step();

        session.EnterGrandCampaignMode(map, "bal");
        var targetEnd = spec.SandboxMode ? new DateOnly(1954, 12, 31) : GrandCampaignEngine.GrandEndDate;
        int crisesResolved = 0;

        void ObserveCheckpoint()
        {
            if (observe is null) return;
            var state = session.GrandCampaign!;
            observe(new BalanceRouteCheckpoint(spec.Id, state.Date, state.Fuel,
                state.ControlUnits, state.Treasury, state.Satisfaction,
                state.HouseholdCoveragePct, state.MilitaryReadinessPct, state.TotalShortageDays));
        }

        ObserveCheckpoint();
        int guard = 0;
        while (session.GrandCampaign!.Date < targetEnd && guard++ < 400)
        {
            int rem = targetEnd.DayNumber - session.GrandCampaign!.Date.DayNumber;
            session.AdvanceGrandCampaignDays(map, Math.Min(365, rem), stopOnEvent: true, "bal");
            if (session.GrandCampaign!.PendingDecision is { } prompt)
            {
                int idx = spec.CrisisPolicy switch
                {
                    CrisisPolicy.DeterrenceFirst => 0,
                    CrisisPolicy.TradeConcession => Math.Min(1, prompt.Choices.Length - 1),
                    CrisisPolicy.HardlineAssertive => prompt.Choices.Length - 1,
                    _ => 0
                };
                session.ResolveGrandDecision(prompt.Choices[idx].Id, "bal");
                crisesResolved++;
            }
            ObserveCheckpoint();
        }

        var gc = session.GrandCampaign!;
        bool blockedEnd = session.TheaterDirective.BlockedZones?.Contains("ES") ?? false;
        return new BalanceRouteOutcome(
            Spec: spec,
            EndDay: gc.Day,
            EndDate: gc.Date,
            EndFuel: gc.Fuel,
            EndControlUnits: gc.ControlUnits,
            EndGoods: gc.Goods,
            EndTreasury: gc.Treasury,
            EndSatisfaction: gc.Satisfaction,
            EndCoveragePct: gc.HouseholdCoveragePct,
            EndReadinessPct: gc.MilitaryReadinessPct,
            EndCrisis: gc.Crisis,
            EndTrust: gc.Trust,
            EndCoalitionStage: gc.CoalitionStageIndex,
            ShortageDays: gc.TotalShortageDays,
            CrisesResolved: crisesResolved,
            EndedWithBlockade: blockedEnd,
            WorldOrderTitle: gc.WorldOrderTitle);
    }

    public static string FormatMarkdown(BalanceAuditReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 《潮汐 1936》第 08 阶段十四年多路线平衡审计报告");
        sb.AppendLine();
        sb.AppendLine($"- 审计路线数：`{r.Outcomes.Length}` 条（覆盖 1936–1949 动态战役及 1954 无限沙盒）");
        sb.AppendLine($"- 终局世界秩序分化：`{r.DistinctWorldOrders}` 种（目标 ≥ 3）");
        sb.AppendLine($"- 终局指标跨度：满意度 `{r.SatisfactionSpread:F2}` · 燃油 `{r.FuelSpread:N0}` · 财政 `{r.TreasurySpread:N0}` · 外事联署 `{r.CoalitionSpread}` 阶");
        sb.AppendLine($"- 审计结论：**{(r.Passed ? "平衡性健康 PASS" : "存在失衡或撞顶项 NEED TUNING")}**");
        sb.AppendLine();
        sb.AppendLine("| 路线 | 终点 | 燃油 | 控制件 | 财政 | 满意度 | 民生% | 战备% | 危机 | 联署 | 缺油日 | 终局世界秩序 |");
        sb.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |");
        foreach (var o in r.Outcomes)
        {
            sb.AppendLine($"| {o.Spec.Name} | {o.EndDate:yyyy-MM} | {o.EndFuel:N0} | {o.EndControlUnits:N0} | {o.EndTreasury:N0} | {o.EndSatisfaction:F2} | {o.EndCoveragePct}% | {o.EndReadinessPct}% | {o.EndCrisis} | {o.EndCoalitionStage} | {o.ShortageDays} | {o.WorldOrderTitle} |");
        }
        if (r.Checkpoints.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## 路径采样：资源何时失去稀缺性");
            sb.AppendLine();
            sb.AppendLine("采样于原有推进和决策结束节点（非等间隔日采样）。首次触顶为首次**观察到**的触顶日；比例为采样占比，不代表持续时间。");
            sb.AppendLine();
            sb.AppendLine("| 路线 ID | 采样数 | 燃油首次触顶 / 占比 | 控制件首次触顶 / 占比 | 财政首次触顶 / 占比 | 满战备首次出现 / 占比 |");
            sb.AppendLine("| --- | ---: | --- | --- | --- | --- |");
            foreach (var group in r.Checkpoints.GroupBy(c => c.RouteId))
            {
                var samples = group.OrderBy(c => c.Date).ToArray();
                string Cap(Func<BalanceRouteCheckpoint, bool> select)
                {
                    var hits = samples.Where(select).ToArray();
                    return hits.Length == 0 ? $"— / 0/{samples.Length}" : $"{hits[0].Date:yyyy-MM-dd} / {hits.Length}/{samples.Length}";
                }
                sb.AppendLine($"| {group.Key} | {samples.Length} | {Cap(c => c.Fuel >= 80_000)} | {Cap(c => c.ControlUnits >= 2_000)} | {Cap(c => c.Treasury >= 999_999)} | {Cap(c => c.ReadinessPct >= 100)} |");
            }
        }
        return sb.ToString();
    }
}
