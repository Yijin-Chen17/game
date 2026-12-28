using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class GrandStorageMovementTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    [Fact]
    public void LongCampaignActualStockDeltasMatchClosingMinusOpeningAndOverflowIsNotIncome()
    {
        var s = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        s.StepTo(90);
        s.EnterGrandCampaignMode(EastAsia, "test");
        s.AdvanceGrandCampaignDays(EastAsia, 3000, false, "test");
        var opening = s.GrandCampaign!;
        s.AdvanceGrandCampaignDays(EastAsia, 1, false, "test");
        var end = s.GrandCampaign!;
        var flow = end.LastFlow;
        Assert.NotNull(flow.Storage);
        Assert.Equal(end.Fuel - opening.Fuel, flow.StoredFuelDelta);
        Assert.Equal(end.ControlUnits - opening.ControlUnits, flow.StoredControlDelta);
        Assert.Equal(end.Goods - opening.Goods, flow.StoredGoodsDelta);
        Assert.Equal(end.Treasury - opening.Treasury, flow.StoredTreasuryDelta);
        if (opening.ControlUnits == 2000 && flow.ControlDelta > 0)
            Assert.Equal(0, flow.StoredControlDelta);
        Assert.Equal(3, GrandStorageMovement.Overflow(4, 1));
        Assert.Equal(2, GrandStorageMovement.Unmet(-5, -3));
    }

    [Fact]
    public void OlderGrandFlowJsonOmitsNewOptionalReconciliationAndFallsBack()
    {
        var old = new GrandDayFlow(4, 2, 5, 8, 0, 0, 0);
        var json = JsonSerializer.Serialize(old, Scenario.JsonOptions);
        Assert.DoesNotContain("storage", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("storedFuelDelta", json, StringComparison.OrdinalIgnoreCase);
        var loaded = JsonSerializer.Deserialize<GrandDayFlow>(json, Scenario.JsonOptions)!;
        Assert.Null(loaded.Storage);
        Assert.Equal(4, loaded.StoredFuelDelta);
        Assert.Equal(2, loaded.StoredControlDelta);
    }
}
