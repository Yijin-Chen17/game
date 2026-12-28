namespace Tide.Sim;

/// <summary>Fictional local civic service units; not real equipment, staffing or maintenance specifications.</summary>
public sealed record CivilFacilityDefinition(string Id, string DistrictId, int DailyCapacity, int FullLoadLifeDays, int PartsPerRepair)
{
    public int MaximumServiceUnits => checked(DailyCapacity * FullLoadLifeDays);
}

public sealed record CivilFacilityOrder(int QueuedDay, int? RepairDay = null)
{
    public int? RestoresOn => RepairDay + 1;
}

public sealed record CivilFacilityStatus(string Id, int RemainingServiceUnits, CivilFacilityOrder? Order = null);

/// <summary>Close-of-day state. An order paid today remains out of service until the next morning.</summary>
public sealed record CivilFacilityRenewalState(int Day, int PartsStock, CivilFacilityStatus[] Facilities);

public sealed record CivilFacilityRenewalPolicy(int AuthorizedDailyRepairSlots, int BasePartsReserve, bool EarmarkScheduledProject);

/// <summary>Service limits are already in common abstract household-service units, not physical energy or staffing quantities.</summary>
public sealed record CivilDistrictDemand(string DistrictId, int Requested, int StaffSupported, int PowerSupported);

public sealed record CivilFacilityDayInput(
    int PartsProduced, int MandatoryPartsDemand, int ProjectPaymentDue, int FutureProjectReserve,
    int PhysicalRepairSlots, CivilDistrictDemand[] Districts);

public sealed record CivilDistrictService(
    string DistrictId, int Requested, int ExternallyFeasible, int Delivered, int ExternalGap, int FacilityGap);

public enum CivilFacilityOrderTransition { Queued, RepairStarted, Restored }

public sealed record CivilFacilityOrderEvent(string FacilityId, int QueuedDay, int Day, CivilFacilityOrderTransition Transition);

public sealed record CivilFacilityDayResult(
    CivilFacilityRenewalState NextState,
    int OpeningStock, int ProducedParts, int ProjectPaymentDue, int ProjectPaid, int MandatoryPartsUsed, int MandatoryPartsUnmet,
    int EffectiveReserve, int EffectiveSlots, int RepairsStarted, int RepairPartsUsed, int OlderOrdersWaitingForSlot,
    int OlderOrdersWaitingForParts, int Overflow, int PendingOrders, int InRepairOrders,
    int LargestPendingAge, CivilDistrictService[] Services, CivilFacilityOrderEvent[] OrderEvents)
{
    public int TotalDemand => Services.Sum(x => x.Requested);
    public int Delivered => Services.Sum(x => x.Delivered);
    public int ExternalGap => Services.Sum(x => x.ExternalGap);
    public int FacilityGap => Services.Sum(x => x.FacilityGap);
}

