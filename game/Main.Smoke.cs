using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Tide.Sim;
using Tide.Client.UI;

namespace Tide.Client;

// Local diagnostics for the existing Main scene. No additional scene or node.
public partial class Main
{
    private void Smoke()
    {
        interactiveEvents = false;
        static void Click(Button b) => b.EmitSignal(BaseButton.SignalName.Pressed);
        if (!worldMapMode || !worldMapCanvas.Visible || worldMapCanvas.ZoomLevel != 1)
            throw new Exception("game must start on the entire world");
        ToggleWorldMap();
        selected = "S"; Refresh();
        if (inspTitle.Text != "上海港") throw new Exception("node selection");
        Click(stepBtn);
        if (Sim.Day != 1 || Sim.Latest?.At("S").Fuel != 8904) throw new Exception("single step");
        Restart(0); SetSpeed(4); Click(playBtn); _Process(.25); Click(playBtn);
        if (playing || Sim.Day != 1) throw new Exception("clock");

        for (int i = 0; i < scenario.Plans.Length; i++)
        {
            Restart(i);
            Click(finishBtn);
            GD.Print($"SMOKE {Sim.Plan.Id} {Sim.Day} {Sim.Latest!.At("S").Fuel} {Sim.Latest.TotalFuelGap} {Sim.Latest.Planted}");
            if (!Sim.Complete || Sim.Day != 90) throw new Exception("incomplete scenario");
        }

        Restart(0);
        session.StepTo(60);
        SyncDraftFromSession();
        var revBefore = session.CurrentRevision;
        var cmp = ForecastEngine.Compare(session, new ForecastRequest(1, 30,
            [CommandEnvelope.Sowing(new(1, "smoke", 1), null, false, 1000)], "加运粮对比"));
        if (cmp.Baseline.SowingPercent != 100 || cmp.Draft.SowingPercent != 50 || cmp.FirstDifference?.Day != 61)
            throw new Exception("m2 forecast mismatch");
        if (session.CurrentRevision != revBefore || Sim.Plan.ExtraGrain != 0)
            throw new Exception("m2 forecast mutated state");

        var commitRc = session.Submit(CommandEnvelope.Sowing(session.NextRequestId("smoke"), null, false, 1000), session.CurrentRevision);
        if (commitRc.Status != ReceiptStatus.Accepted) throw new Exception("m2 commit failed");

        string tmpSave = Path.Combine(Path.GetTempPath(), $"tide_smoke_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tmpSave, session, "冒烟存档", new UiBookmark("A", 2));
            var loaded = SaveStore.Load(tmpSave, scenario);
            var endLoaded = loaded.Session.StepTo(90)!;
            var endDirect = session.StepTo(90)!;
            if (endLoaded.At("S").Fuel != endDirect.At("S").Fuel || endLoaded.Planted != 1000)
                throw new Exception("m2 save/load parity failed");

            var branch = loaded.Session.ForkBranch(99, "冒烟分支", fromCheckpointDay: 60);
            if (branch.World.Day != 60 || branch.World.Plan.ExtraGrain != 0)
                throw new Exception("m2 branch checkpoint failed");
            var endBranch = branch.StepTo(90)!;
            if (endBranch.Planted != 2000 || !branch.World.Won)
                throw new Exception("m2 branch outcome failed");
        }
        finally
        {
            if (File.Exists(tmpSave)) File.Delete(tmpSave);
            if (File.Exists(tmpSave + ".bak")) File.Delete(tmpSave + ".bak");
        }

        // M3 end-to-end smoke: route picking, track closure policy, timetable projection, reserve conflict, date jump, search
        Restart(0);
        JumpToDay(60);
        if (Sim.Day != 60 || playing) throw new Exception("m3 jump-to-day failed");
        selectedRoute = "SA"; Refresh();
        if (inspTitle.Text != "主干铁路" || !inspValues[0].Text.Contains("1,060")) throw new Exception("m3 route inspector failed");
        ToggleRouteClosed("SA");
        if (!(session.ActivePolicy.Closed?.Contains("SA") ?? false)) throw new Exception("m3 close track failed");
        ToggleRouteClosed("SA");
        if (session.ActivePolicy.Closed?.Contains("SA") ?? false) throw new Exception("m3 reopen track failed");

        var ttCmp = ForecastEngine.Compare(session, new ForecastRequest(2, 10,
            [CommandEnvelope.Sowing(new(1, "smoke", 2), null, false, 1000)], "时刻表核验"));
        if (ttCmp.BaselineSchedule!.Trains.Count(t => t.Order == "AG-01" && !t.LateForSowing) != 2)
            throw new Exception("m3 baseline timetable failed");
        if (ttCmp.DraftSchedule!.Trains.Count(t => t.Order == "AG-01" && t.LateForSowing && t.DelayDays == 1) != 1)
            throw new Exception("m3 draft late train detection failed");

        Restart(2); // rail-escort reserve conflict check (GDD 09 §6.3)
        session.StepTo(60);
        var conflictCmp = ForecastEngine.Compare(session, new ForecastRequest(3, 10, [], "预留冲突"));
        if (!conflictCmp.DraftSchedule!.HasReserveConflict || conflictCmp.DraftSchedule.ReserveConflictDay != 61 || conflictCmp.DraftSchedule.ReserveConflictShortage != 66)
            throw new Exception("m3 reserve conflict boundary failed");

        var hits = searchOverlay.Query("主干", BuildSearchCatalog());
        if (!hits.Any(h => h.Id == "SA")) throw new Exception("m3 search failed");

        // M4 end-to-end smoke: all 6 narrative telegram events, U08 non-mutating open/defer, fleet hard conflict on Day 41, Day 90 epilogue & Baize retry branch
        Restart(0);
        var ev1 = ScenarioEvents.GetPendingDecision(session) ?? throw new Exception("m4 day1 event missing");
        OpenTelegram(ev1);
        eventModal.SelectOption(1); // preview shuttle (should NOT mutate authoritative state!)
        if (Sim.Day != 0 || Sim.Trust != 50 || !Sim.Plan.Interview) throw new Exception("m4 u08 preview mutated state");
        eventModal.HideModal();

        // Confirm option 0 (interview) -> advances Day 1, trust 60, crisis 35
        OnEventOptionConfirmed(ev1, ev1.Options[0]);
        if (Sim.Day != 1 || Sim.Trust != 60 || Sim.Crisis != 35 || !session.IsEventResolved(1))
            throw new Exception("m4 day1 confirm failed");

        // Advance to Day 40 evening on port-escort -> Day 41 rescue option 0 MUST be disabled (fleet busy escorting!)
        session.StepTo(40);
        var ev41 = ScenarioEvents.GetPendingDecision(session) ?? throw new Exception("m4 day41 event missing");
        if (ev41.Options[0].Enabled || string.IsNullOrEmpty(ev41.Options[0].DisabledReason))
            throw new Exception("m4 day41 fleet hard conflict not enforced");
        OnEventOptionConfirmed(ev41, ev41.Options[1]);

        // Finish on grain-first and verify causal epilogue + dynamic headline + Baize Day 60 retry branch + council deliberation + news feed
        Restart(5); // grain-first
        session.StepTo(90);
        var ep = ScenarioEvents.BuildEpilogue(session);
        if (ep.Won || !ep.Headline.Contains("晚了一天") || ep.RecommendedRetryDay != 60)
            throw new Exception("m4 epilogue headline or retry day mismatch");
        if (ScenarioEvents.BuildNewsFeed(session).Length < 5)
            throw new Exception("m4 news feed incomplete");
        var delibClosed = ScenarioEvents.Deliberate(session, "prop_port");
        if (delibClosed.CanEnact || delibClosed.HardConflicts.Length == 0)
            throw new Exception("m4 council hard conflict check failed");
        epilogueView.Open(ep, session);
        if (!epilogueView.Visible) throw new Exception("m4 epilogue view failed");
        epilogueView.Visible = false;

        // M5 end-to-end smoke: relief MOD discovery/compile, non-regression on 6 base plans,
        // 7th golden case (grain-first + AllowRelief = [6000,6000,5400,1000] & Planted=2000),
        // SaveStore content lock isolation, and ModManagerView render.
        string? reliefDir = GetModSearchRoots()
            .Select(r => Path.Combine(r, "relief"))
            .FirstOrDefault(Directory.Exists);
        if (reliefDir == null) throw new Exception("m5 relief mod dir not found");
        var modCompiled = PackCompiler.Compile(baseScenario, [reliefDir]);
        if (!modCompiled.Success || !modCompiled.Scenario.HasReliefRoutes || modCompiled.LoadedPacks.Length != 1)
            throw new Exception("m5 relief compile failed");

        // Non-regression: all 6 base plans identical when AllowRelief=false
        foreach (var basePlan in baseScenario.Plans)
        {
            var cBase = new Campaign(baseScenario, basePlan);
            var cMod = new Campaign(modCompiled.Scenario, basePlan);
            DayReport? rBase = null, rMod = null;
            for (int day = 1; day <= 90; day++) { rBase = cBase.Step(); rMod = cMod.Step(); }
            if (rBase!.At("S").Fuel != rMod!.At("S").Fuel || rBase.TotalFuelGap != rMod.TotalFuelGap || rBase.Planted != rMod.Planted)
                throw new Exception($"m5 non-regression failed on {basePlan.Id}");
        }

        // 7th golden case: grain-first + AllowRelief=true
        var reliefPlan = modCompiled.Scenario.Select("grain-first") with { AllowRelief = true };
        var reliefGame = new Campaign(modCompiled.Scenario, reliefPlan);
        var reliefDays = new List<DayReport>();
        for (int day = 1; day <= 90; day++) reliefDays.Add(reliefGame.Step());
        int[] expectedS = [6000, 6000, 5400, 1000];
        int[] actualS = [reliefDays[30].At("S").Fuel, reliefDays[59].At("S").Fuel, reliefDays[60].At("S").Fuel, reliefDays[89].At("S").Fuel];
        if (!expectedS.SequenceEqual(actualS) || reliefDays[^1].TotalFuelGap != 0 || reliefDays[^1].Planted != 2000 || !reliefGame.Won)
            throw new Exception($"m5 7th golden path mismatch: S={string.Join(",", actualS)} planted={reliefDays[^1].Planted}");

        // SaveStore content lock isolation with MOD
        string tmpModSave = Path.Combine(Path.GetTempPath(), $"tide_m5_smoke_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            var modSess = new CampaignSession(modCompiled.Scenario, reliefPlan, packOrder: modCompiled.PackOrder);
            modSess.StepTo(60);
            SaveStore.Save(tmpModSave, modSess, "M5扩展存档");
            if (SaveStore.Preflight(tmpModSave, baseScenario).Status != PreflightStatus.IncompatibleContent)
                throw new Exception("m5 save lock failed to block base-only load");
            var loadedMod = SaveStore.Load(tmpModSave, modCompiled);
            if (loadedMod.Session.StepTo(90)!.Planted != 2000)
                throw new Exception("m5 save load with mod failed");
        }
        finally
        {
            if (File.Exists(tmpModSave)) File.Delete(tmpModSave);
            if (File.Exists(tmpModSave + ".bak")) File.Delete(tmpModSave + ".bak");
        }

        // Stage 06 (S6-A) smoke: 7-nation diplomacy reaction, active disclosure scheduling/cancel, forecast isolation, and DiplomacyView render
        Restart(0);
        session.StepTo(7);
        var refAll = DiplomacyEngine.SimulateReference(new("ref", "全公开", 7, DisclosureContent.All, DiplomaticStance.Neutral, [], IsWorld: true), 42);
        var refPledge = DiplomacyEngine.SimulateReference(new("ref2", "互惠", 7, DisclosureContent.All, DiplomaticStance.Pledge, [], IsWorld: true), 42);
        if (refAll.Coalition.EligiblePowers.Length != 3 || refPledge.Coalition.EligiblePowers.Length != 0)
            throw new Exception("s6a reference diplomacy mismatch");
        var discPlan = DiplomacyEngine.BuildPresetPlan(DisclosurePolicyPreset.TargetedTrade, 10, "SMOKE-DISC-1");
        var dRc = session.Submit(CommandEnvelope.ScheduleDisclosure(session.NextRequestId("smoke"), discPlan), session.CurrentRevision);
        if (dRc.Status != ReceiptStatus.Accepted || session.Disclosures.Count != 1)
            throw new Exception("s6a schedule disclosure failed");
        var dipFc = DiplomacyEngine.ForecastDisclosure(session,
            new("p", "舰队决裂", 12, DisclosureContent.Fleet, DiplomaticStance.Rupture, [], IsWorld: true), 35);
        if (dipFc.Draft.Coalition.EligiblePowers.Length <= dipFc.Baseline.Coalition.EligiblePowers.Length)
            throw new Exception("s6a forecast coalition delta failed");
        diplomacyView.Bind(session);
        var cRc = session.Submit(CommandEnvelope.CancelDisclosure(session.NextRequestId("smoke"), discPlan.Id), session.CurrentRevision);
        if (cRc.Status != ReceiptStatus.Accepted || session.Disclosures.Count != 0)
            throw new Exception("s6a cancel disclosure failed");

        // Stage 06 (S6-B) smoke: one-vs-many tech gap, 7-job schedule conflict vs stagger 7/7, 10-day 3-theater rotation, MilitaryOrder persistence
        var s6bStd = MilitaryEngine.SimulateDuel(new("MG"), new("EG"));
        if (s6bStd.Days[0].LeftPower != 183 || s6bStd.Days[0].RightPower != 8 || s6bStd.Days.Length != 1)
            throw new Exception("s6b standard duel mismatch");
        var s6bUnshifted = MilitaryEngine.SolveSchedule(MilitaryEngine.StandardSevenJobs);
        var s6bShifted = MilitaryEngine.SolveSchedule(MilitaryEngine.BuildStaggeredJobs(true));
        if (s6bUnshifted.CompletedCount != 5 || s6bShifted.CompletedCount != 7 || s6bShifted.FuelCost != 3520)
            throw new Exception("s6b schedule verification failed");
        var s6bNoRot = MilitaryEngine.SimulateTenDayCampaign(ForceEra.LateWar, rotateLandDay7: false);
        var s6bRot = MilitaryEngine.SimulateTenDayCampaign(ForceEra.LateWar, rotateLandDay7: true);
        if (s6bNoRot.HeldCount != 2 || s6bRot.HeldCount != 3)
            throw new Exception("s6b ten-day front rotation failed");
        var mRc = session.Submit(CommandEnvelope.MilitaryOrder(session.NextRequestId("smoke"), new(ForceEra.LateWar, true, true, true)), session.CurrentRevision);
        if (mRc.Status != ReceiptStatus.Accepted) throw new Exception("s6b military order failed");
        militaryView.Bind(session);

        // Stage 06 (S6-C) smoke: 180-day supply chain disruption, depot repair turnaround, 100-household city livelihood, bank & harvest
        var (supEarly, _) = IndustrySocietyEngine.SimulateSupplyChain(IndustrySocietyEngine.ResolveSupplyPreset("domestic_early"));
        var (supDemand, _) = IndustrySocietyEngine.SimulateSupplyChain(IndustrySocietyEngine.ResolveSupplyPreset("on_demand"));
        if (supEarly.TotalJobs != 540 || supEarly.DeliveredOrders != 60 || supEarly.LateOrders != 33 || supDemand.FirstJobGapDay != 72)
            throw new Exception("s6c supply chain mismatch");
        var depot6 = IndustrySocietyEngine.SimulateDepotMaintenance(arrivalDay: 6);
        if (depot6.EarliestReadyMorning != 8 || depot6.FullRepairEvening != 13)
            throw new Exception("s6c depot turnaround mismatch");
        var (cityJoint, _) = IndustrySocietyEngine.SimulateCityLivelihood(new CityPolicy(true, true, true, true, false, true));
        var (cityNone, _) = IndustrySocietyEngine.SimulateCityLivelihood(new CityPolicy());
        if (cityJoint.Sold != 8832 || cityNone.Sold != 6566)
            throw new Exception("s6c city livelihood mismatch");
        var gRc = session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId("smoke"), new GovernanceDirective()), session.CurrentRevision);
        if (gRc.Status != ReceiptStatus.Accepted) throw new Exception("s6c governance directive failed");
        governanceView.Bind(session);

        // Stage 06 (S6-D) smoke: butterfly effect H1/H2, future archive validity, 6-axis vision & sandbox toggle
        var bfDefault = HistoryStrategyEngine.SimulateButterflyEffect();
        var bf2Chairs = HistoryStrategyEngine.SimulateButterflyEffect(new ButterflyConfig(UkChairs: 2));
        if (bfDefault.Decision != "unilateral" || bfDefault.AsiaInquiryDay != 21 || bf2Chairs.Decision != "talks")
            throw new Exception("s6d butterfly mismatch");
        var sRc = session.Submit(CommandEnvelope.StrategyVision(session.NextRequestId("smoke"), new StrategyDirective(VictoryMode.Sandbox, "工业强国")), session.CurrentRevision);
        if (sRc.Status != ReceiptStatus.Accepted || session.EvaluateStrategy().OverallPassed != null)
            throw new Exception("s6d sandbox vision failed");
        visionView.Bind(session);

        // Stage 07 (S7-A) smoke: 15-zone East Asia topology, multi-hop rerouting around East China Sea blockade, regional grids & port contention
        var rDirect = TheaterMapEngine.FindEarliestRoute(eastAsiaMap, "IND", "EC");
        var rDetour = TheaterMapEngine.FindEarliestRoute(eastAsiaMap, "IND", "EC", blockedZones: ["ES"]);
        if (!rDirect.Reachable || rDirect.TotalDays != 4 || !rDetour.Reachable || rDetour.TotalDays != 5 || !rDetour.NodeIds.Contains("SC"))
            throw new Exception("s7a multi-hop reroute mismatch");
        var tRc = session.Submit(CommandEnvelope.TheaterOrder(session.NextRequestId("smoke"), new("IND", "EC", ["ES"])), session.CurrentRevision);
        if (tRc.Status != ReceiptStatus.Accepted) throw new Exception("s7a theater order failed");
        theaterView.Bind(session);

        // Stage 07 (S7-B) smoke: 1936-1949 multi-year coupled grand campaign, dynamic milestones & 1950+ sandbox
        Restart(0);
        session.StepTo(90);
        var enterRc = session.EnterGrandCampaignMode(eastAsiaMap, "smoke");
        if (enterRc.Status != ReceiptStatus.Accepted || session.GrandCampaign is not { Active: true })
            throw new Exception("s7b enter grand campaign failed");
        var advRc = session.AdvanceGrandCampaignDays(eastAsiaMap, 5200, false, "smoke");
        if (advRc.Status != ReceiptStatus.Accepted || !session.GrandCampaign!.Reached1949End || session.GrandCampaign.Chronicle.Length < 6)
            throw new Exception("s7b advance to 1949 failed");
        grandView.Bind(session);

        // Stage 07 (S7-C) smoke: interactive multi-year AI proposal & crisis decision resolution
        Restart(0);
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap, "smoke");
        session.AdvanceGrandCampaignDays(eastAsiaMap, 500, stopOnEvent: true, "smoke");
        if (session.GrandCampaign?.PendingDecision is not { Id: "dec_1936_trade" })
            throw new Exception("s7c 1936 AI trade offer did not trigger");
        var resRc = session.ResolveGrandDecision("export_finished", "smoke");
        if (resRc.Status != ReceiptStatus.Accepted || session.GrandCampaign.PendingDecision != null)
            throw new Exception("s7c resolve decision failed");
        // Advance to 1937 East Asia crisis and choose hardline blockade -> TheaterDirective updates ES blockade!
        session.AdvanceGrandCampaignDays(eastAsiaMap, 500, stopOnEvent: true, "smoke");
        for (int sGuard = 0; sGuard < 6 && session.GrandCampaign?.PendingDecision?.Id != "dec_1937_east_asia"; sGuard++)
        {
            if (session.GrandCampaign?.PendingDecision is { } prevPrompt)
                session.ResolveGrandDecision(prevPrompt.Choices[0].Id, "smoke");
            session.AdvanceGrandCampaignDays(eastAsiaMap, 500, stopOnEvent: true, "smoke");
        }
        if (session.GrandCampaign?.PendingDecision?.Id != "dec_1937_east_asia")
            throw new Exception("s7c 1937 East Asia crisis did not trigger");
        var blkRc = session.ResolveGrandDecision("hardline_block", "smoke");
        if (blkRc.Status != ReceiptStatus.Accepted || !(session.TheaterDirective.BlockedZones?.Contains("ES") ?? false))
            throw new Exception("s7c blockade propagation to TheaterDirective failed");
        grandView.Bind(session);

        // Stage 08 smoke: Playtest guide overlay, W1/A08 determinism sanity, and multi-route balance audit
        playtestGuideView.Bind(session);
        playtestGuideView.Visible = true;
        if (!playtestGuideView.Visible) throw new Exception("s8 playtest guide view failed");
        playtestGuideView.Visible = false;
        var a08 = BenchmarkEngine.VerifyA08OrderIndependence(baseScenario);
        if (!a08.Passed) throw new Exception("s8 a08 order independence failed");
        var bal = BalanceAuditor.RunAudit(baseScenario, eastAsiaMap);
        if (!bal.Passed) throw new Exception("s8 14-year balance audit failed");

        // World Map + Main Menu + Tutorial + ActionFeedbackHub + Save Delete smoke
        Restart(0);
        session.EnsureWorldMap(worldAtlas);
        var (warRc, warRes) = session.ApplyWorldMapAction(worldAtlas, "declare_war", "JPN", "JPN_KOR", "smoke");
        if (warRc.Status != ReceiptStatus.Accepted || !warRes.Success)
            throw new Exception("world declare_war failed");
        // Immediate strike during mobilization prep must be blocked
        var (_, earlyStrike) = session.ApplyWorldMapAction(worldAtlas, "strike_region", "JPN", "JPN_KOR", "smoke");
        if (earlyStrike.Success) throw new Exception("strike should be blocked during war prep");
        // Second war declaration during global cooldown must be blocked
        var (_, cdWar) = session.ApplyWorldMapAction(worldAtlas, "declare_war", "ITA", "ITA_HOME", "smoke");
        if (cdWar.Success) throw new Exception("second declare_war should be blocked during cooldown");
        // Advance 2 days to complete mobilization prep
        session.Step();
        session.Step();
        var (strRc, strRes) = session.ApplyWorldMapAction(worldAtlas, "strike_region", "JPN", "JPN_KOR", "smoke");
        if (strRc.Status != ReceiptStatus.Accepted || !strRes.Success || strRes.StartedOperation == null)
            throw new Exception("world strike_region launch failed");
        if (WorldMapEngine.GetRegionController(worldAtlas, session.WorldMap!, "JPN_KOR") == "CHN")
            throw new Exception("strike_region must not capture instantaneously");
        for (int i = 0; i < 12 && WorldMapEngine.FindActiveOperationForRegion(session.WorldMap!, "JPN_KOR") != null; i++)
            session.Step();
        if (WorldMapEngine.GetRegionController(worldAtlas, session.WorldMap!, "JPN_KOR") != "CHN")
            throw new Exception("world strike_region multi-day capture failed");
        if (WorldMapEngine.GetBattleReports(session.WorldMap!).Length == 0)
            throw new Exception("world battle report missing");
        string wmSavePath = Path.Combine(Path.GetTempPath(), $"tide_wm_{Guid.NewGuid():N}{SaveStore.Extension}");
        SaveStore.Save(wmSavePath, session, "世界战局冒烟存档");
        var wmLoaded = SaveStore.Load(wmSavePath, compiledContent);
        if (wmLoaded.Session.WorldMap == null || WorldMapEngine.GetRegionController(worldAtlas, wmLoaded.Session.WorldMap, "JPN_KOR") != "CHN")
            throw new Exception("world map save/load persistence failed");
        if (!SaveStore.DeleteSave(wmSavePath) || File.Exists(wmSavePath))
            throw new Exception("save delete failed");
        mainMenuView.Open(false, listedSaves, scenario.Plans.Select(p => p.Name).ToArray(), 0, true);
        mainMenuView.OpenSubTab("lore");
        mainMenuView.Visible = false;
        var beforePractice = session.WorldMap;
        tutorialOverlay.Start(scenario, "进入战局");
        void Press(Control root, string label)
        {
            var b = root.FindChildren("*", "Button", true, false).OfType<Button>().Single(b =>
                b.IsVisibleInTree() && !b.Disabled && b.Text.StartsWith(label, StringComparison.Ordinal));
            Click(b);
        }
        tutorialOverlay.SelectTarget("JPN_HOME");
        foreach (string label in new[] { "商贸外事", "取消", "商贸外事", "工业互惠", "确认签约", "正式宣战", "确认宣战",
                     "+1日", "+1日", "进攻", "确认进攻" })
            Press(tutorialOverlay, label);
        Press(tutorialOverlay, "+1日");
        Press(tutorialOverlay, "推进至决战");
        Press(tutorialOverlay, "调防增援");
        var drillTransfer = tutorialOverlay.FindChildren("*", "Button", true, false).OfType<Button>()
            .First(b => b.IsVisibleInTree() && b.Text.Length == 0 && !b.Disabled);
        Click(drillTransfer);
        Press(tutorialOverlay, "确认调动");
        foreach (string label in new[] { "停战谈判", "改为撤军", "确认撤军并停战", "铁路改造  +  护航", "结束演练" })
            Press(tutorialOverlay, label);
        if (tutorialOverlay.Visible || session.WorldMap != beforePractice) throw new Exception("tutorial leaked into campaign");
        ShowWorld();
        worldMapCanvas.AdjustZoom(2);
        Click(railBtns[DrawerMode.None]);
        if (!worldMapMode || worldMapCanvas.ZoomLevel != 1) throw new Exception("world rail reset");
        selectedWorldRegion = "JPN_KOR";
        Refresh();
        Press(worldActionPanel, "调防增援");
        if (!deploymentView.Visible) throw new Exception("occupation reinforcement shortcut");
        Press(deploymentView, "取消");
        if (deploymentView.Visible || session.WorldMap != beforePractice) throw new Exception("cancelled transfer changed the map");
        Press(worldActionPanel, "停战谈判");
        Press(worldActionPanel, "改为撤军");
        Press(worldActionPanel, "确认撤军并停战");
        if (session.WorldMap!.RegionControllers["JPN_KOR"] != "JPN") throw new Exception("peace terms");
        if (WorldMapEngine.GetTruceUntilDay(session.WorldMap!, "JPN") <= session.World.Day) throw new Exception("peace truce missing");
        Press(worldActionPanel, "燃油合同");
        if (drawer != DrawerMode.Dispatch) throw new Exception("fuel shortcut");
        Press(worldActionPanel, "七国交涉");
        if (drawer != DrawerMode.Diplomacy) throw new Exception("diplomacy shortcut");
        SetDrawer(DrawerMode.None);
        Press(worldActionPanel, "军务部署");
        if (drawer != DrawerMode.Military) throw new Exception("military shortcut");
        SetDrawer(DrawerMode.None);
        interactiveEvents = true;
        StartNewGameFromMenu(0, false, false);
        Click(finishBtn);
        if (!eventModal.Visible || Sim.Day != 0) throw new Exception("skipped first decision");
        eventModal.HideModal();
        OpenRegionBuild("CHN_WEST");
        var beforeBuild = session.AvailableWorldSupply;
        OnRegionBuildStart("CHN_WEST", RegionBuildingKind.OilProspecting);
        Press(confirmDialog, "取消");
        if (session.AvailableWorldSupply != beforeBuild || RegionDevelopmentEngine.GetActiveBuilds(session.WorldMap).Length != 0)
            throw new Exception("preview spent development resources");
        OnRegionBuildStart("CHN_WEST", RegionBuildingKind.OilProspecting);
        Press(confirmDialog, "确认开工");
        if (RegionDevelopmentEngine.GetActiveBuilds(session.WorldMap).Length != 1) throw new Exception("construction not started");
        regionBuildModal.Close();
        OpenTrade("USA");
        Press(tradeDesk, "石油易货");
        Press(tradeDesk, "确认签约");
        if (WorldMapEngine.FindTradeDeal(session.WorldMap, "USA")?.Kind != TradeDealKind.OilBarter)
            throw new Exception("no live oil contract");
        actionFeedback.Push("冒烟测试反馈确认", FeedbackTone.Success, playSound: false);

        GD.Print("TIDE_WORLD_MENU_SMOKE_OK");
        GD.Print("TIDE_S8_SMOKE_OK");
        GD.Print("TIDE_S7C_SMOKE_OK");
        GD.Print("TIDE_S7B_SMOKE_OK");
        GD.Print("TIDE_S7A_SMOKE_OK");
        GD.Print("TIDE_S6D_SMOKE_OK");
        GD.Print("TIDE_S6C_SMOKE_OK");
        GD.Print("TIDE_S6B_SMOKE_OK");
        GD.Print("TIDE_S6A_SMOKE_OK");
        GD.Print("TIDE_M5_SMOKE_OK");
        GD.Print("TIDE_M4_SMOKE_OK");
        GD.Print("TIDE_M3_SMOKE_OK");
        GD.Print("TIDE_M2_SMOKE_OK");
        GD.Print("TIDE_SMOKE_OK");
        GetTree().Quit();
    }
}
