using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class ShortageResponseTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static CampaignSession Open()
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-escort"));
        s.StepTo(61);
        return s;
    }

    [Theory]
    [InlineData("release_500", 75)]
    [InlineData("keep_hold", 100)]
    public void OptionPreviewMatchesAnIndependentRun(string id, int percent)
    {
        var s = Open();
        string Snapshot() => JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var before = Snapshot();
        var alert = ScenarioEvents.GetPendingDecision(s)!;
        var first = ScenarioEvents.PreviewShortage(s, alert);
        var repeat = ScenarioEvents.PreviewShortage(s, alert);
        Assert.Equal(first.Options, repeat.Options);
        Assert.Equal(before, Snapshot());
        var option = first.Options.Single(o => o.Id == id);
        var actual = Open();
        if (option.Command is { } cmd)
            Assert.Equal(ReceiptStatus.Accepted, actual.Submit(cmd with { RequestId = actual.NextRequestId() }, actual.CurrentRevision).Status);
        Assert.Equal(66, actual.World.TotalFuelGap);
        actual.StepTo(68);
        int added = actual.History.Where(d => d.Day > 61).Sum(d => d.FuelGap);
        Assert.Equal(percent, actual.World.Planted * 100 / Sc.Rules.FarmDemand);
        Assert.Contains($"新增交通缺油 {added:N0} 份", option.PreviewText);
        Assert.Contains($"春耕 {percent}%", option.PreviewText);
        Assert.Contains($"港余 {actual.World.Stocks.Single(r => r.Id == "S").Fuel:N0} 份", option.PreviewText);
    }

    [Fact]
    public void AReleasedOrExpiredReservationCannotBeSpentTwice()
    {
        var s = Open();
        var alert = ScenarioEvents.GetPendingDecision(s)!;
        var release = CommandEnvelope.Reserve(s.NextRequestId(), "S", -1000);
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(release, s.CurrentRevision).Status);
        var result = ScenarioEvents.PreviewShortage(s, alert);
        Assert.False(result.Options[0].Enabled);
        Assert.Null(result.Options[0].Command);
        Assert.Contains("新增交通缺油", result.Options[1].PreviewText);
        s.MarkEventIdResolved(alert.Id);
        Assert.Throws<InvalidOperationException>(() => ScenarioEvents.PreviewShortage(s, alert));
        var other = Open();
        other.Step();
        Assert.Throws<InvalidOperationException>(() => ScenarioEvents.PreviewShortage(other, alert));
    }
}