/// <summary>
/// Standalone pure municipal renewal state machine. GDD 04's load-dependent wear and next-morning
/// repair return, GDD 07's actual minimum-of-constraints service concept. All quantities here are
/// test-game units, independent of existing campaign's already-aggregated consumption and M score.
/// </summary>
public static class CivilFacilityRenewalEngine
{
    public static CivilFacilityDayResult SettleDay(
        IReadOnlyList<CivilFacilityDefinition> definitions, int warehouseCapacity, CivilFacilityRenewalState state,
        CivilFacilityRenewalPolicy policy, CivilFacilityDayInput input)
    {
        Validate(definitions, warehouseCapacity, state, policy, input);
        int day = checked(state.Day + 1);
        var defs = definitions.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var facilities = state.Facilities.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var events = new List<CivilFacilityOrderEvent>();

        // Dawn: yesterday's paid work order now restores usable units. No earlier availability.
        foreach (var facility in facilities.Values.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray())
            if (facility.Order is { RepairDay: int repairDay } order && repairDay + 1 == day)
            {
                facilities[facility.Id] = facility with
                {
                    RemainingServiceUnits = defs[facility.Id].MaximumServiceUnits,
                    Order = null
                };
                events.Add(new(facility.Id, order.QueuedDay, day, CivilFacilityOrderTransition.Restored));
            }

        // Morning project must have already arrived at the warehouse. Today's new output cannot
        // retroactively pay it. Authorized mandatory living service can draw the base reserve.
        int opening = state.PartsStock;
        int projectPaid = opening >= input.ProjectPaymentDue ? input.ProjectPaymentDue : 0;
        int stock = checked(opening - projectPaid + input.PartsProduced);
        int mandatoryUsed = Math.Min(stock, input.MandatoryPartsDemand);
        stock -= mandatoryUsed;

        // Separate optional reserve and known project reservation. Optional renewal never spends
        // either protected amount, but the morning project and mandatory demand remain real.
        int hold = checked(policy.BasePartsReserve + (policy.EarmarkScheduledProject
            ? input.FutureProjectReserve + input.ProjectPaymentDue - projectPaid : 0));
        int slots = Math.Min(policy.AuthorizedDailyRepairSlots, input.PhysicalRepairSlots);
        int repairs = 0, repairParts = 0;
        CivilFacilityStatus[] readyQueue = facilities.Values
            .Where(x => x.Order is { RepairDay: null } o && o.QueuedDay < day)
            .OrderBy(x => x.Order!.QueuedDay).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
        foreach (var facility in readyQueue)
        {
            if (repairs >= slots) break;
            int cost = defs[facility.Id].PartsPerRepair;
            if (stock - hold < cost) break; // strict oldest-first; don't jump ahead of a waiting order
            stock -= cost;
            repairParts += cost;
            repairs++;
            facilities[facility.Id] = facility with { Order = facility.Order! with { RepairDay = day } };
            events.Add(new(facility.Id, facility.Order!.QueuedDay, day, CivilFacilityOrderTransition.RepairStarted));
        }
        var olderWaiting = readyQueue.Where(x => facilities[x.Id].Order is { RepairDay: null }).ToArray();
        int slotBlocked = repairs >= slots ? olderWaiting.Length : 0;
        int partsBlocked = olderWaiting.Count(x => stock - hold < defs[x.Id].PartsPerRepair);
        int overflow = Math.Max(0, stock - warehouseCapacity);
        stock -= overflow;

        // Daily service is separately bounded by demand, staff/power and genuinely operable
        // facilities. Wear accrues from actual service, not merely existence or the passage of a day.
        var services = new List<CivilDistrictService>();
        foreach (var district in input.Districts.OrderBy(x => x.DistrictId, StringComparer.Ordinal))
        {
            int feasible = Math.Min(district.Requested, Math.Min(district.StaffSupported, district.PowerSupported));
            int remaining = feasible;
            var operable = facilities.Values.Where(x => defs[x.Id].DistrictId == district.DistrictId &&
                x.Order == null && x.RemainingServiceUnits > 0)
                .OrderBy(x => x.RemainingServiceUnits).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
            foreach (var facility in operable)
            {
                if (remaining == 0) break;
                int units = Math.Min(remaining, Math.Min(defs[facility.Id].DailyCapacity, facility.RemainingServiceUnits));
                if (units == 0) continue;
                remaining -= units;
                int lifeLeft = facility.RemainingServiceUnits - units;
                if (lifeLeft == 0)
                {
                    facilities[facility.Id] = facility with { RemainingServiceUnits = 0, Order = new CivilFacilityOrder(day) };
                    // This evening's order can only join tomorrow's repair queue.
                    events.Add(new(facility.Id, day, day, CivilFacilityOrderTransition.Queued));
                }
                else facilities[facility.Id] = facility with { RemainingServiceUnits = lifeLeft };
            }
            services.Add(new(district.DistrictId, district.Requested, feasible, feasible - remaining,
                district.Requested - feasible, remaining));
        }

        var next = new CivilFacilityRenewalState(day, stock,
            definitions.Select(d => facilities[d.Id]).ToArray());
        int pending = next.Facilities.Count(x => x.Order is { RepairDay: null });
        int inRepair = next.Facilities.Count(x => x.Order is { RepairDay: not null });
        int largestAge = next.Facilities.Where(x => x.Order is { RepairDay: null })
            .Select(x => day - x.Order!.QueuedDay).DefaultIfEmpty(0).Max();
        ValidateState(definitions, warehouseCapacity, next);
        if (stock != opening - projectPaid + input.PartsProduced - mandatoryUsed - repairParts - overflow ||
            repairs != inRepair || repairs > slots ||
            services.Any(x => x.Requested != x.Delivered + x.ExternalGap + x.FacilityGap))
            throw new InvalidOperationException("市政试点日账守恒或服务、工位上限未满足。");

        return new(next, opening, input.PartsProduced, input.ProjectPaymentDue, projectPaid, mandatoryUsed,
            input.MandatoryPartsDemand - mandatoryUsed, hold, slots, repairs, repairParts, slotBlocked,
            partsBlocked, overflow, pending, inRepair, largestAge, services.ToArray(), events.ToArray());
    }

