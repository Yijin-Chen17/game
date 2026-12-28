using Tide.Sim;

namespace Tide.Tests;

public sealed class SituationDirectorTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    [Fact]
    public void OpeningDay_RecommendsHandlingFirstTelegram()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        var brief = SituationDirector.Evaluate(session);

        Assert.Contains("第一幕", brief.ActLabel);
        Assert.Equal(2, brief.Goals.Length);
        Assert.NotEmpty(brief.Alerts);
        Assert.Equal(ActionTarget.EventModal, brief.Alerts[0].Target);
        Assert.Equal(AlertSeverity.ActionNeeded, brief.Alerts[0].Severity);
    }

    [Fact]
    public void FuelShortage_SurfacesCriticalAlertPointingToDispatch()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("rail-escort"));
        session.StepTo(61);
        var brief = SituationDirector.Evaluate(session);

        Assert.Contains(brief.Alerts, a => a.Severity == AlertSeverity.Critical && a.Target == ActionTarget.Dispatch);
        Assert.True(brief.Goals[0].AtRisk);
    }

    [Theory]
    [InlineData(63, 0, 1000)]
    [InlineData(64, 1000, 0)]
    public void EveningDeliveryCannotCountForSameMorningSowing(int day, int stock, int onTime)
    {
        var s = new CampaignSession(BaseScenario, BaseScenario.Select("grain-first"));
        s.StepTo(day);
        var brief = SituationDirector.Evaluate(s);
        Assert.Equal(50, brief.Goals[1].ProgressPercent);
        Assert.True(brief.Goals[1].AtRisk);
        Assert.Contains($"已到 {stock:N0}", brief.Goals[1].ProgressText);
        Assert.Contains($"可赶上 {onTime:N0}", brief.Goals[1].ProgressText);
        var alert = Assert.Single(brief.Alerts, a => a.Id == "alt_sow_urgent");
        Assert.Contains("1,000", alert.Title);
        Assert.Contains("D66", alert.Reason);
        Assert.Equal("timetable", alert.TargetArg);
        var loaded = CampaignSession.FromSessionSnapshot(BaseScenario, s.CaptureSessionSnapshot());
        Assert.Equal(brief.Goals[1], SituationDirector.Evaluate(loaded).Goals[1]);
        loaded.StepTo(65);
        Assert.Equal(1000, loaded.World.Planted);
        Assert.Equal(50, SituationDirector.Evaluate(loaded).Goals[1].ProgressPercent);
        Assert.DoesNotContain(SituationDirector.Evaluate(loaded).Alerts, a => a.Id == "alt_sow_urgent");
    }

    [Fact]
    public void PreviousEveningUnloadStillQualifiesAndPendingIsNotActual()
    {
        var s = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        s.StepTo(62);
        var brief = SituationDirector.Evaluate(s);
        Assert.False(brief.Goals[1].Completed);
        Assert.False(brief.Goals[1].AtRisk);
        Assert.Contains("可赶上 2,000", brief.Goals[1].ProgressText);
        s.StepTo(65);
        Assert.True(SituationDirector.Evaluate(s).Goals[1].Completed);
    }

    [Fact]
    public void PowerOutageNeverAppearsAsOnlyZeroFuelMissing()
    {
        var s = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        s.StepTo(9);
        s.Submit(CommandEnvelope.Policy(s.NextRequestId(), new(Power: 0)), s.CurrentRevision);
        s.Step();
        var goal = SituationDirector.Evaluate(s).Goals[0];
        Assert.Contains("民电", goal.ProgressText);
        Assert.DoesNotContain("缺油", goal.ProgressText);
        Assert.Equal(10, goal.ProgressPercent);
    }

    [Fact]
    public void GrandCampaignCrisis_ProducesFocusedGrandAlert()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);
        session.EnterGrandCampaignMode(EastAsia, "test");
        session.AdvanceGrandCampaignDays(EastAsia, 400, stopOnEvent: true, "test");

        var brief = SituationDirector.Evaluate(session, EastAsia);
        Assert.Contains("大战略", brief.ActLabel);
        Assert.Contains(brief.Alerts, a => a.Target == ActionTarget.Grand);
    }
}
