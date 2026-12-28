using Tide.Sim;

namespace Tide.Tests;

public sealed class CivilFacilityRenewalTests
{
    private static readonly CivilFacilityDefinition[] One = [new("a", "district", 10, 2, 1)];
    private static readonly CivilFacilityDefinition[] Two =
    [
        new("a", "district", 10, 2, 1), new("b", "district", 10, 2, 1)
    ];
    private static CivilFacilityDayInput Input(int demand = 10, int staff = 10, int power = 10,
        int produced = 0, int mandatory = 0, int project = 0, int future = 0, int physicalSlots = 2) =>
        new(produced, mandatory, project, future, physicalSlots, [new("district", demand, staff, power)]);

    [Fact]
    public void WornFacilityQueuesInEveningRepairsNextDayAndServesOnlyAfterNextDawn()
    {
        var opening = new CivilFacilityRenewalState(0, 2, [new("a", 10)]);
        var policy = new CivilFacilityRenewalPolicy(1, 0, false);
        var d1 = CivilFacilityRenewalEngine.SettleDay(One, 90, opening, policy, Input());
        Assert.Equal(10, d1.Delivered);
        Assert.Equal(0, d1.RepairsStarted);
        Assert.Equal(1, d1.PendingOrders);
        Assert.Equal(1, d1.NextState.Facilities[0].Order!.QueuedDay);
        Assert.Equal(2, d1.NextState.PartsStock);
        Assert.Equal(10, opening.Facilities[0].RemainingServiceUnits); // no mutation of source state
        Assert.Null(opening.Facilities[0].Order);
        var queue = Assert.Single(d1.OrderEvents);
        Assert.Equal(CivilFacilityOrderTransition.Queued, queue.Transition);

        var d2 = CivilFacilityRenewalEngine.SettleDay(One, 90, d1.NextState, policy, Input());
        Assert.Equal(1, d2.RepairsStarted);
        Assert.Equal(1, d2.RepairPartsUsed);
        Assert.Equal(1, d2.NextState.PartsStock);
        Assert.Equal(0, d2.Delivered); // paid repair still occupies entire day
        Assert.Equal(10, d2.FacilityGap);
        Assert.Equal(1, d2.InRepairOrders);
        Assert.Equal(3, d2.NextState.Facilities[0].Order!.RestoresOn);

        var d3 = CivilFacilityRenewalEngine.SettleDay(One, 90, d2.NextState, policy, Input());
        Assert.Equal(10, d3.Delivered);
        Assert.Equal(0, d3.RepairPartsUsed); // never charge same order twice
        Assert.Equal(1, d3.NextState.PartsStock);
        Assert.Null(d3.NextState.Facilities[0].Order);
        var returned = Assert.Single(d3.OrderEvents);
        Assert.Equal(CivilFacilityOrderTransition.Restored, returned.Transition);
        Assert.Equal(1, returned.QueuedDay);
        Assert.Equal(3, returned.Day);
    }

    [Fact]
    public void ServiceIsMinOfRealConstraintsAndOnlyActualLoadConsumesLife()
    {
        var state = new CivilFacilityRenewalState(0, 0, [new("a", 20), new("b", 20)]);
        var policy = new CivilFacilityRenewalPolicy(2, 0, false);
        var d1 = CivilFacilityRenewalEngine.SettleDay(Two, 90, state, policy,
            Input(demand: 18, staff: 15, power: 12));
        Assert.Equal(12, d1.Delivered);
        Assert.Equal(6, d1.ExternalGap);
        Assert.Equal(0, d1.FacilityGap);
        Assert.Equal(new[] {10, 18}, d1.NextState.Facilities.Select(f => f.RemainingServiceUnits));
        var d2 = CivilFacilityRenewalEngine.SettleDay(Two, 90, d1.NextState, policy,
            Input(demand: 18, staff: 15, power: 0));
        Assert.Equal(0, d2.Delivered);
        Assert.Equal(18, d2.ExternalGap);
        Assert.Equal(0, d2.FacilityGap);
        Assert.Equal(new[] {10, 18}, d2.NextState.Facilities.Select(f => f.RemainingServiceUnits));
    }

    [Fact]
    public void OldestOrdersCannotExceedRealSlotsAndZeroSlotDayDoesNotConsumeParts()
    {
        var state = new CivilFacilityRenewalState(1, 2,
            [new("a", 0, new CivilFacilityOrder(1)), new("b", 0, new CivilFacilityOrder(0))]);
        var policy = new CivilFacilityRenewalPolicy(2, 0, false);
        var d2 = CivilFacilityRenewalEngine.SettleDay(Two, 90, state, policy,
            Input(demand: 18, staff: 18, power: 18, physicalSlots: 1));
        Assert.Equal(1, d2.RepairsStarted);
        Assert.Equal("b", Assert.Single(d2.OrderEvents).FacilityId); // older, not lower ID
        Assert.Equal(1, d2.OlderOrdersWaitingForSlot);
        Assert.Equal(0, d2.Delivered);
        Assert.Equal(1, d2.NextState.PartsStock);
        var d3 = CivilFacilityRenewalEngine.SettleDay(Two, 90, d2.NextState, policy,
            Input(demand: 18, staff: 18, power: 18, physicalSlots: 0));
        Assert.Equal(10, d3.Delivered);
        Assert.Equal(8, d3.FacilityGap);
        Assert.Equal(0, d3.RepairPartsUsed);
        Assert.Equal(1, d3.PendingOrders);
        Assert.Equal(1, d3.NextState.PartsStock);
    }