    private static void Validate(IReadOnlyList<CivilFacilityDefinition> defs, int cap, CivilFacilityRenewalState state,
        CivilFacilityRenewalPolicy policy, CivilFacilityDayInput input)
    {
        ValidateState(defs, cap, state);
        if (policy.AuthorizedDailyRepairSlots < 0 || policy.BasePartsReserve < 0 || policy.BasePartsReserve > cap ||
            input.PartsProduced < 0 || input.MandatoryPartsDemand < 0 || input.ProjectPaymentDue < 0 ||
            input.FutureProjectReserve < 0 || input.PhysicalRepairSlots < 0)
            throw new ArgumentException("市政试点投入、储备、付款和槽位须非负，基础留量不得超仓容。");
        var districts = defs.Select(d => d.DistrictId).Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        if (input.Districts.Length != districts.Count || input.Districts.Select(d => d.DistrictId).Distinct().Count() != districts.Count ||
            input.Districts.Any(d => !districts.Contains(d.DistrictId) || d.Requested < 0 || d.StaffSupported < 0 || d.PowerSupported < 0))
            throw new ArgumentException("各市政分区必须有且仅有一个有效需求/能力输入。");
    }

    private static void ValidateState(IReadOnlyList<CivilFacilityDefinition> defs, int cap, CivilFacilityRenewalState state)
    {
        if (cap <= 0 || state.Day < 0 || state.PartsStock < 0 || state.PartsStock > cap ||
            defs.Count == 0 || defs.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() != defs.Count ||
            defs.Any(d => string.IsNullOrWhiteSpace(d.Id) || string.IsNullOrWhiteSpace(d.DistrictId) ||
                d.DailyCapacity <= 0 || d.FullLoadLifeDays <= 0 || d.PartsPerRepair <= 0))
            throw new ArgumentException("市政设施定义或库存状态无效。");
        var byId = defs.ToDictionary(x => x.Id, StringComparer.Ordinal);
        if (state.Facilities.Length != defs.Count || state.Facilities.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != defs.Count)
            throw new ArgumentException("不能重复或丢失设施身份。");
        foreach (var facility in state.Facilities)
        {
            if (!byId.TryGetValue(facility.Id, out var def) ||
                facility.RemainingServiceUnits < 0 || facility.RemainingServiceUnits > def.MaximumServiceUnits ||
                (facility.RemainingServiceUnits == 0) != (facility.Order != null))
                throw new ArgumentException("设施服务寿命与工单状态不一致。");
            if (facility.Order is { } order && (order.QueuedDay < 0 || order.QueuedDay > state.Day ||
                order.RepairDay is int paid && (paid <= order.QueuedDay || paid != state.Day)))
                throw new ArgumentException("工单时间非法或已付款工单没有次晨恢复。");
        }
    }
}
