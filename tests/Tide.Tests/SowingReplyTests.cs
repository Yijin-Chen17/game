using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class SowingReplyTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static CampaignSession Open(string plan, bool early = false)
    {
        var s = new CampaignSession(Sc, Sc.Select(plan));
        if (early)
        {
            s.StepTo(57);
            var freight = CommandEnvelope.Freight(s.NextRequestId(), "PRE", "S", "A", Cargo.Fuel, 500);
            Assert.Equal(ReceiptStatus.Accepted, s.Submit(freight, s.CurrentRevision).Status);
        }
        s.StepTo(60);
        s.MarkEventIdResolved("evt_arrival");
        return s;
    }

    [Theory]
    [InlineData("port-escort", false, 0, 2000, 0)]
    [InlineData("port-escort", true, 1, 1500, 0)]
    [InlineData("port-escort", true, 2, 1500, 0)]
    [InlineData("rail-escort", false, 0, 2000, 66)]
    [InlineData("rail-escort", false, 1, 1000, 0)]
    public void EverySelectedReplyMatchesActualSettlements(string plan, bool early, int index, int planted, int shortage)
    {
        var s = Open(plan, early);
        string Snapshot() => JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var before = Snapshot();
        var option = ScenarioEvents.PreviewSowing(s).Options[index];
        var quote = SowingReply.Evaluate(s, option.Command!);
        Assert.Equal((planted, shortage), (quote.Planted, quote.SameDayGap));
        Assert.Contains($"春耕 {planted / 20}%", option.Summary);
        Assert.Equal(before, Snapshot());
        s.Submit(option.Command! with { RequestId = s.NextRequestId() }, s.CurrentRevision);
        s.StepTo(65);
        Assert.Equal(s.World.Planted, quote.Planted);
        Assert.Equal(s.World.Sowing!.Late, quote.LateByClose);
        Assert.Equal(s.History.Where(d => d.Day >= 61).Sum(d => d.FuelGap), quote.Gap);
        Assert.Throws<InvalidOperationException>(() => ScenarioEvents.PreviewSowing(s));
    }

    [Fact]
    public void ClosedTrackAndLowFreeStockAreNotAFullHarvest()
    {
        var s = Open("port-escort");
        s.Submit(CommandEnvelope.Policy(s.NextRequestId(), new(Closed: ["SA"])), s.CurrentRevision);
        s.Submit(CommandEnvelope.Reserve(s.NextRequestId(), "S", 5500), s.CurrentRevision);
        var reply = ScenarioEvents.PreviewSowing(s).Options[0];
        Assert.Contains("实锁 500", reply.Summary);
        Assert.Contains("春耕 0%", reply.Summary);
        Assert.Contains("8.00", reply.PreviewText);
        s.MarkEventResolved(61);
        Assert.Throws<InvalidOperationException>(() => ScenarioEvents.PreviewSowing(s));
    }
}
