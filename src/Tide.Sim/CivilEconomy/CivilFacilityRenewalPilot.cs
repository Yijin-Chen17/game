using System.Text;

namespace Tide.Sim;

public sealed record CivilFacilityPilotRoute(string Name, CivilFacilityRenewalPolicy Policy,
    int? ProjectPaidDay, CivilFacilityDayResult[] Days, int OrdersCreated, int OrdersRestored,
    int CommittedRepairWaitDays, int LongestCommittedWait);

public sealed record CivilFacilityPilotReport(int HorizonDays, CivilFacilityRenewalState Opening,
    CivilFacilityDefinition[] Definitions, CivilFacilityPilotRoute[] Routes, string[] Errors)
{
    public bool Passed => Errors.Length == 0;
}

/// <summary>
/// A controlled fictional civic district fixture, never attached to GrandCampaignState.
/// Varies authorization and protected money/parts only; same facilities, exogenous input and demand.
/// </summary>
public static class CivilFacilityRenewalPilot
{
    public const int DefaultDays = 90;
    public const int WarehouseCapacity = 90;
    public const int ProjectDueDay = 31;
    public const int ProjectCost = 18;

    public static CivilFacilityRenewalPolicy ReferencePolicy { get; } = new(2, 6, false);

    public static CivilFacilityPilotReport Run(int days = DefaultDays) => RunPolicies(days,
    [
        ("暂停额外检修", new(0, 6, true)),
        ("单槽·普通留量", new(1, 6, false)),
        ("双槽·普通留量", ReferencePolicy),
        ("单槽·工程专款", new(1, 6, true)),
        ("双槽·工程专款", new(2, 6, true)),
        ("双槽·不留量", new(2, 0, false))
    ]);

    // Same scenario and exact state machine as the CLI audit; there is deliberately no session
    // argument and no command write. A UI can rebuild either route from the same opening.
    public static CivilFacilityPilotReport Compare(CivilFacilityRenewalPolicy selected, int days) =>
        RunPolicies(days, [("所选方案", selected), ("固定对照", ReferencePolicy)]);

