using Tide.Sim;

namespace Tide.Tests;

public class CivilBranchTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static void Approve(CampaignSession s, GovernanceDirective directive) =>
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(CommandEnvelope.GovernanceOrder(
            s.NextRequestId(), directive), s.CurrentRevision).Status);

    [Fact]
    public void CheckpointRestoresThePolicyBeforeSameDayAndLaterAmendments()
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-escort"));
        s.StepTo(59);
        var initial = new GovernanceDirective(BankRecap: 0, BeanPlots: 20);
        Approve(s, initial);
        s.Step();
        Approve(s, initial with { BeanPlots = 30 });
        s.Step();
        Approve(s, new GovernanceDirective(City: new CityPolicy(Budget: 12000)));
        var branch = s.ForkBranch(10, "另议", 60);
        Assert.Equal(initial, branch.GovernanceDirective);
        Assert.Single(branch.CommandLog);
        Assert.Equal(new GovernanceDirective(), s.ForkBranch(11, "最初", 0).GovernanceDirective);
        Assert.Equal(12000, s.GovernanceDirective.EffectiveCity.Budget);
        Assert.Equal(s.GovernanceDirective, s.ForkBranch(12, "此刻").GovernanceDirective);
    }

    [Fact]
    public void LaterAcknowledgmentCannotSilenceAReplayedEmergencyAfterSaving()
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-escort"));
        s.StepTo(35);
        s.MarkEventIdResolved("evt_rail_brief");
        s.StepTo(61);
        var urgent = ScenarioEvents.GetPendingDecision(s)!;
        s.MarkEventIdResolved(urgent.Id);
        string path = Path.Combine(Path.GetTempPath(), $"tide_branch_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(path, s, "缺油后");
            var loaded = SaveStore.Load(path, Sc).Session;
            var branch = loaded.ForkBranch(2, "重排物流", 60);
            Assert.True(branch.IsEventIdResolved("evt_rail_brief"));
            Assert.False(branch.IsEventIdResolved(urgent.Id));
            branch.Step();
            Assert.Equal("evt_shortage_alert", ScenarioEvents.GetPendingDecision(branch)?.Id);
            Assert.True(loaded.IsEventIdResolved(urgent.Id));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void LegacyCheckpointRecoversOnlyEarlierCommandsAndVerifiableAlerts()
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-escort"));
        s.StepTo(35);
        s.MarkEventIdResolved("evt_rail_brief");
        var earlier = new GovernanceDirective(BankRecap: 0, BeanPlots: 20);
        Approve(s, earlier);
        s.StepTo(61);
        s.MarkEventIdResolved("evt_shortage_alert");
        Approve(s, new GovernanceDirective(BeanPlots: 30));
        var snap = s.CaptureSessionSnapshot();
        var old = snap with { Checkpoints = snap.Checkpoints.Select(cp => cp with { Civil = null }).ToArray() };
        var loaded = CampaignSession.FromSessionSnapshot(Sc, old);
        var branch = loaded.ForkBranch(2, "旧档", 60);
        Assert.Equal(earlier, branch.GovernanceDirective);
        Assert.True(branch.IsEventIdResolved("evt_rail_brief"));
        Assert.False(branch.IsEventIdResolved("evt_shortage_alert"));
        branch.Step();
        Assert.Equal("evt_shortage_alert", ScenarioEvents.GetPendingDecision(branch)?.Id);
        Assert.Equal(30, loaded.GovernanceDirective.BeanPlots);
    }

    [Fact]
    public void AcknowledgmentAfterTheEveningCheckpointStaysOnParentOnly()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(60);
        Assert.Equal("evt_arrival", ScenarioEvents.GetPendingDecision(s)?.Id);
        s.MarkEventIdResolved("evt_arrival");
        Assert.Equal("evt_sowing", ScenarioEvents.GetPendingDecision(s)?.Id);
        var child = s.ForkBranch(2, "卸货时点", 60);
        Assert.Equal("evt_arrival", ScenarioEvents.GetPendingDecision(child)?.Id);
    }
}
