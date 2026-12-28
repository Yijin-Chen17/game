using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class PowerPriorityTrialTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Fact]
    public void D61PriorityUnder160ChangesProductionAndTransportButNotLivePolicy()
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-stay"));
        s.StepTo(60);
        string Original() => JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var before = Original();
        var f = ForecastEngine.Compare(s, new(1, 7, [], IncludePower: true));
        var t = f.PowerTrial!;
        Assert.Equal(61, t.Day);
        Assert.Equal(t.Rail, t.Factory);
        Assert.Equal(200, t.Rail.Supply);
        Assert.Equal(10, t.Rail.Unused);
        Assert.Equal(new PowerOutcome(160, 80, 40, 20, 20, 40, 106, 0, -30), t.LimitedRail);
        Assert.Equal(new PowerOutcome(160, 80, 40, 0, 40, 80, 140, 0, -30), t.LimitedFactory);
        Assert.Equal(0, t.LimitedRail.Unused);
        Assert.Equal(0, t.LimitedFactory.Unused);
        Assert.Equal(before, Original());
        Assert.Null(ForecastEngine.Compare(s, new(2, 7, [])).PowerTrial);
    }

    [Theory]
    [InlineData(160, true)]
    [InlineData(160, false)]
    [InlineData(70, true)]
    [InlineData(191, false)]
    public void AcceptedDraftMatchesIndependentDayWithSamePolicy(int supply, bool factory)
    {
        var s = new CampaignSession(Sc, Sc.Select("rail-escort"));
        s.StepTo(60);
        var command = CommandEnvelope.Policy(s.NextRequestId("test"), new(supply, factory, ["AF"]));
        var t = ForecastEngine.Compare(s, new(1, 1, [command], IncludePower: true)).PowerTrial!;
        Assert.Equal(factory, t.FactoryFirst);
        var pick = factory ? t.Factory : t.Rail;
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(command, s.CurrentRevision).Status);
        var row = s.Step();
        Assert.Equal((row.GoodsOutput, row.FuelDemand, row.FuelGap, row.PowerMargin, row.Electric),
            (pick.Goods, pick.FuelDemand, pick.FuelGap, pick.Margin, pick.Rail > 0));
        Assert.Equal(Sc.Rules.CivilPower - row.CivilGap, pick.Civil);
        Assert.True(pick.Unused >= 0);
    }

    [Fact]
    public void NoRailNoInventedSavingsAndNoPreviewAfterClose()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(60);
        var t = ForecastEngine.Compare(s, new(1, 7, [], IncludePower: true)).PowerTrial!;
        Assert.Equal(t.LimitedRail, t.LimitedFactory);
        Assert.Equal(0, t.LimitedRail.Rail);
        Assert.Null(ForecastEngine.Compare(s, new(2, 0, [], IncludePower: true)).PowerTrial);
        s.StepTo(90);
        Assert.Null(ForecastEngine.Compare(s, new(3, 7, [], IncludePower: true)).PowerTrial);
    }
}
