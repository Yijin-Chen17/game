using Tide.Sim;

namespace Tide.Tests;

public sealed class S7BGrandCampaignTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    [Fact]
    public void FourteenYearContinuousRun_Reaches1949EndWithDynamicChronicleAndAnnualSeries()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);

        var enter = session.EnterGrandCampaignMode(EastAsia, "test");
        Assert.Equal(ReceiptStatus.Accepted, enter.Status);
        Assert.NotNull(session.GrandCampaign);
        Assert.Equal(new DateOnly(1936, 3, 30), session.GrandCampaign!.Date);

        var adv = session.AdvanceGrandCampaignDays(EastAsia, 5200, false, "test");
        Assert.Equal(ReceiptStatus.Accepted, adv.Status);
        var gc = session.GrandCampaign!;
        Assert.True(gc.Reached1949End);
        Assert.Equal(new DateOnly(1949, 12, 31), gc.Date);
        Assert.True(gc.SubstitutionComplete);
        Assert.True(gc.YearlyHistory.Length >= 14);
        Assert.Contains(gc.Chronicle, e => e.EraTag.Contains("1937"));
        Assert.Contains(gc.Chronicle, e => e.EraTag.Contains("1945"));
        Assert.Contains(gc.Chronicle, e => e.EraTag.Contains("1949"));
    }

    [Fact]
    public void CrossSystemCoupling_SeaBlockadeAndRuptureAlterFuelFlowsAndHistoricalTimeline()
    {
        // Path A: Peaceful open maritime routes
        var sPeace = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        sPeace.StepTo(90);
        sPeace.EnterGrandCampaignMode(EastAsia, "test");
        sPeace.AdvanceGrandCampaignDays(EastAsia, 5200, false, "test");

        // Path B: South China Sea blockade + Rupture diplomatic stance
        var sBlock = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        sBlock.StepTo(20);
        sBlock.Submit(CommandEnvelope.ScheduleDisclosure(sBlock.NextRequestId("test"),
            new("rupt", "强硬决裂", 21, DisclosureContent.Fleet, DiplomaticStance.Rupture, [], IsWorld: true)), sBlock.CurrentRevision);
        sBlock.Submit(CommandEnvelope.TheaterOrder(sBlock.NextRequestId("test"),
            new("IND", "EC", ["ES", "SS"])), sBlock.CurrentRevision);
        sBlock.StepTo(90);
        sBlock.EnterGrandCampaignMode(EastAsia, "test");
        sBlock.AdvanceGrandCampaignDays(EastAsia, 5200, false, "test");

        var gPeace = sPeace.GrandCampaign!;
        var gBlock = sBlock.GrandCampaign!;
        Assert.True(gBlock.LastFlow.MaritimeFuelImport < gPeace.LastFlow.MaritimeFuelImport);
        Assert.True(gBlock.LastFlow.MilitaryFuelUpkeep > gPeace.LastFlow.MilitaryFuelUpkeep);
        Assert.Contains(gBlock.Chronicle, e => e.EraTag.Contains("东海危机") || e.EraTag.Contains("太平洋海运危机"));
        Assert.NotEqual(gPeace.WorldOrderTitle, gBlock.WorldOrderTitle);
    }

    [Fact]
    public void SandboxMode_ContinuesPast1949Into1950s_AndMidCampaignSaveResumesIdentically()
    {
        var sDirect = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        sDirect.StepTo(90);
        sDirect.EnterGrandCampaignMode(EastAsia, "test");
        sDirect.AdvanceGrandCampaignDays(EastAsia, 1800, false, "test");

        string tmpSave = Path.Combine(Path.GetTempPath(), $"tide_s7b_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tmpSave, sDirect, "S7B-1941存档");
            var loaded = SaveStore.Load(tmpSave, BaseScenario);

            // Advance both from 1941 to 1949-12-31 -> bit-identical state!
            sDirect.AdvanceGrandCampaignDays(EastAsia, 4000, false, "test");
            loaded.Session.AdvanceGrandCampaignDays(EastAsia, 4000, false, "test");
            Assert.Equal(sDirect.GrandCampaign!.Date, loaded.Session.GrandCampaign!.Date);
            Assert.Equal(sDirect.GrandCampaign.Fuel, loaded.Session.GrandCampaign.Fuel);
            Assert.Equal(sDirect.GrandCampaign.ControlUnits, loaded.Session.GrandCampaign.ControlUnits);
            Assert.Equal(sDirect.GrandCampaign.Treasury, loaded.Session.GrandCampaign.Treasury);
            Assert.Equal(sDirect.GrandCampaign.SatisfactionPermille, loaded.Session.GrandCampaign.SatisfactionPermille);

            // Switch to Sandbox mode and continue smoothly into 1952!
            loaded.Session.Submit(CommandEnvelope.StrategyVision(
                loaded.Session.NextRequestId("test"),
                loaded.Session.StrategyDirective with { Mode = VictoryMode.Sandbox }),
                loaded.Session.CurrentRevision);
            loaded.Session.AdvanceGrandCampaignDays(EastAsia, 365 * 3, false, "test");
            Assert.True(loaded.Session.GrandCampaign.Date.Year >= 1952);
        }
        finally
        {
            if (File.Exists(tmpSave)) File.Delete(tmpSave);
            if (File.Exists(tmpSave + ".bak")) File.Delete(tmpSave + ".bak");
        }
    }
}
