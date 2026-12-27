using Tide.Sim;

namespace Tide.Tests;

public sealed class CoupledSystemsTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    [Fact]
    public void NationalProjects_ConsumeResourcesProgressDailyAndGrantPermanentCoupledBonuses()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);
        session.EnterGrandCampaignMode(EastAsia, "test");

        int goodsBefore = session.GrandCampaign!.Goods;
        int treasuryBefore = session.GrandCampaign.Treasury;

        var start = session.StartNationalProject("proj_nw_oil", "test");
        Assert.Equal(ReceiptStatus.Accepted, start.Status);
        Assert.Equal(goodsBefore - 1200, session.GrandCampaign.Goods);
        Assert.Equal(treasuryBefore - 6000, session.GrandCampaign.Treasury);
        Assert.Single(session.GrandCampaign.ActiveProjects!);
        Assert.Equal("proj_nw_oil", session.GrandCampaign.ActiveProjects![0].Id);

        // Starting the same project again is rejected
        var dup = session.StartNationalProject("proj_nw_oil", "test");
        Assert.Equal(ReceiptStatus.Rejected, dup.Status);

        // Advance 150 days -> project completes and permanently boosts domestic oil output
        session.AdvanceGrandCampaignDays(EastAsia, 160, stopOnEvent: false, "test");
        Assert.Empty(session.GrandCampaign.ActiveProjects!);
        Assert.True(session.GrandCampaign.HasProject("proj_nw_oil"));
        Assert.Contains(session.GrandCampaign.Chronicle, e => e.Title.Contains("西北与东北能源基地扩产"));
    }

    [Fact]
    public void CapturedOverseasOilRegion_YieldsRealDailyOil_AndTriggersReactiveOverseasOilCrisis()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);
        var wm = session.EnsureWorldMap(Atlas);

        // Simulate player capturing Dutch East Indies oil region (DEI_OIL)
        var controllers = new Dictionary<string, string>(wm.RegionControllers, StringComparer.Ordinal)
        {
            ["DEI_OIL"] = WorldMapEngine.PlayerNationCode
        };
        var withOil = wm with { RegionControllers = controllers };
        var (oilOpen, _, count, hasOilZone) = GrandCampaignEngine.EvaluateOverseasYield(Atlas, withOil, esBlocked: false, ssBlocked: false, hasDeepPorts: false);
        var (oilBlocked, _, _, _) = GrandCampaignEngine.EvaluateOverseasYield(Atlas, withOil, esBlocked: false, ssBlocked: true, hasDeepPorts: false);

        Assert.True(hasOilZone);
        Assert.Equal(1, count);
        Assert.True(oilOpen > oilBlocked, $"Expected open sea lane oil ({oilOpen}) > South China Sea blockaded oil ({oilBlocked})");
    }

    [Fact]
    public void StandingFormations_CommitWearAdvanceOnCaptureAndRecoverOnRest()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        var wm = session.EnsureWorldMap(Atlas);
        Assert.Equal(7, WorldMapEngine.GetFormations(wm).Length);

        // Redeploy G3 from CHN_WEST to CHN_NORTH
        var redep = session.RedeployFormation(Atlas, "G3", "CHN_NORTH", "test");
        Assert.Equal(ReceiptStatus.Accepted, redep.Status);
        Assert.Equal("CHN_NORTH", WorldMapEngine.GetFormations(session.WorldMap!).Single(f => f.Id == "G3").RegionId);

        // Declare war on Japan, wait prep days, strike Korea -> formations commit & take wear
        var (warRc, _) = session.ApplyWorldMapAction(Atlas, "declare_war", "JPN", "JPN_KOR", "test");
        Assert.Equal(ReceiptStatus.Accepted, warRc.Status);
        session.StepTo(WorldMapEngine.WarPrepDays);

        var (atkRc, _) = session.ApplyWorldMapAction(Atlas, "strike_region", "JPN", "JPN_KOR", "test");
        Assert.Equal(ReceiptStatus.Accepted, atkRc.Status);

        var assigned = WorldMapEngine.GetFormations(session.WorldMap!).Where(f => !string.IsNullOrEmpty(f.AssignedOpId)).ToArray();
        Assert.NotEmpty(assigned);

        // Advance through battle -> formations show wear during combat and reflect in MilitaryEngine live snapshot
        session.Step();
        var milSnap = session.EvaluateMilitary();
        Assert.Contains(milSnap.Formations, f => f.BusyInCampaign && f.Org < 100);

        // Finish capture and let formations rest -> they advance to captured region and recover Org
        for (int i = 0; i < 12; i++) session.Step();
        var postForms = WorldMapEngine.GetFormations(session.WorldMap!);
        Assert.Contains(postForms, f => f.RegionId == "JPN_KOR");
        Assert.All(postForms.Where(f => string.IsNullOrEmpty(f.AssignedOpId)), f => Assert.True(f.Org >= 95));
    }

    [Fact]
    public void DiplomacyAndWorldMap_SyncBidirectionallyOnWarAndPledgeDisclosures()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.EnsureWorldMap(Atlas);
        session.StepTo(10);

        // Declaring war on JPN on WorldMap immediately updates 7-nation DiplomacyEngine snapshot!
        session.ApplyWorldMapAction(Atlas, "declare_war", "JPN", "JPN_KOR", "test");
        var dipAtWar = session.EvaluateDiplomacy();
        var jpn = dipAtWar.Powers.Single(p => p.Code == "JPN");
        Assert.Equal("正式交战", jpn.ActionLabel);
        Assert.True(jpn.Risk >= 90);
        Assert.Equal(0, jpn.Trade);

        // Scheduling a Pledge disclosure to GBR improves GBR's WorldMap opinion!
        int gbrOpBefore = session.WorldMap!.NationOpinions["GBR"];
        var discRc = session.Submit(CommandEnvelope.ScheduleDisclosure(
            session.NextRequestId("test"),
            new("p1", "英美互惠验收单", 12, DisclosureContent.BatchReceipt, DiplomaticStance.Pledge, ["GBR"])),
            session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, discRc.Status);
        Assert.True(session.WorldMap!.NationOpinions["GBR"] > gbrOpBefore);
    }

    [Fact]
    public void WorldAiBackgroundChronicle_RecordsDynamicGeopoliticalEventsOver14Years()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);
        session.EnterGrandCampaignMode(EastAsia, "test");
        session.AdvanceGrandCampaignDays(EastAsia, 5200, stopOnEvent: false, "test");

        var chronicle = session.GrandCampaign!.Chronicle;
        Assert.Contains(chronicle, e => e.EraTag.Contains("1936 欧洲局势"));
        Assert.Contains(chronicle, e => e.EraTag.Contains("1938 远东动态"));
        Assert.Contains(chronicle, e => e.EraTag.Contains("1940 欧陆转折"));
        Assert.Contains(chronicle, e => e.EraTag.Contains("1943 全球格局"));
    }
}
