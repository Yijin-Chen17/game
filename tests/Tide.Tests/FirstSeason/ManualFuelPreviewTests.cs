using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class ManualFuelPreviewTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static CampaignSession Start(int day, string id = "port-escort")
    {
        var s = new CampaignSession(Sc, Sc.Select(id));
        s.StepTo(day);
        return s;
    }

    [Theory]
    [InlineData(61, 63, 66, 500)]
    [InlineData(62, 63, 66, 500)]
    [InlineData(64, null, null, 0)]
    [InlineData(89, 90, null, 0)]
    public void QuoteUsesActualDeparturesAndDeliveryCutoff(int day, int? sent, int? usable, int late)
    {
        var s = Start(day);
        string Snapshot() => JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        string before = Snapshot();
        var q = new ManualFuelPreview(s);
        Assert.Equal(before, Snapshot());
        Assert.Equal((sent, usable, late), (q.FirstDeparture, q.FirstUsable, q.Late));
        Assert.True(q.Risk);
        int past = s.World.TotalFuelGap;
        Assert.Equal(ReceiptStatus.Accepted, q.Confirm(s)!.Status);
        string committed = Snapshot();
        Assert.Null(q.Confirm(s));
        Assert.Equal(committed, Snapshot());
        s.StepTo(90);
        Assert.Equal(q.ProposedGap, s.World.TotalFuelGap - past);
        Assert.Equal(q.ProposedFirstGap, s.History.FirstOrDefault(d => d.Day > day && d.FuelGap > 0)?.Day);
        Assert.Equal(q.Forecast.Draft.Planted, s.World.Planted);
        Assert.Equal(q.Received, s.History.SelectMany(d => d.Entries).Where(e => e.Site == "A" && e.Phase == Phase.Arrival &&
            e.Ref?.StartsWith(q.Code + "/") == true).Sum(e => e.Change));
    }

    [Fact]
    public void ReplacingSessionOrAdvancingOneDayInvalidatesTheOffer()
    {
        var s = Start(60);
        var q = new ManualFuelPreview(s);
        Assert.Null(q.Confirm(Start(60)));
        s.Step();
        Assert.Null(q.Confirm(s));
        Assert.Empty(s.PendingManualFreight);
    }

    [Fact]
    public void AnInsufficientFreeBalanceNeverCreatesAJob()
    {
        var s = Start(61, "rail-escort");
        var q = new ManualFuelPreview(s);
        Assert.True(q.Free < 500);
        Assert.False(q.Forecast.AllDraftCommandsAccepted);
        Assert.Null(q.Confirm(s));
        Assert.Empty(s.PendingManualFreight);
    }
}
