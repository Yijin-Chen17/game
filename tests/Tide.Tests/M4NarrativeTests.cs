using Tide.Sim;

namespace Tide.Tests;

public class M4NarrativeTests
{
    private static Scenario Load() => Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Fact]
    public void AllSixNarrativeBranchesCanBePlayedThroughDay90ViaFormalEventCommands()
    {
        var s = Load();
        // Play through a full 90-day interactive run answering every single telegram event cleanly:
        // Day 1: Interview (T=60, H=35) -> Day 7: Observers (T=65, H=30) -> Day 30: Small deal ->
        // Day 32: Stay (escort disabled on small!) -> Day 41: Navy rescue (+2 satisfaction!) -> Day 61: Full direct sowing
        var session = new CampaignSession(s, s.Select("port-escort"));
        int eventsHandled = 0;

        while (!session.World.Complete)
        {
            if (ScenarioEvents.GetPendingDecision(session) is { } ev)
            {
                eventsHandled++;
                EventOption chosen = ev.TargetDay switch
                {
                    1 => ev.Options.Single(o => o.Id == "interview"),
                    7 => ev.Options.Single(o => o.Id == "observers"),
                    15 => ev.Options.Single(o => o.Id == "civil_steady"),
                    30 => ev.Options.Single(o => o.Id == "small"),
                    32 => ev.Options.Single(o => o.Id == "stay"),
                    41 => ev.Options.Single(o => o.Id == "navy"),
                    61 => ev.Options.Single(o => o.Id == "full_direct"),
                    _ => ev.Options[0]
                };

                if (ev.TargetDay == 32)
                    Assert.False(ev.Options.Single(o => o.Id == "escort").Enabled);

                Assert.True(chosen.Enabled, chosen.DisabledReason);
                if (chosen.Command != null)
                {
                    var rc = session.Submit(chosen.Command with { RequestId = session.NextRequestId("evt") }, session.CurrentRevision);
                    Assert.Equal(ReceiptStatus.Accepted, rc.Status);
                }
                if (ev.AdvancesDayOnConfirm) session.MarkEventResolved(ev.TargetDay);
                else session.MarkEventIdResolved(ev.Id);
            }
            session.Step();
        }

        Assert.True(eventsHandled >= 9); // 7 scheduled decisions + Day 46 arrival + Day 65 sowing verification!
        Assert.True(session.World.Won);
        Assert.True(session.World.Rescued);
        Assert.Equal(81.50m, session.World.Satisfaction);
        Assert.Equal("small", session.World.ActiveContract);

        var ep = ScenarioEvents.BuildEpilogue(session);
        Assert.True(ep.Won);
        Assert.Contains("近海救援", ep.Headline);
        Assert.Null(ep.PromisedFutureNote);
        Assert.True(ep.Chronicle.Length >= 7);
    }

    [Fact]
    public void ReactiveCrisisAndShortageAlertsTriggerAndApplyFormalCommands()
    {
        var s = Load();

        // 1. Demonstration spikes crisis >= 50 -> triggers reactive evt_crisis_note with de-escalation option!
        var demo = new CampaignSession(s, s.Select("port-escort"));
        demo.Submit(CommandEnvelope.DiplomaticVisit(demo.NextRequestId(), Visit.Demonstration), demo.CurrentRevision);
        demo.StepTo(7);
        Assert.True(demo.World.Crisis >= 50);

        var crisisEv = ScenarioEvents.GetPendingDecision(demo);
        Assert.NotNull(crisisEv);
        Assert.Equal("evt_crisis_note", crisisEv!.Id);
        Assert.False(crisisEv.AdvancesDayOnConfirm);
        var deesc = crisisEv.Options.Single(o => o.Id == "deescalate");
        var rc = demo.Submit(deesc.Command! with { RequestId = demo.NextRequestId() }, demo.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);
        demo.MarkEventIdResolved(crisisEv.Id);
        Assert.True(demo.World.Crisis < 50);

        // 2. Rail-escort Day 61 triggers reactive evt_shortage_alert with emergency 500-fuel reserve release!
        var rail = new CampaignSession(s, s.Select("rail-escort"));
        rail.StepTo(61);
        var gapEv = ScenarioEvents.GetPendingDecision(rail);
        Assert.NotNull(gapEv);
        Assert.Equal("evt_shortage_alert", gapEv!.Id);
        var releaseOpt = gapEv.Options.Single(o => o.Id == "release_500");
        Assert.True(releaseOpt.Enabled);
        var relRc = rail.Submit(releaseOpt.Command! with { RequestId = rail.NextRequestId() }, rail.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, relRc.Status);
        Assert.Equal(500, rail.World.Stocks.Single(x => x.Id == "S").Held);
    }

    [Fact]
    public void CouncilDeliberationEnforcesThreeVotesAndHardConflictBlocking()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));

        // Day 0: prop_port has >= 3 votes and 0 hard conflicts -> CanEnact == true
        var portDelib = ScenarioEvents.Deliberate(session, "prop_port");
        Assert.Equal(5, portDelib.Votes.Length);
        Assert.True(portDelib.SupportCount >= 3);
        Assert.Empty(portDelib.HardConflicts);
        Assert.True(portDelib.CanEnact);

        // Day 0: prop_grain_first has < 3 support votes -> CanEnact == false
        var grainDelib = ScenarioEvents.Deliberate(session, "prop_grain_first");
        Assert.True(grainDelib.SupportCount < 3);
        Assert.False(grainDelib.CanEnact);

        // Day 35: contract window closed -> hard conflict blocks enactment even though ministers favor it (U10)
        session.StepTo(35);
        var closedDelib = ScenarioEvents.Deliberate(session, "prop_port");
        Assert.NotEmpty(closedDelib.HardConflicts);
        Assert.False(closedDelib.CanEnact);
    }

    [Fact]
    public void CouncilDeliberationTracksAlreadyActiveAndPreventsRedundantEnactment()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));

        // Default port-escort already has prop_port, prop_escort, prop_sowing_full active -> CanSubmit == false
        var portInit = ScenarioEvents.Deliberate(session, "prop_port");
        Assert.True(portInit.AlreadyActive);
        Assert.False(portInit.CanSubmit);
        Assert.Equal(30, portInit.ExecutionDay);

        var escortInit = ScenarioEvents.Deliberate(session, "prop_escort");
        Assert.True(escortInit.AlreadyActive);
        Assert.False(escortInit.CanSubmit);

        var sowInit = ScenarioEvents.Deliberate(session, "prop_sowing_full");
        Assert.True(sowInit.AlreadyActive);
        Assert.False(sowInit.CanSubmit);

        // Disable escort so prop_rail gathers >=3 votes and becomes actionable
        session.Submit(CommandEnvelope.Escort(session.NextRequestId(), false), session.CurrentRevision);
        Assert.False(ScenarioEvents.Deliberate(session, "prop_escort").AlreadyActive);
        Assert.True(ScenarioEvents.Deliberate(session, "prop_escort").CanSubmit);

        var railBefore = ScenarioEvents.Deliberate(session, "prop_rail");
        Assert.False(railBefore.AlreadyActive);
        Assert.True(railBefore.CanSubmit);

        // Enacting prop_rail locks prop_rail as AlreadyActive and re-opens prop_port before Day 30
        var rc = session.Submit(railBefore.Command! with { RequestId = session.NextRequestId("council") }, session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);

        var railAfter = ScenarioEvents.Deliberate(session, "prop_rail");
        Assert.True(railAfter.AlreadyActive);
        Assert.False(railAfter.CanSubmit);

        var portSwitchable = ScenarioEvents.Deliberate(session, "prop_port");
        Assert.False(portSwitchable.AlreadyActive);
        Assert.True(portSwitchable.CanSubmit);

        // After Day 30 execution, rail remains AlreadyActive with closed window
        session.StepTo(35);
        var railExecuted = ScenarioEvents.Deliberate(session, "prop_rail");
        Assert.True(railExecuted.AlreadyActive);
        Assert.NotEmpty(railExecuted.HardConflicts);
        Assert.False(railExecuted.CanEnact);
        Assert.False(railExecuted.CanSubmit);
    }

    [Fact]
    public void NewsFeedReflectsOnlyActualOccurredFacts()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-stay"));
        Assert.Empty(ScenarioEvents.BuildNewsFeed(session));

        session.StepTo(65);
        var news = ScenarioEvents.BuildNewsFeed(session);
        Assert.Contains(news, n => n.Headline.Contains("现代高楼"));
        Assert.Contains(news, n => n.Headline.Contains("护卫舰"));
        Assert.Contains(news, n => n.Headline.Contains("100%"));
        Assert.DoesNotContain(news, n => n.Headline.Contains("缺口"));
    }

    [Fact]
    public void EventHardConflictsDisableSmallDealBelowTrustAndNavyRescueWhenEscorting()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));

        // Day 1: Shuttle (T stays 50) -> Day 7: Talks (T stays 50, H=20)
        session.Submit(CommandEnvelope.Telegram(session.NextRequestId(), false), session.CurrentRevision);
        session.MarkEventResolved(1);
        session.StepTo(6);
        session.Submit(CommandEnvelope.DiplomaticVisit(session.NextRequestId(), Visit.Talks), session.CurrentRevision);
        session.MarkEventResolved(7);
        session.StepTo(29);

        // Day 30: Small deal requires Trust >= 60 -> must be disabled with reason!
        var ev30 = ScenarioEvents.GetPendingDecision(session)!;
        var smallOpt = ev30.Options.Single(o => o.Id == "small");
        Assert.False(smallOpt.Enabled);
        Assert.Contains("60", smallOpt.DisabledReason);

        // Choose port + escort -> fleet busy through Day 60 -> Day 41 navy rescue must be disabled!
        session.Submit(ev30.Options.Single(o => o.Id == "port").Command! with { RequestId = session.NextRequestId() }, session.CurrentRevision);
        session.MarkEventResolved(30);
        session.StepTo(31);
        var ev32 = ScenarioEvents.GetPendingDecision(session)!;
        session.Submit(ev32.Options.Single(o => o.Id == "escort").Command! with { RequestId = session.NextRequestId() }, session.CurrentRevision);
        session.MarkEventResolved(32);
        session.StepTo(40);

        var ev41 = ScenarioEvents.GetPendingDecision(session)!;
        var navyOpt = ev41.Options.Single(o => o.Id == "navy");
        Assert.False(navyOpt.Enabled);
        Assert.Contains("60", navyOpt.DisabledReason);
    }

    [Fact]
    public void EpilogueSeparatesAprilShipPromiseAndTracesFailuresToCheckpoints()
    {
        var s = Load();

        // Case 1: rail-escort -> basic supply shortage on Day 61 + April ship promise NOT counted as delivered
        var railEscort = new CampaignSession(s, s.Select("rail-escort"));
        railEscort.StepTo(90);
        var epRail = ScenarioEvents.BuildEpilogue(railEscort);
        Assert.False(epRail.Won);
        Assert.Contains("断供", epRail.Headline);
        Assert.NotNull(epRail.PromisedFutureNote);
        Assert.Contains("4 月 30 日", epRail.PromisedFutureNote);
        Assert.Contains("未计入本期", epRail.PromisedFutureNote);
        Assert.Equal(31, epRail.RecommendedRetryDay);

        // Case 2: grain-first -> oil arrives on time, second sowing train late 1 day -> Baize recommends Day 60 checkpoint
        var grainFirst = new CampaignSession(s, s.Select("grain-first"));
        grainFirst.StepTo(90);
        var epGrain = ScenarioEvents.BuildEpilogue(grainFirst);
        Assert.False(epGrain.Won);
        Assert.Contains("晚了一天", epGrain.Headline);
        Assert.Equal(50, epGrain.SowingPercent);
        Assert.Equal(60, epGrain.RecommendedRetryDay);

        // Forking from Baize's recommended Day 60 checkpoint lets player recover 100% sowing!
        var retry = grainFirst.ForkBranch(2, "白泽回溯分支", fromCheckpointDay: epGrain.RecommendedRetryDay!.Value);
        retry.Submit(CommandEnvelope.Sowing(retry.NextRequestId(), null, false, 0), retry.CurrentRevision);
        retry.StepTo(90);
        Assert.True(retry.World.Won);
    }

    [Fact]
    public void ResolvedEventStatePersistsAcrossSaveAndLoad()
    {
        var s = Load();
        string dir = Path.Combine(Path.GetTempPath(), $"tide_m4_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var session = new CampaignSession(s, s.Select("port-escort"));
            Assert.NotNull(ScenarioEvents.GetPendingDecision(session));
            session.MarkEventResolved(1);
            Assert.Null(ScenarioEvents.GetPendingDecision(session));

            string path = Path.Combine(dir, $"m4_evt{SaveStore.Extension}");
            SaveStore.Save(path, session, "M4事件状态存档");
            var loaded = SaveStore.Load(path, s);
            Assert.True(loaded.Session.IsEventResolved(1));
            Assert.Null(ScenarioEvents.GetPendingDecision(loaded.Session));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
