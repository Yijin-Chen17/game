using Tide.Sim;

namespace Tide.Tests;

public sealed class S6ADiplomacyTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Theory]
    [InlineData(DisclosureContent.None, DiplomaticStance.Neutral, 0)]
    [InlineData(DisclosureContent.Fair, DiplomaticStance.Neutral, 0)]
    [InlineData(DisclosureContent.Fleet, DiplomaticStance.Neutral, 2)]
    [InlineData(DisclosureContent.All, DiplomaticStance.Neutral, 3)]
    [InlineData(DisclosureContent.Fleet, DiplomaticStance.Exclusion, 5)]
    [InlineData(DisclosureContent.Fleet, DiplomaticStance.Rupture, 7)]
    [InlineData(DisclosureContent.All, DiplomaticStance.Pledge, 0)]
    public void ReferenceScenarios_MatchGdd03DiplomacyJsGoldenMatrix(
        DisclosureContent content, DiplomaticStance stance, int expectedEligible)
    {
        var plan = new DisclosurePlan("ref", "测试", 7, content, stance, [], IsWorld: true);
        var snap = DiplomacyEngine.SimulateReference(plan, endDay: 42);
        Assert.Equal(expectedEligible, snap.Coalition.EligiblePowers.Length);

        if (content == DisclosureContent.All && stance == DiplomaticStance.Neutral)
        {
            Assert.Equal(21, snap.Coalition.FirstThresholdDay);
            Assert.Equal([75, 70, 66, 56, 58, 55, 53], snap.Powers.Select(p => p.Vote).ToArray());
        }
    }

    [Fact]
    public void SourceDeduplication_AndSelectiveAudiencePropagation_MatchGdd03()
    {
        var reports = new[]
        {
            new EvidenceReport(1, "x", new(80, 0, 0, 0, 0), "首报"),
            new EvidenceReport(3, "x", new(90, 0, 0, 0, 0), "同源续报"),
            new EvidenceReport(2, "y", new(30, 0, 0, 0, 0), "独立次源")
        };
        Assert.Equal(95, DiplomacyEngine.Confidence(reports, 0, day: 2));
        Assert.Equal(100, DiplomacyEngine.Confidence(reports, 0, day: 3));

        // Passive leakage only: UK exposure at day 42 = [71, 49, 0, 0, 26]
        var passive = DiplomacyEngine.SimulateReference(
            new("none", "不公开", 7, DisclosureContent.None, DiplomaticStance.Neutral, [], IsWorld: true), 42);
        var uk = passive.Powers.Single(p => p.Code == "GBR");
        Assert.Equal(new ExposureVector(71, 49, 0, 0, 26), uk.Exposure);

        // UK-only full reveal -> only UK reaches eligible; US sees press relay [72, 60, 41, 35, 36]
        var ukOnly = DiplomacyEngine.SimulateReference(
            new("uk", "仅英国", 7, DisclosureContent.All, DiplomaticStance.Neutral, ["GBR"], IsWorld: false), 42);
        Assert.Equal(["GBR"], ukOnly.Coalition.EligiblePowers);
        var us = ukOnly.Powers.Single(p => p.Code == "USA");
        Assert.Equal(new ExposureVector(72, 60, 41, 35, 36), us.Exposure);
    }

    [Fact]
    public void BatchReceipt_LimitsIndustryConfirmationToInvitedBuyers_UnlessForwarded()
    {
        var receiptPlan = new DisclosurePlan("rec", "英美验收单", 7, DisclosureContent.BatchReceipt, DiplomaticStance.Neutral, ["GBR", "USA"]);
        var clean = DiplomacyEngine.SimulateReference(receiptPlan, endDay: 42);
        Assert.Equal(2, clean.ConfirmedIndustryCount);
        Assert.True(clean.Powers.Single(p => p.Code == "GBR").Exposure.E >= 60);
        Assert.True(clean.Powers.Single(p => p.Code == "USA").Exposure.E >= 60);
        Assert.True(clean.Powers.Single(p => p.Code == "FRA").Exposure.E < 60);

        var leaked = DiplomacyEngine.SimulateReference(receiptPlan, endDay: 42, unauthorizedForward: ("FRA", 18));
        Assert.Equal(3, leaked.ConfirmedIndustryCount);
        Assert.True(leaked.Powers.Single(p => p.Code == "FRA").Exposure.E >= 60);
    }

    [Fact]
    public void CoalitionCharter_SeparatesSigning_DefensePact_WarVote_AndDispatch()
    {
        var summit = DiplomacyEngine.SimulateReference(
            new("rupt", "舰队决裂", 7, DisclosureContent.Fleet, DiplomaticStance.Rupture, [], IsWorld: true), 42);
        Assert.Equal(7, summit.Coalition.EligiblePowers.Length);

        var offers = DiplomacyEngine.Powers.Select((p, i) => new CharterOffer(
            p.Code, SameText: true, Acceptable: true, Mandate: i < 5, Channel: true, Veto: false,
            Defense: i < 4, Deposit: i < 3, Incident: true, Consulted: true, WarVote: i < 2,
            Ceasefire: false, Route: i == 0, Reserve: true)).ToArray();

        var res = DiplomacyEngine.EvaluateCharter(summit, offers);
        Assert.Equal(5, res.Signed.Length);
        Assert.Equal(3, res.DefensePact.Length);
        Assert.Equal(2, res.AtWar.Length);
        Assert.Single(res.Dispatched);

        // No incident -> zero at war
        var noIncident = DiplomacyEngine.EvaluateCharter(summit, offers.Select(o => o with { Incident = false }));
        Assert.Equal(3, noIncident.DefensePact.Length);
        Assert.Empty(noIncident.AtWar);

        // Duplicate same-country offers cannot inflate signature count above 2
        var dup = DiplomacyEngine.EvaluateCharter(summit, [offers[0], offers[1], offers[1]]);
        Assert.Empty(dup.Signed);
    }

    [Fact]
    public void SessionIntegration_ScheduleCancelSaveLoadAndNewsFeed_WorkDeterministically()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(10);

        var plan = DiplomacyEngine.BuildPresetPlan(DisclosurePolicyPreset.TargetedTrade, 12, "DISC-TRADE-1");
        var rc = session.Submit(CommandEnvelope.ScheduleDisclosure(session.NextRequestId("test"), plan), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);
        Assert.Single(session.Disclosures);

        // Isolated forecast preview does NOT mutate authoritative disclosures
        var fc = DiplomacyEngine.ForecastDisclosure(session,
            new("draft", "决裂测试", 14, DisclosureContent.Fleet, DiplomaticStance.Rupture, [], IsWorld: true), 35);
        Assert.Single(session.Disclosures);
        Assert.True(fc.Draft.Coalition.EligiblePowers.Length > fc.Baseline.Coalition.EligiblePowers.Length);

        // Save and reload preserves scheduled disclosure
        string tmpSave = Path.Combine(Path.GetTempPath(), $"tide_s6a_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tmpSave, session, "S6A外交存档");
            var loaded = SaveStore.Load(tmpSave, BaseScenario);
            Assert.Single(loaded.Session.Disclosures);
            Assert.Equal("DISC-TRADE-1", loaded.Session.Disclosures[0].Id);

            // Step past day 12 -> disclosure executes and appears in News Feed, can no longer be canceled
            loaded.Session.StepTo(15);
            Assert.Contains(ScenarioEvents.BuildNewsFeed(loaded.Session), n => n.PaperName == "《外事公报》");
            var lateCancel = loaded.Session.Submit(
                CommandEnvelope.CancelDisclosure(loaded.Session.NextRequestId("test"), "DISC-TRADE-1"),
                loaded.Session.CurrentRevision);
            Assert.Equal(ReceiptStatus.Rejected, lateCancel.Status);
            Assert.Equal(RejectReason.WindowClosed, lateCancel.Reason);
        }
        finally
        {
            if (File.Exists(tmpSave)) File.Delete(tmpSave);
            if (File.Exists(tmpSave + ".bak")) File.Delete(tmpSave + ".bak");
        }

        // Before execution day, cancel succeeds cleanly
        var cancelRc = session.Submit(CommandEnvelope.CancelDisclosure(session.NextRequestId("test"), "DISC-TRADE-1"), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, cancelRc.Status);
        Assert.Empty(session.Disclosures);
    }
}