    [Fact]
    public void OptionalPartsAndProjectEarmarkAreSeparateAndMorningBillIsNotFundedRetroactively()
    {
        var state = new CivilFacilityRenewalState(0, 4, [new("a", 0, new CivilFacilityOrder(0))]);
        var regular = CivilFacilityRenewalEngine.SettleDay(One, 90, state,
            new(1, 2, false), Input(future: 3));
        Assert.Equal(1, regular.RepairsStarted);
        Assert.Equal(3, regular.NextState.PartsStock);
        var protectedProject = CivilFacilityRenewalEngine.SettleDay(One, 90, state,
            new(1, 2, true), Input(future: 3));
        Assert.Equal(0, protectedProject.RepairsStarted);
        Assert.Equal(1, protectedProject.OlderOrdersWaitingForParts);
        Assert.Equal(5, protectedProject.EffectiveReserve);
        Assert.Equal(4, protectedProject.NextState.PartsStock);
        var d1 = CivilFacilityRenewalEngine.SettleDay(One, 90, state,
            new(0, 0, true), Input(project: 6, produced: 4));
        Assert.Equal(0, d1.ProjectPaid);
        Assert.Equal(8, d1.NextState.PartsStock);
        var d2 = CivilFacilityRenewalEngine.SettleDay(One, 90, d1.NextState,
            new(0, 0, true), Input(project: 6));
        Assert.Equal(6, d2.ProjectPaid);
        Assert.Equal(2, d2.NextState.PartsStock);
    }

    [Fact]
    public void MandatoryDemandCanCrossReserveButPartialRepairIsNotStarted()
    {
        CivilFacilityDefinition[] costly = [new("a", "district", 10, 2, 2)];
        var state = new CivilFacilityRenewalState(0, 1, [new("a", 0, new CivilFacilityOrder(0))]);
        var d1 = CivilFacilityRenewalEngine.SettleDay(costly, 90, state, new(1, 0, false), Input());
        Assert.Equal(0, d1.RepairsStarted);
        Assert.Equal(0, d1.RepairPartsUsed);
        Assert.Equal(1, d1.OlderOrdersWaitingForParts);
        Assert.Equal(1, d1.NextState.PartsStock);
        var d2 = CivilFacilityRenewalEngine.SettleDay(costly, 90, state, new(1, 5, true), Input(mandatory: 2));
        Assert.Equal(1, d2.MandatoryPartsUsed);
        Assert.Equal(1, d2.MandatoryPartsUnmet);
        Assert.Equal(0, d2.RepairsStarted);
        Assert.Equal(0, d2.NextState.PartsStock);
    }

    [Fact]
    public void WarehouseCapsOnlyRemainderAfterActualAuthorizedUsesAndRejectsCorruptFacilityState()
    {
        var state = new CivilFacilityRenewalState(0, 90, [new("a", 0, new CivilFacilityOrder(0))]);
        var result = CivilFacilityRenewalEngine.SettleDay(One, 90, state, new(1, 0, false),
            Input(produced: 4, mandatory: 1));
        Assert.Equal(1, result.RepairPartsUsed);
        Assert.Equal(2, result.Overflow);
        Assert.Equal(90, result.NextState.PartsStock);
        Assert.Throws<ArgumentException>(() => CivilFacilityRenewalEngine.SettleDay(One, 90,
            state with { Facilities = [new("a", 0)] }, new(1, 0, false), Input()));
        Assert.Throws<ArgumentException>(() => CivilFacilityRenewalEngine.SettleDay(One, 90,
            state, new(1, 0, false), Input(demand: -1)));
    }

