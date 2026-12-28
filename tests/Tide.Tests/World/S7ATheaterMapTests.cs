using Tide.Sim;

namespace Tide.Tests;

public sealed class S7ATheaterMapTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    [Fact]
    public void EastAsiaTopology_MatchesP1Spec_12LandAnd3SeaZones()
    {
        Assert.Equal(15, EastAsia.Zones.Length);
        Assert.Equal(12, EastAsia.Zones.Count(z => !z.Sea));
        Assert.Equal(3, EastAsia.Zones.Count(z => z.Sea));
        Assert.Equal(7, EastAsia.Zones.Count(z => z.Owner == "CHN"));
        Assert.Equal(27, EastAsia.Corridors.Length);
    }

    [Fact]
    public void EarliestArrivalPathfinding_ReroutesCleanlyAroundEastChinaSeaBlockade()
    {
        // Unblocked: IND -> SS (2d) -> ES (1d) -> EC (1d) = 4 days, bottleneck 3500
        var direct = TheaterMapEngine.FindEarliestRoute(EastAsia, "IND", "EC");
        Assert.True(direct.Reachable);
        Assert.Equal(4, direct.TotalDays);
        Assert.Equal(3500, direct.BottleneckCapacity);
        Assert.Equal(["IND", "SS", "ES", "EC"], direct.NodeIds);
        Assert.Equal(0, direct.SeaTransshipments);

        // East China Sea blockaded -> reroutes via South China Sea -> Pearl River Delta -> Central/East China!
        // IND -> SS (2d) -> SC (1d) -> CC (1d) -> EC (1d) = 5 days, bottleneck 1550 (beats SC->EC direct 2d which is also 5d with 1300 cap!)
        var detour = TheaterMapEngine.FindEarliestRoute(EastAsia, "IND", "EC", blockedZones: ["ES"]);
        Assert.True(detour.Reachable);
        Assert.Equal(5, detour.TotalDays);
        Assert.Equal(1550, detour.BottleneckCapacity);
        Assert.Equal(["IND", "SS", "SC", "CC", "EC"], detour.NodeIds);
        Assert.Equal(1, detour.SeaTransshipments);

        // Blocking South China Sea cuts off maritime oil from Borneo completely
        var cut = TheaterMapEngine.FindEarliestRoute(EastAsia, "IND", "EC", blockedZones: ["SS"]);
        Assert.False(cut.Reachable);
    }

    [Fact]
    public void RegionalGrids_TransferWestToEastSurplus_AndDetectPortBerthContention()
    {
        var grids = TheaterMapEngine.EvaluateChinaGrids(EastAsia);
        Assert.Equal(7, grids.Length);
        // East China local margin is only 135-130=5, boosted via West-to-East transfer to >=15!
        var ecGrid = grids.Single(g => g.ZoneId == "EC");
        Assert.True(ecGrid.NetTransfer > 0);
        Assert.True(ecGrid.EffectiveMargin >= 15);

        // Closing key east-west corridors removes East China grid inflow
        var isolatedGrids = TheaterMapEngine.EvaluateChinaGrids(EastAsia, closedCorridors: ["EC-CC", "NC-EC", "EC-SC"]);
        Assert.Equal(5, isolatedGrids.Single(g => g.ZoneId == "EC").EffectiveMargin);
        Assert.Equal("偏紧", isolatedGrids.Single(g => g.ZoneId == "EC").StatusLabel);

        // Port congestion at Shanghai when S1 carrier group is docked/escorting + oil tanker route active
        var direct = TheaterMapEngine.FindEarliestRoute(EastAsia, "IND", "EC");
        var ports = TheaterMapEngine.EvaluateMajorPorts(EastAsia, TheaterDirective.DefaultDeployments(), direct, escortActive: true);
        var shanghai = ports.Single(p => p.ZoneId == "EC");
        Assert.True(shanghai.Congested);
        Assert.Equal(88, shanghai.UtilizationPercent);
    }

    [Fact]
    public void RedeployEstimation_AndSessionPersistence_WorkDeterministically()
    {
        // Aviation redeploys across China in 1 day; Ground forces use land-only corridors
        Assert.Equal(1, TheaterMapEngine.EstimateRedeployDays(EastAsia, "A1", "EC", "NE"));
        Assert.Equal(2, TheaterMapEngine.EstimateRedeployDays(EastAsia, "G1", "EC", "NE")); // EC->NC (1) -> NE (1)

        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(35);
        var dir = new TheaterDirective("IND", "EC", ["ES"], [], new() { ["S1"] = "YS", ["G3"] = "NE" });
        var rc = session.Submit(CommandEnvelope.TheaterOrder(session.NextRequestId("test"), dir), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);

        var snap = session.EvaluateTheater(EastAsia);
        Assert.Equal(5, snap.ActiveRoute.TotalDays);
        Assert.Equal("YS", snap.Deployments["S1"]);
        Assert.Equal("NE", snap.Deployments["G3"]);

        string tmpSave = Path.Combine(Path.GetTempPath(), $"tide_s7a_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tmpSave, session, "S7A战区存档");
            var loaded = SaveStore.Load(tmpSave, BaseScenario);
            Assert.Equal(["ES"], loaded.Session.TheaterDirective.BlockedZones!);
            Assert.Equal("YS", loaded.Session.TheaterDirective.EffectiveDeployments["S1"]);
        }
        finally
        {
            if (File.Exists(tmpSave)) File.Delete(tmpSave);
            if (File.Exists(tmpSave + ".bak")) File.Delete(tmpSave + ".bak");
        }
    }
}
