using Tide.Sim;

namespace Tide.Tests;

public sealed class TrainUnloadingTests
{
    private static readonly Scenario Base = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static CampaignSession NearCapacity(int space)
    {
        var sc = Base with { Nodes = Base.Nodes.Select(n => n.Id == "A" ? n with { Fuel = Base.Capacity - space } : n).ToArray() };
        sc.Validate();
        var session = new CampaignSession(sc, sc.Select("port-escort"));
        session.StepTo(60);
        return session;
    }

    [Fact]
    public void ManualFarmFuelCountsAgainstTheSameMorningDeadline()
    {
        var s = new CampaignSession(Base, Base.Select("port-escort"));
        s.StepTo(62);
        var cmd = CommandEnvelope.Freight(s.NextRequestId(), "LATE", "S", "A", Cargo.Fuel, 500, priority: 2);
        var f = ForecastEngine.Compare(s, new(1, 5, [cmd]));
        var train = Assert.Single(f.DraftSchedule!.Trains, x => x.Order == "LATE");
        Assert.Equal((65, 66, true, 1), (train.ArrivalDay, train.AvailableDay, train.LateForSowing, train.DelayDays));
        Assert.Equal(62, s.World.Day);
        Assert.DoesNotContain(f.BaselineSchedule!.Trains, x => x.Order == "LATE");
    }

    [Fact]
    public void PartialUnloadDoesNotChargeWholeBatchAsLate()
    {
        var s = NearCapacity(400);
        var t = ForecastEngine.Compare(s, new(1, 7, [])).DraftSchedule!.Trains.First();
        Assert.Equal(new[] { new TrainUnload(63, 400), new TrainUnload(65, 600) }, t.Unloads);
        Assert.Equal((64, 600, 1, 0), (t.AvailableDay, t.LateAmount, t.DelayDays, t.Pending));
        Assert.Null(t.EarliestPendingMorning);
        s.StepTo(65);
        Assert.Equal((400, 1600), (s.World.Sowing!.ReadyBySowing, s.World.Sowing.Late));
    }

    [Fact]
    public void ForecastBoundaryDoesNotInventUnloadingOrBackdateBlockedBatches()
    {
        var s = NearCapacity(0);
        var shortView = ForecastEngine.Compare(s, new(1, 2, [])).DraftSchedule!.Trains.First();
        Assert.Empty(shortView.Unloads);
        Assert.Equal((1000, 64, 0), (shortView.Pending, shortView.EarliestPendingMorning, shortView.LateAmount));
        s.StepTo(64);
        var pending = ForecastEngine.Compare(s, new(2, 0, [])).DraftSchedule!.Trains.First();
        Assert.Empty(pending.Unloads);
        Assert.Equal((1000, 66, 1000), (pending.Pending, pending.EarliestPendingMorning, pending.LateAmount));
        var loaded = ForecastEngine.Compare(s, new(3, 1, [])).DraftSchedule!.Trains.First();
        Assert.Equal(new TrainUnload(65, 1000), Assert.Single(loaded.Unloads));
        Assert.Equal(0, loaded.Pending);
        Assert.Null(loaded.DepartureLoad);
    }

    [Fact]
    public void AFullStoreCannotUseGoodsOnScheduledArrival()
    {
        var s = NearCapacity(0);
        var train = ForecastEngine.Compare(s, new(1, 7, [])).DraftSchedule!.Trains.First();
        s.StepTo(65);
        Assert.Equal(2000, s.World.Sowing!.Late);
        Assert.Equal((63, 66, true), (train.ArrivalDay, train.AvailableDay, train.LateForSowing));
    }
}