    private static CivilFacilityPilotReport RunPolicies(int days,
        (string Name, CivilFacilityRenewalPolicy Policy)[] policies)
    {
        if (days is < 1 or > 180) throw new ArgumentOutOfRangeException(nameof(days));
        CivilFacilityDefinition[] definitions =
        [
            new("water-a", "water", 10, 6, 1), new("water-b", "water", 10, 6, 1),
            new("payment-a", "payment", 10, 6, 1), new("payment-b", "payment", 10, 6, 1),
            new("cold-a", "cold", 10, 6, 1), new("cold-b", "cold", 10, 6, 1)
        ];
        var opening = new CivilFacilityRenewalState(0, 30,
        [
            new("water-a", 10), new("water-b", 40), new("payment-a", 20),
            new("payment-b", 50), new("cold-a", 30), new("cold-b", 60)
        ]);
        var routes = new List<CivilFacilityPilotRoute>();
        var errors = new List<string>();
        foreach (var (name, policy) in policies)
        {
            var state = opening;
            var results = new List<CivilFacilityDayResult>();
            int? projectPaidDay = null;
            int created = 0, restored = 0, totalWait = 0, maxWait = 0;
            var lifecycle = new Dictionary<(string Id, int Queued), int?>();
            void Error(int day, string text) => errors.Add($"{name} D{day}：{text}");

            for (int day = 1; day <= days; day++)
            {
                int futureProject = projectPaidDay == null && day < ProjectDueDay ? ProjectCost : 0;
                int due = projectPaidDay == null && day >= ProjectDueDay ? ProjectCost : 0;
                // Same fixture input regardless of choice. Recovery is exogenous and is NOT the
                // result of paying the scheduled engineering bill in this district trial.
                int produced = day is >= 45 and <= 49 ? 0 : day < 31 ? 2 : 4;
                int physicalSlots = day is >= 18 and <= 20 ? 0 : day is >= 45 and <= 49 ? 1 : 2;
                CivilDistrictDemand[] need =
                [
                    new("water", 18, 18, day is >= 55 and <= 57 ? 8 : 18),
                    new("payment", 18, day is >= 16 and <= 18 ? 9 : 18, 18),
                    new("cold", 18, 18, 18)
                ];
                var result = CivilFacilityRenewalEngine.SettleDay(definitions, WarehouseCapacity, state, policy,
                    new(produced, 2, due, futureProject, physicalSlots, need));
                if (result.ProjectPaid > 0)
                {
                    if (projectPaidDay != null || due != ProjectCost || result.ProjectPaid != ProjectCost)
                        Error(day, "工程付款重复或金额不符。");
                    projectPaidDay = day;
                }
                if (result.RepairsStarted > policy.AuthorizedDailyRepairSlots || result.RepairsStarted > physicalSlots ||
                    result.NextState.Day != day || result.TotalDemand != 54 || result.RepairPartsUsed != result.RepairsStarted ||
                    result.Delivered + result.ExternalGap + result.FacilityGap != result.TotalDemand)
                    Error(day, "每日服务、工位、付款或日历门禁不符。");

                foreach (var ev in result.OrderEvents)
                {
                    var key = (ev.FacilityId, ev.QueuedDay);
                    switch (ev.Transition)
                    {
                        case CivilFacilityOrderTransition.Queued:
                            if (ev.QueuedDay != day || !lifecycle.TryAdd(key, null))
                                Error(day, "重复或非当日晚间创建工单。");
                            created++;
                            break;
                        case CivilFacilityOrderTransition.RepairStarted:
                            if (ev.QueuedDay >= day || !lifecycle.TryGetValue(key, out int? paid) || paid != null)
                                Error(day, "不存在、当日新增或已付工单重复维修。");
                            else lifecycle[key] = day;
                            int waited = day - ev.QueuedDay;
                            totalWait += waited;
                            maxWait = Math.Max(maxWait, waited);
                            break;
                        case CivilFacilityOrderTransition.Restored:
                            if (!lifecycle.TryGetValue(key, out int? started) || started != day - 1)
                                Error(day, "未等一个完整维修日就恢复，或工单无付款。");
                            else lifecycle.Remove(key);
                            restored++;
                            break;
                    }
                }

                // Check independent lifecycle receipt vs next state, not just aggregate counts.
                var carriedOrders = result.NextState.Facilities.Where(f => f.Order != null)
                    .ToDictionary(f => (f.Id, f.Order!.QueuedDay), f => f.Order!.RepairDay);
                if (carriedOrders.Count != lifecycle.Count ||
                    lifecycle.Any(pair => !carriedOrders.TryGetValue(pair.Key, out var repairDay) || repairDay != pair.Value))
                    Error(day, "持久工单与独立事件账不一致。");
                results.Add(result);
                state = result.NextState;
            }

            int remaining = state.Facilities.Count(f => f.Order != null);
            if (created - restored != remaining || results.Sum(r => r.RepairPartsUsed) != results.Sum(r => r.RepairsStarted))
                Error(days, "期末工单数量或付款守恒失败。");
            var route = new CivilFacilityPilotRoute(name, policy, projectPaidDay, results.ToArray(), created, restored,
                totalWait, maxWait);
            routes.Add(route);
        }
        var externalGaps = routes.Select(r => r.Days.Sum(d => d.ExternalGap)).Distinct().Count();
        if (externalGaps != 1) errors.Add("同一外部人员/供电限制的各路线缺口不一致。");
        return new(days, opening, definitions, routes.ToArray(), errors.ToArray());
    }

