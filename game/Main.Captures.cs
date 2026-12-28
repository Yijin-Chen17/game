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
    // Preserve the established priority of diagnostic switches. Normal startup does not scan this list.
    private bool TryStartCapture(string[] args)
    {
        if (args.Length == 0) return false;
        if (args.Contains("--capture-prologue")) CapturePrologue();
        else if (args.Contains("--capture-cabinet-lore")) CaptureCabinetLore();
        else if (args.Contains("--capture-grand-epilogue")) CaptureGrandEpilogue();
        else if (args.Contains("--capture-trade")) CaptureEconomy("trade");
        else if (args.Contains("--capture-build-preview")) CaptureEconomy("build-preview");
        else if (args.Contains("--capture-build")) CaptureEconomy("build");
        else if (args.Contains("--capture-power-priority")) CapturePowerPriority();
        else if (args.Contains("--capture-policy")) CaptureEconomy("policy");
        else if (args.Contains("--capture-opening")) CaptureOpening();
        else if (args.Contains("--capture-mainmenu")) CaptureMainMenu();
        else if (args.Contains("--capture-deployment")) CaptureWorldMap(true);
        else if (args.Contains("--capture-worldmap")) CaptureWorldMap(false);
        else if (args.Contains("--capture-tutorial")) CaptureTutorial();
        else if (args.Contains("--capture-playtest")) CapturePlaytest();
        else if (args.Contains("--capture-grand-crisis")) CaptureGrandCrisis();
        else if (args.Contains("--capture-grand")) CaptureGrand();
        else if (args.Contains("--capture-theater")) CaptureTheater();
        else if (args.Contains("--capture-vision")) CaptureVision();
        else if (args.Contains("--capture-governance")) CaptureGovernance();
        else if (args.Contains("--capture-supply-handover")) CaptureGovernance(true);
        else if (args.Contains("--capture-city-waiting")) CaptureCityPolicy("city-waiting");
        else if (args.Contains("--capture-city-aid-ledger")) CaptureCityPolicy("city-aid-ledger");
        else if (args.Contains("--capture-city-aid-gained")) CaptureCityPolicy("city-aid-gained");
        else if (args.Contains("--capture-city-aid-wages")) CaptureCityPolicy("city-aid-wages");
        else if (args.Contains("--capture-city-aid-review")) CaptureCityPolicy("city-aid-review");
        else if (args.Contains("--capture-city-funding")) CaptureCityPolicy("city-funding");
        else if (args.Contains("--capture-city-saving")) CaptureCityPolicy("city-saving");
        else if (args.Contains("--capture-city-longest")) CaptureCityPolicy("city-longest");
        else if (args.Contains("--capture-city-pressure")) CaptureCityPolicy("city-pressure");
        else if (args.Contains("--capture-city-cap")) CaptureCityPolicy("city-cap");
        else if (args.Contains("--capture-city-price")) CaptureCityPolicy("city-price");
        else if (args.Contains("--capture-city-policy")) CaptureCityPolicy("city-policy");
        else if (args.Contains("--capture-harvest-allocation")) CaptureHarvestAllocation();
        else if (args.Contains("--capture-bank-history")) CaptureBankTrial(true, true);
        else if (args.Contains("--capture-bank-receipt")) CaptureBankTrial(true);
        else if (args.Contains("--capture-bank-trial")) CaptureBankTrial();
        else if (args.Contains("--capture-governance-draft")) CaptureGovernanceDraft();
        else if (args.Contains("--capture-city-receipt")) CaptureCityPolicy("city-receipt");
        else if (args.Contains("--capture-sowing-reply")) CaptureSowingReply();
        else if (args.Contains("--capture-sowing-hold")) CaptureFarmHold();
        else if (args.Contains("--capture-sowing-warning")) CaptureSowingWarning();
        else if (args.Contains("--capture-supply-boundary")) CaptureSupplyBoundary();
        else if (args.Contains("--capture-grand-satisfaction")) CaptureGrandSatisfaction();
        else if (args.Contains("--capture-satisfaction")) CaptureSatisfaction();
        else if (args.Contains("--capture-city-rail")) CaptureCityPolicy("city-rail");
        else if (args.Contains("--capture-city-buffer")) CaptureCityPolicy("city-buffer");
        else if (args.Contains("--capture-city-account")) CaptureCityPolicy("city-account");
        else if (args.Contains("--capture-city-payroll-exit")) CaptureCityPolicy("city-payroll-exit");
        else if (args.Contains("--capture-city-payroll-impact")) CaptureCityPolicy("city-payroll-impact");
        else if (args.Contains("--capture-city-payroll")) CaptureCityPolicy("city-payroll");
        else if (args.Contains("--capture-city-access")) CaptureCityPolicy("city-access");
        else if (args.Contains("--capture-city-followup")) CaptureCityPolicy("city-followup");
        else if (args.Contains("--capture-city-coverage")) CaptureCityPolicy("city-coverage");
        else if (args.Contains("--capture-city-employment")) CaptureCityPolicy("city-employment");
        else if (args.Contains("--capture-city-restock")) CaptureCityPolicy("city-restock");
        else if (args.Contains("--capture-governance-fuel")) CaptureGovernanceFuel();
        else if (args.Contains("--capture-governance-tax")) CaptureGovernanceForecast("tax");
        else if (args.Contains("--capture-governance-opening")) CaptureGovernanceForecast("opening");
        else if (args.Contains("--capture-governance-jobs")) CaptureGovernanceForecast("jobs");
        else if (args.Contains("--capture-governance-project")) CaptureGovernanceForecast("project");
        else if (args.Contains("--capture-governance-review")) CaptureGovernanceReview();
        else if (args.Contains("--capture-governance-week")) CaptureGovernanceForecast("week");
        else if (args.Contains("--capture-governance-urban")) CaptureGovernanceForecast("urban");
        else if (args.Contains("--capture-governance-turn")) CaptureGovernanceForecast("turn");
        else if (args.Contains("--capture-governance-timing")) CaptureGovernanceForecast("timing");
        else if (args.Contains("--capture-governance-forecast")) CaptureGovernanceForecast();
        else if (args.Contains("--capture-governance-materials")) CaptureGovernanceForecast("materials");
        else if (args.Contains("--capture-civil-facility-preview")) CaptureCivilFacilityPreview();
        else if (args.Contains("--capture-civil-economy-overview")) CaptureCivilEconomyOverview();
        else if (args.Contains("--capture-civil-investment-planning")) CaptureCivilInvestmentPlanning();
        else if (args.Contains("--capture-civil-jobs")) CaptureCivilInvestmentPlanning(daily: true, jobs: true);
        else if (args.Contains("--capture-civil-daily")) CaptureCivilInvestmentPlanning(true);
        else if (args.Contains("--capture-civil-investment-opportunity")) CaptureCivilInvestmentOpportunity();
        else if (args.Contains("--capture-civil-investment-quote")) CaptureCivilInvestmentCompetition(quote: true);
        else if (args.Contains("--capture-civil-investment-turn")) CaptureCivilInvestmentCompetition(turn: true);
        else if (args.Contains("--capture-civil-investment-ledger")) CaptureCivilInvestmentCompetition(true);
        else if (args.Contains("--capture-civil-investment-competition")) CaptureCivilInvestmentCompetition();
        else if (args.Contains("--capture-military")) CaptureMilitary();
        else if (args.Contains("--capture-diplomacy")) CaptureDiplomacy();
        else if (args.Contains("--capture-mods")) CaptureMods();
        else if (args.Contains("--capture-council")) CaptureCouncil();
        else if (args.Contains("--capture-inbox")) CaptureInbox();
        else if (args.Contains("--capture-telegram")) CaptureTelegram();
        else if (args.Contains("--capture-epilogue-branch")) CaptureBranchReview();
        else if (args.Contains("--capture-epilogue")) CaptureEpilogue();
        else if (args.Contains("--capture-supply-council")) CaptureSupplyCouncil();
        else if (args.Contains("--capture-supply-recap")) CaptureSupplyRecap();
        else if (args.Contains("--capture-shortage-reply")) CaptureShortageReply();
        else if (args.Contains("--capture-m3")) CaptureM3();
        else if (args.Contains("--capture-train-preview")) CaptureManualUnload(preview: true);
        else if (args.Contains("--capture-train-queue")) CaptureManualUnload(mixed: true);
        else if (args.Contains("--capture-train-unload")) CaptureManualUnload();
        else if (args.Contains("--capture-train-load")) CaptureM3(true);
        else if (args.Contains("--capture-reserve-conflict")) CaptureReserveCheck();
        else if (args.Contains("--capture-cabinet")) CaptureCabinet();
        else if (args.Contains("--capture-saves")) CaptureSaves();
        else if (args.Contains("--capture-saves-continuation")) CaptureSaves(true);
        else if (args.Contains("--capture-m2")) CaptureM2();
        else if (args.Contains("--capture")) Capture();
        else return false;
        return true;
    }

    private async Task SaveShot(string fileName)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var shot = GetViewport().GetTexture().GetImage();
        var error = shot.SavePng(ProjectSettings.GlobalizePath($"res://../artifacts/{fileName}"));
        GD.Print($"TIDE_CAPTURE {fileName} ", error);
        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }

    private async void CapturePrologue()
    {
        interactiveEvents = false;
        Restart(0);
        prologueView.Open(instantReveal: true);
        prologueView.JumpToSlide(2, instantReveal: true);
        Refresh();
        await SaveShot("prototype-prologue.png");
    }

    private async void CaptureGrandEpilogue()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap, "capture");
        session.LaunchGrandProject("proj_nw_oil", "capture");
        session.LaunchGrandProject("proj_uhv_grid", "capture");
        for (int i = 0; i < 30 && !session.GrandCampaign!.Reached1949End; i++)
        {
            session.AdvanceGrandCampaignDays(eastAsiaMap, 1000, stopOnEvent: true, "capture");
            if (session.GrandCampaign.PendingDecision is { } p)
                session.ResolveGrandDecision(p.Choices[0].Id, "capture");
        }
        drawer = DrawerMode.Grand;
        grandView.Bind(session);
        grandEpilogueModal.Open(NarrativeLore.BuildGrandEpilogue(session));
        Refresh();
        await SaveShot("prototype-grand-epilogue.png");
    }

    private async void CaptureCabinetLore()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(60);
        drawer = DrawerMode.Cabinet;
        cabinetView.SetTab(CabinetView.CabinetTab.Lore);
        cabinetView.Bind(session);
        Refresh();
        await SaveShot("prototype-cabinet-lore.png");
    }

    private async void Capture()
    {
        session.StepTo(61);
        Refresh();
        await SaveShot("prototype.png");
    }

    private async void CaptureM2()
    {
        session.StepTo(60);
        drawer = DrawerMode.Dispatch;
        sheetTab = DispatchSheetTab.Comparison;
        SyncDraftFromSession();
        draftExtraGrain = 1000;
        forecastHorizon = 30;
        activeForecast = ForecastEngine.Compare(session, PrepareForecast("春耕对比"));
        SetFeedback("已预览「加运 1,000 份粮」草案（尚未提交，地图已高亮预警）。", false);
        Refresh();
        await SaveShot("prototype-m2.png");
    }

    private async void CapturePowerPriority()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "rail-stay"));
        session.StepTo(60);
        sheetTab = DispatchSheetTab.Power;
        SetDrawer(DrawerMode.Dispatch);
        while (forecastPending) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await SaveShot("prototype-power-priority.png");
    }

    private async void CaptureReserveCheck()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "rail-escort"));
        session.StepTo(60);
        SetDrawer(DrawerMode.Dispatch);
        while (forecastPending) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await SaveShot("prototype-reserve-conflict.png");
    }

    private async void CaptureManualUnload(bool mixed = false, bool preview = false)
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "port-escort"));
        session.StepTo(mixed ? 61 : 62);
        sheetTab = DispatchSheetTab.Timetable;
        SetDrawer(DrawerMode.Dispatch);
        SubmitManualFuelOrder();
        if (preview)
        {
            await SaveShot("prototype-train-preview.png");
            return;
        }
        confirmDialog.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.Text == "确认增发 500 份").EmitSignal(BaseButton.SignalName.Pressed);
        while (forecastPending) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        fcTimetable.GetNode<Button>("TrainPick2").EmitSignal(BaseButton.SignalName.Pressed);
        await SaveShot(mixed ? "prototype-train-queue.png" : "prototype-train-unload.png");
    }

    private async void CaptureM3(bool detail = false)
    {
        interactiveEvents = false;
        session.StepTo(60);
        selectedRoute = "SA";
        drawer = DrawerMode.Dispatch;
        sheetTab = DispatchSheetTab.Timetable;
        SyncDraftFromSession();
        draftExtraGrain = 1000;
        forecastHorizon = 30;
        activeForecast = ForecastEngine.Compare(session, PrepareForecast("两列油车时刻表"));
        SetFeedback("已选中主干铁路 SA 并展开《两列油车》车次时刻表。", false);
        Refresh();
        if (detail)
            fcTimetable.GetNode<Button>("TrainPick1").EmitSignal(BaseButton.SignalName.Pressed);
        await SaveShot(detail ? "prototype-train-load.png" : "prototype-m3.png");
    }

    private async void CaptureTelegram()
    {
        interactiveEvents = false;
        Restart(0);
        var ev = ScenarioEvents.GetPendingDecision(session)!;
        OpenTelegram(ev, preselectIndex: 0, instantReveal: true);
        Refresh();
        await SaveShot("prototype-telegram.png");
    }

    private void PrepareSupplyCouncil()
    {
        session = new CampaignSession(scenario, scenario.Select("port-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.Submit(CommandEnvelope.Policy(session.NextRequestId(), new(Power: 0)), session.CurrentRevision);
        session.StepTo(6);
        Refresh();
        OpenTelegram(ScenarioEvents.GetPendingDecision(session)!, 0, instantReveal: true);
    }

    private async void CaptureSupplyCouncil()
    {
        interactiveEvents = false;
        PrepareSupplyCouncil();
        await SaveShot("prototype-supply-council.png");
    }

    private void PrepareSupplyRecap()
    {
        session = new CampaignSession(scenario, scenario.Select("port-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(9);
        session.Submit(CommandEnvelope.Policy(session.NextRequestId(), new(Power: 0)), session.CurrentRevision);
        session.Step();
        session.Submit(CommandEnvelope.Policy(session.NextRequestId(), new()), session.CurrentRevision);
        session.StepTo(38);
        session = CampaignSession.FromSessionSnapshot(scenario, session.CaptureSessionSnapshot(), session.PackOrder);
        session.AttachWorldAtlas(worldAtlas);
        session.StepTo(scenario.Duration);
        Refresh();
        epilogueView.Open(ScenarioEvents.BuildEpilogue(session), session);
    }

    private async void CaptureShortageReply()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "rail-escort"));
        session.StepTo(61);
        Refresh();
        OpenTelegram(ScenarioEvents.GetPendingDecision(session)!, 0, instantReveal: true);
        await SaveShot("prototype-shortage-reply.png");
    }

    private async void CaptureSupplyRecap()
    {
        interactiveEvents = false;
        PrepareSupplyRecap();
        await SaveShot("prototype-supply-recap.png");
    }

    private Vector2 HoverSatisfaction()
    {
        var center = satisfactionPill.GetGlobalRect().GetCenter();
        var outside = center + new Vector2(0, 64);
        GetViewport().PushInput(new InputEventMouseMotion { Position = outside, GlobalPosition = outside }, true);
        GetViewport().PushInput(new InputEventMouseMotion { Position = center, GlobalPosition = center }, true);
        return center;
    }

    // Isolated D91 boundary fixture. Derive both opening stocks from the
    // scenario demand, then actually settle using the normal session command.
    private void PrepareSupplyBoundary(int deficit, bool beforeSettlement = false)
    {
        var initial = new CampaignSession(scenario, scenario.Select("port-escort"));
        initial.EnsureWorldMap(worldAtlas);
        initial.Submit(CommandEnvelope.GovernanceOrder(initial.NextRequestId(),
            new(SupplyPresetId: "domestic_late")), initial.CurrentRevision);
        initial.StepTo(90);
        initial.EnterGrandCampaignMode(eastAsiaMap);
        var snap = initial.CaptureSessionSnapshot() with
        {
            TheaterDirective = initial.TheaterDirective with { BlockedZones = ["SS"] }
        };
        CampaignSession Restore(SessionSnapshot snapshot, bool advance = true)
        {
            var restored = CampaignSession.FromSessionSnapshot(scenario, snapshot, initial.PackOrder);
            restored.EnsureWorldMap(worldAtlas);
            if (advance) restored.AdvanceGrandCampaignDays(eastAsiaMap, 1);
            return restored;
        }
        var plan = Restore(snap).GrandCampaign!.LastFlow;
        if (plan.FuelDelta >= 0 || plan.ControlDelta >= 0) throw new Exception("invalid T16 fixture");
        session = Restore(snap with { GrandCampaign = snap.GrandCampaign! with
            { Fuel = -plan.FuelDelta - deficit, ControlUnits = -plan.ControlDelta - deficit } }, !beforeSettlement);
        Refresh();
    }

    private async void CaptureSowingReply()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "rail-escort"));
        session.StepTo(60);
        Refresh();
        OpenTelegram(ScenarioEvents.GetPendingDecision(session)!, 0, instantReveal: true);
        await SaveShot("prototype-sowing-reply.png");
    }

    private void PrepareFarmHold()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "port-escort"));
        session.StepTo(64);
        var order = CommandEnvelope.Freight(session.NextRequestId(), "OUT", "A", "S", Cargo.Fuel, 500);
        if (session.Submit(order, session.CurrentRevision).Status != ReceiptStatus.Accepted)
            throw new InvalidOperationException("无法登记农区预留。");
        worldMapMode = false;
        Refresh();
    }

    private async void CaptureFarmHold()
    {
        PrepareFarmHold();
        await SaveShot("prototype-sowing-hold.png");
    }

    private async void CaptureSowingWarning()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "grain-first"));
        session.StepTo(63);
        worldMapMode = false;
        Refresh();
        await SaveShot("prototype-sowing-warning.png");
    }

    private async void CaptureSupplyBoundary()
    {
        interactiveEvents = false;
        PrepareSupplyBoundary(0);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        HoverSatisfaction();
        await ToSignal(GetTree().CreateTimer(0.3), SceneTreeTimer.SignalName.Timeout);
        await SaveShot("prototype-supply-boundary.png");
    }

    private void PrepareGrandSatisfaction()
    {
        session = new CampaignSession(scenario, scenario.Select("port-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap);
        if (session.StartNationalProject("proj_urban_grid").Status != ReceiptStatus.Accepted)
            throw new Exception("could not start the urban project");
        session.AdvanceGrandCampaignDays(eastAsiaMap, NationalProjectCatalog.Find("proj_urban_grid")!.DurationDays);
        Refresh();
    }

    private async void CaptureGrandSatisfaction()
    {
        interactiveEvents = false;
        PrepareGrandSatisfaction();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        HoverSatisfaction();
        await ToSignal(GetTree().CreateTimer(0.3), SceneTreeTimer.SignalName.Timeout);
        await SaveShot("prototype-grand-satisfaction.png");
    }

    private async void CaptureSatisfaction()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "grain-first"));
        session.StepTo(65);
        Refresh();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        HoverSatisfaction();
        await ToSignal(GetTree().CreateTimer(0.3), SceneTreeTimer.SignalName.Timeout);
        await SaveShot("prototype-satisfaction.png");
    }

    private void PrepareBranchReview()
    {
        saveDir = Path.Combine(Path.GetTempPath(), $"tide_review_{Guid.NewGuid():N}");
        var original = new CampaignSession(scenario, scenario.Select("port-escort"));
        original.StepTo(60);
        var order = CommandEnvelope.Sowing(original.NextRequestId(), null, false, 1000);
        if (original.Submit(order, original.CurrentRevision).Status != ReceiptStatus.Accepted)
            throw new InvalidOperationException("复盘分支调度失败");
        original.StepTo(scenario.Duration);
        session = BranchArchive.Create(saveDir, original, 2, new UiBookmark(), 60);
        session.StepTo(scenario.Duration);
        epilogueView.Open(ScenarioEvents.BuildEpilogue(session), session);
        Refresh();
    }

    private async void CaptureBranchReview()
    {
        interactiveEvents = false;
        PrepareBranchReview();
        epilogueView.FindChildren("CompareParent", "Button", true, false).OfType<Button>().Single()
            .EmitSignal(BaseButton.SignalName.Pressed);
        await SaveShot("prototype-epilogue-branch.png");
    }

    private async void CaptureEpilogue()
    {
        interactiveEvents = false;
        Restart(5); // grain-first (demonstrates causal trace + Baize Day 60 branch!)
        session.StepTo(90);
        epilogueView.Open(ScenarioEvents.BuildEpilogue(session), session);
        Refresh();
        await SaveShot("prototype-epilogue.png");
    }

    private async void CaptureEconomy(string mode)
    {
        interactiveEvents = false;
        Restart(0);
        ShowWorld();
        session.SetNationalLaw(worldAtlas, trade: TradeLawKind.OpenTrade);
        if (mode != "build-preview") session.StartRegionBuild(worldAtlas, "CHN_WEST", RegionBuildingKind.OilProspecting);
        session.StartRegionBuild(worldAtlas, "CHN_EAST", RegionBuildingKind.IndustrialPark);
        session.ApplyWorldMapAction(worldAtlas, "trade", "GBR");
        session.ApplyWorldMapAction(worldAtlas, "trade_oil", "SOV");
        session.StepTo(4);
        Refresh();
        if (mode == "trade") { OpenTrade("USA"); tradeDesk.Preview(1); }
        else if (mode is "build" or "build-preview")
        {
            OpenRegionBuild("CHN_WEST");
            if (mode == "build-preview") OnRegionBuildStart("CHN_WEST", RegionBuildingKind.OilProspecting);
        }
        else OpenNationalPolicy();
        await SaveShot($"prototype-{mode}.png");
    }

    private async void CaptureOpening()
    {
        StartNewGameFromMenu(0, false, false);
        await SaveShot("prototype-opening.png");
    }

    private async void CaptureMainMenu()
    {
        interactiveEvents = false;
        Restart(0);
        OpenMainMenu(inGamePauseMode: false);
        Refresh();
        await SaveShot("prototype-mainmenu.png");
    }

    private async void CaptureWorldMap(bool deployment)
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(30);
        session.EnsureWorldMap(worldAtlas);
        session.ApplyWorldMapAction(worldAtlas, "trade", "GBR", "GBR_HOME", "capture");
        session.ApplyWorldMapAction(worldAtlas, "declare_war", "JPN", "JPN_KOR", "capture");
        session.Step();
        session.Step();
        session.ApplyWorldMapAction(worldAtlas, "strike_region", "JPN", "JPN_KOR", "capture");
        for (int i = 0; i < 10 && WorldMapEngine.FindActiveOperationForRegion(session.WorldMap!, "JPN_KOR") != null; i++)
            session.Step();
        // Now launch a second active offensive on JPN_HOME and advance halfway so the map shows arcs & progress bar!
        session.ApplyWorldMapAction(worldAtlas, "strike_region", "JPN", "JPN_HOME", "capture");
        session.Step();
        session.Step();
        session.Step();
        // Also deter/declare war on AUS to show Commonwealth reaction badges in the capture
        session.ApplyWorldMapAction(worldAtlas, "declare_war", "AUS", "AUS_DOM", "capture");
        worldMapMode = true;
        selectedWorldRegion = "JPN_HOME";
        inspectorOpen = true;
        worldMapCanvas.ResetCamera();

        Refresh();
        if (deployment)
        {
            OpenDeployment("JPN_KOR");
            var row = deploymentView.FindChildren("*", "Button", true, false).OfType<Button>()
                .First(b => b.Text.Length == 0 && !b.Disabled);
            row.EmitSignal(BaseButton.SignalName.Pressed);
        }
        await SaveShot(deployment ? "prototype-deployment.png" : "prototype-worldmap.png");
    }

    private async void CaptureTutorial()
    {
        interactiveEvents = false;
        Restart(0);
        tutorialOverlay.Start(scenario, "进入战局");
        tutorialOverlay.SelectTarget("JPN_HOME");
        tutorialOverlay.Act("trade", "JPN", "JPN_HOME");
        tutorialOverlay.Act("declare_war", "JPN", "JPN_HOME");
        Refresh();
        await SaveShot("prototype-tutorial.png");
    }

    private async void CapturePlaytest()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(60);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        session.Step();
        sw.Stop();
        lastStepMs = sw.Elapsed.TotalMilliseconds;
        playtestGuideView.Visible = true;
        playtestGuideView.Bind(session);
        Refresh();
        await SaveShot("prototype-playtest.png");
    }

    private async void CaptureGrandCrisis()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap, "capture");
        session.AdvanceGrandCampaignDays(eastAsiaMap, 500, stopOnEvent: true, "capture");
        session.ResolveGrandDecision("export_finished", "capture");
        while (session.GrandCampaign?.PendingDecision?.Id != "dec_1937_east_asia" && !session.GrandCampaign!.Reached1949End)
            session.AdvanceGrandCampaignDays(eastAsiaMap, 400, stopOnEvent: true, "capture");
        drawer = DrawerMode.Grand;
        grandView.Bind(session);
        Refresh();
        await SaveShot("prototype-grand-crisis.png");
    }

    private async void CaptureGrand()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap, "capture");
        for (int i = 0; i < 20 && !session.GrandCampaign!.Reached1949End; i++)
        {
            session.AdvanceGrandCampaignDays(eastAsiaMap, 1000, stopOnEvent: true, "capture");
            if (session.GrandCampaign.PendingDecision is { } p)
                session.ResolveGrandDecision(p.Choices[0].Id, "capture");
        }
        drawer = DrawerMode.Grand;
        grandView.Bind(session);
        Refresh();
        await SaveShot("prototype-grand.png");
    }

    private async void CaptureTheater()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(35);
        session.Submit(CommandEnvelope.TheaterOrder(session.NextRequestId("capture"), new("IND", "EC", ["ES"])), session.CurrentRevision);
        drawer = DrawerMode.Theater;
        theaterView.Bind(session);
        Refresh();
        await SaveShot("prototype-theater.png");
    }

    private async void CaptureVision()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(42);
        drawer = DrawerMode.Vision;
        visionView.Bind(session);
        Refresh();
        await SaveShot("prototype-vision.png");
    }

    private async void CaptureCivilInvestmentCompetition(bool ledger = false, bool turn = false, bool quote = false)
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap,"capture");
        session.StartNationalProject("proj_elec_rail","capture");
        SetDrawer(DrawerMode.Governance);
        OpenCivilEconomyOverview();
        OpenCivilInvestmentPlanning();
        OpenCivilInvestmentOpportunity();
        Button Choice(string name) => civilInvestmentOpportunity.FindChildren(name,"Button",true,false).OfType<Button>().Single();
        Choice("OpportunityProject2").EmitSignal(BaseButton.SignalName.Pressed);
        Choice("OpportunityLeftProject0").EmitSignal(BaseButton.SignalName.Pressed);
        Choice(turn ? "OpportunityHorizon120" : "OpportunityHorizon90").EmitSignal(BaseButton.SignalName.Pressed);
        while (civilInvestmentOpportunity.IsBusy)
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        if (civilInvestmentOpportunity.LatestResult is {Available:true,IsCompetition:true})
        {
            if (quote)
            {
                Choice("OpportunityQuoteB").EmitSignal(BaseButton.SignalName.Pressed);
                if (confirmDialog.Visible) await SaveShot("prototype-civil-investment-quote.png");
                else GD.PushError("investment quote missing");
                return;
            }
            if (ledger || turn) Choice("OpportunityBook2").EmitSignal(BaseButton.SignalName.Pressed);
            if (turn) Choice("OpportunityDay3").EmitSignal(BaseButton.SignalName.Pressed);
            await SaveShot(turn ? "prototype-civil-investment-turn.png" : ledger ? "prototype-civil-investment-ledger.png" : "prototype-civil-investment-competition.png");
        }
        else GD.PushError("civil competition capture unavailable");
    }

    private async void CaptureCivilInvestmentOpportunity()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap, "capture");
        session.StartNationalProject("proj_elec_rail", "capture");
        SetDrawer(DrawerMode.Governance);
        OpenCivilEconomyOverview();
        OpenCivilInvestmentPlanning();
        OpenCivilInvestmentOpportunity();
        civilInvestmentOpportunity.FindChildren("OpportunityProject2", "Button", true, false).OfType<Button>()
            .Single().EmitSignal(BaseButton.SignalName.Pressed);
        civilInvestmentOpportunity.FindChildren("OpportunityHorizon90", "Button", true, false).OfType<Button>()
            .Single().EmitSignal(BaseButton.SignalName.Pressed);
        while (civilInvestmentOpportunity.IsBusy)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (civilInvestmentOpportunity.LatestResult is { Available: true })
            await SaveShot("prototype-civil-investment-opportunity.png");
        else GD.PushError("civil opportunity capture unavailable");
    }

    private async void CaptureCivilInvestmentPlanning(bool daily = false, bool jobs = false)
    {
        interactiveEvents = false;
        Restart(0);
        session.StartRegionBuild(worldAtlas, "CHN_EAST", RegionBuildingKind.IndustrialPark, "capture");
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap, "capture");
        session.AdvanceGrandCampaignDays(eastAsiaMap, 730, false, "capture");
        if (jobs)
        {
            var draft = session.GovernanceDirective with { City = session.GovernanceDirective.EffectiveCity with { JobRetraining = false } };
            var cmd = CommandEnvelope.GovernanceOrder(session.NextRequestId(), draft);
            if (session.Submit(cmd, session.CurrentRevision).Status != ReceiptStatus.Accepted)
                throw new InvalidOperationException("未签发转岗调整。");
            session.AdvanceGrandCampaignDays(eastAsiaMap, 1, false, "capture");
        }
        else if (daily)
        {
            session.StartNationalProject("proj_urban_grid", "capture");
            session.AdvanceGrandCampaignDays(eastAsiaMap, 1, false, "capture");
        }
        SetDrawer(DrawerMode.Governance);
        OpenCivilEconomyOverview();
        OpenCivilInvestmentPlanning();
        if (daily) civilInvestmentPlanning.FindChildren("PlanningDaily", "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree() && !b.Disabled).EmitSignal(BaseButton.SignalName.Pressed);
        if (jobs) civilInvestmentPlanning.FindChildren("PlanningFilter4", "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree() && !b.Disabled).EmitSignal(BaseButton.SignalName.Pressed);
        await SaveShot(jobs ? "prototype-civil-jobs.png" : daily ? "prototype-civil-daily.png" : "prototype-civil-investment-planning.png");
    }

    private async void CaptureCivilEconomyOverview()
    {
        interactiveEvents = false;
        Restart(0);
        session.StartRegionBuild(worldAtlas, "CHN_EAST", RegionBuildingKind.IndustrialPark, "capture");
        session.StartRegionBuild(worldAtlas, "CHN_SOUTH", RegionBuildingKind.PowerGrid, "capture");
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap, "capture");
        session.AdvanceGrandCampaignDays(eastAsiaMap, 1, false, "capture");
        SetDrawer(DrawerMode.Governance);
        OpenCivilEconomyOverview();
        await SaveShot("prototype-civil-economy-overview.png");
    }

    private async void CaptureCivilFacilityPreview()
    {
        interactiveEvents = false;
        Restart(0);
        SetDrawer(DrawerMode.Governance);
        OpenCivilFacilityPreview();
        await SaveShot("prototype-civil-facility-preview.png");
    }

    private async void CaptureGovernanceFuel()
    {
        interactiveEvents = false;
        PrepareSupplyBoundary(0, beforeSettlement: true);
        SetDrawer(DrawerMode.Governance);
        CityPress("CityCompare");
        CityPress("CityRail");
        CityPress("GovDays7");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        CityPress("GovMaterials");
        CityPress("GovStock1");
        CityPress("GovFollow");
        await SaveShot("prototype-governance-fuel.png");
    }

    private async void CaptureGovernanceForecast(string view = "forecast")
    {
        interactiveEvents = false;
        Restart(0);
        bool materials = view == "materials";
        var policy = session.GovernanceDirective.EffectiveCity with { Budget = 12000 };
        if (view == "opening") policy = policy with { JobRetraining = false };
        session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId("capture"),
            new(SupplyPresetId: materials ? "domestic_late" : "domestic_early", City: policy)), session.CurrentRevision);
        session.StepTo(scenario.Duration);
        session.EnterGrandCampaignMode(eastAsiaMap);
        if (view is "urban" or "project" or "opening" or "jobs")
        {
            session.StartNationalProject("proj_urban_grid");
            if (view != "opening") session.AdvanceGrandCampaignDays(eastAsiaMap, 30);
        }
        if (view is "project" or "opening")
        {
            SetDrawer(DrawerMode.Grand);
            grandView.FindChildren("*", "Button", true, false).OfType<Button>()
                .Single(b => b.Text.StartsWith("国家战略工程", StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
            if (view == "opening")
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                grandView.FindChildren("ProjectUrbanTiming", "Button", true, false).OfType<Button>()
                    .Single(b => b.IsVisibleInTree()).EmitSignal(BaseButton.SignalName.Pressed);
                while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await SaveShot($"prototype-governance-{view}.png");
            return;
        }
        SetDrawer(DrawerMode.Governance);
        CityPress("CityCompare");
        CityPress(materials ? "Supply_domestic_early" : "CityChoice1");
        if (view is "timing" or "turn" or "urban" or "jobs") CityPress("GovTiming");
        if (view is "urban" or "jobs") CityPress("GovTiming");
        CityPress(materials ? "GovDays30" : "GovDays90");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (materials) CityPress("GovMaterials");
        if (view == "turn") CityPress("GovTurn");
        if (view == "urban") CityPress("GovCompletion");
        if (view == "jobs")
        {
            CityPress("GovEmployment");
            CityPress("GovFollow");
        }
        if (view == "week")
        {
            CityPress("GovFirst");
            CityPress("GovCoverage");
        }
        if (view == "tax") CityPress("GovFollow");
        await SaveShot($"prototype-governance-{view}.png");
    }

    private async void CaptureGovernanceReview()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "port-escort"));
        session.StepTo(scenario.Duration);
        session.EnterGrandCampaignMode(eastAsiaMap);
        session.AdvanceGrandCampaignDays(eastAsiaMap, 1);
        SetDrawer(DrawerMode.Governance);
        CityPress("CityAid");
        var applied = session.GovernanceDirective with { BankBridge = 0 };
        session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId("capture"), applied), session.CurrentRevision);
        Refresh();
        session.AdvanceGrandCampaignDays(eastAsiaMap, 2);
        Refresh();
        await SaveShot("prototype-governance-review.png");
    }

    private async void CaptureGovernanceDraft()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "grain-first"));
        session.StepTo(60);
        SetDrawer(DrawerMode.Governance);
        CityPress("HarvestAllocation");
        CityPress("HarvestPick5");
        CityPress("BankRecap0");
        CityPress("CityTightBudget");
        session.Step();
        Refresh();
        await SaveShot("prototype-governance-draft.png");
    }

    private async void CaptureBankTrial(bool receipt = false, bool history = false)
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(65);
        SetDrawer(DrawerMode.Governance);
        CityPress("BankBridge");
        if (receipt)
        {
            CityPress("CitySign");
            if (history)
            {
                CityPress("BankBridge");
                CityPress("CitySign");
                CityPress("BankRecap0");
            }
            CityPress("BankReceipt");
            if (history)
                confirmDialog.FindChildren("*", "Button", true, false).OfType<Button>()
                    .Single(b => b.Text == "前一笔" && !b.Disabled).EmitSignal(BaseButton.SignalName.Pressed);
        }
        await SaveShot(history ? "prototype-bank-history.png" : receipt ? "prototype-bank-receipt.png" : "prototype-bank-trial.png");
    }

    private async void CaptureHarvestAllocation()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "grain-first"));
        session.StepTo(60);
        SetDrawer(DrawerMode.Governance);
        CityPress("HarvestAllocation");
        CityPress("HarvestPick3");
        await SaveShot("prototype-harvest-allocation.png");
    }

    private async void CaptureCityPolicy(string view)
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(65);
        SetDrawer(DrawerMode.Governance);
        CityPress("CityCompare");
        string[] steps = view switch
        {
            "city-policy" => ["CityTightBudget"],
            "city-receipt" => ["CityTightBudget", "ReceiptJump1"],
            "city-restock" => ["ReceiptDay15", "ReceiptRestock"],
            "city-buffer" => ["ReceiptDay15", "ReceiptRestock", "ReceiptFirstLack"],
            "city-account" => ["CityTightBudget", "ReceiptDay18", "ReceiptRoster", "ReceiptReview", "ReceiptExit1", "ReceiptWaiting", "ReceiptGainedReceipt", "ReceiptAccount"],
            "city-payroll-exit" => ["CityTightBudget", "ReceiptRoster", "ReceiptPayroll", "PayrollDelay7", "PayrollCompareExit"],
            "city-payroll-impact" => ["CityTightBudget", "ReceiptRoster", "ReceiptPayroll", "PayrollDelay7", "PayrollImpact"],
            "city-payroll" => ["CityTightBudget", "ReceiptRoster", "ReceiptPayroll", "PayrollDelay7"],
            "city-access" => ["ReceiptRoster", "ReceiptCompareAccess"],
            "city-followup" => ["ReceiptRoster", "ReceiptFollowUp"],
            "city-coverage" => ["CityAid", "ReceiptDay15", "ReceiptEarlier", "ReceiptEarlier", "ReceiptInspectPrice"],
            "city-employment" => ["ReceiptRoster", "ReceiptResumed"],
            "city-rail" => ["ReceiptDay15", "CityTightBudget", "ReceiptRail"],
            "city-cap" => ["CityTightBudget", "ReceiptInspectPrice", "ReceiptCompareCap", "ReceiptCapSales"],
            "city-price" => ["ReceiptDay15", "CityPriceCap", "ReceiptInspectPrice"],
            "city-pressure" => ["CityDesk", "ReceiptJump0", "ReceiptLater", "ReceiptPressure"],
            "city-funding" => ["CityRail", "CityTraining", "CityDesk", "CitySaving"],
            "city-saving" => ["CityTightBudget", "CityChoice4", "CitySavingLast"],
            "city-longest" => ["CityTightBudget", "CityLongestRun"],
            "city-waiting" => ["CityTightBudget", "ReceiptDay18", "ReceiptRoster", "ReceiptReview", "ReceiptExit1", "ReceiptWaiting"],
            "city-aid-review" => ["ReceiptDay22", "ReceiptRoster", "ReceiptReview"],
            "city-aid-wages" => ["ReceiptDay18", "ReceiptRoster", "ReceiptReview", "ReceiptExit3"],
            "city-aid-gained" => ["ReceiptDay18", "ReceiptRoster", "ReceiptReview", "ReceiptExit3", "ReceiptGainedReceipt"],
            "city-aid-ledger" => ["ReceiptDay22", "ReceiptAid", "ReceiptDay15", "ReceiptAid", "ReceiptAid"],
            _ => throw new ArgumentOutOfRangeException(nameof(view))
        };
        foreach (string name in steps) CityPress(name);
        await SaveShot($"prototype-{view}.png");
    }

    private void CityPress(string name) => governanceView.FindChildren(name, "Button", true, false)
        .OfType<Button>().Single(b => b.IsVisibleInTree() && !b.Disabled).EmitSignal(BaseButton.SignalName.Pressed);

    private async void CaptureGovernance(bool handover = false)
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(65); // Day 65: sowing completed with 2,000 fuel feeding right into harvest processing!
        drawer = DrawerMode.Governance;
        governanceView.Bind(session);
        Refresh();
        if (handover) CityPress("Supply_emergency_salvage");
        await SaveShot(handover ? "prototype-supply-handover.png" : "prototype-governance.png");
    }

    private async void CaptureMilitary()
    {
        interactiveEvents = false;
        Restart(0); // port-escort: Day 35 shows S1 actively occupied on ocean escort!
        session.StepTo(35);
        lens = MapLens.Military;
        drawer = DrawerMode.Military;
        militaryView.Bind(session);
        militaryView.SetPreviewScenario(ForceEra.LateWar, rotateDay7: true, stagger: true, syncDip: false);
        Refresh();
        await SaveShot("prototype-military.png");
    }

    private async void CaptureDiplomacy()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(21);
        var plan = DiplomacyEngine.BuildPresetPlan(DisclosurePolicyPreset.TargetedTrade, 14, "CAP-TRADE-1");
        session.Submit(CommandEnvelope.ScheduleDisclosure(session.NextRequestId("capture"), plan with { Day = 22 }), session.CurrentRevision);
        lens = MapLens.Diplomacy;
        drawer = DrawerMode.Diplomacy;
        diplomacyView.Bind(session);
        diplomacyView.ApplyPreset(DisclosurePolicyPreset.LimitedDeterrence);
        Refresh();
        await SaveShot("prototype-diplomacy.png");
    }

    private async void CaptureMods()
    {
        interactiveEvents = false;
        string? reliefDir = GetModSearchRoots()
            .Select(r => Path.Combine(r, "relief"))
            .FirstOrDefault(Directory.Exists);
        if (reliefDir != null)
        {
            var compiled = PackCompiler.Compile(baseScenario, [reliefDir]);
            if (compiled.Success)
            {
                compiledContent = compiled;
                activeModDirs = [Path.GetFullPath(reliefDir)];
                mapCanvas.UpdateScenario(scenario);
            }
        }
        Restart(5); // grain-first
        session.StepTo(60);
        session.Submit(CommandEnvelope.Sowing(session.NextRequestId("capture"), null, false, 1000, allowRelief: true), session.CurrentRevision);
        session.Step(); // Day 61: relief train visibly in transit on the emerald-gold northern arc!
        selectedRoute = "example.relief:reserve_train";
        drawer = DrawerMode.Mods;
        modManagerView.Bind(GetModSearchRoots(), compiledContent, activeModDirs);
        Refresh();
        await SaveShot("prototype-mods.png");
    }

    private async void CaptureCouncil()
    {
        interactiveEvents = false;
        Restart(Array.FindIndex(scenario.Plans, p => p.Id == "rail-escort"));
        session.StepTo(60);
        drawer = DrawerMode.Cabinet;
        cabinetView.Bind(session);
        cabinetView.SetTab(CabinetView.CabinetTab.Deliberation, "prop_sowing_full");
        Refresh();
        await SaveShot("prototype-council.png");
    }

    private async void CaptureInbox()
    {
        interactiveEvents = false;
        Restart(0); // port-escort at Day 60 evening (oil tanker arrived, news clippings + chronicle + pending D61 telegram!)
        session.StepTo(60);
        drawer = DrawerMode.Inbox;
        Refresh();
        await SaveShot("prototype-inbox.png");
    }

    private async void CaptureCabinet()
    {
        session.StepTo(60);
        drawer = DrawerMode.Cabinet;
        Refresh();
        await SaveShot("prototype-cabinet.png");
    }

    private async void CaptureSaves(bool continuation = false)
    {
        saveDir = Path.Combine(Path.GetTempPath(), $"tide_capture_{Guid.NewGuid():N}");
        if (continuation)
        {
            session.StepTo(scenario.Duration);
            session.EnterGrandCampaignMode(eastAsiaMap);
            session.AdvanceGrandCampaignDays(eastAsiaMap, 17);
            CreateSavedBranch(null);
        }
        else
        {
            session.StepTo(61);
            CreateSavedBranch(60);
        }
        drawer = DrawerMode.Archive;
        RefreshSaveList();
        Refresh();
        await SaveShot(continuation ? "prototype-saves-continuation.png" : "prototype-saves.png");
    }
}
