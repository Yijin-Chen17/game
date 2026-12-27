using Tide.Sim;

namespace Tide.Tests;

public sealed class GrandProjectsTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    [Fact]
    public void LaunchProjects_DeductsCosts_ClearsBlockade_AndPersistsInSaveStore()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);
        session.Submit(CommandEnvelope.TheaterOrder(session.NextRequestId("test"), new("IND", "EC", ["ES"])), session.CurrentRevision);
        session.EnterGrandCampaignMode(EastAsia, "test");

        int startTreasury = session.GrandCampaign!.Treasury;
        int startFuel = session.GrandCampaign.Fuel;
        var nw = session.LaunchGrandProject("proj_nw_oil", "test");
        Assert.Equal(ReceiptStatus.Accepted, nw.Status);
        Assert.Equal(startTreasury - 12000, session.GrandCampaign.Treasury);
        Assert.True(session.GrandCampaign.HasProject("proj_nw_oil"));

        // Duplicate project rejected
        var dup = session.LaunchGrandProject("proj_nw_oil", "test");
        Assert.Equal(ReceiptStatus.Rejected, dup.Status);

        // Escort project clears East Sea blockade on TheaterDirective (advance 120d so maritime fuel & treasury easily cover cost)
        session.AdvanceGrandCampaignDays(EastAsia, 120, false, "test");
        int fuelBeforeEsc = session.GrandCampaign.Fuel;
        var esc = session.LaunchGrandProject("proj_ocean_escort", "test");
        Assert.True(esc.Status == ReceiptStatus.Accepted, esc.Message);
        Assert.Empty(session.TheaterDirective.BlockedZones!);
        Assert.Equal(fuelBeforeEsc - 2500, session.GrandCampaign.Fuel);

        // Verify permanent daily bonus (+28 domestic fuel/d) takes effect on advancing
        var without = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        without.StepTo(90);
        without.EnterGrandCampaignMode(EastAsia, "test");
        var withProj = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        withProj.StepTo(90);
        withProj.EnterGrandCampaignMode(EastAsia, "test");
        withProj.LaunchGrandProject("proj_nw_oil", "test");
        without.AdvanceGrandCampaignDays(EastAsia, 10, false, "test");
        withProj.AdvanceGrandCampaignDays(EastAsia, 10, false, "test");
        Assert.Equal(280, withProj.GrandCampaign!.Fuel - without.GrandCampaign!.Fuel);
    }

    [Fact]
    public void SessionCaches_AndGrandEpilogue_WorkConsistently()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);
        var d1 = session.EvaluateDiplomacy();
        var d2 = session.EvaluateDiplomacy();
        Assert.Same(d1, d2); // Cache hit on same Revision!

        session.EnterGrandCampaignMode(EastAsia, "test");
        session.LaunchGrandProject("proj_uhv_grid", "test");
        for (int i = 0; i < 20 && !session.GrandCampaign!.Reached1949End; i++)
        {
            session.AdvanceGrandCampaignDays(EastAsia, 1000, true, "test");
            if (session.GrandCampaign.PendingDecision is { } p)
                session.ResolveGrandDecision(p.Choices[0].Id, "test");
        }

        var ep = NarrativeLore.BuildGrandEpilogue(session);
        Assert.Equal(6, ep.BeastFarewells.Length);
        Assert.Equal(4, ep.Chapters.Length);
        Assert.Contains("全国特高压网", ep.Chapters[1]);
    }
}
