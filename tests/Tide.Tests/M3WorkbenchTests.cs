using Tide.Sim;

namespace Tide.Tests;

public class M3WorkbenchTests
{
    private static Scenario Load() => Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Theory]
    [InlineData(4, null)]
    [InlineData(5, -4)]
    [InlineData(30, -4)]
    public void DispatchSeparatesUnsettledSowingFromActualPenalty(int days, int? expected)
    {
        var s = Load();
        var live = new CampaignSession(s, s.Select("port-escort"));
        live.StepTo(60);
        var cmp = ForecastEngine.Compare(live, new(1, days, [CommandEnvelope.Sowing(new(1, "draft", 1), null, false, 1000)]));
        Assert.Equal((decimal?)expected, cmp.SowingSatisfactionDelta(s.Rules));
        if (expected is null) return;
        var alternative = new CampaignSession(s, s.Select("grain-first"));
        alternative.StepTo(64);
        live.StepTo(64);
        var baseline = live.Step();
        var grain = alternative.Step();
        Assert.Equal((2000, 1000), (baseline.Planted, grain.Planted));
        Assert.Equal(grain.Satisfaction - baseline.Satisfaction, cmp.SowingSatisfactionDelta(s.Rules));
    }

    [Fact]
    public void TwoOilTrainsTimetableMatchesExactGdd09Dates()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));
        session.StepTo(60);

        var cmp = ForecastEngine.Compare(session, new ForecastRequest(
            1, 30, [CommandEnvelope.Sowing(new(1, "draft", 1), null, false, 1000)], "加运粮对比"));

        // Baseline: two direct trains (Day 61 -> 63 night -> 64 morning; Day 62 -> 64 night -> 65 morning)
        var baseTrains = cmp.BaselineSchedule!.Trains.Where(t => t.Order == "AG-01").ToArray();
        Assert.Equal(2, baseTrains.Length);
        Assert.Equal((61, 63, 64, false, 0),
            (baseTrains[0].DepartedDay, baseTrains[0].ArrivalDay, baseTrains[0].AvailableDay, baseTrains[0].LateForSowing, baseTrains[0].DelayDays));
        Assert.Equal((62, 64, 65, false, 0),
            (baseTrains[1].DepartedDay, baseTrains[1].ArrivalDay, baseTrains[1].AvailableDay, baseTrains[1].LateForSowing, baseTrains[1].DelayDays));

        // Baseline Day 61 SA shared track load: 60 grain + 1000 fuel = 1060 / 1060
        var baseLoad61 = cmp.BaselineSchedule.PeakTrackLoads.Single(l => l.Day == 61 && l.RouteId == "SA");
        Assert.Equal((60, 1000, 1060, 1060), (baseLoad61.GrainLoad, baseLoad61.FuelLoad, baseLoad61.TotalLoad, baseLoad61.Capacity));

        // Draft (ExtraGrain=1000): Day 61 SA saturated by 1060 grain; Train 02 arrives Day 65 night -> available Day 66 morning (1 day late!)
        var draftLoad61 = cmp.DraftSchedule!.PeakTrackLoads.Single(l => l.Day == 61 && l.RouteId == "SA");
        Assert.Equal((1060, 0, 1060), (draftLoad61.GrainLoad, draftLoad61.FuelLoad, draftLoad61.TotalLoad));

        var draftTrains = cmp.DraftSchedule.Trains.Where(t => t.Order == "AG-01").ToArray();
        Assert.Equal(2, draftTrains.Length);
        Assert.Equal((62, 64, 65, false, 0),
            (draftTrains[0].DepartedDay, draftTrains[0].ArrivalDay, draftTrains[0].AvailableDay, draftTrains[0].LateForSowing, draftTrains[0].DelayDays));
        Assert.Equal((63, 65, 66, true, 1),
            (draftTrains[1].DepartedDay, draftTrains[1].ArrivalDay, draftTrains[1].AvailableDay, draftTrains[1].LateForSowing, draftTrains[1].DelayDays));
        Assert.False(cmp.DraftSchedule.HasReserveConflict);
    }

    [Fact]
    public void EachTrainOwnsItsDepartureLoadRatherThanThePeakDay()
    {
        var sc = Load();
        var s = new CampaignSession(sc, sc.Select("port-escort"));
        s.StepTo(60);
        var cmp = ForecastEngine.Compare(s, new(1, 7, [CommandEnvelope.Sowing(new(1, "draft", 1), null, false, 1000)]));
        var trains = cmp.DraftSchedule!.Trains;
        var grain = Assert.Single(trains, t => t.Order == "EXTRA");
        Assert.Equal(0, grain.OppositeGrain);
        Assert.Equal((61, 1060, 0), (grain.DepartedDay, grain.DepartureLoad!.GrainLoad, grain.DepartureLoad.FuelLoad));
        foreach (var t in trains.Where(t => t.Order == "AG-01"))
        {
            Assert.Equal(60, t.OppositeGrain);
            Assert.Equal((t.DepartedDay, "SA", 1060, 1060), (t.DepartureLoad!.Day, t.DepartureLoad.RouteId,
                t.DepartureLoad.TotalLoad, t.DepartureLoad.Capacity));
        }
    }

    [Fact]
    public void InTransitShipmentNeverBorrowsTheNextTrainsDepartureRecords()
    {
        var sc = Load();
        var s = new CampaignSession(sc, sc.Select("port-escort"));
        s.StepTo(61);
        var forecast = ForecastEngine.Compare(s, new(1, 7, []));
        var trains = forecast.DraftSchedule!.Trains.Where(t => t.Order == "AG-01").ToArray();
        Assert.Null(trains[0].DepartureLoad);
        Assert.Null(trains[0].OppositeGrain);
        Assert.Equal(62, trains[1].DepartureLoad!.Day);
    }

    [Fact]
    public void RailEscortDetectsReserveConflictAndAllowsComparingReducedReserve()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("rail-escort"));
        session.StepTo(60);

        // Baseline keeps full 2,000 reserve on Day 61 -> triggers 66-unit traffic shortage while holding reserve (GDD 09 §6.3)
        // Draft reduces reserve to 1,000 -> eliminates Day 61 traffic shortage!
        var cmp = ForecastEngine.Compare(session, new ForecastRequest(
            2, 30, [CommandEnvelope.Sowing(new(1, "draft", 1), 1000, false, 0)], "减预留保交通"));

        Assert.True(cmp.BaselineSchedule!.HasReserveConflict);
        Assert.Equal(61, cmp.BaselineSchedule.ReserveConflictDay);
        Assert.Equal(66, cmp.BaselineSchedule.ReserveConflictShortage);
        Assert.Equal(new TrafficFuelCheck(61, 2000, 40, 106), cmp.BaselineSchedule.FirstConflict);
        Assert.Equal(new TrafficFuelCheck(61, 1000, 1040, 106), cmp.DraftSchedule!.OnReserveDay);
        Assert.Equal(2040, cmp.BaselineSchedule.FirstConflict!.Value.Total);
        Assert.Equal(0, cmp.DraftSchedule.OnReserveDay!.Value.Gap);
        var actual = session.Step();
        Assert.Equal(66, actual.FuelGap);
        Assert.Equal(1000, actual.At("S").Held); // One train departed after traffic had already run short.

        Assert.False(cmp.DraftSchedule!.HasReserveConflict);
        Assert.True(cmp.Draft.TotalFuelGap < cmp.Baseline.TotalFuelGap);
    }

    [Theory]
    [InlineData(59, 1, false)]
    [InlineData(60, 1, true)]
    [InlineData(61, 7, false)]
    public void ReserveDayFiguresAreOnlyShownWhenActuallyObserved(int day, int days, bool included)
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));
        session.StepTo(day);
        var f = ForecastEngine.Compare(session, new(1, days, []));
        Assert.Equal(included, f.DraftSchedule!.OnReserveDay.HasValue);
        Assert.Null(f.DraftSchedule.FirstConflict);
        if (included) Assert.Equal(2000, f.DraftSchedule.OnReserveDay!.Value.Held);
    }

    [Fact]
    public void ClosedMainTrackShowsInTrackLoadAndBlocksLockedSowingTrains()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));
        session.StepTo(60);

        var closeCmd = CommandEnvelope.Policy(new(1, "draft", 1), new DayPolicy(Closed: ["SA"]));
        var cmp = ForecastEngine.Compare(session, new ForecastRequest(3, 10, [closeCmd], "封闭主干测试"));

        var sa61 = cmp.DraftSchedule!.PeakTrackLoads.Single(l => l.Day == 61 && l.RouteId == "SA");
        Assert.True(sa61.Closed);
        Assert.Equal(0, sa61.TotalLoad);
        Assert.DoesNotContain(cmp.DraftSchedule.Trains, t => t.Order == "AG-01");
        Assert.Equal(0, cmp.Draft.SowingPercent);
    }

    [Fact]
    public void ViaFactoryRouteMarksIntermediateTransferLegs()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));
        session.StepTo(60);

        var viaCmd = CommandEnvelope.Sowing(new(1, "draft", 1), 200, true, 0);
        var cmp = ForecastEngine.Compare(session, new ForecastRequest(4, 10, [viaCmd], "经厂转运"));

        var agTrains = cmp.DraftSchedule!.Trains.Where(t => t.Order == "AG-01").ToArray();
        Assert.Equal(2, agTrains.Length);
        Assert.True(agTrains[0].IsTransferLeg);
        Assert.NotEqual(agTrains[0].DepartureLoad!.RouteId, agTrains[1].DepartureLoad!.RouteId);
        Assert.Equal(agTrains[1].DepartedDay, agTrains[1].DepartureLoad!.Day);
        Assert.Equal(("S", "F", 61, 62, 63), (agTrains[0].From, agTrains[0].To, agTrains[0].DepartedDay, agTrains[0].ArrivalDay, agTrains[0].AvailableDay));
        Assert.False(agTrains[1].IsTransferLeg);
        Assert.Equal(("F", "A", 63, 64, 65), (agTrains[1].From, agTrains[1].To, agTrains[1].DepartedDay, agTrains[1].ArrivalDay, agTrains[1].AvailableDay));
    }
}
