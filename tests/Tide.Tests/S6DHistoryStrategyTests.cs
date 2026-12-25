using Tide.Sim;

namespace Tide.Tests;

public sealed class S6DHistoryStrategyTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Fact]
    public void CrossRegionButterflyEffect_MatchesAllHistoryJsGoldenCases()
    {
        (ButterflyConfig Cfg, int? Asia, int? Brit, int? DecDay, string Dec)[] cases =
        [
            (new(), 21, 42, 42, "unilateral"),
            (new(Show: DisclosureContent.Fair), null, 35, 42, "talks"),
            (new(Show: DisclosureContent.Fleet), null, 35, 42, "talks"),
            (new(Audience: "2"), null, 35, 42, "talks"),
            (new(VerifyDay: 34), 21, 35, 42, "talks"),
            (new(VerifyDay: 35), 21, 42, 42, "unilateral"),
            (new(UkChairs: 2), 21, 35, 42, "talks"),
            (new(Growth: 6), 21, 49, 56, "talks"),
            (new(GermanMandate: false), 21, 42, 49, "talks"),
            (new(Show: DisclosureContent.Fair, TravelDays: 8), null, 35, 42, "unilateral"),
            (new(FrenchOffer: false, GermanMandate: false), 21, null, null, "hold"),
            (new(Day: 28), 49, 35, 42, "talks")
        ];

        foreach (var c in cases)
        {
            var r = HistoryStrategyEngine.SimulateButterflyEffect(c.Cfg);
            Assert.Equal((c.Asia, c.Brit, c.DecDay, c.Dec), (r.AsiaInquiryDay, r.BritishGuaranteeDay, r.DecisionDay, r.Decision));
        }
    }

    [Fact]
    public void TradeJointVerification_AndWarMerging_MatchGdd05References()
    {
        var (_, earlyHist) = IndustrySocietyEngine.SimulateSupplyChain(IndustrySocietyEngine.ResolveSupplyPreset("domestic_early"));
        var rev0 = HistoryStrategyEngine.EvaluateTradeVerification(earlyHist, extensionDays: 0);
        Assert.Equal([new(63, "提议核验"), new(140, "撤回草案")], rev0);
        Assert.Empty(HistoryStrategyEngine.EvaluateTradeVerification(earlyHist, extensionDays: 30));

        var (_, barterHist) = IndustrySocietyEngine.SimulateSupplyChain(IndustrySocietyEngine.ResolveSupplyPreset("barter_trade"));
        Assert.Equal([new(119, "提议核验")], HistoryStrategyEngine.EvaluateTradeVerification(barterHist));

        var (_, blackHist) = IndustrySocietyEngine.SimulateSupplyChain(IndustrySocietyEngine.ResolveSupplyPreset("barter_blackout"));
        Assert.Equal([new(105, "提议核验")], HistoryStrategyEngine.EvaluateTradeVerification(blackHist));

        // War merging connected components
        var west = new ConflictNode("W", true, ["甲", "乙"], ["西"]);
        var east = new ConflictNode("E", true, ["丙", "丁"], ["东"]);
        var link = new ConflictNode("C", true, ["乙", "丙"], ["西"]);
        Assert.Equal(2, HistoryStrategyEngine.MergeActiveConflicts([west, east]).Length);
        var merged = HistoryStrategyEngine.MergeActiveConflicts([west, east, link]);
        Assert.Single(merged);
        Assert.True(merged[0].GlobalCandidate);
    }

    [Fact]
    public void FutureArchiveValidity_EvaluatesObservationsWithoutCalendarLock()
    {
        var bridge = new HistoricalArchiveSpec(
            "bridge", "卢沟桥事变", "1937-07-07",
            ["oldUnits"], ["contact"], new() { ["dispute"] = 50, ["alarm"] = 30, ["delay"] = 20 }, "说明");

        Assert.Equal(ArchiveValidity.PremiseVanished,
            HistoryStrategyEngine.AssessArchive(bridge, new() { ["oldUnits"] = false }).Validity);
        Assert.Equal(ArchiveValidity.InsufficientIntel,
            HistoryStrategyEngine.AssessArchive(bridge, new()).Validity);
        Assert.Equal(ArchiveValidity.ConditionsIncomplete,
            HistoryStrategyEngine.AssessArchive(bridge, new() { ["oldUnits"] = true, ["contact"] = false }).Validity);

        var partial = HistoryStrategyEngine.AssessArchive(bridge,
            new() { ["oldUnits"] = true, ["contact"] = true, ["dispute"] = true, ["delay"] = false });
        Assert.Equal((50, 80), (partial.MinMatchPercent, partial.MaxMatchPercent));

        var similar = HistoryStrategyEngine.AssessArchive(bridge,
            new() { ["oldUnits"] = true, ["contact"] = true, ["dispute"] = true, ["alarm"] = true, ["delay"] = false });
        Assert.Equal(ArchiveValidity.ContextSimilar, similar.Validity);
    }

    [Fact]
    public void CombinatorialGoalTrees_WeightedFloor_AndSandboxMode_MatchStrategyPy()
    {
        var sample = new Dictionary<string, double?> { ["自"] = 1, ["和"] = 1, ["工"] = 1, ["经"] = null };

        // 3 of 4 already satisfied -> True even while 4th is pending (null)!
        var k3 = new GoalNode(Op: CombineOp.AtLeastK, K: 3, Children:
        [
            new(LeafId: "自"), new(LeafId: "和"), new(LeafId: "工"), new(LeafId: "经")
        ]);
        Assert.True(HistoryStrategyEngine.EvaluateGoalTree(k3, sample, VictoryMode.Adaptive));

        // Required "经" is null -> pending (null)
        var reqPending = new GoalNode(Op: CombineOp.All, Children:
        [
            new(LeafId: "经"),
            new(Op: CombineOp.AtLeastK, K: 2, Children: [new(LeafId: "自"), new(LeafId: "和"), new(LeafId: "工")])
        ]);
        Assert.Null(HistoryStrategyEngine.EvaluateGoalTree(reqPending, sample, VictoryMode.Adaptive));

        // Sandbox always returns null regardless of tree
        Assert.Null(HistoryStrategyEngine.EvaluateGoalTree(k3, sample, VictoryMode.Sandbox));

        // Duplicate leaf scoring throws
        var dup = new GoalNode(Op: CombineOp.AtLeastK, K: 2, Children: [new(LeafId: "工"), new(LeafId: "工")]);
        Assert.Throws<InvalidOperationException>(() => HistoryStrategyEngine.EvaluateGoalTree(dup, sample, VictoryMode.Adaptive));

        // Weighted floor and target check (0.8 target, 0.5 floor)
        Assert.True(HistoryStrategyEngine.GradeWeighted([1.0, 0.5], [6, 4]).Passed);
        Assert.False(HistoryStrategyEngine.GradeWeighted([1.0, 0.5], [599, 401]).Passed);
        Assert.Null(HistoryStrategyEngine.GradeWeighted([null, 1.0], [1, 1]).Passed);
        Assert.True(HistoryStrategyEngine.GradeWeighted([null, 1.0], [0, 1]).Passed);
    }

    [Fact]
    public void SessionIntegration_DynamicVisionHistory_FixedLock_AndSandboxPersistence()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(42);

        // Adaptive switch preserves OriginalVisionTitle ("和平崛起") and increments RevisionCount
        var adaptDir = new StrategyDirective(VictoryMode.Adaptive, "工业强国", AxisWeights: HistoryStrategyEngine.VisionWeightPresets["工业强国"]);
        var rc1 = session.Submit(CommandEnvelope.StrategyVision(session.NextRequestId("test"), adaptDir), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc1.Status);
        Assert.Equal("和平崛起", session.StrategyDirective.OriginalVisionTitle);
        Assert.Equal("工业强国", session.StrategyDirective.VisionTitle);
        Assert.Equal(1, session.StrategyDirective.RevisionCount);

        // Switch to Fixed mode, then verify changing vision title is blocked
        var fixRc = session.Submit(CommandEnvelope.StrategyVision(session.NextRequestId("test"),
            session.StrategyDirective with { Mode = VictoryMode.Fixed }), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, fixRc.Status);
        var blocked = session.Submit(CommandEnvelope.StrategyVision(session.NextRequestId("test"),
            session.StrategyDirective with { Mode = VictoryMode.Fixed, VisionTitle = "全球秩序" }), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Rejected, blocked.Status);

        // Switch to Sandbox -> OverallPassed becomes null and persists across SaveStore
        var sbRc = session.Submit(CommandEnvelope.StrategyVision(session.NextRequestId("test"),
            session.StrategyDirective with { Mode = VictoryMode.Sandbox }), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, sbRc.Status);
        Assert.Null(session.EvaluateStrategy().OverallPassed);

        string tmpSave = Path.Combine(Path.GetTempPath(), $"tide_s6d_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tmpSave, session, "S6D沙盒存档");
            var loaded = SaveStore.Load(tmpSave, BaseScenario);
            Assert.Equal(VictoryMode.Sandbox, loaded.Session.StrategyDirective.Mode);
            Assert.Equal("和平崛起", loaded.Session.StrategyDirective.OriginalVisionTitle);
            Assert.Null(loaded.Session.EvaluateStrategy().OverallPassed);
        }
        finally
        {
            if (File.Exists(tmpSave)) File.Delete(tmpSave);
            if (File.Exists(tmpSave + ".bak")) File.Delete(tmpSave + ".bak");
        }
    }
}