    [Fact]
    public void SnapshotRetainsUnfinishedWorkOrderAndDoesNotChargeAgainOnNextDay()
    {
        var opening = new CivilFacilityRenewalState(0, 2, [new("a", 0, new CivilFacilityOrder(0))]);
        var policy = new CivilFacilityRenewalPolicy(1, 0, false);
        var paid = CivilFacilityRenewalEngine.SettleDay(One, 90, opening, policy, Input());
        Assert.Equal(1, paid.RepairPartsUsed);
        string json = System.Text.Json.JsonSerializer.Serialize(paid.NextState);
        var decoded = System.Text.Json.JsonSerializer.Deserialize<CivilFacilityRenewalState>(json)!;
        var expected = CivilFacilityRenewalEngine.SettleDay(One, 90, paid.NextState, policy, Input());
        var resumed = CivilFacilityRenewalEngine.SettleDay(One, 90, decoded, policy, Input());
        Assert.Equal(expected.NextState.Day, resumed.NextState.Day);
        Assert.Equal(expected.NextState.PartsStock, resumed.NextState.PartsStock);
        Assert.Equal(expected.NextState.Facilities, resumed.NextState.Facilities);
        Assert.Equal(expected.OrderEvents, resumed.OrderEvents);
        Assert.Equal(0, resumed.RepairPartsUsed);
        Assert.Equal(10, resumed.Delivered);
    }

    [Fact]
    public void InteractiveComparisonUsesSameFixtureAndSupportsUnlistedPolicyCombinations()
    {
        var defaultSelected = new CivilFacilityRenewalPolicy(2, 6, true);
        var comparison = CivilFacilityRenewalPilot.Compare(defaultSelected, 90);
        var all = CivilFacilityRenewalPilot.Run(90);
        Assert.True(comparison.Passed);
        Assert.Equal(2, comparison.Routes.Length);
        var selected = comparison.Routes[0];
        var reference = comparison.Routes[1];
        Assert.Equal(defaultSelected, selected.Policy);
        Assert.Equal(CivilFacilityRenewalPilot.ReferencePolicy, reference.Policy);
        Assert.Equal(all.Routes.Single(r => r.Policy == defaultSelected).Days.Select(x => x.Delivered),
            selected.Days.Select(x => x.Delivered));
        Assert.Equal(all.Routes.Single(r => r.Policy == CivilFacilityRenewalPilot.ReferencePolicy).Days.Select(x => x.Delivered),
            reference.Days.Select(x => x.Delivered));
        var arbitrary = CivilFacilityRenewalPilot.Compare(new(1, 0, true), 7);
        Assert.True(arbitrary.Passed);
        Assert.All(arbitrary.Routes, r => { Assert.Equal(7, r.Days.Length); Assert.Null(r.ProjectPaidDay); });
        Assert.Equal(comparison.Opening.PartsStock, arbitrary.Opening.PartsStock);
        Assert.Equal(comparison.Opening.Facilities, arbitrary.Opening.Facilities);
    }

    [Fact]
    public void PilotSeparatesRealServiceTradeoffFromScheduledProjectAndMandatoryShortage()
    {
        var report = CivilFacilityRenewalPilot.Run(90);
        Assert.True(report.Passed, string.Join("\n", report.Errors));
        Assert.Equal(6, report.Routes.Length);
        foreach (var route in report.Routes)
        {
            Assert.Equal(90, route.Days.Length);
            Assert.Equal(4860, route.Days.Sum(d => d.TotalDemand));
            Assert.Equal(57, route.Days.Sum(d => d.ExternalGap)); // staffing/power fixture identical
            Assert.Equal(18, route.Days.Sum(d => d.ProjectPaid));
            Assert.Equal(route.Days[^1].NextState.PartsStock,
                report.Opening.PartsStock + route.Days.Sum(d => d.ProducedParts - d.ProjectPaid -
                    d.MandatoryPartsUsed - d.RepairPartsUsed - d.Overflow));
            Assert.Equal(route.OrdersCreated - route.OrdersRestored,
                route.Days[^1].PendingOrders + route.Days[^1].InRepairOrders);
        }
        var paused = report.Routes.Single(r => r.Policy.AuthorizedDailyRepairSlots == 0);
        var ordinary = report.Routes.Single(r => r.Policy == new CivilFacilityRenewalPolicy(2, 6, false));
        var earmarked = report.Routes.Single(r => r.Policy == new CivilFacilityRenewalPolicy(2, 6, true));
        var noReserve = report.Routes.Single(r => r.Policy.BasePartsReserve == 0);
        Assert.Equal(210, paused.Days.Sum(d => d.Delivered));
        Assert.Equal(0, paused.Days.Sum(d => d.RepairPartsUsed));
        Assert.Equal(31, earmarked.ProjectPaidDay);
        Assert.Equal(39, ordinary.ProjectPaidDay);
        Assert.True(ordinary.Days.Sum(d => d.Delivered) > earmarked.Days.Sum(d => d.Delivered));
        Assert.Equal(0, earmarked.Days.Sum(d => d.MandatoryPartsUnmet));
        Assert.True(noReserve.Days.Sum(d => d.MandatoryPartsUnmet) > 0);
        Assert.All(report.Routes, r =>
            Assert.All(r.Days.Where(d => d.NextState.Day is >= 18 and <= 20), d => Assert.Equal(0, d.RepairsStarted)));
    }
}
