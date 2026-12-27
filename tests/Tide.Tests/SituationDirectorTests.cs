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
