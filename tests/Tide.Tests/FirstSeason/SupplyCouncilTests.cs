using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class SupplyCouncilTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static CampaignSession Blackout(int start = 0)
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(start);
        s.Submit(CommandEnvelope.Policy(s.NextRequestId(), new(Power: 0)), s.CurrentRevision);
        return s;
    }

    [Fact]
    public void ExactlySixtyDoesNotTriggerAndSixthDayDoesNotStealScheduledDecision()
    {
        var s = Blackout();
        s.StepTo(5);
        Assert.Equal(60m, s.World.Satisfaction);
        Assert.Null(s.World.Council);
        Assert.Null(ScenarioEvents.GetPendingDecision(s));
        s.Step();
        var ev = ScenarioEvents.GetPendingDecision(s)!;
        Assert.Equal("evt_supply_council_6", ev.Id);
        Assert.Contains("民用缺 80 电", ev.Body);
        Assert.False(ev.AdvancesDayOnConfirm);
        Assert.All(ev.Options, op => Assert.Null(op.Command));
        s.MarkEventIdResolved(ev.Id);
        Assert.Equal("evt_visit", ScenarioEvents.GetPendingDecision(s)!.Id);
        Assert.Equal(57m, s.World.Satisfaction);
        Assert.Equal(6, s.World.Day);
        Assert.Single(s.CommandLog);
    }

    [Fact]
    public void ReloadedAcknowledgmentPersistsAndNoNewMeetingWhileBelowThreshold()
    {
        var s = Blackout();
        s.StepTo(6);
        var ev = ScenarioEvents.GetPendingDecision(s)!;
        s.MarkEventIdResolved(ev.Id);
        var json = JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var loaded = CampaignSession.FromSessionSnapshot(Sc, JsonSerializer.Deserialize<SessionSnapshot>(json, Scenario.JsonOptions)!);
        Assert.Equal("evt_visit", ScenarioEvents.GetPendingDecision(loaded)!.Id);
        loaded.StepTo(20);
        Assert.Equal(6, loaded.World.Council!.Day);
        Assert.Null(ScenarioEvents.GetPendingDecision(loaded));
        loaded.StepTo(90);
        Assert.Contains(ScenarioEvents.BuildEpilogue(loaded).Chronicle, e => e.Title.Contains("保供会") && e.Day == 6);
    }

    [Fact]
    public void NoRearmAt64Point99ButNewFallAfter65OpensAnotherMeeting()
    {
        SupplyCouncil? last = null;
        void Close(int day, decimal before, decimal after) =>
            last = SupplyCouncil.Observe(last, new(day, before, after, 0, 0, 0, 0, 0, 0, 0, 0), 0, 0, 0, 0);
        Close(10, 60m, 59.99m);
        Close(11, 59.99m, 64.99m);
        Close(12, 64.99m, 59m);
        Assert.Equal(10, last!.Day);
        Assert.Null(last.RecoveredDay);
        Close(13, 59m, 65m);
        Assert.Equal(13, last.RecoveredDay);
        Close(14, 65m, 59m);
        Assert.Equal(14, last.Day);
        Assert.Null(last.RecoveredDay);
    }

    [Fact]
    public void LegacyLowPeriodCannotOpenAFreshMeetingUntilRecovered()
    {
        var s = Blackout();
        s.StepTo(6);
        var snap = s.CaptureSessionSnapshot();
        var legacy = snap with { World = snap.World with { Council = null, Satisfaction = 59.99m, RecentSatisfaction = null } };
        var loaded = CampaignSession.FromSessionSnapshot(Sc, legacy);
        loaded.Submit(CommandEnvelope.Policy(loaded.NextRequestId(), new()), loaded.CurrentRevision);
        loaded.Step();
        Assert.Equal(60.04m, loaded.World.Satisfaction);
        var again = loaded.CloneIsolated();
        again.Submit(CommandEnvelope.Policy(again.NextRequestId(), new(Power: 0)), again.CurrentRevision);
        again.Step();
        Assert.True(again.World.Satisfaction < 60m);
        Assert.Null(again.World.Council);
    }

    [Fact]
    public void ForkCannotInheritParentAcknowledgmentOfFutureMeeting()
    {
        var s = Blackout(8);
        s.StepTo(14);
        var ev = ScenarioEvents.GetPendingDecision(s)!;
        Assert.Equal("evt_supply_council_14", ev.Id);
        s.MarkEventIdResolved(ev.Id);
        var child = s.ForkBranch(7, "重查民电", 6);
        child.StepTo(8);
        child.Submit(CommandEnvelope.Policy(child.NextRequestId(), new(Power: 0)), child.CurrentRevision);
        child.StepTo(14);
        Assert.Equal(ev.Id, ScenarioEvents.GetPendingDecision(child)!.Id);
        Assert.True(s.IsEventIdResolved(ev.Id));
    }
}
