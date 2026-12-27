using Tide.Sim;

namespace Tide.Tests;

public sealed class DeepCouplingAlgorithmsTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    [Fact]
    public void TheaterMap_EdmondsKarpMaxFlowAndGridSolver_CoupleParallelCorridorsAndWorldFormations()
    {
        // Under East China Sea blockade, single earliest path bottleneck is 1,550/d (SC->CC->EC),
        // while Edmonds-Karp parallel multi-corridor flow aggregates SC->CC->EC + SC->EC + SW bypass up to 3,500/d.
        var singleDetour = TheaterMapEngine.FindEarliestRoute(EastAsia, "IND", "EC", blockedZones: ["ES"]);
        var multiFlow = TheaterMapEngine.ComputeMaxThroughputFlow(EastAsia, "IND", "EC", blockedZones: ["ES"]);
        Assert.True(multiFlow.Reachable);
        Assert.True(multiFlow.TotalMaxCapacity > singleDetour.BottleneckCapacity,
            $"Expected parallel max flow ({multiFlow.TotalMaxCapacity}) > single-path bottleneck ({singleDetour.BottleneckCapacity})");
        Assert.Equal(3500, multiFlow.TotalMaxCapacity);
        Assert.True(multiFlow.ActiveCorridorCount >= 4);

        // Closing coastal & central rail corridors out of SC reduces aggregate max flow accordingly
        var degradedFlow = TheaterMapEngine.ComputeMaxThroughputFlow(
            EastAsia, "IND", "EC", blockedZones: ["ES"], closedCorridors: ["EC-SC", "CC-SC"]);
        Assert.True(degradedFlow.Reachable);
        Assert.True(degradedFlow.TotalMaxCapacity < multiFlow.TotalMaxCapacity);

        // Blocking South China Sea cuts off IND->EC completely
        var cutFlow = TheaterMapEngine.ComputeMaxThroughputFlow(EastAsia, "IND", "EC", blockedZones: ["SS"]);
        Assert.False(cutFlow.Reachable);
        Assert.Equal(0, cutFlow.TotalMaxCapacity);

        // Order-independent grid convergence + UHV grid link bonus
        var baseGrids = TheaterMapEngine.EvaluateChinaGrids(EastAsia);
        var uhvGrids = TheaterMapEngine.EvaluateChinaGrids(EastAsia, gridLinkBonusPct: 30);
        Assert.True(uhvGrids.Single(g => g.ZoneId == "EC").EffectiveMargin >= baseGrids.Single(g => g.ZoneId == "EC").EffectiveMargin);

        // Live WorldMap formation redeployment reflects automatically in East Asia 15-zone TheaterSnapshot
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.EnsureWorldMap(Atlas);
        Assert.Equal(ReceiptStatus.Accepted, session.RedeployFormation(Atlas, "G3", "CHN_NORTH", "test").Status);
        var snap = session.EvaluateTheater(EastAsia);
        Assert.Equal("NE", snap.Deployments["G3"]);
        Assert.NotNull(snap.NetworkFlow);
        Assert.True(snap.NetworkFlow!.Reachable);
    }

    [Fact]
    public void WorldMap_SupplyLinesAndEncirclement_PenalizeIsolatedPocketsAndRewardEncirclements()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);

        // Core homeland province is fully supplied
        var coreSup = WorldMapEngine.ComputeSupplyStatus(Atlas, state, "CHN_EAST");
        Assert.True(coreSup.Supplied);
        Assert.False(coreSup.IsEncircled);
        Assert.Equal(100, coreSup.CombatModifierPct);

        // Isolated inland CHN occupation (POL_HOME with no connected CHN land neighbors) is encircled (-35% garrison)
        var pocket = state with
        {
            RegionControllers = new Dictionary<string, string>(state.RegionControllers, StringComparer.Ordinal)
            {
                ["POL_HOME"] = WorldMapEngine.PlayerNationCode
            }
        };
        var pocketSup = WorldMapEngine.ComputeSupplyStatus(Atlas, pocket, "POL_HOME");
        Assert.False(pocketSup.Supplied);
        Assert.True(pocketSup.IsEncircled);
        Assert.Equal(65, pocketSup.CombatModifierPct);

        // Connecting POL_HOME via GER_HOME (coastal) restores supply and lifts garrison power
        var connected = state with
        {
            RegionControllers = new Dictionary<string, string>(state.RegionControllers, StringComparer.Ordinal)
            {
                ["POL_HOME"] = WorldMapEngine.PlayerNationCode,
                ["GER_HOME"] = WorldMapEngine.PlayerNationCode
            }
        };
        Assert.True(WorldMapEngine.ComputeSupplyStatus(Atlas, connected, "POL_HOME").Supplied);
        Assert.True(WorldMapEngine.GarrisonPower(Atlas, connected, "POL_HOME") > WorldMapEngine.GarrisonPower(Atlas, pocket, "POL_HOME"));

        // Encircled enemy inland province (SOV loses SOV_WEST capital and SOV_FE coast, leaving SOV_SIB isolated) suffers -25% defense
        var sovBase = WorldMapEngine.CreateInitial(Atlas);
        sovBase.NationRelations["SOV"] = WorldDiplomaticStatus.AtWar;
        var baseEst = WorldMapEngine.EstimateOperationPlan(Atlas, sovBase, "SOV_SIB");
        Assert.False(baseEst.TargetEncircled);

        var sovEncircled = sovBase with
        {
            RegionControllers = new Dictionary<string, string>(sovBase.RegionControllers, StringComparer.Ordinal)
            {
                ["SOV_WEST"] = WorldMapEngine.PlayerNationCode,
                ["SOV_FE"] = WorldMapEngine.PlayerNationCode
            }
        };
        var encEst = WorldMapEngine.EstimateOperationPlan(Atlas, sovEncircled, "SOV_SIB");
        Assert.True(encEst.TargetEncircled);
        Assert.True(encEst.DefensePower < baseEst.DefensePower);
    }

    [Fact]
    public void WorldMap_SameRegionStagingBonus_MatchesPreviewAndLiveFrontlineBalance()
    {
        var staged = WorldMapEngine.CreateInitial(Atlas);
        staged.NationRelations["JPN"] = WorldDiplomaticStatus.AtWar;
        // G2 starts in CHN_NORTH (staging province for JPN_KOR)
        var stagedPreview = WorldMapEngine.EstimateOperationPlan(Atlas, staged, "JPN_KOR");
        Assert.True(stagedPreview.StagedAtOrigin);

        // Move G2 away from CHN_NORTH so no ground unit is staged at origin
        var unstaged = staged with
        {
            Formations = WorldMapEngine.GetFormations(staged)
                .Select(f => f.Id == "G2" ? f with { RegionId = "CHN_EAST" } : f)
                .ToArray()
        };
        var unstagedPreview = WorldMapEngine.EstimateOperationPlan(Atlas, unstaged, "JPN_KOR");
        Assert.False(unstagedPreview.StagedAtOrigin);
        Assert.True(stagedPreview.AttackPower > unstagedPreview.AttackPower);

        // Launching matches preview power 100% identically
        var launch = WorldMapEngine.ApplyAction(Atlas, staged, 0, "strike_region", "JPN", "JPN_KOR");
        Assert.True(launch.Success);
        Assert.Equal((stagedPreview.AttackPower, stagedPreview.DefensePower),
            WorldMapEngine.FrontlineBalance(Atlas, launch.State, launch.StartedOperation!));
    }

    [Fact]
    public void WorldMap_TacticalCounterAttackAI_PrefersUnguardedProvinceOverHeavilyDefendedOne()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);
        state.NationRelations["GBR"] = WorldDiplomaticStatus.AtWar;
        // GBR retains SEA_IND (adjacent to both IND_RAJ and DEI_OIL? Check IND_RAJ & SEA_IND; let's have CHN occupy IND_RAJ and AFR_SOUTH? Wait: IND_RAJ & SEA_IND both border each other).
        // Even cleaner: GBR holds GBR_HOME (coastal) and SEA_IND (adjacent to IND_RAJ); let CHN occupy IND_RAJ & SEA_IND while GBR holds AUS_DOM? Wait: AUS_DOM owner is AUS!
        // Use SOV: SOV owns SOV_WEST, SOV_SIB, SOV_FE. Let SOV hold SOV_SIB (land-adjacent to BOTH SOV_WEST and SOV_FE!).
        // CHN occupies SOV_WEST and SOV_FE. Reinforce SOV_WEST heavily (G1+G2+G3) and leave SOV_FE unguarded -> SOV must counter-attack SOV_FE!
        var sov = WorldMapEngine.CreateInitial(Atlas);
        sov.NationRelations["SOV"] = WorldDiplomaticStatus.AtWar;
        sov.RegionControllers["SOV_WEST"] = WorldMapEngine.PlayerNationCode;
        sov.RegionControllers["SOV_FE"] = WorldMapEngine.PlayerNationCode;
        sov.NationStrength["SOV"] = 85;
        sov = sov with
        {
            Formations = WorldMapEngine.GetFormations(sov)
                .Select(f => f.Domain == MilitaryDomain.Ground ? f with { RegionId = "SOV_WEST" } : f)
                .ToArray()
        };
        var adv = WorldMapEngine.AdvanceDay(Atlas, sov, 4);
        var counterOp = WorldMapEngine.GetActiveOperations(adv.State).SingleOrDefault(o => !o.IsPlayerAttack);
        Assert.NotNull(counterOp);
        Assert.Equal("SOV_FE", counterOp!.TargetRegionId);
    }

    [Fact]
    public void Diplomacy_CancelDisclosureRevertsWorldMapSync_ClosingFarmingExploit()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.EnsureWorldMap(Atlas);
        session.StepTo(10);

        int opBefore = session.WorldMap!.NationOpinions["GBR"];
        int thBefore = WorldMapEngine.GetNationThreat(session.WorldMap, "GBR");
        int tenBefore = session.WorldMap.WorldTension;

        var sched = session.Submit(CommandEnvelope.ScheduleDisclosure(
            session.NextRequestId("test"),
            new("exploit_check", "测试互惠", 20, DisclosureContent.BatchReceipt, DiplomaticStance.Pledge, ["GBR"])),
            session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, sched.Status);
        Assert.True(session.WorldMap.NationOpinions["GBR"] > opBefore);

        var cancel = session.Submit(CommandEnvelope.CancelDisclosure(
            session.NextRequestId("test"), "exploit_check"),
            session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, cancel.Status);
        Assert.Equal(opBefore, session.WorldMap.NationOpinions["GBR"]);
        Assert.Equal(thBefore, WorldMapEngine.GetNationThreat(session.WorldMap, "GBR"));
        Assert.Equal(tenBefore, session.WorldMap.WorldTension);
    }

    [Fact]
    public void GrandCampaign_UnlocksDiplomacy_PropagatesDecisionsToWorldMap_AndPersistsStructuralBonuses()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);
        session.EnsureWorldMap(Atlas);
        session.EnterGrandCampaignMode(EastAsia, "test");
        session.AdvanceGrandCampaignDays(EastAsia, 5, false, "test");

        // 1. Scheduling & forecasting disclosures now works past Day 90 in Grand Campaign!
        int gcDay = session.StrategicDay;
        int crisisBefore = session.GrandCampaign!.Crisis;
        var discPlan = new DisclosurePlan("gc_pledge", "续局互惠照会", gcDay + 7,
            DisclosureContent.BatchReceipt, DiplomaticStance.Pledge, ["GBR", "USA"]);
        var fc = DiplomacyEngine.ForecastDisclosure(session, discPlan, 30);
        Assert.Equal(gcDay + 30, fc.EndDay);

        var rc = session.Submit(CommandEnvelope.ScheduleDisclosure(session.NextRequestId("test"), discPlan), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);
        Assert.True(session.GrandCampaign.Crisis < crisisBefore);

        // 2. Grand decision with CoalitionDelta < 0 genuinely de-escalates WorldMap coalition & tension!
        var coalWm = session.WorldMap! with
        {
            WorldTension = 78,
            CoalitionMembers = ["GBR", "FRA", "HOL"]
        };
        var deesc = WorldMapEngine.ApplyGrandDecisionSync(Atlas, coalWm,
            new GrandChoice("coalition_deescalate", "白皮书降温", "", TrustDelta: 14, CrisisDelta: -18, CoalitionDelta: -2));
        Assert.True(deesc.WorldTension < 78);
        Assert.Single(deesc.CoalitionMembers!);

        // 3. Structural decision carryover (oil_modernize +25% overseas oil; open_far_east_line +14/d overland oil)
        var wmWithOil = session.WorldMap! with
        {
            RegionControllers = new Dictionary<string, string>(session.WorldMap.RegionControllers, StringComparer.Ordinal)
            {
                ["DEI_OIL"] = WorldMapEngine.PlayerNationCode
            }
        };
        var (baseOil, _, _, _) = GrandCampaignEngine.EvaluateOverseasYield(Atlas, wmWithOil, false, false, false, hasModernizedOil: false);
        var (modOil, _, _, _) = GrandCampaignEngine.EvaluateOverseasYield(Atlas, wmWithOil, false, false, false, hasModernizedOil: true);
        Assert.True(modOil > baseOil);

        // Advance until dec_1936_far_east_rail triggers, pick open_far_east_line, verify AppliedDecisionChoices persists in SaveStore
        for (int i = 0; i < 10 && session.GrandCampaign!.PendingDecision?.Id != "dec_1936_far_east_rail"; i++)
        {
            session.AdvanceGrandCampaignDays(EastAsia, 120, stopOnEvent: true, "test");
            if (session.GrandCampaign!.PendingDecision is { } p && p.Id != "dec_1936_far_east_rail")
                session.ResolveGrandDecision(p.Choices[0].Id, "test");
        }
        Assert.Equal("dec_1936_far_east_rail", session.GrandCampaign!.PendingDecision?.Id);
        Assert.Equal(ReceiptStatus.Accepted, session.ResolveGrandDecision("open_far_east_line", "test").Status);
        Assert.True(session.GrandCampaign.HasDecisionChoice("open_far_east_line"));

        // Even under South China Sea blockade, overland far-east line supplies +14/day oil!
        session.Submit(CommandEnvelope.TheaterOrder(session.NextRequestId("test"), new("IND", "EC", ["ES", "SS"])), session.CurrentRevision);
        session.AdvanceGrandCampaignDays(EastAsia, 1, false, "test");
        Assert.True(session.GrandCampaign.LastFlow.MaritimeFuelImport >= 14);

        string tmpSave = Path.Combine(Path.GetTempPath(), $"tide_deep_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tmpSave, session, "深度耦合测试");
            var loaded = SaveStore.Load(tmpSave, BaseScenario);
            Assert.True(loaded.Session.GrandCampaign!.HasDecisionChoice("open_far_east_line"));
        }
        finally
        {
            if (File.Exists(tmpSave)) File.Delete(tmpSave);
            if (File.Exists(tmpSave + ".bak")) File.Delete(tmpSave + ".bak");
        }
    }

    [Fact]
    public void HistoryStrategy_AndSituationDirector_ReactToLiveWorldMapFrontlineState()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.EnsureWorldMap(Atlas);
        session.StepTo(10);

        // 1. Capture JPN_HOME -> pacific_1941 historical archive premise vanishes dynamically!
        var baseStrat = session.EvaluateStrategy();
        var pacBefore = baseStrat.Archives.Single(a => a.Id == "pacific_1941");
        Assert.NotEqual(ArchiveValidity.PremiseVanished, pacBefore.Validity);

        Assert.True(session.ApplyWorldMapAction(Atlas, "declare_war", "JPN", "JPN_HOME", "test").Receipt.Status == ReceiptStatus.Accepted);
        session.StepTo(12);
        Assert.True(session.ApplyWorldMapAction(Atlas, "strike_region", "JPN", "JPN_HOME", "test").Receipt.Status == ReceiptStatus.Accepted);
        for (int i = 0; i < 12 && session.WorldMap!.RegionControllers["JPN_HOME"] == "JPN"; i++) session.Step();
        Assert.Equal("CHN", session.WorldMap!.RegionControllers["JPN_HOME"]);

        var afterStrat = session.EvaluateStrategy();
        var pacAfter = afterStrat.Archives.Single(a => a.Id == "pacific_1941");
        Assert.Equal(ArchiveValidity.PremiseVanished, pacAfter.Validity);

        // 2. Active enemy counter-attack surfaces critical WorldDeploy alert in SituationDirector!
        var caSession = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        caSession.EnsureWorldMap(Atlas);
        caSession.ApplyWorldMapAction(Atlas, "declare_war", "JPN", "JPN_KOR", "test");
        caSession.StepTo(2);
        caSession.ApplyWorldMapAction(Atlas, "strike_region", "JPN", "JPN_KOR", "test");
        for (int i = 0; i < 15 && WorldMapEngine.GetActiveOperations(caSession.WorldMap!).All(o => o.IsPlayerAttack); i++)
            caSession.Step();

        var brief = SituationDirector.Evaluate(caSession, EastAsia);
        Assert.Contains(brief.Alerts, a => a.Severity == AlertSeverity.Critical && a.Target == ActionTarget.WorldDeploy && a.TargetArg == "JPN_KOR");
    }
}