    public static string FormatMarkdown(CivilFacilityPilotReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 民用设施检修试点：真实服务量与资源/工位选择");
        sb.AppendLine($"\n独立虚构示范区，观察 {r.HorizonDays} 日。三类社区服务（供水、支付、冷链），各2处设施，正常每天每处最多10虚拟服务组单位；额定满载寿命6日，检修耗1虚构件，占1完整日工位，次日晨才恢复。按实际服务量累积磨损，空闲不扣寿命；同区服务不得超过实际需求/人员/电力支持/可用设施。上述为试验参数，不代表现实设备或长局正式价格。");
        sb.AppendLine("同一开局库存30、仓容90，六设施剩余服务量10/40/20/50/30/60。每日刚性需求2，D1–30自产2、D31起4（外生恢复，不是工程付款的收益），D45–49自产0；D18–20合格工位0、D45–49工位1，其余2。三区需求各18，支付区D16–18人员支持9，供水区D55–57供电支持8。预定D31晨工程付款18、晨库存不足则次晨重试；工程收益未在本地试点模拟。基础留量只约束额外检修，可另为已知项目付款专门保留。");
        sb.AppendLine("完整工单仅在实际服务耗尽时晚间创建，次晨最早按FIFO开始；消耗真实库存与有限工位后下个晨间返回服务。外部人员/供电缺口与设施缺口分开计算，不额外虚构满意度或收入。政策只影响授权检修上限、基础留量与专款；不把结果直接应用于现有长局的合计需求，不对路线做加权排名。");
        sb.AppendLine($"\n工单生命周期、守恒、同日服务门禁：**{(r.Passed ? "PASS" : "FAIL")}**");
        foreach (string error in r.Errors) sb.AppendLine($"- {error}");
        sb.AppendLine("\n|方案|授权/日|基础留量|工程专款|实际项目付款日|请求服务|实际服务|外部缺口|设施缺口|实际维修/已恢复|待修/维修中|平均维修等待日|最长已修等待/末待修年龄|耗件|刚性缺件|末库存|");
        sb.AppendLine("|---|---:|---:|---|---|---:|---:|---:|---:|---|---|---:|---|---:|---:|---:|");
        foreach (var route in r.Routes)
        {
            var last = route.Days[^1];
            int repairs = route.Days.Sum(d => d.RepairsStarted);
            string paid = route.ProjectPaidDay is int p ? $"D{p}" : "未支付";
            string avg = repairs > 0 ? (route.CommittedRepairWaitDays / (double)repairs).ToString("F2") : "—";
            sb.AppendLine($"|{route.Name}|{route.Policy.AuthorizedDailyRepairSlots}|{route.Policy.BasePartsReserve}|{(route.Policy.EarmarkScheduledProject ? "是" : "否")}|{paid}|{route.Days.Sum(d => d.TotalDemand)}|{route.Days.Sum(d => d.Delivered)}|{route.Days.Sum(d => d.ExternalGap)}|{route.Days.Sum(d => d.FacilityGap)}|{repairs}/{route.OrdersRestored}|{last.PendingOrders}/{last.InRepairOrders}|{avg}|{route.LongestCommittedWait}/{last.LargestPendingAge}|{route.Days.Sum(d => d.RepairPartsUsed)}|{route.Days.Sum(d => d.MandatoryPartsUnmet)}|{last.NextState.PartsStock}|");
        }
        sb.AppendLine("\n### 分区服务与等待（不以总数掩盖局部缺口）");
        sb.AppendLine("服务单位只在本试点内有相同抽象尺度；按区记录原始需求、实际可达、外部限制和设施限制，不以一处多供抵另一处缺额。");
        sb.AppendLine("\n|方案|服务区|总需求|实际服务|外部缺口|设施缺口|首次设施缺口日|设施缺口日数|");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---|---:|");
        foreach (var route in r.Routes)
            foreach (string district in r.Definitions.Select(d => d.DistrictId).Distinct(StringComparer.Ordinal))
            {
                var daily = route.Days.Select(d => (Day: d.NextState.Day,
                    Flow: d.Services.Single(s => s.DistrictId == district))).ToArray();
                string label = district switch { "water" => "供水", "payment" => "支付", "cold" => "冷链", _ => district };
                int first = daily.FirstOrDefault(row => row.Flow.FacilityGap > 0).Day;
                sb.AppendLine($"|{route.Name}|{label}|{daily.Sum(row => row.Flow.Requested)}|{daily.Sum(row => row.Flow.Delivered)}|{daily.Sum(row => row.Flow.ExternalGap)}|{daily.Sum(row => row.Flow.FacilityGap)}|{(first == 0 ? "—" : $"D{first}")}|{daily.Count(row => row.Flow.FacilityGap > 0)}|");
            }
        sb.AppendLine("\n### 同日截面（当天真实服务、状态和资源）");
        sb.AppendLine("槽/件阻塞列为当天旧工单未启动的条件标记，可重叠；当天新工单不能计作当日可修。修、归分别为开始检修和次晨归还（按工单独立事件核查）。");
        sb.AppendLine("\n|方案|日|有效保护金额|实际付款|实际维修/次晨归还|待修/维修中|旧单槽/件不足|实际服务/应求|设施/外部缺口|库存|");
        sb.AppendLine("|---|---:|---:|---:|---|---|---|---|---|---:|");
        int[] checkpoints = new[] { 1, 2, 15, 18, 30, 31, 45, 55, 60, r.HorizonDays }.Distinct().Where(d => d <= r.HorizonDays).Order().ToArray();
        foreach (var route in r.Routes)
            foreach (var d in route.Days.Where(d => checkpoints.Contains(d.NextState.Day)))
                sb.AppendLine($"|{route.Name}|{d.NextState.Day}|{d.EffectiveReserve}|{d.ProjectPaid}|{d.RepairsStarted}/{d.OrderEvents.Count(e => e.Transition == CivilFacilityOrderTransition.Restored)}|{d.PendingOrders}/{d.InRepairOrders}|{d.OlderOrdersWaitingForSlot}/{d.OlderOrdersWaitingForParts}|{d.Delivered}/{d.TotalDemand}|{d.FacilityGap}/{d.ExternalGap}|{d.NextState.PartsStock}|");
        return sb.ToString();
    }
}
