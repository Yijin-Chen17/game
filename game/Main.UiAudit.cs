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
    private async void AuditUiButtons()
    {
        // Godot logs exceptions from async void callbacks but can otherwise exit
        // successfully at the frame limit without completing a single audit.
        try { await RunUiAudit(); }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            GetTree().Quit(1);
        }
    }

    private async Task RunUiAudit()
    {
        interactiveEvents = false;
        int totalChecked = 0;
        int totalBlocked = 0;
        int totalZeroSize = 0;
        int totalOverlaps = 0;

        async Task SettleLayout()
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        static Control? HitTest(Control node, Vector2 point)
        {
            if (!node.Visible) return null;
            var rect = node.GetGlobalRect();
            if (node.ClipContents && !rect.HasPoint(point)) return null;

            for (int i = node.GetChildCount() - 1; i >= 0; i--)
            {
                if (node.GetChild(i) is Control child)
                {
                    var hit = HitTest(child, point);
                    if (hit != null) return hit;
                }
            }

            if (node.MouseFilter == MouseFilterEnum.Stop && rect.HasPoint(point))
                return node;
            return null;
        }

        void CollectButtons(Node root, List<Button> outList)
        {
            if (root is Control c && !c.Visible) return;
            if (root is Button b && b.Visible && !b.Disabled && b.IsVisibleInTree())
                outList.Add(b);
            foreach (Node ch in root.GetChildren())
                CollectButtons(ch, outList);
        }

        async Task CheckScreen(string name, Control? focusRoot = null, bool skipBackdropCoveredBase = false)
        {
            Refresh();
            await SettleLayout();
            var scope = focusRoot ?? this;
            var btns = new List<Button>();
            CollectButtons(scope, btns);
            int blocked = 0;
            var vp = GetViewport();

            // Compute exact visible clipped rect of a button within all ClipContents/ScrollContainer ancestors
            Rect2 VisibleClippedRect(Control ctrl)
            {
                Rect2 vr = ctrl.GetGlobalRect().Intersection(new Rect2(0, 0, 1600, 900));
                for (var p = ctrl.GetParent() as Control; p != null && p != this; p = p.GetParent() as Control)
                {
                    if (p.ClipContents || p is ScrollContainer)
                        vr = vr.Intersection(p.GetGlobalRect());
                }
                return vr;
            }

            foreach (var b in btns)
            {
                var r = b.GetGlobalRect();
                if (r.Size.X < 4 || r.Size.Y < 4)
                {
                    totalZeroSize++;
                    GD.Print($"AUDIT_TINY [{name}] '{b.Text}' rect={r}");
                    continue;
                }
                var vr = VisibleClippedRect(b);
                if (vr.Size.X < 6 || vr.Size.Y < 6) continue; // clipped out inside a ScrollContainer

                // Sample 5 points inside the visible portion (center + 4 inset corners)
                Vector2[] pts =
                [
                    vr.GetCenter(),
                    new(vr.Position.X + vr.Size.X * 0.15f, vr.Position.Y + vr.Size.Y * 0.15f),
                    new(vr.Position.X + vr.Size.X * 0.85f, vr.Position.Y + vr.Size.Y * 0.15f),
                    new(vr.Position.X + vr.Size.X * 0.15f, vr.Position.Y + vr.Size.Y * 0.85f),
                    new(vr.Position.X + vr.Size.X * 0.85f, vr.Position.Y + vr.Size.Y * 0.85f)
                ];

                totalChecked++;
                bool anyFail = false;
                for (int pi = 0; pi < pts.Length; pi++)
                {
                    var pt = pts[pi];
                    var hit = HitTest(this, pt);
                    if (hit != b)
                    {
                        if (skipBackdropCoveredBase && hit == bureauBackdrop) continue;
                        anyFail = true;
                        string hitDesc = hit == null ? "<null>" : $"{hit.GetType().Name}({hit.Name})@{hit.GetGlobalRect()}";
                        if (hit is Label hl) hitDesc += $" text='{hl.Text}'";
                        else if (hit is Button hb) hitDesc += $" btn='{hb.Text}'";
                        GD.Print($"AUDIT_BLOCKED [{name}] pt={pi}({pt.X:F0},{pt.Y:F0}) btn='{b.Text}'@{r} hit={hitDesc}");
                        break;
                    }

                    // Also verify via Godot 4's real C++ viewport GUI hit-tester on the center point!
                    if (pi == 0)
                    {
                        var mm = new InputEventMouseMotion { Position = pt, GlobalPosition = pt };
                        vp.PushInput(mm, false);
                        var hovered = vp.GuiGetHoveredControl();
                        if (hovered != null && hovered != b && !b.IsAncestorOf(hovered))
                        {
                            anyFail = true;
                            GD.Print($"AUDIT_ENGINE_MISMATCH [{name}] btn='{b.Text}'@{r} engineHovered={hovered.GetType().Name}({hovered.Name})@{hovered.GetGlobalRect()}");
                            break;
                        }
                    }
                }
                if (anyFail)
                {
                    blocked++;
                    totalBlocked++;
                }
            }

            // Also check button-vs-button overlaps across visible clipped rects
            var visibleBtns = btns
                .Select(b => (Btn: b, Rect: VisibleClippedRect(b)))
                .Where(x => x.Rect.Size.X >= 6 && x.Rect.Size.Y >= 6)
                .ToList();
            for (int i = 0; i < visibleBtns.Count; i++)
            {
                var r1 = visibleBtns[i].Rect;
                for (int j = i + 1; j < visibleBtns.Count; j++)
                {
                    if (visibleBtns[i].Btn.IsAncestorOf(visibleBtns[j].Btn) || visibleBtns[j].Btn.IsAncestorOf(visibleBtns[i].Btn)) continue;
                    var r2 = visibleBtns[j].Rect;
                    var inter = r1.Intersection(r2);
                    if (inter.Size.X > 4 && inter.Size.Y > 4)
                    {
                        totalOverlaps++;
                        GD.Print($"AUDIT_OVERLAP [{name}] '{visibleBtns[i].Btn.Text}'@{r1} <-> '{visibleBtns[j].Btn.Text}'@{r2}");
                    }
                }
            }
            GD.Print($"AUDIT_SCREEN [{name}] checked={btns.Count} blocked={blocked}");
        }

        void CloseAll()
        {
            confirmDialog.Close();
            pauseSystemModal.Close();
            policyModal.Close();
            regionBuildModal.Close();
            civilFacilityPreview.Close();
            civilEconomyOverview.Close();
            civilInvestmentPlanning.Close();
            civilInvestmentOpportunity.Close();
            mainMenuView.Visible = false;
            tutorialOverlay.Visible = false;
            prologueView.Visible = false;
            grandEpilogueModal.Visible = false;
            eventModal.HideModal();
            epilogueView.Visible = false;
            worldWarReportModal.HideModal();
            playtestGuideView.Visible = false;
            searchOverlay.Close();
            HidePopovers();
            SetDrawer(DrawerMode.None);
        }

        // 1. Base maps
        Restart(0);
        session.EnsureWorldMap(worldAtlas);
        CloseAll();
        worldMapMode = true; inspectorOpen = true; await CheckScreen("WorldMap");
        selectedWorldRegion = "JPN_KOR"; await CheckScreen("WorldMap_Foreign");
        inspectorOpen = false; await CheckScreen("WorldMap_Collapsed");
        inspectorOpen = true;
        OpenWorldContextMenu("CHN_EAST", new(600, 420)); await CheckScreen("ContextMenu_World", contextMenu);
        contextMenu.Visible = false;
        OpenRegionBuild("CHN_WEST");
        await CheckScreen("RegionBuildModal", regionBuildModal);
        OnRegionBuildStart("CHN_WEST", RegionBuildingKind.OilProspecting);
        await CheckScreen("ConfirmRegionalBuild", confirmDialog);
        confirmDialog.Close();
        OnRegionBuildStart("CHN_WEST", RegionBuildingKind.OilProspecting);
        var beforeStaleBuild = session.AvailableWorldSupply;
        int beforeStaleQueue = RegionDevelopmentEngine.GetActiveBuilds(session.WorldMap).Length;
        var changedBuildRevision = session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId("audit"), session.GovernanceDirective), session.CurrentRevision);
        if (changedBuildRevision.Status != ReceiptStatus.Accepted) throw new Exception("stale civilian build fixture failed");
        confirmDialog.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && b.Text == "确认开工").EmitSignal(BaseButton.SignalName.Pressed);
        if (session.AvailableWorldSupply != beforeStaleBuild ||
            RegionDevelopmentEngine.GetActiveBuilds(session.WorldMap).Length != beforeStaleQueue ||
            !lastFeedback.Contains("报价已失效", StringComparison.Ordinal))
            throw new Exception("stale civilian regional build charged or started");
        GD.Print("AUDIT_CIVIL_REGION_STALE_QUOTE_OK");
        regionBuildModal.Close();
        OpenNationalPolicy();
        await CheckScreen("NationalPolicyModal_Laws", policyModal);
        policyModal.Close();
        OpenTrade("USA");
        tradeDesk.Preview(1);
        await CheckScreen("TradeDesk", tradeDesk);
        tradeDesk.Close();
        OpenDeployment("CHN_NORTH");
        await CheckScreen("FormationDeployment", deploymentView);
        deploymentView.Close();
        deploymentView.OpenForUnit(session.WorldMap!, "G3");
        await CheckScreen("FormationDestination", deploymentView);
        deploymentView.Close();
        worldMapMode = false; inspectorOpen = true; await CheckScreen("YangtzeMap");
        selectedRoute = "SA"; await CheckScreen("YangtzeMap_Route");
        selectedRoute = null;
        OpenContextMenu("S", null, new(600, 420)); await CheckScreen("ContextMenu_Yangtze", contextMenu);
        contextMenu.Visible = false;

        OpenGrandCampaign();
        if (session.GrandCampaign != null) throw new Exception("planning preview started a campaign");
        var previewTab = grandView.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.Text.StartsWith("国家战略工程", StringComparison.Ordinal));
        previewTab.EmitSignal(BaseButton.SignalName.Pressed);
        await CheckScreen("Grand_ProjectPreview", grandView);
        if (grandView.FindChildren("*", "Button", true, false).OfType<Button>()
            .Any(b => b.IsVisibleInTree() && !b.Disabled && b.Text == "立项开工"))
            throw new Exception("construction offered before early transition");
        CloseAll();

        // 2. Main Menu subtabs
        OpenMainMenu(inGamePauseMode: false);
        await CheckScreen("MainMenu_Welcome", mainMenuView);
        mainMenuView.OpenSubTab("new"); await CheckScreen("MainMenu_New", mainMenuView);
        mainMenuView.OpenSubTab("saves"); await CheckScreen("MainMenu_Saves", mainMenuView);
        mainMenuView.OpenSubTab("lore"); await CheckScreen("MainMenu_Lore", mainMenuView);
        mainMenuView.OpenSubTab("settings"); await CheckScreen("MainMenu_Settings", mainMenuView);
        CloseAll();

        // 3. In-Game Pause System Modal, ConfirmDialog (2-btn & 3-btn) & Pause Menu
        OpenPauseSystemModal();
        await CheckScreen("PauseSystemModal", pauseSystemModal);
        confirmDialog.Open("确认测试（双键）", "验证双按钮确认弹窗的命中与布局。", "确认执行", () => { }, isDanger: true, warningHint: "测试提示文本");
        await CheckScreen("ConfirmDialog_2Btn", confirmDialog);
        confirmDialog.Open("确认测试（三键）", "验证三按钮保存并离开确认弹窗的命中与布局。", "直接离开", () => { }, isDanger: true, warningHint: "建议先快存", saveAndProceedText: "先快存再离开", onSaveAndProceedAction: () => { });
        await CheckScreen("ConfirmDialog_3Btn", confirmDialog);
        CloseAll();

        OpenMainMenu(inGamePauseMode: true);
        await CheckScreen("PauseMenu", mainMenuView);
        CloseAll();

        // 4. Tutorial & Prologue
        tutorialOverlay.Start(scenario, "返回");
        await CheckScreen("Tutorial", tutorialOverlay);
        CloseAll();
        prologueView.Open(instantReveal: true);
        await CheckScreen("Prologue", prologueView);
        CloseAll();

        // 5. Left-rail drawers (WHOLE-SCREEN checks verify zero clashes with HUD chrome!)
        worldMapMode = false;
        void ClickButton(Button target)
        {
            if (target.Disabled || !target.IsVisibleInTree()) throw new Exception($"unavailable button {target.Text}");
            var center = target.GetGlobalRect().GetCenter();
            GetViewport().PushInput(new InputEventMouseMotion { Position = center, GlobalPosition = center }, true);
            foreach (bool down in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton { Position = center, GlobalPosition = center,
                    ButtonIndex = MouseButton.Left, Pressed = down }, true);
        }
        async Task WaitForDispatch()
        {
            for (int i = 0; i < 40 && forecastPending; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (CurrentForecast(BuildDraftEnvelopes()) is not { AllDraftCommandsAccepted: true })
                throw new Exception($"dispatch preview unavailable {fcFirstDiff.Text}");
        }

        var previousDispatch = (session, forecastHorizon, sheetTab);
        SetDrawer(DrawerMode.Dispatch);
        await WaitForDispatch();
        await CheckScreen("Dispatch_WholeScreen");
        ClickButton(btnTabTimetable);
        await CheckScreen("Dispatch_Timetable", dispatchPanel);
        SetDrawer(DrawerMode.None);
        session = new CampaignSession(scenario, scenario.Select("port-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(60);
        string DispatchState() => System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var originalDispatch = DispatchState();
        forecastHorizon = 7;
        sheetTab = DispatchSheetTab.Comparison;
        SetDrawer(DrawerMode.Dispatch);
        await WaitForDispatch();
        await CheckScreen("Dispatch_D60_Comparison");
        ClickButton(btnGrain1k);
        ClickButton(btnGrain0);
        ClickButton(btnGrain1k);
        if (!forecastPending || activeForecast != null || !btnCommit.Disabled || btnDiscard.Disabled)
            throw new Exception("rapid switch retained obsolete preview or locked discard");
        CommitDraft();
        await WaitForDispatch();
        if (activeForecast?.Baseline.Planted != 2000 || activeForecast.Draft.Planted != 1000 ||
            !fcFirstDiff.Text.Contains("-4.00") || btnCommit.Disabled || DispatchState() != originalDispatch)
            throw new Exception($"last draft not isolated {fcFirstDiff.Text}");
        ClickButton(btnTabTimetable);
        await CheckScreen("Dispatch_D60_Timetable", dispatchPanel);
        Button TrainButton(string name) => fcTimetable.FindChildren(name, "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree());
        var trainDetail = fcTimetable.FindChildren("TrainLoadDetail", "Label", true, false).OfType<Label>().Single();
        ClickButton(TrainButton("TrainPick0"));
        if (!trainDetail.Text.Contains("D62 · SA") || !trainDetail.Text.Contains("反向 A→S 运粮 60") ||
            !trainDetail.Text.Contains("余量 0")) throw new Exception($"wrong departure load {trainDetail.Text}");
        ClickButton(TrainButton("TrainPick1"));
        if (!trainDetail.Text.Contains("D63 · SA")) throw new Exception("second train retained first load");
        ClickButton(TrainButton("TrainPick2"));
        if (!trainDetail.Text.Contains("D61 · SA") || !trainDetail.Text.Contains("运粮 0"))
            throw new Exception("grain shipment incorrectly counted its own load as opposing");
        ClickButton(btnViaF);
        await WaitForDispatch();
        if (!trainDetail.Text.Contains("点数量")) throw new Exception("stale batch survived route change");
        await CheckScreen("Dispatch_TransferLoads", dispatchPanel);
        ClickButton(TrainButton("TrainNext"));
        ClickButton(TrainButton("TrainPick0"));
        if (!trainDetail.Text.Contains("再点还原")) throw new Exception("second schedule page failed");
        ClickButton(TrainButton("TrainPrev"));
        if (!trainDetail.Text.Contains("第 1") || DispatchState() != originalDispatch)
            throw new Exception("page navigation wrote orders");
        GD.Print("AUDIT_TRAIN_LOAD_OK D62=60 D63=60 EXTRA=0 paged=true nonmutating=true");
        ClickButton(btnH30);
        ClickButton(btnDiscard);
        await WaitForDispatch();
        if (DispatchState() != originalDispatch || activeForecast?.Draft.Planted != 2000 || !btnCommit.Disabled)
            throw new Exception("discard changed the session or a stale preview won");
        ClickButton(btnGrain1k);
        await WaitForDispatch();
        var reviewedSession = session;
        session = CampaignSession.FromSessionSnapshot(scenario, reviewedSession.CaptureSessionSnapshot(), reviewedSession.PackOrder);
        session.AttachWorldAtlas(worldAtlas);
        CommitDraft();
        if (session.World.Plan.ExtraGrain != 0) throw new Exception("another session reused forecast");
        session = reviewedSession;
        ClickButton(btnCommit);
        CommitDraft();
        if (session.World.Plan.ExtraGrain != 1000 || session.CommandLog.Count != 1)
            throw new Exception("dispatch signature did not apply once");
        SetDrawer(DrawerMode.None);
        session = new CampaignSession(scenario, scenario.Select("grain-first"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(63);
        sheetTab = DispatchSheetTab.Comparison;
        Refresh();
        await SettleLayout();
        var sowingHud = objectiveHud.FindChildren("ObjectiveProgress1", "Label", true, false).OfType<Label>().Single();
        if (!sowingHud.Text.Contains("已到 0") || !sowingHud.Text.Contains("可赶上 1,000"))
            throw new Exception($"incorrect sowing HUD {sowingHud.Text}");
        var warningState = DispatchState();
        ClickButton(objectiveHud.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && b.Text == "看时刻表"));
        await WaitForDispatch();
        await CheckScreen("Sowing_WarningTimetable", dispatchPanel);
        if (!fcTimetable.IsVisibleInTree() || playing || activeForecast?.Draft.Planted != 1000 ||
            activeForecast.DraftSchedule?.Trains.SingleOrDefault(t => t.LateForSowing) is not { AvailableDay: 66, Amount: 1000 } ||
            DispatchState() != warningState)
            throw new Exception("warning did not reach the same late batch");
        GD.Print("AUDIT_SOWING_WARNING_OK D63 stocked=0 onTime=1000 late=1000 available=66 actual=1000");
        SetDrawer(DrawerMode.None);
        PrepareFarmHold();
        await SettleLayout();
        var heldHud = objectiveHud.FindChildren("ObjectiveProgress1", "Label", true, false).OfType<Label>().Single();
        if (!heldHud.Text.Contains("自由 1,500") || !heldHud.Text.Contains("预留 500"))
            throw new Exception($"farm reserve invisible {heldHud.Text}");
        ClickButton(objectiveHud.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && b.Text == "看时刻表"));
        await WaitForDispatch();
        await CheckScreen("Sowing_FarmHold", dispatchPanel);
        if (activeForecast?.Draft.Planted != 1500 || btnCancelShip.Disabled || !btnCancelShip.Text.Contains("OUT"))
            throw new Exception("farm hold missing from dispatch");
        ClickButton(btnCancelShip);
        await WaitForDispatch();
        if (activeForecast?.Draft.Planted != 2000 || session.World.Stocks.Single(x => x.Id == "A").Held != 0 ||
            session.Step().Planted != 2000)
            throw new Exception("release did not recover sowing");
        GD.Print("AUDIT_FARM_RESERVE_OK D64=2000 held=500 before=1500 cancel=OUT D65=2000");
        SetDrawer(DrawerMode.None);
        session = new CampaignSession(scenario, scenario.Select("port-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(62);
        sheetTab = DispatchSheetTab.Timetable;
        SetDrawer(DrawerMode.Dispatch);
        await WaitForDispatch();
        var beforeOrder = DispatchState();
        ClickButton(btnShipFuel);
        await CheckScreen("Dispatch_ManualPreview", confirmDialog);
        string PreviewLabels() => string.Join(" ", confirmDialog.FindChildren("*", "Label", true, false)
            .OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text));
        if (DispatchState() != beforeOrder || !PreviewLabels().Contains("首批 D66 晨可用") ||
            !PreviewLabels().Contains("500 份赶不上 D65") || !PreviewLabels().Contains("交通缺油"))
            throw new Exception($"inaccurate or mutating order preview {PreviewLabels()}");
        ClickButton(ConfirmButton("取消 (Esc)"));
        if (DispatchState() != beforeOrder || confirmDialog.Visible) throw new Exception("cancel wrote to session");
        ClickButton(btnShipFuel);
        await SettleLayout();
        ClickButton(ConfirmButton("确认增发 500 份"));
        await WaitForDispatch();
        if (session.PendingManualFreight.Length != 1) throw new Exception("confirmation did not commit exactly once");
        GD.Print("AUDIT_MANUAL_PREVIEW_OK canceled=unchanged D66=500 late=500 confirmed=1");
        await CheckScreen("Dispatch_ManualUnload", dispatchPanel);
        var beforePick = DispatchState();
        var manual = TrainButton("TrainPick2");
        ClickButton(manual);
        if (!manual.TooltipText.Contains("D65 晚入库 500，D66 晨可用") || !trainDetail.Text.Contains("晚到 500") ||
            !manual.TooltipText.Contains("赶不上春耕") || DispatchState() != beforePick)
            throw new Exception($"manual freight deadline missing {manual.TooltipText} {trainDetail.Text}");
        ClickButton(btnCancelShip);
        await WaitForDispatch();
        if (activeForecast!.DraftSchedule!.Trains.Length != 2 || session.World.PendingFreight.Length != 0)
            throw new Exception("canceled manual order remained in the timetable");
        GD.Print("AUDIT_TRAIN_UNLOAD_OK manual=500 unloaded=65 usable=66 canceled=true");
        SetDrawer(DrawerMode.None);
        session = new CampaignSession(scenario, scenario.Select("port-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(61);
        SetDrawer(DrawerMode.Dispatch);
        await WaitForDispatch();
        if (!btnCancelShip.Disabled || !dispQueueInfo.Text.Contains("不能作为手动单"))
            throw new Exception("automatic second sowing train offered for manual cancellation");
        ClickButton(btnShipFuel);
        await SettleLayout();
        ClickButton(ConfirmButton("确认增发 500 份"));
        await WaitForDispatch();
        await CheckScreen("Dispatch_MixedQueue", dispatchPanel);
        if (btnCancelShip.Text != "撤回 MAN-1" || !dispQueueInfo.Text.Contains("余 500 份") ||
            !dispQueueInfo.Text.Contains("转运 1 笔") || session.World.Stocks.Single(x => x.Id == "S").Held != 1500)
            throw new Exception($"ambiguous cancellation {dispQueueInfo.Text}");
        ClickButton(btnCancelShip);
        await WaitForDispatch();
        if (!btnCancelShip.Disabled || session.World.PendingFreight.Single().Order != "AG-01" ||
            session.World.Stocks.Single(x => x.Id == "S").Held != 1000 || session.StepTo(65)!.Planted != 2000)
            throw new Exception("manual cancellation consumed the sowing allocation");
        GD.Print("AUDIT_MANUAL_QUEUE_OK protected=AG-01 held=1500->1000 planted=2000");
        SetDrawer(DrawerMode.None);
        session = new CampaignSession(scenario, scenario.Select("rail-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(60);
        var beforeReserve = DispatchState();
        sheetTab = DispatchSheetTab.Comparison;
        SetDrawer(DrawerMode.Dispatch);
        await WaitForDispatch();
        await CheckScreen("Dispatch_ReserveConflict", dispatchPanel);
        if (!fcFirstDiff.Text.Contains("实存 2040") || !fcFirstDiff.Text.Contains("预留 2000") ||
            !fcFirstDiff.Text.Contains("需 106 · 缺 66")) throw new Exception($"wrong traffic balance {fcFirstDiff.Text}");
        ClickButton(fcReserveTrial);
        await WaitForDispatch();
        if (!fcFirstDiff.Text.Contains("66 → 0") || !fcFirstDiff.Text.Contains("100% → 50%") || btnCommit.Disabled)
            throw new Exception($"wrong reserve trade-off {fcFirstDiff.Text}");
        ClickButton(fcReserveTrial);
        await WaitForDispatch();
        if (!btnCommit.Disabled || beforeReserve != DispatchState()) throw new Exception("reserve comparison wrote session");
        GD.Print("AUDIT_RESERVE_CONFLICT_OK stock=2040 held=2000 free=40 need=106 gap=66->0 sow=100->50 restored=true");
        SetDrawer(DrawerMode.None);
        session = new CampaignSession(scenario, scenario.Select("rail-stay"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(60);
        var beforePower = DispatchState();
        SetDrawer(DrawerMode.Dispatch);
        await WaitForDispatch();
        ClickButton(btnTabPower);
        await WaitForDispatch();
        await CheckScreen("Dispatch_Power", dispatchPanel);
        if (!fcPower.Visible || !fcPower.Message.Contains("生产 +20 件") || !fcPower.Message.Contains("需油 +34 份") ||
            activeForecast?.PowerTrial is not { Rail.Supply: 200, LimitedRail.FactoryPercent: 40, LimitedFactory.FactoryPercent: 80 })
            throw new Exception($"unexpected power preview {fcPower.Message}");
        ClickButton(btnPowFac);
        await WaitForDispatch();
        if (beforePower != DispatchState() || activeForecast?.PowerTrial?.FactoryFirst != true || btnCommit.Disabled)
            throw new Exception("power comparison mutated live supply or dropped priority");
        ClickButton(btnCommit);
        await WaitForDispatch();
        if (session.ActivePolicy is not { FactoryFirst: true, Power: null } || session.Step().GoodsOutput != 50)
            throw new Exception("stress input escaped into live settlement");
        GD.Print("AUDIT_GRID_PRIORITY_OK D61=40->80 goods=+20 oil=+34 live=200");
        SetDrawer(DrawerMode.None);
        (session, forecastHorizon, sheetTab) = previousDispatch;
        SyncDraftFromSession();
        GD.Print("AUDIT_DISPATCH_DRAFT_OK switches=3 planted=2000->1000 penalty=-4.00 discard=identical crossSession=blocked signed=1");
        SetDrawer(DrawerMode.Cabinet);
        cabinetView.SetTab(CabinetView.CabinetTab.Briefing); await CheckScreen("Cabinet_Briefing_WholeScreen");
        cabinetView.SetTab(CabinetView.CabinetTab.Deliberation); await CheckScreen("Cabinet_Delib", cabinetView);
        var councilOriginal = session;
        session = new CampaignSession(scenario, scenario.Select("rail-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(60);
        cabinetView.Bind(session);
        await SettleLayout();
        string CouncilText() => string.Join(" ", cabinetView.FindChildren("*", "Label", true, false)
            .OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text));
        void CouncilPick(string title) => ClickButton(cabinetView.FindChildren("*", "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree() && b.Text.StartsWith(title)));
        var councilBefore = DispatchState();
        CouncilPick("首日加运1000粮");
        if (!CouncilText().Contains("春耕 50%") || !CouncilText().Contains("当日反向粮 1,060"))
            throw new Exception("grain council does not match the telegram");
        CouncilPick("全额春耕直达");
        await CheckScreen("Cabinet_SowingChoices", cabinetView);
        if (!CouncilText().Contains("交通累计缺油 333 → 0") || !CouncilText().Contains("当日交通缺油 66") ||
            DispatchState() != councilBefore) throw new Exception("council alternative mismatched signed plan");
        session.Submit(CommandEnvelope.Reserve(session.NextRequestId(), "S", 1500), session.CurrentRevision);
        cabinetView.Bind(session);
        if (!CouncilText().Contains("最多可锁 500") || CouncilText().Contains("已过第 61 日"))
            throw new Exception("insufficient fuel mislabeled as executed");
        session.StepTo(65);
        cabinetView.Bind(session);
        if (!CouncilText().Contains($"实际播种 {session.World.Planted:N0} / 2,000"))
            throw new Exception("council failed to switch to recorded sowing");
        GD.Print("AUDIT_SOWING_COUNCIL_OK fullGap=333 halfGap=0 direct=100 grain=50 maxReserve=500");
        session = councilOriginal;
        cabinetView.Bind(session);
        cabinetView.SetTab(CabinetView.CabinetTab.Lore); await CheckScreen("Cabinet_Lore", cabinetView);
        SetDrawer(DrawerMode.Inbox); await CheckScreen("NewsInbox_WholeScreen");
        SetDrawer(DrawerMode.Archive); await CheckScreen("Archive_WholeScreen");
        var archiveState = (session, saveDir, nextBranchId, interactiveEvents, listedSaves, playing, elapsed);
        try
        {
            saveDir = Path.Combine(Path.GetTempPath(), $"tide_ui_branch_{Guid.NewGuid():N}");
            nextBranchId = 2;
            session = new CampaignSession(scenario, scenario.Select("rail-escort"));
            session.EnsureWorldMap(worldAtlas);
            session.StepTo(61);
            SyncDraftFromSession();
            RefreshSaveList();
            Refresh();
            await SettleLayout();
            interactiveEvents = true;
            ClickButton(btnForkPrev);
            await CheckScreen("Archive_ConfirmRewind", confirmDialog);
            ClickButton(ConfirmButton("确认回溯开分支"));
            await CheckScreen("Archive_ParentAndChild", archivePanel);
            if (session.BranchId != 2 || Sim.Day != 60 || playing || listedSaves.Length != 2 ||
                listedSaves.Single(s => s.Header.SaveId == session.ParentSaveId).Header.Day != 61)
                throw new Exception($"missing parent after rewind: {lastFeedback}");
            Button CopyCurrent() => archivePanel.FindChildren("*", "Button", true, false)
                .OfType<Button>().Single(b => b.IsVisibleInTree() && b.Text == "当前另存分支");
            ClickButton(CopyCurrent());
            await SettleLayout();
            if (listedSaves.Length != 4 || session.BranchId != 3 || session.ParentBranchId != 2 || Sim.Day != 60)
                throw new Exception($"forking from current did not preserve both saves: {lastFeedback}");
            var live = session;
            saveDir = listedSaves[0].Path;
            ClickButton(CopyCurrent());
            await SettleLayout();
            if (!ReferenceEquals(session, live) || !lastFeedback.Contains("仍在原局"))
                throw new Exception($"failed fork discarded progress: {lastFeedback}");
            foreach (bool exit in new[] { false, true })
            {
                if (exit) ConfirmQuitGame(true); else ConfirmReturnToTitle();
                await SettleLayout();
                ClickButton(ConfirmButton(exit ? "先快存再退出" : "先快存再返回"));
                await CheckScreen(exit ? "QuitSaveFailed" : "TitleSaveFailed", confirmDialog);
                if (mainMenuView.Visible || !ReferenceEquals(session, live) || !lastFeedback.Contains("保存失败"))
                    throw new Exception("failed save left the current game");
                ClickButton(ConfirmButton("返回战局"));
                await SettleLayout();
            }
            GD.Print("AUDIT_BRANCH_ARCHIVE_OK D61->60 current=3 copies=4 fail=keep title=keep quit=keep");
            saveDir = Path.Combine(Path.GetTempPath(), $"tide_archive_later_{Guid.NewGuid():N}");
            session.StepTo(scenario.Duration);
            session.EnterGrandCampaignMode(eastAsiaMap);
            session.AdvanceGrandCampaignDays(eastAsiaMap, 17);
            RefreshSaveList();
            Refresh();
            await SettleLayout();
            ClickButton(CopyCurrent());
            await CheckScreen("Archive_Continuation", archivePanel);
            if (!archBranch.Text.Contains("源自 #3 (D107)") || session.ForkDay != 107 || playing || listedSaves.Length != 2 ||
                listedSaves.Any(e => e.Header.Day != 107 || e.Header.Date != session.GrandCampaign!.Date) ||
                listedSaves.Single(e => e.Header.BranchId == session.BranchId).Header.ForkDay != 107)
                throw new Exception($"continuation branch date mismatch {archBranch.Text}");
            GD.Print("AUDIT_BRANCH_DATE_OK season=90 current=107 fork=107 copies=2");
            // Confirm the exact row even if a new quicksave sorts ahead of it.
            var selectedFile = listedSaves[0];
            var selectedRow = archiveSavesBox.GetChild<Control>(0);
            ClickButton(selectedRow.FindChildren("*", "Button", true, false).OfType<Button>().Single(b => b.Text == "读档"));
            await CheckScreen("Archive_LoadConfirmation", confirmDialog);
            session.AdvanceGrandCampaignDays(eastAsiaMap, 1);
            BranchArchive.SaveCopy(saveDir, session, "排序变化", new UiBookmark());
            RefreshSaveList();
            if (listedSaves[0].Header.Day != 108) throw new Exception("archive reorder fixture failed");
            ClickButton(ConfirmButton("确认读档"));
            await SettleLayout();
            if (playing || session.StrategicDay != 107 || session.BranchId != selectedFile.Header.BranchId ||
                !lastFeedback.Contains("第 107 日，已暂停"))
                throw new Exception($"archive loaded a different row after reorder: {lastFeedback}");
            GD.Print("AUDIT_ARCHIVE_SELECTION_OK selected=107 newest=108 loaded=107 paused=true");
        }
        finally
        {
            (session, saveDir, nextBranchId, interactiveEvents, listedSaves, playing, elapsed) = archiveState;
            SyncDraftFromSession();
        }
        SetDrawer(DrawerMode.Presets); await CheckScreen("Presets_WholeScreen");
        SetDrawer(DrawerMode.Mods); await CheckScreen("Mods_WholeScreen");

        // 6. All 6 Strategic Bureaus + BureauNavBar
        foreach (var (m, root, lbl) in new (DrawerMode, Control, string)[]
        {
            (DrawerMode.Diplomacy, diplomacyView, "Diplomacy"),
            (DrawerMode.Military, militaryView, "Military"),
            (DrawerMode.Governance, governanceView, "Governance"),
            (DrawerMode.Theater, theaterView, "Theater"),
            (DrawerMode.Vision, visionView, "Vision"),
            (DrawerMode.Grand, grandView, "Grand")
        })
        {
            SetDrawer(m);
            await CheckScreen(lbl, root);
            await CheckScreen($"{lbl}_NavBar", bureauNavBar);
        }
        var beforeScore = session;
        SetDrawer(DrawerMode.None);
        session = new CampaignSession(scenario, scenario.Select("grain-first"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(64);
        Refresh();
        await SettleLayout();
        var scoreCenter = HoverSatisfaction();
        if (tooltip.Displayed?.Subtitle?.Contains("D58–D64") != true) throw new Exception("missing live satisfaction data");
        session.Step();
        Refresh();
        if (tooltip.Displayed is not { } actualScore ||
            !actualScore.Lines.Any(x => x.Key == "春播不足" && x.Value == "-4.00") ||
            !actualScore.Lines.Any(x => x.Key == "近 7 日净变化" && x.Value == "-3.65") ||
            !actualScore.Lines.Any(x => x.Key == "D65 当日净变化" && x.Value == "-3.95"))
            throw new Exception("score sources did not refresh while hovering");
        foreach (bool down in new[] { true, false })
            GetViewport().PushInput(new InputEventMouseButton { Position = scoreCenter, GlobalPosition = scoreCenter,
                ButtonIndex = MouseButton.Left, Pressed = down }, true);
        if (drawer != DrawerMode.Governance || playing ||
            !governanceView.FindChildren("ReceiptFamily", "Label", true, false).OfType<Label>().Any(x => x.IsVisibleInTree()))
            throw new Exception("score click did not open the paused city trial");
        GD.Print("AUDIT_SEASON_SCORE_OK D65=-3.95 weekly=-3.65 sow=-4.00 paused=true");
        SetDrawer(DrawerMode.None);
        foreach (int deficit in new[] { 0, 1 })
        {
            PrepareSupplyBoundary(deficit);
            await SettleLayout();
            HoverSatisfaction();
            var expected = deficit == 0 ? "足额交付 · 空仓" : "未交付 1";
            if (tooltip.Displayed is not { } boundary || boundary.Lines.Count(l => l.Value == expected) != 2 ||
                session.GrandCampaign is not { Day: 91, Fuel: 0, ControlUnits: 0 } g || g.TotalShortageDays != deficit)
                throw new Exception($"weekly supply boundary misreported: {deficit}");
        }
        GD.Print("AUDIT_SUPPLY_BOUNDARY_OK D91 empty=2 gaps=0/1 counted=0/1");
        if (!inspKicker.Text.Contains("首季档案") || !inspHint.Text.Contains("全国燃油实存 0") ||
            kpiDeltas[1].Text != "缺 1" || kpiDeltas[2].Text != "缺 1")
            throw new Exception($"historical inspector {inspKicker.Text} {inspHint.Text}");
        var stockRevision = session.CurrentRevision;
        int[] rowsByKpi = [2, 0, 3, 1];
        string[] stockNames = ["主粮","燃油","控制件","工业品"];
        for (int index = 0; index < 4; index++)
        {
            var center = stockPills[index].GetGlobalRect().GetCenter();
            GetViewport().PushInput(new InputEventMouseMotion { Position = center, GlobalPosition = center }, true);
            if (tooltip.Displayed is not { } stock || stock.Title != GrandKpis[index] ||
                !stock.Lines.Any(l => l.Key == "日结收盘") ||
                (index is 1 or 2 && !stock.Lines.Any(l => l.Key == "未满足净额" && l.Value == "1")))
                throw new Exception($"missing resource hover {index}");
            playing = true;
            foreach (bool down in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton { Position = center, GlobalPosition = center,
                    ButtonIndex = MouseButton.Left, Pressed = down }, true);
            await SettleLayout();
            var row = civilInvestmentPlanning.FindChildren($"PlanningHistory{rowsByKpi[index]}_0", "Label", true, false)
                .OfType<Label>().Single();
            if (!row.IsVisibleInTree() || !row.Text.StartsWith($"▶ {stockNames[index]}") || playing ||
                session.CurrentRevision != stockRevision) throw new Exception($"wrong ledger row: {row.Text}");
            if (index == 1)
            {
                await CheckScreen("HUD_FuelDaily", civilInvestmentPlanning);
                ClickButton(PlanButton("PlanningHistory7"));
                ClickButton(PlanButton("PlanningFilter1"));
                string fuelHistory = PlanLabel("PlanningHistoryNote").Text;
                ClickButton(PlanButton("PlanningOpportunityLink"));
                if (!civilInvestmentOpportunity.Visible) throw new Exception("HUD comparison did not open");
                GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = true }, false);
                await SettleLayout();
                if (!civilInvestmentPlanning.FromHud || !row.IsVisibleInTree() || !row.Text.StartsWith("▶ 燃油") ||
                    PlanLabel("PlanningHistoryNote").Text != fuelHistory || civilInvestmentOpportunity.IsBusy ||
                    PlanButton("PlanningReturn").Text != "返回原界面" || session.CurrentRevision != stockRevision)
                    throw new Exception("HUD comparison lost origin, filter, or focused stock");
            }
            ClickButton(civilInvestmentPlanning.FindChildren("PlanningReturn", "Button", true, false).OfType<Button>().Single());
            await SettleLayout();
            if (civilInvestmentPlanning.Visible || civilEconomyOverview.Visible) throw new Exception("HUD return lost map");
        }
        GD.Print("AUDIT_STOCK_HUD_OK D91 grain/fuel/parts/goods daily=4 paused=true returned=true historical=true");
        PrepareGrandSatisfaction();
        await SettleLayout();
        HoverSatisfaction();
        if (tooltip.Displayed is not { } grandScore || grandScore.Title != "续局民生满意度" ||
            !grandScore.Lines.Any(x => x.Key == "百城工程竣工" && x.Value == "+3.00") ||
            kpiDeltas[4].Text != "+3.00")
            throw new Exception($"continuation score missing {tooltip.Displayed?.Title} {kpiDeltas[4].Text}");
        foreach (bool down in new[] { true, false })
            GetViewport().PushInput(new InputEventMouseButton { Position = scoreCenter, GlobalPosition = scoreCenter,
                ButtonIndex = MouseButton.Left, Pressed = down }, true);
        if (drawer != DrawerMode.Governance || playing ||
            !governanceView.FindChildren("GovValue0_2", "Label", true, false).OfType<Label>().Any(x => x.IsVisibleInTree()))
            throw new Exception("continuation score click did not open policy projections");
        GD.Print("AUDIT_GRAND_SCORE_OK urban=+3.00 policy=true");
        session = beforeScore;
        // Isolated civic sand table: exercise the real entry, policy switches, horizon, day
        // navigation and cancellation. Verify actual displayed numbers and no campaign mutation.
        SetDrawer(DrawerMode.Governance);
        await CheckScreen("Governance_CivilPreviewEntry", governanceView);
        var campaignBeforePreview = System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var previewRevision = session.CurrentRevision;
        // Exercise actual controls on a separate playable session. Keep the original audit route untouched.
        var citySource = session;
        session = CampaignSession.FromSessionSnapshot(scenario, citySource.CaptureSessionSnapshot(), citySource.PackOrder);
        session.AttachWorldAtlas(worldAtlas);
        governanceView.Bind(session);
        string CityText(string name) => governanceView.FindChildren(name, "Label", true, false)
            .OfType<Label>().Single(l => l.IsVisibleInTree()).Text;
        void ClickGovernance(string name)
        {
            var target = governanceView.FindChildren(name, "Button", true, false)
                .OfType<Button>().Single(b => b.IsVisibleInTree() && !b.Disabled);
            ClickButton(target);
        }
        var cityAuditSession = session;
        session = new CampaignSession(scenario, scenario.Select("grain-first"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(60);
        governanceView.Bind(session);
        await SettleLayout();
        var harvestRevision = session.CurrentRevision;
        ClickGovernance("HarvestAllocation");
        await CheckScreen("HarvestAllocation", governanceView);
        if (!CityText("HarvestBasis").Contains($"预计可用燃料 {1000:N0}") ||
            CityText("HarvestValue2_1") != "575" || CityText("HarvestValue2_2") != "10" ||
            CityText("HarvestValue3_1") != "475" || CityText("HarvestValue3_2") != "25")
            throw new Exception("harvest projection replaced actual logistics with assumed full fuel");
        ClickGovernance("HarvestPick3");
        ClickGovernance("HarvestPress12");
        if (CityText("HarvestValue3_4") != "65" || !CityText("HarvestLimits").Contains("压榨已满") ||
            session.CurrentRevision != harvestRevision || session.World.Planted != 0)
            throw new Exception("harvest draft failed to price processing constraint or affected live state");
        ClickGovernance("HarvestPress40");
        ClickGovernance("CitySign");
        if (session.GovernanceDirective is not { BeanPlots: 25, GrainFirst: false, PressCapacity: 40 } ||
            session.CurrentRevision.Sequence != harvestRevision.Sequence + 1)
            throw new Exception("harvest choice did not issue the intended single directive");
        session.StepTo(scenario.Rules.SowDay);
        governanceView.Bind(session);
        if (session.World.Planted != 1000 || session.EvaluateGovernance().Harvest is not { GrainFood: 475, OilBatches: 25 } ||
            !CityText("HarvestBasis").Contains($"已用燃料 {1000:N0}") ||
            !governanceView.FindChildren("HarvestPick*", "Button", true, false).OfType<Button>().All(b => b.Disabled))
            throw new Exception("sow-day reconciliation or post-sowing controls incorrect");
        GD.Print("AUDIT_HARVEST_ALLOCATION_OK");
        session = new CampaignSession(scenario, scenario.Select("grain-first"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(scenario.Rules.SowDay - 1);
        governanceView.Bind(session);
        Button GovControl(string name) => governanceView.FindChildren(name, "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree());
        var draftStart = session.CurrentRevision;
        await CheckScreen("Governance_OrderDeadlines", governanceView);
        if (!CityText("SupplyOrders").Contains("11/20") || !CityText("SupplyOrders").Contains("准时 27") ||
            !CityText("SupplyDeadlines").Contains("逾期 D36") || !CityText("SupplyDeadlines").Contains("补交 D69") ||
            !CityText("SupplyDeadlines").Contains("首次清欠 D131") || !CityText("SupplyDeadlines").Contains("最终清欠 D133"))
            throw new Exception("early supply trial hid a deadline");
        ClickGovernance("Supply_keep_running");
        if (!CityText("SupplyOrders").Contains("未交 60") || !CityText("SupplyDeadlines").Contains("首次补交 无"))
            throw new Exception("unfulfilled orders became deliveries");
        ClickGovernance("Supply_domestic_late");
        if (!CityText("GovernanceHeader").Contains("交接替代 20%") || !CityText("GovernanceBriefing").Contains("仅余 14 件") || !CityText("SupplyOrders").Contains("未交 45"))
            throw new Exception("delayed project counted as started");
        ClickGovernance("Supply_emergency_salvage");
        if (!CityText("GovernanceHeader").Contains("交接替代 65%") || !CityText("GovernanceBriefing").Contains("D121") ||
            !CityText("SupplyOrders").Contains("38/60") || !CityText("SupplyDeadlines").Contains("补交 D137"))
            throw new Exception("salvage overreported fulfillment");
        ClickGovernance("Supply_barter_trade");
        if (!CityText("SupplyOrders").Contains("准时 23") || !CityText("GovernanceBriefing").Contains("未交 19 → 34") ||
            session.CurrentRevision != draftStart)
            throw new Exception("barter stress test contaminated the live contract");
        ClickGovernance("GovernanceRestore");
        if (!GovControl("CitySign").Disabled || !CityText("SupplyOrders").Contains("准时 27"))
            throw new Exception("supply restore changed live policy");
        var beforeSupplyTrial = session;
        session = CampaignSession.FromSessionSnapshot(scenario, beforeSupplyTrial.CaptureSessionSnapshot(), beforeSupplyTrial.PackOrder);
        session.AttachWorldAtlas(worldAtlas);
        governanceView.Bind(session);
        ClickGovernance("Supply_emergency_salvage");
        ClickGovernance("CitySign");
        session.StepTo(scenario.Duration);
        session.EnterGrandCampaignMode(eastAsiaMap);
        session.AdvanceGrandCampaignDays(eastAsiaMap, 1);
        governanceView.Bind(session);
        if (!CityText("GovernanceHeader").Contains("当前替代 65%") ||
            session.GrandCampaign is not { SubstitutionComplete: false, LastFlow.DomesticControlOutput: 4 })
            throw new Exception("salvage was awarded unearned completion");
        ClickGovernance("Supply_domestic_early");
        if (!CityText("GovernanceHeader").Contains("当前替代 65%")) throw new Exception("draft reset current progress");
        session = beforeSupplyTrial;
        governanceView.Bind(session);
        session = CampaignSession.FromSessionSnapshot(scenario, beforeSupplyTrial.CaptureSessionSnapshot(), beforeSupplyTrial.PackOrder);
        session.AttachWorldAtlas(worldAtlas);
        governanceView.Bind(session);
        ClickGovernance("Supply_domestic_late");
        ClickGovernance("CitySign");
        session.StepTo(scenario.Duration);
        session.EnterGrandCampaignMode(eastAsiaMap);
        governanceView.Bind(session);
        var materialBefore = DispatchState();
        ClickGovernance("CityCompare");
        ClickGovernance("Supply_domestic_early");
        ClickGovernance("GovDays30");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        string moneyBefore = CityText("GovValue0_2");
        ClickGovernance("GovMaterials");
        await CheckScreen("Governance_Materials", governanceView);
        if (CityText("GovValue1_0") != "10" || CityText("GovValue1_1") != "0" ||
            !CityText("GovDivergence").Contains("1936-04-24") || !CityText("GovReconciliation").Contains("1936-04-25"))
            throw new Exception($"material outcome mismatch {CityText("GovValue1_0")} {CityText("GovDivergence")} {CityText("GovReconciliation")}");
        ClickGovernance("GovFirst");
        if (!CityText("GovStatus").Contains("1936-04-24") || CityText("GovValue0_0") != "0" ||
            CityText("GovValue1_0") != "0") throw new Exception("control stock was empty but still supplied");
        ClickGovernance("GovFollow");
        if (!CityText("GovStatus").Contains("1936-04-25") || CityText("GovValue1_0") == "0")
            throw new Exception("did not reach first actual deficit");
        ClickGovernance("GovMaterials");
        if (!CityText("GovStatus").Contains("1936-04-25")) throw new Exception("material inspection lost date");
        ClickGovernance("GovLast");
        if (governanceView.ProjectionBusy || moneyBefore != CityText("GovValue0_2") || materialBefore != DispatchState())
            throw new Exception("switching material view restarted forecast or wrote state");
        PrepareSupplyBoundary(0, beforeSettlement: true);
        governanceView.Bind(session);
        var fuelBefore = DispatchState();
        ClickGovernance("CityCompare");
        ClickGovernance("CityRail");
        ClickGovernance("GovDays7");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        ClickGovernance("GovMaterials");
        ClickGovernance("GovStock1");
        ClickGovernance("GovFollow");
        await CheckScreen("Governance_FuelBoundary", governanceView);
        if (CityText("GovValue3_0") != "0" || CityText("GovValue3_1") != "0" ||
            CityText("GovValue1_0") != "0" || CityText("GovValue1_1") != "20" ||
            !CityText("GovDivergence").Contains("燃油首次见底")) throw new Exception("two empty fuel stocks hid a shortfall");
        ClickGovernance("GovMaterials");
        ClickGovernance("GovCoverage");
        if (!CityText("GovDivergence").Contains("供应足额") || !CityText("GovReconciliation").Contains("缺油") ||
            !CityText("GovReconciliation").Contains("就业暂停增长")) throw new Exception("weekly supply result inferred from empty tank");
        ClickGovernance("GovCoverage");
        ClickGovernance("GovMaterials");
        ClickGovernance("GovNext");
        if (CityText("GovValue1_0") == "0") throw new Exception("missed second day fuel gap");
        foreach (int index in new[] { 2, 3, 0 })
        {
            ClickGovernance($"GovStock{index}");
            if (!CityText("GovStatus").Contains("1936-04-01") || !CityText("GovDivergence").Contains(new[] { "控制件", "燃油", "工业品", "主粮" }[index]))
                throw new Exception($"wrong stock focus {index} {CityText("GovDivergence")}");
        }
        if (fuelBefore != DispatchState() || governanceView.ProjectionBusy) throw new Exception("inspection restarted or applied proposal");
        GD.Print("AUDIT_GOV_STOCKS_OK fuel=0/0 unmet=0/20 date=04-01 books=4");
        session = beforeSupplyTrial;
        governanceView.Bind(session);
        GD.Print("AUDIT_GOV_MATERIALS_OK empty=04-24 unmet=04-25 gap=10->0 noMutation=true");
        GD.Print("AUDIT_SUPPLY_HANDOVER_OK unfunded=20 funded=65 output=4 unchanged=true");
        GD.Print("AUDIT_ORDER_DEADLINES_OK firstMiss=36 late=69 cleared=131 final=133 D60=11/20 onTime=27 lateOrders=33 unfilled=0");
        ClickGovernance("HarvestAllocation");
        ClickGovernance("HarvestPick5");
        ClickGovernance("BankRecap0");
        ClickGovernance("CityTightBudget");
        await CheckScreen("Governance_DraftRestore", governanceView);
        if (!GovControl("CitySign").Text.Contains("4 项") || !GovControl("CitySign").TooltipText.Contains("大豆优先"))
            throw new Exception("governance refresh lost cross-panel draft");
        ClickGovernance("GovernanceRestore");
        if (!GovControl("CitySign").Disabled || !GovControl("GovernanceRestore").Disabled ||
            session.CurrentRevision != draftStart || !CityText("HarvestSelected").Contains("主粮优先"))
            throw new Exception("draft restore failed to return to the active directive");
        ClickGovernance("HarvestPick5");
        ClickGovernance("CityTightBudget");
        session.Step();
        governanceView.Bind(session);
        var afterSow = session.CurrentRevision;
        if (!GovControl("CitySign").Text.Contains("复核 1 项") || GovControl("CitySign").TooltipText.Contains("豆田"))
            throw new Exception("stale draft did not isolate expired sowing choices");
        if (!CityText("GovernanceBriefing").Contains($"D{scenario.Rules.SowDay - 1} → D{scenario.Rules.SowDay}"))
            throw new Exception("review lost the draft date at sowing");
        ClickGovernance("CitySign");
        if (session.CurrentRevision != afterSow || !GovControl("CitySign").Text.Contains("签发"))
            throw new Exception("review mistakenly issued a command");
        ClickGovernance("CitySign");
        if (!GovControl("CitySign").Disabled || session.CurrentRevision.Sequence != afterSow.Sequence + 1 ||
            session.GovernanceDirective is not { BeanPlots: 25, GrainFirst: true, EffectiveCity.Budget: 12000 })
            throw new Exception("reviewed draft failed or overwrote a settled allocation");
        ClickGovernance("BankBridge");
        await CheckScreen("Governance_BankTransfers", governanceView);
        if (!CityText("GovernanceBriefing").Contains("到账 20/35，待付 15") ||
            !GovControl("BankBridge").TooltipText.Contains("存款各增 20") ||
            !GovControl("CitySign").TooltipText.Contains("短借 15→0") || session.GovernanceDirective.BankBridge != 15)
            throw new Exception("unfunded interbank transfer preview was incorrect");
        ClickGovernance("CitySign");
        if (session.GovernanceDirective.BankBridge != 0 || session.CurrentRevision.Sequence != afterSow.Sequence + 2)
            throw new Exception("interbank review did not sign exactly once");
        ClickGovernance("BankBridge");
        if (!CityText("GovernanceBriefing").Contains("到账 35/35，待付 0"))
            throw new Exception("borrowing did not restore liquidity");
        GD.Print("AUDIT_BANK_TRANSFER_OK paid=20->35 pending=15->0 debt=0->15 signed=1");
        string signed20 = lastFeedback;
        if (!signed20.Contains("短借 15→0") || !signed20.Contains("试算到账 20/35，待付 15"))
            throw new Exception("first signed receipt feedback missing");
        var beforeDesk = DispatchState();
        for (int visit = 0; visit < 2; visit++)
        {
            ClickGovernance("BankReceipt");
            await CheckScreen($"Governance_BankReceipt{visit}", confirmDialog);
            if (!confirmDialog.FindChildren("*", "Label", true, false).OfType<Label>().Any(l =>
                l.IsVisibleInTree() && l.Text.Contains("收款人到账 20") && l.Text.Contains("110 → 90") && l.Text.Contains("待付 15")))
                throw new Exception("desk used the unsaved 35 draft instead of the original receipt");
            ClickButton(ConfirmButton("核对完毕"));
            await SettleLayout();
            if (beforeDesk != DispatchState() || GovControl("CitySign").Disabled)
                throw new Exception("duplicate desk inquiry changed session or lost the draft");
        }
        GD.Print("AUDIT_BANK_RECEIPT_OK signed=20 draft=35 copies=2 posting=1");
        ClickGovernance("CitySign");
        ClickGovernance("BankRecap0");
        var bankOrder = session.LatestBankOrder!.Value;
        if (!lastFeedback.Contains($"#{bankOrder.Branch}·{bankOrder.Sequence}") || !lastFeedback.Contains("短借 0→15") ||
            !lastFeedback.Contains("试算到账 35/35，待付 0")) throw new Exception("stale bank outcome after new order");
        var beforeHistory = DispatchState();
        ClickGovernance("BankReceipt");
        bool BankLine(string text) => confirmDialog.FindChildren("*", "Label", true, false).OfType<Label>()
            .Any(l => l.IsVisibleInTree() && l.Text.Contains(text));
        if (!BankLine("2 / 2") || !BankLine("收款人到账 35")) throw new Exception("not at newest bank posting");
        ClickButton(ConfirmButton("前一笔"));
        await CheckScreen("Governance_BankHistory", confirmDialog);
        if (!BankLine("1 / 2") || !BankLine("收款人到账 20") || !BankLine("待付 15"))
            throw new Exception("earlier bank posting not preserved");
        ClickButton(ConfirmButton("后一笔"));
        if (!BankLine("2 / 2") || !BankLine("收款人到账 35")) throw new Exception("newer bank posting not restored");
        ClickButton(ConfirmButton("核对完毕"));
        if (DispatchState() != beforeHistory || GovControl("CitySign").Disabled)
            throw new Exception("bank history posted again or lost draft");
        GD.Print("AUDIT_BANK_HISTORY_OK latest=35 earlier=20 restored=35 draft=preserved");
        session = cityAuditSession;
        governanceView.Bind(session);
        if (!GovControl("CitySign").Disabled) throw new Exception("draft transferred to another session");
        GD.Print("AUDIT_GOVERNANCE_DRAFT_OK");
        ClickGovernance("CityCompare");
        await CheckScreen("Governance_CityComparison", governanceView);
        if (!GovControl("ReceiptAid").Disabled) throw new Exception("empty day exposed a receipt");
        ClickGovernance("ReceiptDay22");
        ClickGovernance("ReceiptAid");
        await CheckScreen("Governance_CityAidLedger", governanceView);
        if (!CityText("ReceiptFamily").Contains("027 户") || !CityText("ReceiptReason").Contains("第 1 / 10 笔"))
            throw new Exception("aid did not open the first actual payment");
        ClickGovernance("ReceiptDay15");
        ClickGovernance("ReceiptAid");
        ClickGovernance("ReceiptAid");
        if (!GovControl("ReceiptAid").Text.Contains("查 24 户") || !CityText("ReceiptFamily").Contains("009 户") ||
            !CityText("ReceiptReason").Contains("第 2 / 24 笔") || !CityText("ReceiptPayment").Contains("本笔补差 15"))
            throw new Exception("aid ledger lost payment order");
        ClickGovernance("CityAid");
        if (!GovControl("ReceiptAid").Disabled || !CityText("ReceiptFamily").Contains("009 户") ||
            !CityText("ReceiptPayment").Contains("本笔补差 0")) throw new Exception("stale payment on policy change");
        ClickGovernance("CityAid");
        if (session.CurrentRevision != previewRevision) throw new Exception("ledger changed policy");
        GD.Print("AUDIT_CITY_AID_LEDGER_OK D22=027 D15=009:2/24:15 off=0");
        CityPress("ReceiptJump2");
        if (!CityText("ReceiptCounts").Contains("售罄 14") || !CityText("ReceiptOutcome").Contains("门店售罄") ||
            !CityText("ReceiptQueue").Contains("第 87 位") || !CityText("ReceiptDelivery").Contains("可售 86"))
            throw new Exception("first sold-out receipt was not a real queue attempt");
        CityPress("ReceiptLater");
        if (!CityText("ReceiptQueue").Contains("连续未购 1 日") || !CityText("ReceiptOutcome").Contains("购得"))
            throw new Exception("same household did not retain next-day priority");
        CityPress("ReceiptDay15");
        if (!GovControl("ReceiptAid").Text.Contains("补差 360")) throw new Exception("receipt day 15 aid mismatch");
        string originalReceipt = CityText("ReceiptFamily");
        ClickGovernance("ReceiptRestock");
        await CheckScreen("Governance_CityRestock", governanceView);
        if (!CityText("ReceiptUpcoming").Contains("D16 到货 86") ||
            !CityText("ReceiptRecovery").Contains("成交 D22") ||
            !CityText("ReceiptWithoutAid").Contains("成交 70") ||
            !CityText("ReceiptWithAid").Contains("售罄 14"))
            throw new Exception("restock confused subsidy with shipments");
        ClickGovernance("ReceiptShortDelivery");
        if (!CityText("ReceiptDelivery").Contains("昨余 28") || !CityText("ReceiptDelivery").Contains("店余 14") ||
            !CityText("ReceiptScope").Contains("运力 86") || !CityText("ReceiptScope").Contains("空位 272"))
            throw new Exception("missing first constrained delivery");
        ClickGovernance("ReceiptEmptyClose");
        if (!CityText("ReceiptDelivery").Contains("第 9 日") || !CityText("ReceiptCounts").Contains("售罄 0") ||
            !CityText("ReceiptDelivery").Contains("成交 100")) throw new Exception("empty close counted as missed sales");
        ClickGovernance("ReceiptFirstLack");
        await CheckScreen("Governance_CityBuffer", governanceView);
        if (!CityText("ReceiptDelivery").Contains("第 10 日") || !CityText("ReceiptCounts").Contains("售罄 14") ||
            !CityText("ReceiptScope").Contains("产地 128")) throw new Exception("first missed sale lost its delivery");
        ClickGovernance("ReceiptDay15");
        GD.Print("AUDIT_CITY_BUFFER_OK D8=28+86-100 D9=14+86-100 D10=14-unserved");
        ClickGovernance("CityAid");
        if (!CityText("ReceiptRecovery").Contains("可售 D16") ||
            !CityText("ReceiptRecovery").Contains("成交 期内无"))
            throw new Exception("accumulated stock was confused with household sales");
        ClickGovernance("CityAid");
        ClickGovernance("CityRail");
        if (!GovControl("ReceiptFullLoad").Disabled || !CityText("ReceiptUpcoming").Contains("D16 到货 86"))
            throw new Exception("invented a full shipment with rail disabled");
        ClickGovernance("CityRail");
        ClickGovernance("ReceiptShipment");
        if (!CityText("ReceiptDelivery").Contains("第 16 日")) throw new Exception("next shipment jump");
        ClickGovernance("ReceiptFullLoad");
        if (!CityText("ReceiptDelivery").Contains("第 22 日") || !CityText("ReceiptDelivery").Contains("成交 100"))
            throw new Exception("full shipment jump");
        ClickGovernance("ReceiptRestock");
        if (CityText("ReceiptFamily") != originalReceipt || session.CurrentRevision != previewRevision)
            throw new Exception("restock changed source receipt or committed the draft");
        GD.Print("AUDIT_CITY_RESTOCK_OK D15=70->86 soldOut=14 next=D16x86 full=D22x100 returned=true");
        ClickGovernance("ReceiptRail");
        await CheckScreen("Governance_CityRail", governanceView);
        if (!CityText("ReceiptRailEffect").Contains("成交 +98") ||
            !CityText("ReceiptRailDay").Contains("成交 100") || !CityText("ReceiptDelivery").Contains("成交 86"))
            throw new Exception("rail opening trial replaced the original ledger");
        ClickGovernance("ReceiptRail2");
        if (!CityText("ReceiptRailEffect").Contains("成交 -98")) throw new Exception("late rail comparison");
        ClickGovernance("ReceiptRail0");
        ClickGovernance("CityAid");
        if (!CityText("ReceiptRailEffect").Contains("成交 0") || !CityText("ReceiptRailDay").Contains("成交 70"))
            throw new Exception("unfunded demand was assumed to be sales");
        ClickGovernance("CityAid");
        ClickGovernance("CityTightBudget");
        if (!CityText("ReceiptRailEffect").Contains("成交 +151") || !GovControl("ReceiptRail0").Text.Contains("D43"))
            throw new Exception("tight budget date comparison");
        ClickGovernance("CityFullBudget");
        ClickGovernance("ReceiptRail1");
        ClickGovernance("ReceiptDay22");
        if (!CityText("ReceiptRailEffect").Contains("成交 0") || !CityText("ReceiptRailDay").Contains("第 22 日"))
            throw new Exception("baseline opening date");
        ClickGovernance("CityRail");
        if (!GovControl("ReceiptRail").Disabled || CityText("ReceiptFamily") != originalReceipt)
            throw new Exception("disabled rail left an impossible plan visible");
        ClickGovernance("CityRail");
        if (!GovControl("CitySign").Disabled || session.CurrentRevision != previewRevision)
            throw new Exception("opening-date experiment changed draft or committed");
        GD.Print("AUDIT_CITY_RAIL_OK early=98 late=-98 tight=151 aidOff=0 restored=true");
        ClickGovernance("ReceiptInspectPrice");
        await CheckScreen("Governance_CityPrice", governanceView);
        if (!CityText("ReceiptStoreBalance").Contains("财政补差 360") ||
            !CityText("ReceiptDifference").Contains("当日价差 0")) throw new Exception("uncapped income");
        ClickGovernance("ReceiptCompareCap");
        if (!GovControl("ReceiptCapSales").Disabled || !CityText("ReceiptDifference").Contains("门店 -4,270"))
            throw new Exception("ordinary budget invented sales gains");
        ClickGovernance("CityTightBudget");
        ClickGovernance("ReceiptCapSales");
        await CheckScreen("Governance_PriceContrast", governanceView);
        if (!CityText("ReceiptQuoteFormula").Contains("D37 成交 +2") ||
            !CityText("ReceiptDifference").Contains("家庭 -3,221 ＋ 补差 +1 ＝ 门店 -3,220") ||
            !CityText("ReceiptEntirePrice").Contains("全期成交 +105") || !CityText("ReceiptCoverage").Contains("全期 4,270"))
            throw new Exception("price cap discount confused with lost revenue");
        ClickGovernance("ReceiptCapAid");
        if (!CityText("ReceiptStoreBalance").Contains("D13") || !CityText("ReceiptStoreBalance").Contains("补差 -208"))
            throw new Exception("price cap missed first aid change");
        ClickGovernance("CityFullBudget");
        ClickGovernance("ReceiptDay15");
        ClickGovernance("ReceiptCompareCap");
        if (!GovControl("CitySign").Disabled || session.CurrentRevision != previewRevision)
            throw new Exception("price contrast issued an order");
        GD.Print("AUDIT_PRICE_CONTRAST_OK sales=105 household=-3221 aid=1 receipts=-3220 first=37/13");
        ClickGovernance("CityPriceCap");
        if (!CityText("ReceiptStoreBalance").Contains("家庭自付 692 ＋ 财政补差 168 ＝ 门店实收 860") ||
            !CityText("ReceiptDifference").Contains("当日价差 430")) throw new Exception("cap mistaken for subsidy");
        ClickGovernance("ReceiptDay10");
        if (!CityText("ReceiptQuoteFormula").Contains("D8 可售 114") || !CityText("ReceiptDelivery").Contains("可售 86"))
            throw new Exception("quoted price recalculated on intervening day");
        ClickGovernance("ReceiptQuoteBasis");
        ClickGovernance("ReceiptNextQuote");
        ClickGovernance("ReceiptNextQuote");
        if (!CityText("ReceiptQuoteFormula").Contains("D22 可售 100") ||
            !CityText("ReceiptDifference").Contains("当日价差 0")) throw new Exception("next weekly reprice");
        ClickGovernance("CityPriceCap");
        ClickGovernance("ReceiptBackPrice");
        if (CityText("ReceiptFamily") != originalReceipt || session.CurrentRevision != previewRevision)
            throw new Exception("pricing panel failed to restore original receipt");
        GD.Print("AUDIT_CITY_PRICE_OK D15=692+168=860 discount=430 D10=basis8 D22=0");
        ClickGovernance("ReceiptRoster");
        await CheckScreen("Governance_CityEmployment", governanceView);
        ClickGovernance("ReceiptStopped");
        if (!GovControl("ReceiptWork1").Text.Contains("培训 20 户") || !GovControl("ReceiptWork0").Disabled)
            throw new Exception("unpaid training counted as paid work");
        ClickGovernance("ReceiptResumed");
        ClickGovernance("ReceiptPayroll");
        ClickGovernance("PayrollDelay1");
        if (!CityText("PayrollTotal").Contains($"{9339:N0}") || !CityText("PayrollSales").Contains("190 → 450"))
            throw new Exception("one-day arrears did not affect actual aid");
        ClickGovernance("PayrollDelay7");
        ClickGovernance("CityTightBudget");
        await CheckScreen("Governance_Payroll", governanceView);
        if (!CityText("PayrollTotal").Contains($"{8300:N0} → {8153:N0}") ||
            !CityText("PayrollGap").Contains("D37 → D24") || !CityText("PayrollJobs").Contains("领薪 70 → 50") ||
            !CityText("ReceiptJobs").Contains("有薪 70")) throw new Exception("trial changed original or failed to reprice");
        ClickGovernance("PayrollCompareExit");
        await CheckScreen("Governance_PayrollExit", governanceView);
        if (!CityText("PayrollJobs").Contains("原定两薪 D20 → 实收两薪 D27") ||
            !CityText("PayrollLedger").Contains($"{8174:N0} → {8153:N0}") ||
            !CityText("PayrollSales").Contains("待岗成交 307 → 216"))
            throw new Exception("late pay incorrectly counted as multiple posted batches");
        ClickGovernance("CityFullBudget");
        if (!CityText("PayrollLedger").Contains($"{8760:N0} → {8832:N0}")) throw new Exception("stale withdrawal comparison");
        ClickGovernance("CityTightBudget");
        ClickGovernance("PayrollStart");
        if (!CityText("PayrollJobs").Contains("D20") || !CityText("PayrollLedger").Contains("到账 0"))
            throw new Exception("original withdrawal day was not unpaid");
        ClickGovernance("PayrollCompareExit");
        ClickGovernance("PayrollSettle");
        if (!CityText("PayrollJobs").Contains("D27") || !CityText("PayrollLedger").Contains("到账 260"))
            throw new Exception("real second pay exit opened wrong day");
        ClickGovernance("PayrollCompareExit");
        ClickGovernance("CityAid");
        if (!GovControl("PayrollCompareExit").Disabled || !CityText("PayrollJobs").Contains("D27"))
            throw new Exception("withdrawal without active aid");
        ClickGovernance("CityAid");
        GD.Print("AUDIT_PAYROLL_EXIT_OK D20=0 D27=260 tight=8174/8153 full=8760/8832");
        ClickGovernance("PayrollSettle");
        if (!CityText("PayrollLedger").Contains($"前欠 {1820:N0}") || !CityText("PayrollLedger").Contains($"到账 {2080:N0}"))
            throw new Exception("first payment did not catch up");
        ClickGovernance("ReceiptLater");
        if (!CityText("PayrollLedger").Contains("到账 260") || !CityText("PayrollLedger").Contains("前欠 0"))
            throw new Exception("duplicate catch-up");
        ClickGovernance("PayrollStart");
        ClickGovernance("CityFullBudget");
        ClickGovernance("PayrollDelay0");
        if (!CityText("PayrollTotal").Contains($"{9119:N0} → {9119:N0}") || session.CurrentRevision != previewRevision)
            throw new Exception("reset payroll changed campaign or original trial");
        ClickGovernance("PayrollBack");
        GD.Print("AUDIT_CITY_PAYROLL_OK D18=260-due D25=2080-posted D26=260 tight=8300/8153");
        if (!GovControl("ReceiptWork0").Text.Contains("工资 260") || !GovControl("ReceiptWork1").Disabled ||
            !CityText("ReceiptWorkTotal").Contains("全市 190")) throw new Exception("new wages and aid disagree");
        ClickGovernance("ReceiptFollowUp");
        await CheckScreen("Governance_CityFollowUp", governanceView);
        if (!CityText("ReceiptWorkTitle").Contains("D47 回访") || !CityText("ReceiptWorkTitle").Contains("20/20") ||
            !CityText("ReceiptScope").Contains($"{7800:N0}") || !GovControl("ReceiptFollowUp").Disabled)
            throw new Exception("wrong thirty-day training follow-up");
        ClickGovernance("ReceiptEarlier");
        if (CityText("ReceiptWorkTitle").Contains("回访") || CityText("ReceiptScope").Contains("D18–47"))
            throw new Exception("training follow-up visible before the thirtieth day");
        ClickGovernance("ReceiptFollowUp");
        ClickGovernance("CityTraining");
        if (!GovControl("ReceiptPayroll").Disabled || !GovControl("ReceiptFollowUp").Disabled || GovControl("ReceiptFollowUp").Text != "无适用人群" ||
            !GovControl("ReceiptResumed").Disabled || !GovControl("ReceiptWork2").Text.Contains("停工 30 户"))
            throw new Exception("training-off draft retained a wage date");
        GD.Print("AUDIT_CITY_FOLLOWUP_OK D18-47 paid=20/20 wages=7800 disabledWithoutTraining=true");
        ClickGovernance("CityTraining");
        ClickGovernance("ReceiptRoster");
        if (CityText("ReceiptFamily") != originalReceipt) throw new Exception("did not restore receipt");
        ClickGovernance("ReceiptRoster");
        ClickGovernance("ReceiptResumed");
        ClickGovernance("ReceiptWork2");
        if (!CityText("ReceiptFunds").Contains("停工无薪") || session.CurrentRevision != previewRevision)
            throw new Exception("unpaid group did not open the correct household");
        ClickGovernance("ReceiptRoster");
        ClickGovernance("ReceiptWork0");
        if (!CityText("ReceiptFunds").Contains("工资 13")) throw new Exception("new job wage missing");
        GD.Print("AUDIT_CITY_EMPLOYMENT_OK D8=20 trainees D18=260 wages aid=190 waiting=10->30");
        ClickGovernance("ReceiptRoster");
        ClickGovernance("ReceiptCompareAccess");
        await CheckScreen("Governance_CityAccess", governanceView);
        if (!CityText("ReceiptAccessSales").Contains($"{8832:N0} → {8832:N0}") ||
            !CityText("ReceiptAccessMoney").Contains($"{-12489:N0}") ||
            !CityText("ReceiptAccessGroup").Contains("给付 33") || !CityText("ReceiptAccessGroupLoss").Contains("在岗 21"))
            throw new Exception("equal sales obscured changes in household access");
        ClickGovernance("CityTightBudget");
        if (!CityText("ReceiptAccessGroup").Contains($"{1282:N0} 户次")) throw new Exception("stale work package comparison");
        ClickGovernance("CityFullBudget");
        ClickGovernance("ReceiptAccessGain");
        if (!CityText("ReceiptFamily").Contains("081 户") || !CityText("ReceiptScope").Contains("渠道受阻") ||
            !CityText("ReceiptOutcome").Contains("购得")) throw new Exception("first gain did not open actual receipt");
        ClickGovernance("ReceiptRoster");
        ClickGovernance("ReceiptCompareAccess");
        ClickGovernance("ReceiptAccessLoss");
        if (!CityText("ReceiptFamily").Contains("057 户") || !CityText("ReceiptScope").Contains("同关 购得") ||
            !CityText("ReceiptOutcome").Contains("售罄") || session.CurrentRevision != previewRevision)
            throw new Exception("first loss did not match the current draft");
        GD.Print("AUDIT_CITY_ACCESS_OK sales=8832/8832 jobs=50/70 gain=33 loss=33 D11=081/057 tight=1282");
        CityPress("ReceiptDay18");
        if (!GovControl("ReceiptAid").Text.Contains("补差 190")) throw new Exception("receipt day 18 aid mismatch");
        CityPress("ReceiptDay22");
        if (!CityText("ReceiptDelivery").Contains("成交 100")) throw new Exception("receipt day 22 delivery mismatch");
        ClickGovernance("ReceiptRoster");
        ClickGovernance("ReceiptReview");
        await CheckScreen("Governance_AidReview", governanceView);
        if (!GovControl("ReceiptExit2").Text.Contains("6,210") || !CityText("ReceiptShifts").Contains("690 户次") ||
            !GovControl("ReceiptLostReceipt").Text.Contains("D22")) throw new Exception("D22 exit window wrong");
        ClickGovernance("ReceiptExit1");
        if (!GovControl("ReceiptLostReceipt").Disabled) throw new Exception("false loss on reopening");
        ClickGovernance("ReceiptDay18");
        if (!GovControl("ReceiptExit1").Text.Contains("当天 80") || !GovControl("ReceiptExit1").Text.Contains("7,395"))
            throw new Exception("D18 early targeting did not refresh");
        ClickGovernance("ReceiptExit3");
        await CheckScreen("Governance_AidPaydays", governanceView);
        if (!GovControl("ReceiptExit3").Text.Contains("7,508") || !CityText("ReceiptScope").Contains("D20 起退出 20 户") ||
            !CityText("ReceiptScope").Contains("+33") || !GovControl("ReceiptLostReceipt").Text.Contains("D20"))
            throw new Exception("two payrolls were not credited before the eligibility change");
        if (!CityText("ReceiptShifts").Contains("转购得 3 户次 +45") || !CityText("ReceiptShifts").Contains("两案均购 -6") ||
            !GovControl("ReceiptGainedReceipt").Text.Contains("021 户")) throw new Exception("aid movement missing");
        ClickGovernance("ReceiptGainedReceipt");
        await CheckScreen("Governance_AidGained", governanceView);
        if (!CityText("ReceiptFamily").Contains("021 户") || !CityText("ReceiptOutcome").Contains("售罄") ||
            !CityText("ReceiptScope").Contains("购得，实付 0，补差 15") || session.CurrentRevision != previewRevision)
            throw new Exception("wrong alternative receipt or original replaced");
        ClickGovernance("ReceiptDay18");
        ClickGovernance("ReceiptRoster");
        ClickGovernance("ReceiptReview");
        ClickGovernance("ReceiptExit3");
        GD.Print("AUDIT_AID_MOVEMENT_OK lost=-6 gained=45 same=-6 net=33 original=021:soldOut revised=15");
        ClickGovernance("CityTightBudget");
        if (!GovControl("ReceiptExit1").Text.Contains("6,720") || !GovControl("ReceiptExit3").Text.Contains("6,708"))
            throw new Exception("stale budget");
        ClickGovernance("CityTraining");
        if (!GovControl("ReceiptLostReceipt").Disabled || !CityText("ReceiptScope").Contains("未见转岗"))
            throw new Exception("ordinary wages mistaken for retraining");
        ClickGovernance("CityTraining");
        ClickGovernance("ReceiptLostReceipt");
        if (!CityText("ReceiptFamily").Contains("第 20 日") || !CityText("ReceiptFunds").Contains("工资 13") ||
            !CityText("ReceiptOutcome").Contains("购得") || session.CurrentRevision != previewRevision)
            throw new Exception("failed to retrieve the retained-aid receipt after two wages");
        ClickGovernance("ReceiptDay18");
        ClickGovernance("ReceiptRoster");
        ClickGovernance("ReceiptReview");
        ClickGovernance("ReceiptExit1");
        GD.Print("AUDIT_AID_PAYDAYS_OK D18=86 D20=20 cost=7475->7508 tight=6708 wages=13");
        ClickGovernance("ReceiptWaiting");
        await CheckScreen("Governance_WaitingList", governanceView);
        if (!CityText("ReceiptWorkTitle").Contains("待岗 10 户") || !GovControl("ReceiptExit0").Text.Contains("累计 191") ||
            !GovControl("ReceiptExit1").Text.Contains("累计 199") || !CityText("ReceiptShifts").Contains("转购得 8 户次 +80") ||
            !GovControl("ReceiptGainedReceipt").Text.Contains("029 户")) throw new Exception("waiting group did not match original roster");
        ClickGovernance("CityTraining");
        if (!CityText("ReceiptWorkTitle").Contains("待岗 30 户")) throw new Exception("stale waiting roster");
        ClickGovernance("CityTraining");
        ClickGovernance("ReceiptGainedReceipt");
        if (!CityText("ReceiptFamily").Contains("第 37 日") || !CityText("ReceiptFamily").Contains("029 户") ||
            !CityText("ReceiptOutcome").Contains("资金不足") || session.CurrentRevision != previewRevision)
            throw new Exception("missing first newly covered waiting household");
        GD.Print("AUDIT_WAITING_LIST_OK D18=10 off=30 sold=191->199 D37=029");
        ClickGovernance("ReceiptAccount");
        await CheckScreen("Governance_HouseholdAccount", governanceView);
        if (!CityText("ReceiptAccountCash").Contains("工资 98") || !CityText("ReceiptAccountCash").Contains("实付 134") ||
            !CityText("ReceiptAccountSales").Contains("实际补差 245") || !CityText("ReceiptAccountFailures").Contains("资金不足 1") ||
            !GovControl("ReceiptAccountJump3").Text.Contains("D37")) throw new Exception("waiting household cash not reconciled");
        ClickGovernance("ReceiptAccountJump2");
        if (!CityText("ReceiptAccountTodayLine").Contains("D13") || !CityText("ReceiptAccountTodayLine").Contains("补差 8") ||
            !GovControl("ReceiptAccountJump3").Disabled) throw new Exception("later gap leaked into first aid receipt");
        ClickGovernance("ReceiptAccountJump1");
        if (!CityText("ReceiptAccountTodayLine").Contains("停工无薪") || !GovControl("ReceiptAccountJump2").Disabled)
            throw new Exception("first unpaid day is wrong");
        ClickGovernance("ReceiptAccountJump0");
        if (!CityText("ReceiptAccountTodayLine").Contains("D7") || !CityText("ReceiptAccountTodayLine").Contains("工资 14") ||
            !GovControl("ReceiptAccountJump1").Disabled) throw new Exception("last actual pay was lost");
        ClickGovernance("ReceiptAccountBack");
        if (!CityText("ReceiptFamily").Contains("第 37 日") || !CityText("ReceiptFamily").Contains("029 户") ||
            session.CurrentRevision != previewRevision) throw new Exception("household account changed selection or state");
        GD.Print("AUDIT_HOUSEHOLD_ACCOUNT_OK H029 D37=36+98-134 aid=245 D13=8 D8=0 D7=14");
        ClickGovernance("ReceiptRoster");
        ClickGovernance("ReceiptPayroll");
        ClickGovernance("PayrollDelay7");
        ClickGovernance("PayrollImpact");
        await CheckScreen("Governance_PayrollImpact", governanceView);
        if (!CityText("PayrollLedger").Contains("转岗 9") || !CityText("PayrollLedger").Contains("待岗 138") ||
            !CityText("PayrollSales").Contains($"+{1375:N0}") || !CityText("PayrollTotal").Contains("变化 -5"))
            throw new Exception("cash movements or original waiting list lost");
        ClickGovernance("PayrollDelay0");
        if (!GovControl("PayrollSettle").Disabled || !GovControl("PayrollStart").Disabled)
            throw new Exception("immediate payment fabricated losses");
        ClickGovernance("PayrollDelay1");
        if (!CityText("PayrollLedger").Contains("待岗 22")) throw new Exception("cached waiting list not updated");
        ClickGovernance("PayrollDelay7");
        ClickGovernance("PayrollSettle");
        if (!CityText("ReceiptFamily").Contains("第 24 日") || !CityText("ReceiptFamily").Contains("021 户") ||
            !CityText("ReceiptPayment").Contains("本笔补差 10") || !CityText("ReceiptScope").Contains("预算 6") ||
            session.CurrentRevision != previewRevision) throw new Exception("first waiting loss mismatched actual receipt");
        GD.Print("AUDIT_PAYROLL_IMPACT_OK D24=021 funds=6 required=10 placed=9 waiting=138 net=-5");
        ClickGovernance("ReceiptRoster");
        ClickGovernance("ReceiptReview");
        if (!CityText("ReceiptWorkTitle").Contains("全市 100")) throw new Exception("review did not restore city");
        ClickGovernance("CityFullBudget");
        ClickGovernance("ReceiptDay22");
        ClickGovernance("ReceiptExit2");
        ClickGovernance("ReceiptLostReceipt");
        if (!CityText("ReceiptFunds").Contains("停工无薪") || !CityText("ReceiptOutcome").Contains("成交") ||
            session.CurrentRevision != previewRevision) throw new Exception("failed to trace original receipt");
        GD.Print("AUDIT_CITY_AID_REVIEW_OK D22=6900->6210 D18=80x7395 tight=6720 firstUnpaid=true");
        CityPress("CityDesk");
        CityPress("ReceiptJump0");
        if (!CityText("ReceiptOutcome").Contains("受阻") || !CityText("ReceiptPayment").Contains("家庭实付 0"))
            throw new Exception("blocked payment invented an expense");
        if (!GovControl("ReceiptPressure").Disabled) throw new Exception("single day mistaken for consecutive misses");
        ClickGovernance("ReceiptLater");
        ClickGovernance("ReceiptPressure");
        await CheckScreen("Governance_CityPressure", governanceView);
        if (!CityText("ReceiptFamily").Contains("088") || !CityText("ReceiptOutcome").Contains("受阻") ||
            !CityText("ReceiptScope").Contains("连缺 20 户") || !CityText("ReceiptScope").Contains("088 户 2 日"))
            throw new Exception("wrong household or overdue streak");
        ClickGovernance("ReceiptAccount");
        if (!GovControl("ReceiptAccountJump0").Disabled || !GovControl("ReceiptAccountJump1").Disabled ||
            !CityText("ReceiptAccountCash").Contains("给付 132")) throw new Exception("transfer counted as wage");
        ClickGovernance("ReceiptAccountToday");
        ClickGovernance("ReceiptLater");
        if (!CityText("ReceiptScope").Contains("待复查 20 户") || !CityText("ReceiptOutcome").Contains("购得"))
            throw new Exception("closed the case before follow-up");
        ClickGovernance("ReceiptLater");
        if (!GovControl("ReceiptPressure").Disabled || !CityText("ReceiptScope").Contains("已复查 20 户"))
            throw new Exception("two sales did not settle the household warning");
        ClickGovernance("ReceiptEarlier");
        ClickGovernance("ReceiptEarlier");
        CityPress("CityDesk");
        if (!CityText("ReceiptFamily").Contains("088") || !GovControl("ReceiptPressure").Disabled ||
            session.CurrentRevision != previewRevision) throw new Exception("stale alert after reopening payment desk");
        GD.Print("AUDIT_CITY_PRESSURE_OK D11=0 D12=20 first=088 D13=pending20 D14=closed20 counterfactual=0");
        if (!CityText("GovernanceBriefing").Contains("需 17,319，本案余 12,681") ||
            !GovControl("CityTightBudget").TooltipText.Contains("还差 5,319"))
            throw new Exception("full and tight budgets not compared before selection");
        ClickGovernance("CityRail");
        ClickGovernance("CityTraining");
        ClickGovernance("CityDesk");
        ClickGovernance("CitySaving");
        await CheckScreen("Governance_AidBudget", governanceView);
        if (!CityText("GovernanceBriefing").Contains("需 31,812，本案差 1,812") ||
            !GovControl("CityFullBudget").TooltipText.Contains("核资留余 15") ||
            !CityText("GovernanceBriefing").Contains("售罄 1094、受阻 40"))
            throw new Exception("missing verification balance or non-cash failures");
        ClickGovernance("CityAid");
        if (!CityText("GovernanceBriefing").Contains("未开补差") || GovControl("CityFullBudget").TooltipText != "")
            throw new Exception("disabled aid left a stale budget recommendation");
        ClickGovernance("CityAid");
        ClickGovernance("CitySaving");
        ClickGovernance("CityDesk");
        ClickGovernance("CityTraining");
        ClickGovernance("CityRail");
        GD.Print("AUDIT_CITY_FUNDING_OK build=17319 aidOnly=31812 reserve=15 off=clear");
        if (!CityText("CityDetail5").Contains("多购 0 户次")) throw new Exception("ordinary saving created purchases");
        CityPress("CityTightBudget");
        ClickGovernance("CitySavingFirst");
        if (!CityText("CityDetail5").Contains("10 户多购 250 次") || !CityText("ReceiptFamily").Contains("029 户") ||
            !CityText("ReceiptFamily").Contains("第 37 日") || !CityText("ReceiptOutcome").Contains("资金不足"))
            throw new Exception("first additional saving receipt mismatch");
        ClickGovernance("CityChoice4");
        if (!CityText("GovernanceBriefing").Contains("需 14,819，本案差 2,819") ||
            !CityText("GovernanceBriefing").Contains("成交差 +250")) throw new Exception("stale savings impact");
        ClickGovernance("CitySavingLast");
        await CheckScreen("Governance_Saving", governanceView);
        if (!CityText("ReceiptFamily").Contains("028 户") || !CityText("ReceiptFamily").Contains("第 62 日") ||
            !CityText("ReceiptPayment").Contains("本笔补差 10") || !GovControl("CitySavingLast").TooltipText.Contains("+2,500"))
            throw new Exception("missing last additional sale");
        ClickGovernance("CityChoice4");
        if (!CityText("ReceiptFamily").Contains("028 户") || !CityText("ReceiptOutcome").Contains("资金不足") ||
            session.CurrentRevision != previewRevision) throw new Exception("saving comparison lost the original household");
        GD.Print("AUDIT_CITY_SAVING_OK households=10 gained=250 lost=0 first=37/029 last=62/028");
        ClickGovernance("CityLongestRun");
        await CheckScreen("Governance_CityRun", governanceView);
        if (!CityText("CityDetail2").Contains("580/2700 (21.48%)") || CityText("CityValue3_7") != "54日" ||
            CityText("CityValue4_7") != "29日" || !GovControl("CityLongestRun").Text.Contains("D37–90") ||
            !CityText("ReceiptFamily").Contains("第 37 日") || !CityText("ReceiptOutcome").Contains("资金不足"))
            throw new Exception("whole-trial exposure did not open its actual first missed purchase");
        string originalFamily = CityText("ReceiptFamily");
        ClickGovernance("CityChoice4");
        if (CityText("ReceiptFamily") != originalFamily || !CityText("ReceiptOutcome").Contains("购得") ||
            !CityText("CityDetail2").Contains("330/2700 (12.22%)") || CityText("CityValue3_6") != "552")
            throw new Exception("deferred saving lost the original receipt or wrong denominator");
        ClickGovernance("CityLongestRun");
        if (!CityText("ReceiptFamily").Contains("第 62 日") || !CityText("ReceiptOutcome").Contains("资金不足") ||
            session.CurrentRevision != previewRevision) throw new Exception("stale trial run after policy change");
        ClickGovernance("CityChoice4");
        GD.Print("AUDIT_CITY_RUN_OK exposure=580->330 longest=54->29 start=37->62 diversion=552");
        CityPress("ReceiptJump1");
        string gapHome = CityText("ReceiptFamily");
        if (!gapHome.Contains("第 37 日") || !CityText("ReceiptOutcome").Contains("资金不足"))
            throw new Exception("first unfunded purchase was not located");
        ClickGovernance("ReceiptInspectPrice");
        if (!CityText("ReceiptCoverage").Contains("成交 98 → 100") || !CityText("ReceiptCoverage").Contains("需增拨 19"))
            throw new Exception("cash left at opening was not credited");
        ClickGovernance("ReceiptBackPrice");
        CityPress("CityChoice4");
        if (CityText("ReceiptFamily") != gapHome || !CityText("ReceiptOutcome").Contains("购得"))
            throw new Exception("policy comparison lost household or date");
        CityPress("CityChoice4");
        CityPress("ReceiptNextMiss");
        if (CityText("ReceiptFamily") == gapHome || CityText("ReceiptOutcome").Contains("购得"))
            throw new Exception("receipt navigation failed");
        GD.Print("AUDIT_CITY_RECEIPTS_OK");
        ClickGovernance("CityAid");
        ClickGovernance("ReceiptDay15");
        ClickGovernance("ReceiptInspectPrice");
        if (!GovControl("ReceiptDisplaced").Disabled || !CityText("ReceiptCoverage").Contains("成交 70 → 100"))
            throw new Exception("prior unsold stock ignored");
        ClickGovernance("ReceiptEarlier");
        ClickGovernance("ReceiptEarlier");
        await CheckScreen("Governance_CityCoverage", governanceView);
        if (!GovControl("ReceiptGained").Text.Contains("新购得 26") ||
            !GovControl("ReceiptDisplaced").Text.Contains("转未购 10") || !CityText("ReceiptCoverage").Contains("成交 70 → 86"))
            throw new Exception("trial failed to account for displaced households");
        ClickGovernance("ReceiptDisplaced");
        if (!CityText("ReceiptOutcome").Contains("购得") || !CityText("ReceiptScope").Contains("已售罄"))
            throw new Exception("missing original displaced buyer");
        ClickGovernance("ReceiptInspectPrice");
        ClickGovernance("ReceiptGained");
        if (!CityText("ReceiptOutcome").Contains("资金不足") || !CityText("ReceiptScope").Contains("可购得") ||
            session.CurrentRevision != previewRevision) throw new Exception("trial was committed or wrong receipt opened");
        ClickGovernance("CityAid");
        GD.Print("AUDIT_CITY_COVERAGE_OK D13=70+26-10 D15=100 D37=19 unchanged=true");
        if (CityText("CityValue3_0") != $"{8300:N0}" || CityText("CityValue4_0") != $"{8550:N0}" ||
            !CityText("CityDetail1").Contains("第37日") || !CityText("CityDetail4").Contains("92%"))
            throw new Exception("tight budget city comparison mismatch");
        CityPress("CityChoice1");
        if (!CityText("CityDetail1").Contains("上薪 未发生")) throw new Exception("aid alone invented jobs");
        CityPress("CityChoice3");
        CityPress("CityChoice4");
        if (!CityText("CityDetail1").Contains("第62日") || !CityText("CityDetail4").Contains("95%") ||
            !CityText("CityDetail4").Contains($"{15001:N0}") || session.CurrentRevision != previewRevision)
            throw new Exception("city preview changed session or failed to update");
        CityPress("CityCompare");
        CityPress("CityCompare");
        if (!CityText("CityDetail1").Contains("第62日")) throw new Exception("city draft lost on report toggle");
        CityPress("CitySign");
        if (session.GovernanceDirective.EffectiveCity is not { Budget: 12000, PowerSaving: false, PurchaseAid: true, JobRetraining: true }
            || session.CurrentRevision.Sequence != previewRevision.Sequence + 1)
            throw new Exception("city UI sign did not commit exactly the selected policy");
        session.StepTo(scenario.Duration);
        session.EnterGrandCampaignMode(eastAsiaMap);
        if (session.GrandCampaign is not { Treasury: 15001, HouseholdCoveragePct: 95, EmploymentPct: 87 })
            throw new Exception("signed policy handover diverged");
        governanceView.Bind(session);
        string GovState() => System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var beforeProjection = GovState();
        ClickGovernance("BankRecap0");
        ClickGovernance("GovDays30");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!CityText("GovReconciliation").Contains("银行 -360") || CityText("GovValue0_2") != "-360" ||
            CityText("GovValue4_2") != "0" || CityText("GovValue5_2") != "0" || GovState() != beforeProjection)
            throw new Exception("bank stress was not independently reconciled");
        ClickGovernance("BankRecap8");
        if (CityText("GovValue0_2") != "—" || GovState() != beforeProjection)
            throw new Exception("bank trial leaked into national balance");
        GD.Print("AUDIT_BANK_FISCAL_COST_OK");
        CityPress("CityChoice1");
        CityPress("GovDays90");
        CityPress("GovStop");
        if (governanceView.ProjectionBusy || CityText("GovValue0_2") != "—") throw new Exception("governance cancellation failed");
        CityPress("GovDays7");
        await CheckScreen("Governance_ContinuationProjection", governanceView);
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!CityText("GovStatus").Contains("7/7") || CityText("GovValue5_2") != "-98" ||
            CityText("GovValue2_2") != "-1" || !CityText("GovDivergence").Contains("1936-03-31") ||
            !CityText("GovReconciliation").Contains("费用影响 +98") ||
            !CityText("GovReconciliation").Contains("就业税收 -12") ||
            !CityText("GovDivergence").Contains("就业税收 1936-04-01") || CityText("GovValue0_2") != "+86")
            throw new Exception("governance comparison did not show actual weekly outcome");
        ClickGovernance("GovCoverage");
        await CheckScreen("Governance_WeeklyTargets", governanceView);
        if (!CityText("GovDivergence").Contains("覆盖目标 98%") || !CityText("GovReconciliation").Contains("覆盖目标 84%") ||
            !CityText("GovReconciliation").Contains("就业无增长条件") || CityText("GovValue1_1") != "95" ||
            !GovControl("GovFollow").Disabled || !GovControl("GovFirst").Disabled)
            throw new Exception("weekly targets hidden or higher coverage clipped");
        ClickGovernance("GovCoverage");
        ClickGovernance("GovLast");
        ClickGovernance("GovFirst");
        if (!CityText("GovStatus").Contains("1936-03-31") || !GovControl("GovPrevious").Disabled ||
            CityText("GovValue0_2") != "+14" || !CityText("GovDayEffect").Contains("就业税收 0"))
            throw new Exception("employment and tax days collapsed");
        ClickGovernance("GovFollow");
        await CheckScreen("Governance_TaxChange", governanceView);
        if (!CityText("GovStatus").Contains("1936-04-01") || CityText("GovValue0_2") != "+26" ||
            !CityText("GovDayEffect").Contains("当日财政差变化 +12") || !CityText("GovDayEffect").Contains("就业税收 -2"))
            throw new Exception("daily tax did not match projected receipts");
        ClickGovernance("GovPrevious");
        ClickGovernance("GovNext");
        ClickGovernance("GovLast");
        if (governanceView.ProjectionBusy || CityText("GovValue0_2") != "+86" || beforeProjection != GovState())
            throw new Exception("inspection changed the original plan");
        GD.Print("AUDIT_GOV_DAILY_OK jobs=03-31 tax=04-01 change=12 total=26 end=86 unchanged=true");
        ClickGovernance("GovTiming");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await CheckScreen("Governance_Timing", governanceView);
        bool TurnVisible() => governanceView.FindChildren("GovTurn", "Button", true, false)
            .OfType<Button>().Any(b => b.IsVisibleInTree());
        if (TurnVisible()) throw new Exception("projected a reversal beyond the seven-day window");
        if (CityText("GovValue0_2") != "+2" || !CityText("GovBasis").Contains("1936-03-31 周结后") ||
            !GovControl("CitySign").Text.Contains("立即签发")) throw new Exception("wrong weekly trigger");
        ClickGovernance("GovDays30");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (CityText("GovValue0_2") != "-44" || CityText("GovValue5_2") != "-14" ||
            !CityText("GovReconciliation").Contains("就业税收 -58") || GovState() != beforeProjection)
            throw new Exception("wrong immediate vs deferred fiscal difference");
        ClickGovernance("GovCoverage");
        ClickGovernance("GovFirst");
        if (!CityText("GovStatus").Contains("1936-04-21") || !CityText("GovDivergence").Contains("覆盖目标 84%"))
            throw new Exception("deferred signature did not replace weekly target");
        ClickGovernance("GovFollow");
        if (!CityText("GovStatus").Contains("1936-04-28") || GovState() != beforeProjection)
            throw new Exception("weekly navigation changed the campaign");
        ClickGovernance("GovCoverage");
        GD.Print("AUDIT_GOV_WEEK_OK first=03-31 target=98/84 previous=04-21 next=04-28 fuel=blocked");
        ClickGovernance("GovTurn");
        await CheckScreen("Governance_Turn", governanceView);
        if (!CityText("GovStatus").Contains("1936-04-08") || CityText("GovValue0_2") != "-2" ||
            !GovControl("GovTurn").Disabled || !CityText("GovReconciliation").Contains("就业税收 -16"))
            throw new Exception("wrong first fiscal reversal");
        ClickGovernance("GovPrevious");
        if (CityText("GovValue0_2") != "0") throw new Exception("fiscal tie is not a reversal");
        ClickGovernance("GovMaterials");
        if (TurnVisible()) throw new Exception("fiscal jump covers materials");
        ClickGovernance("GovMaterials");
        ClickGovernance("GovTurn");
        if (GovState() != beforeProjection || governanceView.ProjectionBusy) throw new Exception("jump changed source");
        GD.Print("AUDIT_GOV_TURN_OK tie=04-07 reversal=04-08 fees=14 tax=-16 total=-2");
        ClickGovernance("GovTiming");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (TurnVisible() || CityText("GovValue0_2") != "+270") throw new Exception("timing leaked into original comparison");
        GD.Print("AUDIT_GOV_TIMING_OK weekly=03-31 immediateMinusLater=2/-44 restored=270");
        CityPress("CityChoice2");
        CityPress("GovDays30");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (CityText("GovValue0_2") != $"+{1020:N0}" || CityText("GovValue4_2") != $"-{1020:N0}" ||
            CityText("GovValue2_2") != "0" || beforeProjection != GovState())
            throw new Exception("governance forecast unexpected balance or source mutation");
        var projectionSource = session;
        session = CampaignSession.FromSessionSnapshot(scenario, projectionSource.CaptureSessionSnapshot(), projectionSource.PackOrder);
        session.AttachWorldAtlas(worldAtlas);
        await SettleLayout();
        if (!CityText("GovStatus").Contains("已丢弃") || CityText("GovValue0_2") != "—")
            throw new Exception("old governance forecast survived a session replacement");
        session = projectionSource;
        CityPress("GovDays7");
        CityPress("CityCompare");
        if (governanceView.ProjectionBusy || beforeProjection != GovState()) throw new Exception("comparison close changed state");
        CityPress("CityCompare");
        GD.Print("AUDIT_GOVERNANCE_FORECAST_OK");
        if (!CityText("CityDetail4").Contains("补差 0 ＋ 转岗 14") || CityText("CityDetail4").Contains("首次续局"))
            throw new Exception("continued campaign misrepresented city initialization");
        CityPress("CitySign");
        if (!lastFeedback.Contains("日计划 48→14") || !lastFeedback.Contains("补差 关"))
            throw new Exception("signed city feedback missing daily change");
        if (session.GrandCampaign!.Treasury != 15001) throw new Exception("city sign reset national balance");
        session.AdvanceGrandCampaignDays(eastAsiaMap, 1);
        if (session.GrandCampaign.LastFlow.CivilDetails is not { PurchaseAidPlannedExpense: 0, RetrainingPlannedExpense: 14 })
            throw new Exception("signed plan missing from next settlement");
        governanceView.Bind(session);
        ClickGovernance("CityCompare");
        ClickGovernance("CityAid");
        var interleaved = session.GovernanceDirective with { BankBridge = 0 };
        if (session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId("review"), interleaved),
                session.CurrentRevision).Status != ReceiptStatus.Accepted) throw new Exception("failed to establish concurrent change");
        governanceView.Bind(session);
        if (!CityText("GovernanceBriefing").Contains("D91 日内更新")) throw new Exception("wrong same-day revision");
        for (int i = 0; i < 2; i++)
        {
            session.AdvanceGrandCampaignDays(eastAsiaMap, 1);
            governanceView.Bind(session);
        }
        await CheckScreen("Governance_Review", governanceView);
        string reviewText = CityText("GovernanceBriefing");
        if (!reviewText.Contains("D91 → D93") || !reviewText.Contains("已生效   短借 15→0") ||
            !reviewText.Contains("仍待签   补差 开")) throw new Exception($"lost original baseline {reviewText}");
        var reviewState = GovState();
        ClickGovernance("CitySign");
        if (GovState() != reviewState || GovControl("CitySign").TooltipText.Contains("短借"))
            throw new Exception("review signed or left a stale change");
        ClickGovernance("CitySign");
        if (!GovControl("CitySign").Disabled || session.GovernanceDirective.BankBridge != 0 ||
            !session.GovernanceDirective.EffectiveCity.PurchaseAid) throw new Exception("review overwrote applied change");
        if (!lastFeedback.Contains("补差 开") || !lastFeedback.Contains("日计划 14→48") || lastFeedback.Contains("短借"))
            throw new Exception("signed feedback repeated earlier bank change");
        GD.Print("AUDIT_GOV_SIGNED_OK bank=20/35 daily=48/14/48 reviewed=true");
        GD.Print("AUDIT_GOV_REVIEW_OK sameDay=91 advanced=93 retained=bridge pending=aid reviewed=true");
        session = new CampaignSession(scenario, scenario.Select("port-escort"));
        session.EnsureWorldMap(worldAtlas);
        var urbanCity = session.GovernanceDirective.EffectiveCity with { Budget = 12000 };
        session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId(), new(City: urbanCity)), session.CurrentRevision);
        session.StepTo(scenario.Duration);
        session.EnterGrandCampaignMode(eastAsiaMap);
        session.StartNationalProject("proj_urban_grid");
        session.AdvanceGrandCampaignDays(eastAsiaMap, 30);
        governanceView.Bind(session);
        var urbanState = GovState();
        ClickGovernance("CityCompare");
        ClickGovernance("CityChoice1");
        ClickGovernance("GovDays30");
        ClickGovernance("GovTiming");
        if (GovControl("GovTiming").Text != "比较竣工后签") throw new Exception("active project not offered");
        ClickGovernance("GovTiming");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!CityText("GovBasis").Contains("未到竣工") || CityText("GovValue0_2") != "+338")
            throw new Exception("early policy change inferred before handover");
        ClickGovernance("GovDays90");
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!GovControl("GovCompletion").Text.Contains("1936-06-28") || CityText("GovValue0_2") != "+616" ||
            CityText("GovValue2_2") != "0") throw new Exception("unexpected post-completion gap");
        await CheckScreen("Governance_UrbanHandover", governanceView);
        ClickGovernance("GovEmployment");
        await CheckScreen("Governance_EmploymentDays", governanceView);
        if (!CityText("GovDivergence").Contains("较低 63 日") || !CityText("GovDivergence").Contains("最大差 -2") ||
            CityText("GovValue2_2") != "0") throw new Exception("employment duration hidden by tied endpoint");
        ClickGovernance("GovFirst");
        if (!CityText("GovStatus").Contains("1936-05-12") || CityText("GovValue2_2") != "-2")
            throw new Exception("missing first maximum employment difference");
        ClickGovernance("GovFollow");
        if (!CityText("GovStatus").Contains("1936-07-07") || CityText("GovValue2_2") != "0" ||
            !CityText("GovReconciliation").Contains("就业税收 -224")) throw new Exception("missed employment tie");
        ClickGovernance("GovMaterials");
        ClickGovernance("GovMaterials");
        if (!GovControl("GovFollow").Disabled || !CityText("GovDivergence").Contains("较低 63 日"))
            throw new Exception("lost employment drilldown");
        ClickGovernance("GovEmployment");
        if (!CityText("GovDivergence").Contains("首次分化") || GovState() != urbanState)
            throw new Exception("employment audit changed the live campaign");
        GD.Print("AUDIT_EMPLOYMENT_DAYS_OK lower=63 peak=05-12 tie=07-07 tax=-224");
        ClickGovernance("GovCompletion");
        if (CityText("GovValue0_2") != "+638" || CityText("GovValue2_2") != "-2" ||
            !CityText("GovDayEffect").Contains("费用 +14")) throw new Exception("incorrect completion-day fee");
        ClickGovernance("GovNext");
        if (CityText("GovValue0_2") != "+634" || !CityText("GovDayEffect").Contains("费用 0") ||
            urbanState != GovState()) throw new Exception("urban handover changed original session");
        ClickGovernance("GovTiming");
        if (GovControl("GovTiming").Text != "比较签发时点") throw new Exception("original comparison not restored");
        GD.Print("AUDIT_GOV_URBAN_OK D120=active D180=638 D181=634 D210=616 jobs=-2/0");
        SetDrawer(DrawerMode.Grand);
        await SettleLayout();
        ClickButton(grandView.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.Text.StartsWith("国家战略工程", StringComparison.Ordinal)));
        await CheckScreen("Grand_UrbanTiming", grandView);
        Button UrbanButton() => grandView.FindChildren("ProjectUrbanTiming", "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree());
        if (UrbanButton().Text != "试算停转岗" || !UrbanButton().TooltipText.Contains("1936-06-28"))
            throw new Exception("urban card did not match the current directive or work remaining");
        ClickButton(UrbanButton());
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (drawer != DrawerMode.Governance || playing || CityText("GovValue0_2") != "+616" ||
            GovControl("CitySign").TooltipText != "转岗 关" || GovState() != urbanState)
            throw new Exception("urban link lost comparison or issued an order");
        ClickGovernance("GovCompletion");
        ClickGovernance("GovCompletion");
        if (!CityText("GovStatus").Contains("1936-06-29")) throw new Exception("did not land on effective date");
        ClickGovernance("GovernanceRestore");
        if (!GovControl("CitySign").Disabled || GovState() != urbanState) throw new Exception("urban trial did not restore");
        GD.Print("AUDIT_URBAN_LINK_OK active=60 jobs=off effective=06-29 restored=true");
        session = new CampaignSession(scenario, scenario.Select("port-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId(),
            new(City: urbanCity with { JobRetraining = false })), session.CurrentRevision);
        session.StepTo(scenario.Duration);
        session.EnterGrandCampaignMode(eastAsiaMap);
        session.StartNationalProject("proj_urban_grid");
        SetDrawer(DrawerMode.Grand);
        await SettleLayout();
        var openingState = GovState();
        if (UrbanButton().Text != "试算开转岗") throw new Exception("missing reverse urban trial");
        ClickButton(UrbanButton());
        while (governanceView.ProjectionBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await CheckScreen("Governance_UrbanOpening", governanceView);
        if (!CityText("GovBasis").Contains("1936-06-28 竣工") || !CityText("GovBasis").Contains("左案未试签") ||
            GovControl("CitySign").TooltipText != "转岗 开" || GovState() != openingState ||
            CityText("GovValue5_0") != "0" || CityText("GovValue5_1") != "1,260")
            throw new Exception("urban completion at window end reported a phantom signature");
        ClickGovernance("GovEmployment");
        if (!CityText("GovDivergence").Contains("较高 90 日") || !GovControl("GovFollow").Disabled ||
            !GovControl("GovFollow").Text.Contains("无")) throw new Exception("invented employment recovery");
        ClickGovernance("GovernanceRestore");
        GD.Print("AUDIT_URBAN_OPENING_OK active=90 jobs=on signed=false cost=1260");
        session = citySource;
        governanceView.Bind(session);
        if (System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions) != campaignBeforePreview)
            throw new Exception("city comparison changed original route");
        GD.Print("AUDIT_CITY_POLICY_HANDOVER_OK");
        Button OpenLiveButton() => governanceView.FindChildren("OpenCivilEconomyOverview", "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree() && !b.Disabled);
        Label LiveLabel(string name) => civilEconomyOverview.FindChildren(name, "Label", true, false)
            .OfType<Label>().Single(l => l.IsVisibleInTree());
        OpenLiveButton().EmitSignal(BaseButton.SignalName.Pressed);
        if (!civilEconomyOverview.Visible ||
            !LiveLabel("LiveActualStocks").Text.Contains("控制件 未建实账", StringComparison.Ordinal) ||
            !LiveLabel("LiveContractStatus").Text.Contains("未具备", StringComparison.Ordinal))
            throw new Exception("live civil economy opening confused fixture with actual state");
        await CheckScreen("CivilEconomyOverview_Season", civilEconomyOverview);
        civilEconomyOverview.FindChildren("CivilEconomyToPlanning", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree()).EmitSignal(BaseButton.SignalName.Pressed);
        Button PlanButton(string name) => civilInvestmentPlanning.FindChildren(name, "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree() && !b.Disabled);
        Label PlanLabel(string name) => civilInvestmentPlanning.FindChildren(name, "Label", true, false).OfType<Label>()
            .Single(l => l.IsVisibleInTree());
        if (!civilInvestmentPlanning.Visible || civilEconomyOverview.Visible ||
            PlanLabel("PlanningStock3").Text != "未建实账")
            throw new Exception("first-season planning fabricated control balance");
        await CheckScreen("CivilInvestmentPlanning_Season", civilInvestmentPlanning);
        string firstRegion = PlanLabel("PlanningRegionName").Text;
        PlanButton("PlanningRegionNext").EmitSignal(BaseButton.SignalName.Pressed);
        if (firstRegion == PlanLabel("PlanningRegionName").Text) throw new Exception("region planning selection failed");
        PlanButton("PlanningRegionLink").EmitSignal(BaseButton.SignalName.Pressed);
        if (!regionBuildModal.Visible || civilInvestmentPlanning.Visible ||
            session.CurrentRevision != previewRevision)
            throw new Exception("region planning link started construction");
        regionBuildModal.Close();
        OpenLiveButton().EmitSignal(BaseButton.SignalName.Pressed);
        civilEconomyOverview.FindChildren("CivilEconomyToPilot", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree()).EmitSignal(BaseButton.SignalName.Pressed);
        if (civilEconomyOverview.Visible || !civilFacilityPreview.Visible)
            throw new Exception("real account did not bridge to independent sand table");
        civilFacilityPreview.Close();
        if (session.CurrentRevision != previewRevision ||
            System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions) != campaignBeforePreview)
            throw new Exception("real account and preview bridge changed session");

        Button OpenPilotButton() => governanceView.FindChildren("OpenCivilFacilityPreview", "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree() && !b.Disabled);
        Button PilotButton(string name) => civilFacilityPreview.FindChildren(name, "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree() && !b.Disabled);
        Label PilotLabel(string name) => civilFacilityPreview.FindChildren(name, "Label", true, false)
            .OfType<Label>().Single(l => l.IsVisibleInTree());
        void PressPilot(string name) => PilotButton(name).EmitSignal(BaseButton.SignalName.Pressed);

        playing = true;
        OpenPilotButton().EmitSignal(BaseButton.SignalName.Pressed);
        if (!civilFacilityPreview.Visible || playing ||
            civilFacilityPreview.SelectedPolicy != new CivilFacilityRenewalPolicy(2, 6, true) ||
            civilFacilityPreview.HorizonDays != 90 || civilFacilityPreview.ObservedDay != 90 ||
            PilotLabel("PreviewSelectedService").Text != $"{3172:N0} / {4860:N0}" ||
            PilotLabel("PreviewBaselineService").Text != $"{3800:N0} / {4860:N0}" ||
            !PilotLabel("PreviewSelectedPayment").Text.Contains("D31", StringComparison.Ordinal))
            throw new Exception("civil sand table did not display the real default comparison");
        await CheckScreen("CivilFacilityPreview_Default", civilFacilityPreview);
        PressPilot("PreviewDueDay");
        if (civilFacilityPreview.ObservedDay != 31 || !PilotLabel("PreviewDailyLedger").Text.Contains("工程 18", StringComparison.Ordinal))
            throw new Exception("civil sand table key-date payment did not reflect selected actual result");
        PressPilot("PreviewSlotStopDay");
        if (civilFacilityPreview.ObservedDay != 18 || !PilotLabel("PreviewQueueLedger").Text.Contains("实修 0/0", StringComparison.Ordinal))
            throw new Exception("civil sand table missed physical slot-outage limit");
        PressPilot("PreviewSupplyStopDay");
        if (civilFacilityPreview.ObservedDay != 45 || !PilotLabel("PreviewDailyLedger").Text.Contains("自产 0", StringComparison.Ordinal))
            throw new Exception("civil sand table missed supply outage");

        PressPilot("PreviewEarmark");
        if (PilotLabel("PreviewSelectedService").Text != PilotLabel("PreviewBaselineService").Text ||
            !PilotLabel("PreviewSelectedPayment").Text.Contains("D39", StringComparison.Ordinal))
            throw new Exception("civil sand table policy toggle did not recompute same-opening route");
        PressPilot("PreviewSlots1");
        PressPilot("PreviewReserve0");
        PressPilot("PreviewHorizon7");
        var comparisonPilot = CivilFacilityRenewalPilot.Compare(new(1, 0, false), 7);
        string expectedPilotService = $"{comparisonPilot.Routes[0].Days.Sum(d => d.Delivered):N0} / {comparisonPilot.Routes[0].Days.Sum(d => d.TotalDemand):N0}";
        if (civilFacilityPreview.SelectedPolicy != new CivilFacilityRenewalPolicy(1, 0, false) ||
            civilFacilityPreview.HorizonDays != 7 || civilFacilityPreview.ObservedDay != 7 ||
            PilotLabel("PreviewSelectedService").Text != expectedPilotService ||
            !PilotLabel("PreviewSelectedPayment").Text.Contains("未到期", StringComparison.Ordinal))
            throw new Exception("civil sand table shortened horizon or arbitrary policy was false");
        PressPilot("PreviewFirstDay");
        if (civilFacilityPreview.ObservedDay != 1 || !PilotLabel("PreviewObservedDay").Text.Contains("D1 / 7", StringComparison.Ordinal))
            throw new Exception("civil sand table day navigation failed");
        PressPilot("PreviewNextDay");
        if (civilFacilityPreview.ObservedDay != 2 || !PilotLabel("PreviewDailyLedger").Text.Contains($"收盘 {comparisonPilot.Routes[0].Days[1].NextState.PartsStock}", StringComparison.Ordinal))
            throw new Exception("civil sand table daily resource ledger disagrees with actual result");
        await CheckScreen("CivilFacilityPreview_Interactive", civilFacilityPreview);

        GetViewport().PushInput(new InputEventKey { Keycode = Key.Period, Pressed = true }, false);
        _Process(10);
        if (session.CurrentRevision != previewRevision)
            throw new Exception("civil sand table leaked the campaign time shortcut");
        PressPilot("PreviewReset");
        if (civilFacilityPreview.HorizonDays != 90 || civilFacilityPreview.SelectedPolicy != new CivilFacilityRenewalPolicy(2, 6, true))
            throw new Exception("civil sand table reset failed");
        PressPilot("PreviewClose");
        if (civilFacilityPreview.Visible || drawer != DrawerMode.Governance)
            throw new Exception("civil sand table close failed to return to governance");
        OpenPilotButton().EmitSignal(BaseButton.SignalName.Pressed);
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = true }, false);
        if (civilFacilityPreview.Visible || drawer != DrawerMode.Governance)
            throw new Exception("civil sand table Escape did not close only the preview");
        if (session.CurrentRevision != previewRevision ||
            System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions) != campaignBeforePreview)
            throw new Exception("civil sand table changed campaign snapshot");
        GD.Print("AUDIT_CIVIL_FACILITY_PREVIEW_OK");

        // Also verify persistent HUD chrome remains clickable while a wide bureau is open!
        SetDrawer(DrawerMode.Diplomacy);
        await CheckScreen("Diplomacy_WholeScreen");

        // Also test GrandCampaignView pending decision + projects tab + epilogue
        CloseAll();
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap);
        // Inspect real same-opening branches before changing the preexisting audit route.
        string opportunityBefore = System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions);
        SetDrawer(DrawerMode.Governance);
        OpenLiveButton().EmitSignal(BaseButton.SignalName.Pressed);
        civilEconomyOverview.FindChildren("CivilEconomyToPlanning", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree()).EmitSignal(BaseButton.SignalName.Pressed);
        PlanButton("PlanningOpportunityLink").EmitSignal(BaseButton.SignalName.Pressed);
        if (!civilInvestmentOpportunity.Visible || civilInvestmentPlanning.Visible)
            throw new Exception("civil opportunity did not open from real planning");
        Button OpButton(string name) => civilInvestmentOpportunity.FindChildren(name, "Button", true, false).OfType<Button>().Single();
        Label OpLabel(string name) => civilInvestmentOpportunity.FindChildren(name, "Label", true, false).OfType<Label>().Single();
        OpButton("OpportunityHorizon120").EmitSignal(BaseButton.SignalName.Pressed);
        OpButton("OpportunityCancel").EmitSignal(BaseButton.SignalName.Pressed);
        if (civilInvestmentOpportunity.IsBusy || civilInvestmentOpportunity.LatestResult != null ||
            !OpLabel("OpportunityStatus").Text.Contains("已取消", StringComparison.Ordinal))
            throw new Exception("civil opportunity cancel did not discard preview");
        OpButton("OpportunityProject2").EmitSignal(BaseButton.SignalName.Pressed);
        OpButton("OpportunityHorizon7").EmitSignal(BaseButton.SignalName.Pressed);
        for (int i=0; i<100 && civilInvestmentOpportunity.IsBusy; i++)
            await ToSignal(GetTree().CreateTimer(0.025), SceneTreeTimer.SignalName.Timeout);
        var result = civilInvestmentOpportunity.LatestResult;
        if (result is not { Available:true, RequestedDays:7, ComparedDays:7, ProjectId:"proj_urban_grid" } ||
            OpLabel("OpportunityValue1_2").Text != "-800" ||
            OpLabel("OpportunityValue4_2").Text != "-5,000" ||
            !OpLabel("OpportunityStatus").Text.Contains("7/7", StringComparison.Ordinal))
            throw new Exception("civil opportunity actual branch comparison or stale deferral incorrect: "+OpLabel("OpportunityStatus").Text);
        await CheckScreen("CivilInvestmentOpportunity",civilInvestmentOpportunity);
        GetViewport().PushInput(new InputEventKey { Keycode=Key.Period, Pressed=true },false);
        _Process(10);
        OpButton("OpportunityReturn").EmitSignal(BaseButton.SignalName.Pressed);
        if (!civilInvestmentPlanning.Visible || civilInvestmentOpportunity.Visible ||
            opportunityBefore != System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions))
            throw new Exception("civil opportunity changed campaign or return failed");
        PlanButton("PlanningOpportunityLink").EmitSignal(BaseButton.SignalName.Pressed);
        GetViewport().PushInput(new InputEventKey { Keycode=Key.Escape, Pressed=true },false);
        if (civilInvestmentOpportunity.Visible || !civilInvestmentPlanning.Visible || civilInvestmentOpportunity.IsBusy ||
            opportunityBefore != System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions))
            throw new Exception("civil opportunity escape leaked commands or work");
        civilInvestmentPlanning.Close();
        GD.Print("AUDIT_CIVIL_INVESTMENT_OPPORTUNITY_OK");

        // Competing actual legal orders from a separate test fixture with one pre-existing project.
        // Restore the original audit session before subsequent tests; do not change that route.
        var originalAuditSession = session;
        session = CampaignSession.FromSessionSnapshot(scenario,originalAuditSession.CaptureSessionSnapshot(),originalAuditSession.PackOrder);
        session.AttachWorldAtlas(worldAtlas);
        if (session.StartNationalProject("proj_elec_rail","competition-ui-fixture").Status != ReceiptStatus.Accepted)
            throw new Exception("last-slot competition fixture could not start preexisting rail");
        string competitionBefore = System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(),Scenario.JsonOptions);
        OpenCivilEconomyOverview();
        OpenCivilInvestmentPlanning();
        PlanButton("PlanningOpportunityLink").EmitSignal(BaseButton.SignalName.Pressed);
        OpButton("OpportunityProject2").EmitSignal(BaseButton.SignalName.Pressed);
        OpButton("OpportunityLeftProject0").EmitSignal(BaseButton.SignalName.Pressed);
        if (!OpButton("OpportunityProject0").Disabled || !OpButton("OpportunityLeftProject2").Disabled)
            throw new Exception("duplicate competing choice buttons not guarded");
        OpButton("OpportunityHorizon120").EmitSignal(BaseButton.SignalName.Pressed);
        OpButton("OpportunityCancel").EmitSignal(BaseButton.SignalName.Pressed);
        OpButton("OpportunityHorizon30").EmitSignal(BaseButton.SignalName.Pressed);
        for (int i=0;i<100 && civilInvestmentOpportunity.IsBusy;i++)
            await ToSignal(GetTree().CreateTimer(0.025),SceneTreeTimer.SignalName.Timeout);
        var competition = civilInvestmentOpportunity.LatestResult;
        if (competition is not {Available:true,IsCompetition:true,RequestedDays:30,BaselineProjectId:"proj_control_line",ProjectId:"proj_urban_grid"} ||
            OpLabel("OpportunityValue1_2").Text != "+100" ||
            OpLabel("OpportunityValue4_2").Text != "-1,000" ||
            !OpLabel("OpportunityAlternative0_1").Text.Contains("本案今日选定",StringComparison.Ordinal) ||
            !OpLabel("OpportunityAlternative0_2").Text.Contains("槽满",StringComparison.Ordinal) ||
            !OpLabel("OpportunityBasis").Text.Contains("1/2",StringComparison.Ordinal))
            throw new Exception("real competing project UI failed: "+OpLabel("OpportunityStatus").Text);
        await CheckScreen("CivilInvestmentCompetition",civilInvestmentOpportunity);
        ClickButton(OpButton("OpportunityBook2"));
        await CheckScreen("CivilInvestmentLedger", civilInvestmentOpportunity);
        if (OpLabel("OpportunityValue1_2").Text != "-100" || OpLabel("OpportunityValue2_2").Text != "+100" ||
            OpLabel("OpportunityValue6_2").Text != "0" || OpLabel("OpportunityValue7_2").Text != "+100")
            throw new Exception("goods flow confused payment with production");
        ClickButton(OpButton("OpportunityBook5"));
        if (OpLabel("OpportunityValue1_2").Text != "+1,000" || OpLabel("OpportunityValue7_2").Text != "-1,000")
            throw new Exception("treasury ignored project cost");
        foreach (int book in new[] { 1, 3, 4, 0 }) ClickButton(OpButton($"OpportunityBook{book}"));
        if (!ReferenceEquals(competition, civilInvestmentOpportunity.LatestResult) || OpLabel("OpportunityValue4_2").Text != "-1,000")
            throw new Exception("book inspection reset or recomputed the forecast");
        GD.Print("AUDIT_INVESTMENT_LEDGER_OK cost=-100 flow=0 close=100 treasury=-1000");
        ClickButton(OpButton("OpportunityHorizon120"));
        while (civilInvestmentOpportunity.IsBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        ClickButton(OpButton("OpportunityBook2"));
        var extendedTrial = civilInvestmentOpportunity.LatestResult;
        if (OpLabel("OpportunityValue7_2").Text != "-24") throw new Exception("missing completed difference");
        ClickButton(OpButton("OpportunityDay2"));
        if (!OpLabel("OpportunitySelectedDay").Text.Contains("1936-07-22") || OpLabel("OpportunityValue7_2").Text != "0")
            throw new Exception("opening tie presented as investment crossover");
        ClickButton(OpButton("OpportunityDay3"));
        await CheckScreen("InvestmentReversal", civilInvestmentOpportunity);
        if (!OpLabel("OpportunitySelectedDay").Text.Contains("1936-07-23") || OpLabel("OpportunityValue7_2").Text != "-4")
            throw new Exception("investment reversal not on the first opposite day");
        ClickButton(OpButton("OpportunityDay0"));
        ClickButton(OpButton("OpportunityDay1"));
        ClickButton(OpButton("OpportunityDay4"));
        if (!ReferenceEquals(extendedTrial, civilInvestmentOpportunity.LatestResult) || OpLabel("OpportunityValue7_2").Text != "-24")
            throw new Exception("browsing reran investment simulation");
        GD.Print("AUDIT_INVESTMENT_TURN_OK opening=100 tie=07-22 reversal=07-23 closing=-24");
        OpButton("OpportunitySwap").EmitSignal(BaseButton.SignalName.Pressed);
        OpButton("OpportunityHorizon7").EmitSignal(BaseButton.SignalName.Pressed);
        for (int i=0;i<100 && civilInvestmentOpportunity.IsBusy;i++)
            await ToSignal(GetTree().CreateTimer(0.025),SceneTreeTimer.SignalName.Timeout);
        if (civilInvestmentOpportunity.LatestResult is not {Available:true,RequestedDays:7,BaselineProjectId:"proj_urban_grid",ProjectId:"proj_control_line"} ||
            OpLabel("OpportunityValue1_2").Text != "-100" || OpLabel("OpportunityValue4_2").Text != "+1,000")
            throw new Exception("A/B swap or delayed old comparison mismatch");
        GetViewport().PushInput(new InputEventKey {Keycode=Key.Period,Pressed=true},false);
        _Process(10);
        if (competitionBefore != System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(),Scenario.JsonOptions))
            throw new Exception("competitive preview mutated fixture");
        // Explicit same revision/different session identity change rejects stale results.
        session = CampaignSession.FromSessionSnapshot(scenario,session.CaptureSessionSnapshot(),session.PackOrder);
        session.AttachWorldAtlas(worldAtlas);
        await SettleLayout();
        if (civilInvestmentOpportunity.LatestResult != null || !OpButton("OpportunityQuoteB").Disabled ||
            !OpLabel("OpportunityStatus").Text.Contains("已丢弃",StringComparison.Ordinal))
            throw new Exception("competitive preview failed stale identity invalidation");
        session = originalAuditSession;
        GetViewport().PushInput(new InputEventKey {Keycode=Key.Escape,Pressed=true},false);
        if (!civilInvestmentPlanning.Visible || civilInvestmentOpportunity.Visible ||
            opportunityBefore != System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(),Scenario.JsonOptions))
            throw new Exception("competitive preview escaped incorrect original route");
        civilInvestmentPlanning.Close();
        GD.Print("AUDIT_CIVIL_INVESTMENT_COMPETITION_OK");

        session = CampaignSession.FromSessionSnapshot(scenario, originalAuditSession.CaptureSessionSnapshot(), originalAuditSession.PackOrder);
        session.AttachWorldAtlas(worldAtlas);
        string beforeTransfer = DispatchState();
        SetDrawer(DrawerMode.Governance);
        await SettleLayout();
        ClickGovernance("CityAid");
        async Task OpenQuoteTrial(bool compare)
        {
            OpenCivilEconomyOverview();
            OpenCivilInvestmentPlanning();
            await SettleLayout();
            ClickButton(PlanButton("PlanningOpportunityLink"));
            if (compare) ClickButton(OpButton("OpportunityLeftProject2"));
            if (!OpButton("OpportunityQuoteB").Disabled) throw new Exception("quote enabled during computation");
            while (civilInvestmentOpportunity.IsBusy) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await SettleLayout();
        }
        await OpenQuoteTrial(false);
        if (!OpButton("OpportunityQuoteA").Disabled) throw new Exception("no-project branch offered a quote");
        ClickButton(OpButton("OpportunityQuoteB"));
        await CheckScreen("InvestmentFormalQuote", confirmDialog);
        if (drawer != DrawerMode.Grand || !confirmDialog.Visible || playing || civilInvestmentOpportunity.Visible ||
            !confirmDialog.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.Text.Contains("精密控制件")) ||
            DispatchState() != beforeTransfer) throw new Exception("B transfer failed to requote without spending");
        ClickButton(ConfirmButton("取消 (Esc)"));
        await SettleLayout();
        if (DispatchState() != beforeTransfer || !CivilStartButton().IsVisibleInTree())
            throw new Exception("cancelled quote changed session or did not return to national projects");
        SetDrawer(DrawerMode.Governance);
        await SettleLayout();
        ClickGovernance("GovernanceRestore");
        await OpenQuoteTrial(true);
        var formalQuote = GrandCampaignEngine.PreviewNationalProject(session.GrandCampaign!, "proj_urban_grid", false);
        ClickButton(OpButton("OpportunityQuoteA"));
        await SettleLayout();
        if (DispatchState() != beforeTransfer) throw new Exception("A transfer charged before confirmation");
        ClickButton(ConfirmButton("确认拨付并开工"));
        if (session.GrandCampaign is not { } formal || !formal.IsProjectActive("proj_urban_grid") ||
            formal.Goods != formalQuote.After!.Goods || formal.ControlUnits != formalQuote.After.ControlUnits ||
            formal.Treasury != formalQuote.After.Treasury || formal.IsProjectActive("proj_control_line"))
            throw new Exception("formal debit differs from live quote");
        grandView.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.Text.StartsWith("耦合总账")).EmitSignal(BaseButton.SignalName.Pressed);
        session = originalAuditSession;
        GD.Print("AUDIT_INVESTMENT_QUOTE_OK wait=disabled B=cancel draft=preserved A=one-debit");
        session.AdvanceGrandCampaignDays(eastAsiaMap, 500, stopOnEvent: true);
        SetDrawer(DrawerMode.Governance);
        await SettleLayout();
        var longBeforeLive = System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions);
        OpenLiveButton().EmitSignal(BaseButton.SignalName.Pressed);
        var actualGc = session.GrandCampaign!;
        if (!civilEconomyOverview.Visible ||
            !LiveLabel("LiveActualStocks").Text.Contains($"控制件 {actualGc.ControlUnits:N0}", StringComparison.Ordinal) ||
            !LiveLabel("LiveFlowEvidence").Text.Contains($"合计需求 {actualGc.LastFlow.CivilDetails!.CombinedControlDemand}", StringComparison.Ordinal) ||
            !LiveLabel("LiveContractStatus").Text.Contains("未具备", StringComparison.Ordinal))
            throw new Exception("live long civil economy did not use actual persisted accounting");
        await CheckScreen("CivilEconomyOverview_Continuation", civilEconomyOverview);
        civilEconomyOverview.FindChildren("CivilEconomyToPlanning", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree()).EmitSignal(BaseButton.SignalName.Pressed);
        var currentPlanningData = CivilInvestmentPlanningReader.Read(session, worldAtlas);
        var observedRecent = GrandCivilDailyLedger.Summarize(currentPlanningData.RecentLedger, actualGc.Day, 30);
        if (!civilInvestmentPlanning.Visible ||
            PlanLabel("PlanningStock3").Text != $"{actualGc.ControlUnits:N0} / {GrandStockLimits.Control:N0}" ||
            !PlanLabel("PlanningHistoryNote").Text.Contains($"{observedRecent.RecordedDays}/30", StringComparison.Ordinal) ||
            (observedRecent.RecordedDays > 0 && PlanLabel("PlanningHistory0_2").Text == "—"))
            throw new Exception("long planning headroom/recent real evidence incorrect");
        PlanButton("PlanningHistory7").EmitSignal(BaseButton.SignalName.Pressed);
        var actual7 = GrandCivilDailyLedger.Summarize(currentPlanningData.RecentLedger, actualGc.Day, 7);
        if (!PlanLabel("PlanningHistoryNote").Text.Contains($"{actual7.RecordedDays}/7", StringComparison.Ordinal))
            throw new Exception("recent planning 7-day coverage is not real");
        PlanButton("PlanningHistory90").EmitSignal(BaseButton.SignalName.Pressed);
        var actual90 = GrandCivilDailyLedger.Summarize(currentPlanningData.RecentLedger, actualGc.Day, 90);
        if (!PlanLabel("PlanningHistoryNote").Text.Contains($"{actual90.RecordedDays}/90", StringComparison.Ordinal))
            throw new Exception("recent planning 90-day coverage is not real");
        await CheckScreen("CivilInvestmentPlanning_Recent", civilInvestmentPlanning);
        void DetailPress(string name) => PlanButton(name).EmitSignal(BaseButton.SignalName.Pressed);
        DetailPress("PlanningDaily");
        var lastDay = currentPlanningData.RecentLedger[^1];
        if (PlanLabel("PlanningHistory3_1").Text != $"{lastDay.OpeningControl:N0}" ||
            PlanLabel("PlanningHistory3_4").Text != $"{lastDay.Control:N0}" ||
            !PlanLabel("PlanningHistoryNote").Text.Contains($"D{lastDay.Day} "))
            throw new Exception("single day shows wrong opening or closing stock");
        if (lastDay.Jobs is not { } close || !PlanLabel("PlanningHistoryNote").Text.Contains($"就业税收 {close.EmploymentRevenue}") ||
            !PlanLabel("PlanningHistoryNote").Text.Contains($"计划补差 {close.PlannedAid} / 转岗 {close.PlannedTraining}"))
            throw new Exception("lost employment ledger");
        ClickButton(PlanButton("PlanningPreviousDay"));
        var preceding = currentPlanningData.RecentLedger[^2].Jobs!;
        if (!PlanLabel("PlanningHistoryNote").Text.Contains($"{preceding.TaxableEmployment}% → {preceding.ClosingEmployment}%"))
            throw new Exception("tax basis copied from current day");
        if (!PlanLabel("PlanningHistoryNote").Text.Contains($"D{lastDay.Day - 1} "))
            throw new Exception("daily previous jumped over a real record");
        await CheckScreen("CivilInvestmentPlanning_Daily", civilInvestmentPlanning);
        string previousHistory = PlanLabel("PlanningHistoryNote").Text;
        ClickButton(PlanButton("PlanningRegionNext"));
        string previousRegion = PlanLabel("PlanningRegionName").Text;
        ClickButton(PlanButton("PlanningOpportunityLink"));
        await SettleLayout();
        ClickButton(OpButton("OpportunityReturn"));
        await SettleLayout();
        if (civilInvestmentPlanning.FromHud || PlanLabel("PlanningHistoryNote").Text != previousHistory ||
            PlanLabel("PlanningRegionName").Text != previousRegion || DispatchState() != longBeforeLive)
            throw new Exception("return changed region, 90-day window or previous day");
        GD.Print("AUDIT_INVESTMENT_RETURN_OK hud=fuel filtered=7 bureau=90 previous=true region=true");
        DetailPress("PlanningNextDay");
        DetailPress("PlanningHistory7");
        if (!PlanLabel("PlanningHistoryNote").Text.Contains("7/7")) throw new Exception("detail ignored window");
        DetailPress("PlanningDaily");
        if (PlanLabel("PlanningHistory0_2").Text != $"{actual7.Samples[0].Goods:N0}")
            throw new Exception("return lost inventory summary");
        var ledgerBranch = CampaignSession.FromSessionSnapshot(scenario, session.CaptureSessionSnapshot(), session.PackOrder);
        ledgerBranch.AttachWorldAtlas(worldAtlas);
        if (ledgerBranch.StartNationalProject("proj_urban_grid", "ledger-ui").Status != ReceiptStatus.Accepted)
            throw new Exception("daily audit failed to open control allocation");
        ledgerBranch.AdvanceGrandCampaignDays(eastAsiaMap, 1);
        civilInvestmentPlanning.Open(CivilInvestmentPlanningReader.Read(ledgerBranch, worldAtlas));
        DetailPress("PlanningDaily");
        DetailPress("PlanningFilter3");
        if (!PlanLabel("PlanningHistory3_0").Text.Contains("-18") || !PlanLabel("PlanningHistory1_0").Text.Contains("-800") ||
            !PlanLabel("PlanningHistory4_0").Text.Contains($"-{5000:N0}"))
            throw new Exception("daily detail falsely merged a project payment into production");
        DetailPress("PlanningFilter1");
        var latestRows = GrandCivilDailyLedger.Inspect(ledgerBranch.GrandCampaign!.RecentCivilLedger!, ledgerBranch.StrategicDay, 30);
        if (!latestRows.Any(d => d.HasUnmet) && !PlanLabel("PlanningHistoryEmpty").Text.Contains("没有符合"))
            throw new Exception("daily empty filter incorrectly fabricated a shortage");
        DetailPress("PlanningFilter2");
        DetailPress("PlanningFilter0");
        if (!PlanLabel("PlanningHistoryNote").Text.Contains("30/30")) throw new Exception("daily filters lost days");
        GD.Print("AUDIT_CIVIL_DAILY_DETAIL_OK");
        civilInvestmentPlanning.Open(currentPlanningData with { RecentLedger = [lastDay with { Jobs = null }] });
        DetailPress("PlanningDaily");
        if (!PlanLabel("PlanningHistoryNote").Text.Contains("旧账未记录") ||
            PlanLabel("PlanningHistory3_4").Text != $"{lastDay.Control:N0}") throw new Exception("invented job history");
        GD.Print("AUDIT_CIVIL_JOBS_OK daily=true previous=true old=unknown");
        DetailPress("PlanningFilter4");
        if (!PlanLabel("PlanningHistoryEmpty").Text.Contains("未见可核实")) throw new Exception("old data invented job changes");
        var jobsDraft = ledgerBranch.GovernanceDirective with
        {
            City = ledgerBranch.GovernanceDirective.EffectiveCity with { JobRetraining = false }
        };
        var jobsOrder = CommandEnvelope.GovernanceOrder(ledgerBranch.NextRequestId(), jobsDraft);
        if (ledgerBranch.Submit(jobsOrder, ledgerBranch.CurrentRevision).Status != ReceiptStatus.Accepted)
            throw new Exception("ledger policy trial rejected");
        ledgerBranch.AdvanceGrandCampaignDays(eastAsiaMap, 1);
        civilInvestmentPlanning.Open(CivilInvestmentPlanningReader.Read(ledgerBranch, worldAtlas));
        DetailPress("PlanningDaily");
        await SettleLayout();
        ClickButton(PlanButton("PlanningFilter4"));
        await CheckScreen("CivilInvestmentPlanning_JobChanges", civilInvestmentPlanning);
        if (!PlanLabel("PlanningHistoryMetrics").Text.Contains("转岗计划 -14") ||
            !PlanLabel("PlanningHistoryNote").Text.Contains($"D{ledgerBranch.StrategicDay} "))
            throw new Exception($"lost policy change {PlanLabel("PlanningHistoryMetrics").Text}");
        GD.Print("AUDIT_JOB_CHANGE_OK signedTraining=-14 missing=unknown");
        // Explicit old-save presentation fixture: empty optional field must not synthesize points.
        civilInvestmentPlanning.Open(currentPlanningData with { RecentLedger = [] });
        if (!civilInvestmentPlanning.FindChildren("PlanningDaily", "Button", true, false).OfType<Button>().Single().Disabled ||
            !PlanLabel("PlanningHistoryNote").Text.Contains("0/30", StringComparison.Ordinal) ||
            !PlanLabel("PlanningHistoryMetrics").Text.Contains("不能判定", StringComparison.Ordinal))
            throw new Exception("empty older recent ledger became a false zero-shortage history");
        civilInvestmentPlanning.Open(currentPlanningData);
        PlanButton("PlanningHistoryYears").EmitSignal(BaseButton.SignalName.Pressed);
        if (!PlanLabel("PlanningHistoryNote").Text.Contains($"保留 {actualGc.YearlyHistory.Length} 点", StringComparison.Ordinal) ||
            PlanLabel("PlanningHistory0_2").Text != "—")
            throw new Exception("historical year points were fabricated after recent switch");
        GD.Print("AUDIT_CIVIL_RECENT_LEDGER_OK");
        await CheckScreen("CivilInvestmentPlanning_Continuation", civilInvestmentPlanning);
        PlanButton("PlanningNationalLink").EmitSignal(BaseButton.SignalName.Pressed);
        if (drawer != DrawerMode.Grand || civilInvestmentPlanning.Visible ||
            System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions) != longBeforeLive)
            throw new Exception("civil investment national link issued a command");
        if (!grandView.FindChildren("Start_proj_urban_grid", "Button", true, false).OfType<Button>().Any(b => b.IsVisibleInTree()))
            throw new Exception("national link did not show project tab");
        grandView.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.Text.StartsWith("耦合总账")).EmitSignal(BaseButton.SignalName.Pressed);
        SetDrawer(DrawerMode.Governance);
        OpenLiveButton().EmitSignal(BaseButton.SignalName.Pressed);
        civilEconomyOverview.FindChildren("CivilEconomyToPlanning", "Button", true, false).OfType<Button>()
            .Single(b => b.IsVisibleInTree()).EmitSignal(BaseButton.SignalName.Pressed);
        PlanButton("PlanningReturn").EmitSignal(BaseButton.SignalName.Pressed);
        if (!civilEconomyOverview.Visible || civilInvestmentPlanning.Visible) throw new Exception("planning return did not reopen live account");
        GD.Print("AUDIT_CIVIL_INVESTMENT_PLANNING_OK");
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Period, Pressed = true }, false);
        _Process(10);
        GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = true }, false);
        if (civilEconomyOverview.Visible || drawer != DrawerMode.Governance ||
            System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions) != longBeforeLive)
            throw new Exception("live civil economy overview changed campaign or escaped wrong");
        GD.Print("AUDIT_CIVIL_ECONOMY_OVERVIEW_OK");
        SetDrawer(DrawerMode.Grand);
        await CheckScreen("Grand_Crisis", grandView);
        var projectsTab = grandView.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.Text.StartsWith("国家战略工程", StringComparison.Ordinal));
        projectsTab.EmitSignal(BaseButton.SignalName.Pressed);
        await CheckScreen("Grand_Projects", grandView);

        // Civilian project: smoke the real button, confirmation/cancel, stale-quote guard, and debit.
        const string civilId = "proj_control_line";
        var civilState = session.GrandCampaign!;
        var civilRev = session.CurrentRevision;
        var civilQuote = GrandCampaignEngine.PreviewNationalProject(civilState, civilId, allowAfter1949: false);
        if (!civilQuote.CanStart) throw new Exception($"civil audit fixture cannot start: {civilQuote.RejectionReason}");
        Button CivilStartButton() => grandView.FindChildren("Start_proj_control_line", "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree() && !b.Disabled);
        Button ConfirmButton(string text) => confirmDialog.FindChildren("*", "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree() && !b.Disabled && b.Text == text);

        CivilStartButton().EmitSignal(BaseButton.SignalName.Pressed);
        if (!confirmDialog.Visible || !ReferenceEquals(civilState, session.GrandCampaign) || session.CurrentRevision != civilRev)
            throw new Exception("civil quote incorrectly spent or failed to open");
        var quoteLabels = string.Join("\n", confirmDialog.FindChildren("*", "Label", true, false)
            .OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text));
        if (!quoteLabels.Contains($"{civilQuote.Before.Goods:N0} → {civilQuote.After!.Goods:N0}") ||
            !quoteLabels.Contains($"{civilQuote.Before.Treasury:N0} → {civilQuote.After.Treasury:N0}") ||
            !quoteLabels.Contains($"{civilQuote.Before.ControlUnits:N0} → {civilQuote.After.ControlUnits:N0}") ||
            !quoteLabels.Contains($"{civilQuote.ExpectedCompletionDate:yyyy-MM-dd}"))
            throw new Exception("civil confirmation text disagrees with engine quote");
        await CheckScreen("ConfirmCivilProject", confirmDialog);
        ConfirmButton("取消 (Esc)").EmitSignal(BaseButton.SignalName.Pressed);
        if (confirmDialog.Visible || !ReferenceEquals(civilState, session.GrandCampaign) || session.CurrentRevision != civilRev)
            throw new Exception("civil quote cancellation altered state");
        CivilStartButton().EmitSignal(BaseButton.SignalName.Pressed);
        var other = session.StartNationalProject("proj_urban_grid", "audit");
        if (other.Status != ReceiptStatus.Accepted) throw new Exception($"civil stale fixture failed: {other.Message}");
        var changedCivil = session.GrandCampaign;
        ConfirmButton("确认拨付并开工").EmitSignal(BaseButton.SignalName.Pressed);
        if (!ReferenceEquals(changedCivil, session.GrandCampaign) ||
            !lastFeedback.Contains("报价已失效", StringComparison.Ordinal))
            throw new Exception("stale civil quote was not refused");
        await SettleLayout();
        var freshCivilQuote = GrandCampaignEngine.PreviewNationalProject(session.GrandCampaign!, civilId, allowAfter1949: false);
        CivilStartButton().EmitSignal(BaseButton.SignalName.Pressed);
        ConfirmButton("确认拨付并开工").EmitSignal(BaseButton.SignalName.Pressed);
        if (session.GrandCampaign is not { } startedCivil || !startedCivil.IsProjectActive(civilId) ||
            NationalProjectBalances.From(startedCivil) != freshCivilQuote.After)
            throw new Exception("civil confirmation did not apply quoted debit");
        GD.Print("AUDIT_CIVIL_PROJECT_CONFIRM_OK");
        CloseAll();

        // 7. Playtest Guide, DateJump, Search, EventModal, Epilogue, GrandEpilogue, WorldWarReport
        playtestGuideView.Visible = true; Refresh(); await CheckScreen("PlaytestGuide_WholeScreen");
        playtestGuideView.Visible = false;
        RebuildDateJumpPopover(); dateJumpPanel.Visible = true; await CheckScreen("DateJump", dateJumpPanel);
        dateJumpPanel.Visible = false;
        OpenSearch(); await CheckScreen("SearchOverlay", searchOverlay);
        searchOverlay.Close();

        Restart(0);
        if (ScenarioEvents.GetPendingDecision(session) is { } ev)
        {
            OpenTelegram(ev); await CheckScreen("EventModal", eventModal);
            eventModal.HideModal();
        }
        var beforeTelegram = session;
        session = new CampaignSession(scenario, scenario.Select("rail-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(60);
        var originalChoices = DispatchState();
        OpenTelegram(ScenarioEvents.GetPendingDecision(session)!, instantReveal: true);
        await CheckScreen("Event_SowingReply", eventModal);
        var sowingEvent = eventModal.CurrentEvent!;
        var sowingChoice = eventModal.FindChildren("TelegramPreview", "Label", true, false).OfType<Label>().Single();
        ClickButton(TelegramControl("TelegramOption1"));
        if (!sowingChoice.Text.Contains("播种 1,000 份") || !sowingChoice.Text.Contains("春耕扣分 4.00"))
            throw new Exception($"half sowing reply {sowingChoice.Text}");
        ClickButton(TelegramControl("TelegramOption0"));
        if (!sowingChoice.Text.Contains("首缺 D61") || !sowingEvent.Options[0].Summary.Contains("当日交通缺油 66") ||
            !sowingChoice.Text.Contains("播种 2,000 份") || DispatchState() != originalChoices)
            throw new Exception($"full sowing reply {sowingChoice.Text}");
        ClickButton(TelegramControl("TelegramConfirm"));
        OnEventOptionConfirmed(sowingEvent, sowingEvent.Options[0]);
        if (session.World.Day != 61 || session.World.TotalFuelGap != 66 || session.CommandLog.Count != 1 ||
            session.World.Sowing?.Reserved != 2000) throw new Exception("double or stale sowing reply");
        GD.Print("AUDIT_SOWING_REPLY_OK D61=66 full=2000 half=1000 halfPenalty=4.00 signed=1");
        session = new CampaignSession(scenario, scenario.Select("rail-escort"));
        session.EnsureWorldMap(worldAtlas);
        session.StepTo(61);
        var beforeReply = DispatchState();
        OpenTelegram(ScenarioEvents.GetPendingDecision(session)!, instantReveal: true);
        await CheckScreen("Event_ShortageReply", eventModal);
        Button TelegramControl(string name) => eventModal.FindChildren(name, "Button", true, false)
            .OfType<Button>().Single(b => b.IsVisibleInTree());
        var previewText = eventModal.FindChildren("TelegramPreview", "Label", true, false).OfType<Label>().Single();
        ClickButton(TelegramControl("TelegramOption1"));
        if (!previewText.Text.Contains("春耕 100%")) throw new Exception("hold preview");
        ClickButton(TelegramControl("TelegramOption0"));
        var reviewed = eventModal.CurrentEvent!;
        if (!previewText.Text.Contains("春耕 75%") || !reviewed.Options[0].Summary.Contains("AG-01 待发 1,000 → 500") ||
            DispatchState() != beforeReply)
            throw new Exception($"release preview {previewText.Text}");
        ClickButton(TelegramControl("TelegramConfirm"));
        OnEventOptionConfirmed(reviewed, reviewed.Options[0]);
        if (session.CommandLog.Count != 1 || session.World.TotalFuelGap != 66 || session.World.Day != 61 ||
            session.World.Stocks.Single(r => r.Id == "S").Held != 500 || !session.IsEventIdResolved(reviewed.Id))
            throw new Exception("release changed past settlement or applied twice");
        if (session.World.PendingFreight.Single(f => f.Order == "AG-01").Left != 500)
            throw new Exception("released order retained its original quantity");
        GD.Print("AUDIT_FREIGHT_RELEASE_OK AG-01=1000->500 portHeld=500");
        GD.Print("AUDIT_SHORTAGE_REPLY_OK D61=66 release=500 sow=100->75 committed=1");
        var parentReply = session;
        var signedLater = new GovernanceDirective(City: new CityPolicy(Budget: 12000));
        session.Submit(CommandEnvelope.GovernanceOrder(session.NextRequestId(), signedLater), session.CurrentRevision);
        session = session.ForkBranch(22, "回溯保供", 60);
        if (session.GovernanceDirective.EffectiveCity.Budget != 30000) throw new Exception("future policy in branch");
        session.Step();
        OpenTelegram(ScenarioEvents.GetPendingDecision(session)!, instantReveal: true);
        await CheckScreen("Event_ReplayedShortage", eventModal);
        ClickButton(TelegramControl("TelegramOption1"));
        ClickButton(TelegramControl("TelegramConfirm"));
        if (!session.IsEventIdResolved(reviewed.Id) || session.World.Stocks.Single(r => r.Id == "S").Held != 1000 ||
            parentReply.World.Stocks.Single(r => r.Id == "S").Held != 500 ||
            parentReply.GovernanceDirective.EffectiveCity.Budget != 12000) throw new Exception("fork edited parent");
        GD.Print("AUDIT_CIVIL_BRANCH_OK D60=30000 D61=unread parent=500 child=1000");
        PrepareSupplyCouncil();
        await CheckScreen("Event_SupplyCouncil", eventModal);
        var meeting = eventModal.CurrentEvent!;
        var meetingRevision = session.CurrentRevision;
        if (meeting.Id != "evt_supply_council_6" || !meeting.Body.Contains("60.00 → 57.00") ||
            !meeting.Body.Contains("民用缺 80 电")) throw new Exception(meeting.Body);
        ClickButton(TelegramControl("TelegramConfirm"));
        await WaitForDispatch();
        if (session.CurrentRevision != meetingRevision || session.World.Satisfaction != 57m ||
            !session.IsEventIdResolved(meeting.Id) || ScenarioEvents.GetPendingDecision(session)?.Id != "evt_visit" ||
            !fcPower.Visible || activeForecast?.PowerTrial?.Rail.Supply != 0)
            throw new Exception("council modified time, score, power or scheduled decision");
        GD.Print("AUDIT_SUPPLY_COUNCIL_OK D5=60 D6=57 D7=visit power=0 paused=true");
        SetDrawer(DrawerMode.None);
        session = beforeTelegram;
        session.StepTo(90);
        epilogueView.Open(ScenarioEvents.BuildEpilogue(session), session);
        await CheckScreen("Epilogue", epilogueView);
        epilogueView.Visible = false;
        var recapSource = session;
        PrepareSupplyRecap();
        await CheckScreen("Epilogue_AfterReload", epilogueView);
        var supplied = epilogueView.FindChildren("SeasonSupplyDays", "Label", true, false).OfType<Label>().Single().Text;
        if (supplied != "89 / 90 天" || epilogueView.CurrentReport is not { RecommendedRetryDay: 6 } review ||
            !review.Headline.Contains("民电")) throw new Exception($"wrong partial outage after reload {supplied}");
        GD.Print("AUDIT_SEASON_SUPPLY_OK supplied=89/90 power=D10 retry=D6");
        epilogueView.Visible = false;
        session = new CampaignSession(scenario, scenario.Select("grain-first"));
        session.StepTo(90);
        session = CampaignSession.FromSessionSnapshot(scenario, session.CaptureSessionSnapshot(), session.PackOrder);
        var trainReview = ScenarioEvents.BuildEpilogue(session);
        epilogueView.Open(trainReview, session);
        await CheckScreen("Epilogue_SowingLedger", epilogueView);
        var traceLabel = epilogueView.FindChildren("ChronicleLedger", "Label", true, false).OfType<Label>().Single();
        if (!traceLabel.Text.StartsWith("D61") || !traceLabel.Text.Contains("D66")) throw new Exception(traceLabel.Text);
        foreach (var category in new[] { "民生", "调度" })
        {
            int rowIndex = Array.FindIndex(trainReview.Chronicle, e => e.Category == category && e.Day >= 61);
            var row = epilogueView.FindChildren($"Chronicle{rowIndex}", "Button", true, false).OfType<Button>().Single();
            row.GetParent().GetParent<ScrollContainer>().EnsureControlVisible(row);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            ClickButton(row);
            if (!traceLabel.Text.StartsWith(category == "民生" ? "D65" : "D61") || !traceLabel.Text.Contains("D66"))
                throw new Exception(traceLabel.Text);
        }
        GD.Print("AUDIT_SOWING_TRACE_OK D61 -> D65 -> D61 available=D66");
        var originalArchive = saveDir;
        try
        {
            PrepareBranchReview();
            await SettleLayout();
            var compare = epilogueView.FindChildren("CompareParent", "Button", true, false).OfType<Button>().Single();
            var state = DispatchState();
            ClickButton(compare);
            await CheckScreen("Epilogue_Parent", epilogueView);
            Label Cell(int i, int j) => epilogueView.FindChildren($"SeasonCompare{i}_{j}", "Label", true, false).OfType<Label>().Single();
            if (!Cell(0, 0).IsVisibleInTree() || Cell(0, 0).Text != "D60 分支" || Cell(3, 1).Text != "50%" ||
                Cell(3, 2).Text != "100%" || Cell(3, 3).Text != "+50 个百分点" || Cell(5, 3).Text != "+4.00")
                throw new Exception("parent comparison does not match the two settlements");
            ClickButton(compare);
            if (Cell(0, 0).IsVisibleInTree() || DispatchState() != state || SaveStore.ListSaves(saveDir).Length != 2)
                throw new Exception("parent comparison altered branch or archive");
            GD.Print("AUDIT_EPILOGUE_BRANCH_OK checkpoint=60 sowing=50/100 satisfaction=+4.00 unchanged=true");
        }
        finally { saveDir = originalArchive; }
        epilogueView.Visible = false;
        session = new CampaignSession(scenario, scenario.Select("rail-escort"));
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap);
        session = CampaignSession.FromSessionSnapshot(scenario, session.CaptureSessionSnapshot(), session.PackOrder);
        var supplyReview = NarrativeLore.BuildGrandEpilogue(session);
        grandEpilogueModal.Open(supplyReview);
        await CheckScreen("GrandEpilogue_Supply", grandEpilogueModal);
        string total = grandEpilogueModal.FindChildren("GrandSupplyDays", "Label", true, false).OfType<Label>().Single().Text;
        if (!total.EndsWith("30 日") || !supplyReview.Chapters[1].Contains("续局缺油 0 日"))
            throw new Exception($"season carryover {total}");
        var chaptersScroll = grandEpilogueModal.FindChildren("GrandChapters", "ScrollContainer", true, false)
            .OfType<ScrollContainer>().Single();
        grandEpilogueModal.Open(supplyReview with { Chapters = Enumerable.Repeat(supplyReview.Chapters[0], 15).ToArray() });
        await SettleLayout();
        chaptersScroll.ScrollVertical = 200;
        if (chaptersScroll.ScrollVertical == 0) throw new Exception("long epilogue cannot be read");
        GD.Print("AUDIT_GRAND_SUPPLY_OK season=30 later=0 total=30 reload=true scroll=true");
        grandEpilogueModal.Visible = false;
        session = recapSource;

        session.EnterGrandCampaignMode(eastAsiaMap);
        session.AdvanceGrandCampaignDays(eastAsiaMap, 5200, false);
        grandEpilogueModal.Open(NarrativeLore.BuildGrandEpilogue(session));
        await CheckScreen("GrandEpilogue", grandEpilogueModal);
        if (chaptersScroll.ScrollVertical != 0) throw new Exception("next epilogue did not reset");
        grandEpilogueModal.Visible = false;

        Restart(0);
        var wm = session.EnsureWorldMap(worldAtlas);
        deploymentView.Open(wm, "CHN_EAST");
        await CheckScreen("DeploymentView", deploymentView);
        deploymentView.Close();
        var (_, wr) = session.ApplyWorldMapAction(worldAtlas, "declare_war", "JPN", "JPN_KOR");
        worldWarReportModal.OpenWarDeclaration(worldAtlas, session.WorldMap!, "JPN", "JPN_KOR", wr);
        await CheckScreen("WorldWarReport", worldWarReportModal);
        worldWarReportModal.HideModal();

        GD.Print($"AUDIT_FRAME {Engine.GetProcessFrames()}");
        GD.Print($"AUDIT_SUMMARY checked={totalChecked} blocked={totalBlocked} tiny={totalZeroSize} overlaps={totalOverlaps}");
        GetTree().Quit(totalBlocked + totalZeroSize + totalOverlaps > 0 ? 1 : 0);
    }
}
