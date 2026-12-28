using Tide.Sim;
using System.Text.Json;

namespace Tide.Tests;

public sealed class SowingCouncilTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public void ForecastBeforeAndAtTheWindowMatchesActualReply(int day)
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-escort"));
        if (day > 0) s.StepTo(day);
        string Snapshot() => JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        string before = Snapshot();
        var d = ScenarioEvents.Deliberate(s, "prop_sowing_full");
        Assert.Contains("交通缺油 66", d.ChairSummary);
        Assert.Contains("播种 2,000 → 1,000", d.SplitSuggestion);
        Assert.Contains("累计缺油 333 → 0", d.SplitSuggestion);
        Assert.Equal(5, d.Votes.Length);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void ExistingStockCanChangeTheGrainProposalAndMustMatchTheTelegram()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(57);
        s.Submit(CommandEnvelope.Freight(s.NextRequestId(), "EARLY", "S", "A", Cargo.Fuel, 500), s.CurrentRevision);
        s.StepTo(60);
        s.MarkEventIdResolved("evt_arrival");
        var d = ScenarioEvents.Deliberate(s, "prop_grain_first");
        Assert.Contains(ScenarioEvents.PreviewSowing(s).Options[2].Summary, d.ChairSummary);
        Assert.Contains("春耕 75%", d.ChairSummary);
        Assert.Contains("播种 1,500 → 2,000", d.SplitSuggestion);
        Assert.False(d.CanEnact);
    }

    [Fact]
    public void ActivePlanCanBeUnderfundedAndPastWindowUsesRecordedResults()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(60);
        s.Submit(CommandEnvelope.Reserve(s.NextRequestId(), "S", 5500), s.CurrentRevision);
        var d = ScenarioEvents.Deliberate(s, "prop_sowing_full");
        Assert.True(d.AlreadyActive);
        Assert.Contains("最多可锁 500", Assert.Single(d.HardConflicts));
        Assert.False(d.CanEnact);
        s.StepTo(65);
        var result = ScenarioEvents.Deliberate(s, "prop_sowing_full");
        Assert.Contains("实际播种 500 / 2,000", result.SplitSuggestion);
        Assert.Null(result.Command);
        Assert.False(result.CanSubmit);
    }
}
