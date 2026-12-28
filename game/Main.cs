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

/// <summary>
/// Integrated grand strategy client (M1+M2 core + redesigned cartographic UI/UX).
/// Simulation logic remains strictly inside Tide.Sim with zero Godot dependency.
/// </summary>
public partial class Main : Control
{
    private enum DrawerMode { None, Dispatch, Cabinet, Inbox, Diplomacy, Military, Governance, Vision, Theater, Grand, Archive, Presets, Mods }
    private enum DispatchSheetTab { Comparison, Timetable, Power }

    private readonly double[] seconds = [8, 4, 2, 1, .25];
    private Scenario baseScenario = null!;
    private TheaterTopology eastAsiaMap = null!;
    private WorldAtlas worldAtlas = null!;
    private CompiledContent compiledContent = null!;
    private Scenario scenario => compiledContent.Scenario;
    private string[] activeModDirs = [];
    private string userModsDir = "";
    private CampaignSession session = null!;
    private Campaign Sim => session.World;

    private Texture2D relief = null!, terrain = null!, train = null!, portArt = null!;
    private ImageTexture[] cabinetPortraits = [];
    private Font font = null!;

    private MapCanvas mapCanvas = null!;
    private WorldMapCanvas worldMapCanvas = null!;
    private TooltipCard tooltip = null!;
    private Panel satisfactionPill = null!;
    private int watchingKpi = -1;
    private readonly List<Panel> stockPills = [];
    private ActionFeedbackHub actionFeedback = null!;
    private AudioManager audioManager = null!;
    private UserSettings userSettings = new();
    private string settingsPath = "";
    private NationEmblemBanner nationEmblemBanner = null!;
    private MainMenuView mainMenuView = null!;
    private TutorialOverlay tutorialOverlay = null!;

    private bool worldMapMode;
    private string selectedWorldRegion = "CHN_EAST";
    private WorldMapLens worldMapLens = WorldMapLens.Political;
    private Button worldMapPillBtn = null!;
    private Button visionPillBtn = null!;
    private Button theaterPillBtn = null!;
    private Button grandQuickBtn = null!;
    private Button menuQuickBtn = null!;
    private PauseSystemModal pauseSystemModal = null!;
    private ConfirmDialog confirmDialog = null!;
    private FormationDeploymentView deploymentView = null!;
    private RegionBuildModal regionBuildModal = null!;
    private NationalPolicyModal policyModal = null!;
    private TradeDesk tradeDesk = null!;
    private Button policyPillBtn = null!;
    private WorldOrders worldActionPanel = null!;
    private Button objective = null!;
    private bool tutorialFromMenu;
    private CabinetView cabinetView = null!;
    private NewsInboxView newsInboxView = null!;
    private DiplomacyView diplomacyView = null!;
    private MilitaryView militaryView = null!;
    private GovernanceView governanceView = null!;
    private CivilFacilityPreviewView civilFacilityPreview = null!;
    private CivilEconomyOverviewView civilEconomyOverview = null!;
    private CivilInvestmentPlanningView civilInvestmentPlanning = null!;
    private CivilInvestmentOpportunityView civilInvestmentOpportunity = null!;
    private VisionArchiveView visionView = null!;
    private TheaterMapView theaterView = null!;
    private GrandCampaignView grandView = null!;
    private ModManagerView modManagerView = null!;
    private PlaytestGuideView playtestGuideView = null!;
    private FeedbackOverlay feedbackOverlay = null!;
    private ObjectiveHudWidget objectiveHud = null!;
    private BureauNavBar bureauNavBar = null!;
    private ColorRect bureauBackdrop = null!;
    private PrologueView prologueView = null!;
    private GrandEpilogueModal grandEpilogueModal = null!;
    private int lastDeltaDay = -1, lastFuelSnap, lastGrainSnap, lastGoodsSnap;
    private decimal lastSatSnap;
    private double lastStepMs;
    private EventModal eventModal = null!;
    private readonly Queue<Action> worldReports = new();
    private WorldWarReportModal worldWarReportModal = null!;
    private EpilogueView epilogueView = null!;
    private SearchOverlay searchOverlay = null!;
    private Panel dateJumpPanel = null!;
    private Panel contextMenu = null!;
    private readonly List<Button> contextBtns = [];
    private Button telegramRailBtn = null!;
    private Panel telegramUnreadDot = null!;
    private bool interactiveEvents = true;

    // Top bar
    private readonly List<Label> kpiNames = [];
    private static readonly string[] SeasonKpis = ["仓内粮食", "港口燃油", "电力余量", "工业开工", "民生满意度"];
    private static readonly string[] GrandKpis = ["全国粮食", "全国燃油", "控制件", "工业品", "民生满意度"];
    private readonly List<Label> kpiValues = [];
    private readonly List<Label> kpiDeltas = [];
    private Control fuelMiniBar = null!;
    private Label dateLabel = null!, phaseBadge = null!;
    private Button playBtn = null!, stepBtn = null!, dateBtn = null!;
    private readonly List<Button> speedBtns = [];
    private IconGlyph playGlyph = null!;

    // Milestone alert strip
    private Control milestoneStrip = null!;
    private readonly List<(int Day, string ShortName, Button Btn, Label Sub)> milestonePills = [];

    // Left rail
    private readonly Dictionary<DrawerMode, Button> railBtns = new();

    // Right inspector (dual-mode: Node Inspector / Route Inspector)
    private Panel inspectorPanel = null!;
    private Button inspectorToggle = null!;
    private bool inspectorOpen = true;
    private Label inspKicker = null!, inspTitle = null!, inspSub = null!, inspBarLabel = null!, inspHint = null!;
    private TextureRect inspArt = null!;
    private Control inspBar = null!;
    private readonly List<Label> inspRowLabels = [];
    private readonly List<Label> inspValues = [];
    private Button inspActionBtn = null!, inspSecondaryBtn = null!;

    // Bottom floating dock
    private CirclePortrait toastPortrait = null!;
    private Label toastName = null!, toastTag = null!, toastText = null!;
    private readonly Dictionary<MapLens, Button> lensBtns = new();
    private Label zoomLabel = null!, tickerText = null!, dayCounter = null!, statusChips = null!, branchTag = null!;
    private Control timelineBar = null!;
    private Button finishBtn = null!;

    // Dispatch & Forecast workbench
    private Control dispatchPanel = null!;
    private Button btnPort = null!, btnRail = null!, btnSmall = null!;
    private Button btnEscortOn = null!, btnEscortOff = null!;
    private Button btnDirect = null!, btnViaF = null!, btnGrain0 = null!, btnGrain1k = null!;
    private Button btnRes0 = null!, btnRes1k = null!, btnRes2k = null!;
    private Button btnPowRail = null!, btnPowFac = null!, btnReliefOff = null!, btnReliefOn = null!;
    private Button btnShipFuel = null!, btnCancelShip = null!;
    private Button btnH7 = null!, btnH30 = null!, btnH90 = null!;
    private Button btnTabCompare = null!, btnTabTimetable = null!;
    private Button btnCommit = null!, btnDiscard = null!;
    private Label dispRevision = null!, dispQueueInfo = null!, dispFeedback = null!;
    private Label fcHeader = null!, fcFirstDiff = null!;
    private Button fcReserveTrial = null!;
    private ForecastBarsView fcBars = null!;
    private TimetableView fcTimetable = null!;
    private PowerPriorityView fcPower = null!;
    private Button btnTabPower = null!;
    private DispatchSheetTab sheetTab = DispatchSheetTab.Comparison;

    // Archive & Branch drawer
    private Control archivePanel = null!;
    private Label archBranch = null!, archFeedback = null!;
    private LineEdit archiveSaveNameInput = null!;
    private VBoxContainer archiveSavesBox = null!;
    private string? pendingArchiveDeletePath;
    private Button btnForkPrev = null!;
    private readonly List<Button> checkpointBtns = [];
    private Control checkpointContainer = null!;
    private SaveEntry[] listedSaves = [];

    // Scenario Presets popover
    private Control presetPanel = null!;
    private readonly List<Button> presetBtns = [];

    // State
    private DrawerMode drawer = DrawerMode.None;
    private MapLens lens = MapLens.Overview;
    private bool playing;
    private string selected = "S";
    private string? selectedRoute;
    private int speed = 3, planIndex;
    private double elapsed;
    private long nextBranchId = 2;

    // Draft + async forecast
    private string draftContract = "port";
    private bool draftEscort = true;
    private int? draftReserve;
    private bool draftViaFactory;
    private int draftExtraGrain;
    private bool draftAllowRelief;
    private bool draftFactoryFirst;
    private int forecastHorizon = 90;
    private long forecastToken;
    private CancellationTokenSource? forecastCts;
    private CampaignSession? forecastSource;
    private ForecastRequest? forecastRequest;
    private ForecastComparison? activeForecast;
    private bool forecastPending;
    private string lastFeedback = "";
    private bool feedbackIsAlert;
    private string saveDir = "";

    private static byte[] ResourceBytes(string name)
    {
        using var stream = typeof(Main).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException(name);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static Texture2D Texture(string name)
    {
        using var img = new Image();
        if (img.LoadPngFromBuffer(ResourceBytes(name)) != Error.Ok) throw new InvalidDataException(name);
        return ImageTexture.CreateFromImage(img);
    }

    public override void _Ready()
    {
        try
        {
            baseScenario = Scenario.Load(System.Text.Encoding.UTF8.GetString(ResourceBytes("scenario.json")));
            eastAsiaMap = TheaterTopology.Load(System.Text.Encoding.UTF8.GetString(ResourceBytes("east_asia_1936.json")));
            worldAtlas = WorldAtlas.Default;
            compiledContent = PackCompiler.BaseOnly(baseScenario);
            terrain = Texture("terrain.png");
            train = Texture("train.png");
            using (var cabImg = new Image())
            {
                if (cabImg.LoadPngFromBuffer(ResourceBytes("cabinet.png")) != Error.Ok)
                    throw new InvalidDataException("cabinet.png");
                cabinetPortraits = ThemeTokens.SliceCabinetPortraits(cabImg);
            }
            using (var img = new Image())
            {
                if (img.LoadJpgFromBuffer(ResourceBytes("relief.jpg")) != Error.Ok)
                    throw new InvalidDataException("relief.jpg");
                img.GenerateMipmaps();
                relief = ImageTexture.CreateFromImage(img);
            }
            portArt = Texture("port.png");
            font = new FontVariation
            {
                BaseFont = new FontFile { Data = ResourceBytes("NotoSansSC.ttf"), AllowSystemFallback = false },
                VariationOpentype = new Godot.Collections.Dictionary { [0x77676874] = 510 }
            };
            saveDir = ProjectSettings.GlobalizePath("user://saves");
            Directory.CreateDirectory(saveDir);
            settingsPath = ProjectSettings.GlobalizePath("user://settings.json");
            userSettings = UserSettings.Load(settingsPath);
            userModsDir = ProjectSettings.GlobalizePath("user://mods");
            EnsureBundledReliefPack();

            BuildScene();
            Restart(0);

            var args = OS.GetCmdlineUserArgs();
            if (args.Any(a => a.StartsWith("--capture", StringComparison.Ordinal))) worldMapMode = false;
            if (args.Contains("--smoke")) Smoke();
            else if (args.Contains("--audit-ui")) AuditUiButtons();
            else if (!TryStartCapture(args)) OpenMainMenu(inGamePauseMode: false);
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            GetTree().Quit(1);
        }
    }

    public override void _ExitTree()
    {
        ThemeTokens.AnyButtonPressed -= OnAnyButtonPressed;
        forecastCts?.Cancel();
        forecastCts?.Dispose();
    }

    private void OnAnyButtonPressed(Button _)
    {
        audioManager?.Play(SfxKind.Click);
    }

    private void ApplyUserSettings(UserSettings next, bool save = true)
    {
        userSettings = next;
        if (save && !string.IsNullOrEmpty(settingsPath)) next.Save(settingsPath);
        audioManager?.ApplySettings(next);
        if (actionFeedback != null) actionFeedback.SoundEnabled = false; // routed to AudioManager multi-track engine
        if (worldMapCanvas != null) worldMapCanvas.AnimationsEnabled = next.MapAnimations;
        if (mapCanvas != null) mapCanvas.AnimationsEnabled = next.MapAnimations;
        mainMenuView?.SyncSettings(next);
        if (!DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase))
        {
            DisplayServer.WindowSetMode(next.Fullscreen
                ? DisplayServer.WindowMode.Fullscreen
                : DisplayServer.WindowMode.Windowed);
        }
    }

    private void BuildScene()
    {
        // Layer 0: Living Cartographic Map Canvas
        mapCanvas = new MapCanvas(scenario, terrain, font);
        mapCanvas.NodeSelected += id => { selected = id; selectedRoute = null; inspectorOpen = true; HidePopovers(); Refresh(); };
        mapCanvas.RouteSelected += routeId => { selectedRoute = routeId; inspectorOpen = true; HidePopovers(); Refresh(); };
        mapCanvas.ContextMenuRequested += OpenContextMenu;
        mapCanvas.HoverTooltipChanged += (content, pos) =>
        {
            if (content == null) tooltip.HideCard();
            else tooltip.ShowAt(content, pos);
        };
        AddChild(mapCanvas);

        // Layer 0B: 1936 Global Political & Warfare World Map Canvas (toggle via Tab / 世界政区图)
        worldMapCanvas = new WorldMapCanvas(worldAtlas, font, relief);
        worldMapCanvas.RegionSelected += regionId =>
        {
            selectedWorldRegion = regionId;
            inspectorOpen = true;
            HidePopovers();
            tooltip.HideCard();
            Refresh();
        };
        worldMapCanvas.ContextMenuRequested += OpenWorldContextMenu;
        worldMapCanvas.HoverTooltipChanged += (content, pos) =>
        {
            if (content == null) tooltip.HideCard();
            else tooltip.ShowAt(content, pos);
        };
        AddChild(worldMapCanvas);

        // Layer 1: Milestone Strip & Mission Card (dimmed behind wide bureaus/cabinet overlays)
        BuildMilestoneStrip();

        objectiveHud = new ObjectiveHudWidget(font);
        objectiveHud.AlertClicked += OnObjectiveAlertClicked;
        AddChild(objectiveHud);

        // Layer 1b: Subtle dimmed backdrop behind wide S6/S7/Cabinet/Guide overlays.
        // Placed BEFORE TopBar/LeftRail/BottomDock and all Layer 2/3 panels so Godot 4 hit-testing
        // matches ZIndex (28 < 30 < 34–90): keeps map dimmed while keeping HUD chrome & drawers clickable!
        bureauBackdrop = new ColorRect
        {
            Position = Vector2.Zero,
            Size = new(1600, 900),
            Color = new Color("03121696"),
            Visible = false,
            ZIndex = 28,
            MouseFilter = MouseFilterEnum.Stop
        };
        AddChild(bureauBackdrop);

        // Layer 1c: Persistent Interactive HUD Chrome (ZIndex 30 — stays bright & clickable with bureaus open)
        BuildTopBar();
        BuildLeftRail();
        BuildRightInspector();
        BuildBottomDock();

        // Layer 2: Workbenches & Drawers (ZIndex 34–35)
        BuildDispatchWorkbench();
        cabinetView = new CabinetView(font, cabinetPortraits);
        cabinetView.OpenDispatchRequested += () => SetDrawer(DrawerMode.Dispatch);
        cabinetView.OpenTimetableRequested += () => { sheetTab = DispatchSheetTab.Timetable; SetDrawer(DrawerMode.Dispatch); };
        cabinetView.OpenInboxRequested += () => SetDrawer(DrawerMode.Inbox);
        cabinetView.ProposalEnactRequested += OnCouncilProposalEnact;
        cabinetView.CloseRequested += () => SetDrawer(DrawerMode.None);
        AddChild(cabinetView);

        newsInboxView = new NewsInboxView(font);
        newsInboxView.OpenEventRequested += ev => { SetDrawer(DrawerMode.None); OpenTelegram(ev); Refresh(); };
        newsInboxView.OpenEpilogueRequested += () => { SetDrawer(DrawerMode.None); epilogueView.Open(ScenarioEvents.BuildEpilogue(session), session); };
        newsInboxView.ForkCheckpointRequested += (cpDay, lbl) => ConfirmForkCheckpoint(cpDay, lbl, () => SetDrawer(DrawerMode.None));
        newsInboxView.CloseRequested += () => SetDrawer(DrawerMode.None);
        AddChild(newsInboxView);

        diplomacyView = new DiplomacyView(font, cabinetPortraits[2]);
        diplomacyView.ScheduleDisclosureRequested += OnScheduleDisclosure;
        diplomacyView.CancelDisclosureRequested += OnCancelDisclosure;
        diplomacyView.CloseRequested += () => SetDrawer(DrawerMode.None);
        AddChild(diplomacyView);

        militaryView = new MilitaryView(font, cabinetPortraits[3]);
        militaryView.DirectiveCommitted += OnMilitaryDirectiveCommitted;
        militaryView.FormationRedeployRequested += id =>
        {
            playing = false;
            HidePopovers();
            deploymentView.OpenForUnit(session.EnsureWorldMap(worldAtlas), id);
        };
        militaryView.CloseRequested += () => SetDrawer(DrawerMode.None);
        AddChild(militaryView);

        governanceView = new GovernanceView(font, cabinetPortraits[1], cabinetPortraits[4], eastAsiaMap, worldAtlas, () => session);
        governanceView.DirectiveCommitted += OnGovernanceDirectiveCommitted;
        governanceView.BankReceiptRequested += ShowBankReceipt;
        governanceView.CivilFacilityPreviewRequested += OpenCivilFacilityPreview;
        governanceView.CivilEconomyOverviewRequested += OpenCivilEconomyOverview;
        governanceView.CloseRequested += () => SetDrawer(DrawerMode.None);
        AddChild(governanceView);

        visionView = new VisionArchiveView(font, cabinetPortraits[5], cabinetPortraits[0]);
        visionView.StrategyCommitted += OnStrategyCommitted;
        visionView.CloseRequested += () => SetDrawer(DrawerMode.None);
        AddChild(visionView);

        theaterView = new TheaterMapView(font, eastAsiaMap, terrain, cabinetPortraits[3], cabinetPortraits[1]);
        theaterView.TheaterCommitted += OnTheaterCommitted;
        theaterView.CloseRequested += () => SetDrawer(DrawerMode.None);
        AddChild(theaterView);

        grandView = new GrandCampaignView(font, eastAsiaMap, cabinetPortraits);
        grandView.AdvanceRequested += OnGrandAdvance;
        grandView.DecisionChosen += OnGrandDecisionChosen;
        grandView.ProjectStartRequested += OnGrandProjectStart;
        grandView.UrbanTimingRequested += (source, revision) =>
        {
            if (drawer != DrawerMode.Grand || source != session || session.CurrentRevision != revision ||
                session.GrandCampaign is not { Active: true, PendingDecision: null } state ||
                !GovernanceForecast.BuildingUrbanGrid(state)) return;
            SetDrawer(DrawerMode.Governance);
            governanceView.PreviewUrbanTiming();
        };
        grandView.OpenGrandEpilogueRequested += () =>
        {
            if (session.GrandCampaign is { Active: true })
            {
                audioManager?.Play(SfxKind.Victory);
                grandEpilogueModal.Open(NarrativeLore.BuildGrandEpilogue(session));
            }
        };
        grandView.EnableSandboxRequested += OnGrandEnableSandbox;
        grandView.SaveRequested += QuickSave;
        grandView.CloseRequested += () => SetDrawer(DrawerMode.None);
        AddChild(grandView);

        modManagerView = new ModManagerView(font, baseScenario);
        modManagerView.ApplyRequested += ApplyCompiledMods;
        modManagerView.CloseRequested += () => SetDrawer(DrawerMode.None);
        AddChild(modManagerView);
        BuildArchiveDrawer();
        BuildPresetsPopover();

        // Layer 2b: Unified 6-Bureau top navigation bar (ZIndex 40, above all bureau panels)
        bureauNavBar = new BureauNavBar(font);
        bureauNavBar.BureauSelected += NavigateFromGuide;
        bureauNavBar.CloseAllRequested += () => SetDrawer(DrawerMode.None);
        AddChild(bureauNavBar);

        // Layer 2c: Popovers, Guide & Search (ZIndex 45–50)
        BuildDateJumpPopover();
        BuildContextMenu();

        playtestGuideView = new PlaytestGuideView(font, cabinetPortraits);
        playtestGuideView.NavigateRequested += NavigateFromGuide;
        playtestGuideView.CloseRequested += () => { playtestGuideView.Visible = false; Refresh(); };
        AddChild(playtestGuideView);

        searchOverlay = new SearchOverlay(font);
        AddChild(searchOverlay);

        // Layer 3: Modals (ZIndex 55–67)
        eventModal = new EventModal(font, portArt, train, cabinetPortraits);
        eventModal.OptionConfirmed += OnEventOptionConfirmed;
        eventModal.Deferred += ev => SetFeedback($"已暂缓回复《{ev.Title}》，随时可点左侧「来电」继续处理。", false);
        eventModal.OpenWorkbenchRequested += () => { sheetTab = DispatchSheetTab.Timetable; SetDrawer(DrawerMode.Dispatch); };
        AddChild(eventModal);

        epilogueView = new EpilogueView(font, cabinetPortraits);
        epilogueView.ReadParent = child => SeasonBranchReview.Read(saveDir, child);
        epilogueView.RetryBranchRequested += (cpDay, lbl) => ConfirmForkCheckpoint(cpDay, lbl);
        epilogueView.ContinueGrandCampaignRequested += OpenGrandCampaign;
        epilogueView.SaveEpilogueRequested += QuickSave;
        epilogueView.RestartRequested += () => ConfirmRestartCampaign(openFirstEventAfter: true);
        AddChild(epilogueView);

        grandEpilogueModal = new GrandEpilogueModal(font, cabinetPortraits);
        grandEpilogueModal.SaveRequested += QuickSave;
        grandEpilogueModal.EnterSandboxRequested += OnGrandEnableSandbox;
        AddChild(grandEpilogueModal);

        worldWarReportModal = new WorldWarReportModal(font);
        worldWarReportModal.FocusRegionRequested += regionId =>
        {
            worldMapMode = true;
            selectedWorldRegion = regionId;
            inspectorOpen = true;
            worldMapCanvas.FocusRegion(regionId);
            Refresh();
        };
        worldWarReportModal.Closed += ShowNextWorldReport;
        AddChild(worldWarReportModal);

        policyModal = new NationalPolicyModal(font);
        policyModal.LawRequested += OnNationalLawRequested;
        policyModal.CardRequested += OnPolicyCardRequested;
        policyModal.FocusRequested += OnNationalFocusRequested;
        AddChild(policyModal);

        regionBuildModal = new RegionBuildModal(font, worldAtlas);
        regionBuildModal.BuildRequested += OnRegionBuildStart;
        regionBuildModal.CancelBuildRequested += OnRegionBuildCancel;
        regionBuildModal.RegionSwitched += regionId =>
        {
            selectedWorldRegion = regionId;
            worldMapCanvas.FocusRegion(regionId);
            Refresh();
        };
        AddChild(regionBuildModal);
        tradeDesk = new TradeDesk(font, worldAtlas);
        tradeDesk.Confirmed += (kind, code) =>
        {
            var (_, result) = session.ApplyWorldMapAction(worldAtlas, kind, code);
            playing = false;
            audioManager?.Play(result.Success ? SfxKind.Stamp : SfxKind.Error);
            if (result.Success && worldMapMode && drawer == DrawerMode.None)
            {
                var current = result.State;
                if (current.RegionControllers.GetValueOrDefault(selectedWorldRegion) != code)
                    selectedWorldRegion = WorldMapEngine.GetControlledRegions(worldAtlas, current, code).FirstOrDefault()?.Id ?? selectedWorldRegion;
                inspectorOpen = true;
            }
            SetFeedback(result.Message, !result.Success);
            Refresh();
        };
        AddChild(tradeDesk);

        deploymentView = new FormationDeploymentView(font, worldAtlas);
        deploymentView.Confirmed += OnFormationRedeploy;
        AddChild(deploymentView);

        civilFacilityPreview = new CivilFacilityPreviewView(font);
        AddChild(civilFacilityPreview);
        civilEconomyOverview = new CivilEconomyOverviewView(font);
        civilEconomyOverview.PreviewRequested += () => { civilEconomyOverview.Close(); OpenCivilFacilityPreview(); };
        civilEconomyOverview.PlanningRequested += OpenCivilInvestmentPlanning;
        AddChild(civilEconomyOverview);
        civilInvestmentPlanning = new CivilInvestmentPlanningView(font);
        civilInvestmentPlanning.ReturnRequested += ReturnFromCivilPlanning;
        civilInvestmentPlanning.RegionRequested += regionId => { civilInvestmentPlanning.Close(); OpenRegionBuild(regionId); };
        civilInvestmentPlanning.NationalRequested += () =>
        {
            governanceView.PreserveDraftForQuote(session);
            SetDrawer(DrawerMode.Grand);
            grandView.ShowProjects();
        };
        civilInvestmentPlanning.OpportunityRequested += OpenCivilInvestmentOpportunity;
        AddChild(civilInvestmentPlanning);
        civilInvestmentOpportunity = new CivilInvestmentOpportunityView(font);
        civilInvestmentOpportunity.ReturnRequested += ReturnFromCivilOpportunity;
        civilInvestmentOpportunity.QuoteRequested += OpenComparedProjectQuote;
        AddChild(civilInvestmentOpportunity);

        // Layer 4: Non-blocking Tooltip & KPI/Vignette Feedback Layers (MouseFilter = Ignore)
        tooltip = new TooltipCard(font);
        AddChild(tooltip);

        feedbackOverlay = new FeedbackOverlay(font);
        AddChild(feedbackOverlay);

        // Layer 5: In-Game Pause System Modal, Full-screen Menus, Tutorial, ConfirmDialog & Opening Prologue
        // Ordered strictly to match ZIndex: 72 -> 75 -> 80 -> 88 -> 90
        pauseSystemModal = new PauseSystemModal(font);
        pauseSystemModal.ResumeRequested += () => { Refresh(); };
        pauseSystemModal.QuickSaveRequested += () =>
        {
            QuickSave();
            pauseSystemModal.Open(BuildCampaignStatusLine(), userSettings);
        };
        pauseSystemModal.SettingsRequested += OpenInGameSettingsPage;
        pauseSystemModal.ArchiveRequested += () => SetDrawer(DrawerMode.Archive);
        pauseSystemModal.GuideRequested += () => { playtestGuideView.Visible = true; playtestGuideView.Bind(session); Refresh(); };
        pauseSystemModal.ModsRequested += () => SetDrawer(DrawerMode.Mods);
        pauseSystemModal.TutorialRequested += () =>
        {
            tutorialFromMenu = false;
            tutorialOverlay.Start(scenario, "返回战局");
            Refresh();
        };
        pauseSystemModal.RestartRequested += () => ConfirmRestartCampaign(openFirstEventAfter: false);
        pauseSystemModal.ReturnToTitleRequested += ConfirmReturnToTitle;
        pauseSystemModal.QuitRequested += () => ConfirmQuitGame(inGame: true);
        AddChild(pauseSystemModal);

        mainMenuView = new MainMenuView(font, worldAtlas, relief, portArt, cabinetPortraits);
        mainMenuView.ResumeGameRequested += () =>
        {
            mainMenuView.Visible = false;
            actionFeedback.Push("已返回当前战局。", FeedbackTone.Info, playSound: false);
            Refresh();
        };
        mainMenuView.LoadSaveRequested += entry => ConfirmLoadSave(entry, fromTitleMenu: mainMenuView.Visible && !mainMenuView.IsPauseMode);
        mainMenuView.DeleteSaveRequested += DeleteSaveByPath;
        mainMenuView.QuickSaveNamedRequested += QuickSaveNamed;
        mainMenuView.StartNewGameRequested += StartNewGameFromMenu;
        mainMenuView.StartTutorialRequested += () =>
        {
            mainMenuView.Visible = false;
            tutorialFromMenu = true;
            tutorialOverlay.Start(scenario, "返回菜单");
        };
        mainMenuView.ReplayPrologueRequested += () =>
        {
            mainMenuView.Visible = false;
            prologueView.Open(instantReveal: false);
            Refresh();
        };
        mainMenuView.SoundToggled += enabled =>
        {
            ApplyUserSettings(userSettings with { SoundEnabled = enabled });
            actionFeedback.Push(enabled ? "已开启多轨音频与拟音反馈。" : "已静音全部音频（保留横幅提示）。", FeedbackTone.Info, playSound: false);
        };
        mainMenuView.SettingsChanged += next =>
        {
            ApplyUserSettings(next);
            audioManager?.Play(SfxKind.Click);
        };
        mainMenuView.OpenGuideRequested += () =>
        {
            mainMenuView.Visible = false;
            playtestGuideView.Visible = true;
            playtestGuideView.Bind(session);
            Refresh();
        };
        mainMenuView.OpenModsRequested += () =>
        {
            mainMenuView.Visible = false;
            SetDrawer(DrawerMode.Mods);
        };
        mainMenuView.ReturnToTitleRequested += ConfirmReturnToTitle;
        mainMenuView.QuitRequested += () => ConfirmQuitGame(inGame: !mainMenuView.Visible || mainMenuView.IsPauseMode);
        AddChild(mainMenuView);

        tutorialOverlay = new TutorialOverlay(font, worldAtlas, relief);
        tutorialOverlay.Completed += () =>
        {
            if (tutorialFromMenu) mainMenuView.Visible = true;
            tutorialFromMenu = false;
            Refresh();
        };
        AddChild(tutorialOverlay);

        confirmDialog = new ConfirmDialog(font);
        AddChild(confirmDialog);

        prologueView = new PrologueView(font, portArt, train, terrain, cabinetPortraits);
        prologueView.Finished += () =>
        {
            audioManager?.Play(SfxKind.Telegraph);
            MaybeOpenPendingEvent();
            Refresh();
        };
        AddChild(prologueView);

        audioManager = new AudioManager();
        AddChild(audioManager);

        actionFeedback = new ActionFeedbackHub(font);
        AddChild(actionFeedback);
        ApplyUserSettings(userSettings, save: false);
        ThemeTokens.AnyButtonPressed += OnAnyButtonPressed;
    }

    private void BuildTopBar()
    {
        var bar = new Panel { Position = Vector2.Zero, Size = new(1600, 62), ZIndex = 30 };
        bar.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f5"), ThemeTokens.Brass, 0, 0, 12, new(0, 3)));
        AddChild(bar);
        // Bottom brushed brass trim
        bar.AddChild(new ColorRect { Position = new(0, 60), Size = new(1600, 2), Color = ThemeTokens.Brass, MouseFilter = MouseFilterEnum.Ignore });

        // Brand crest + Search button
        var crest = new CrestWidget(ThemeTokens.Gold) { Position = new(14, 10), Size = new(42, 42) };
        bar.AddChild(crest);
        ThemeTokens.MakeLabel(bar, "潮 汐", 62, 8, 72, 30, 22, ThemeTokens.GoldBright, font);
        ThemeTokens.MakeLabel(bar, "1 9 3 6", 64, 36, 70, 18, 10, ThemeTokens.Brass, font);
        var searchBtn = ThemeTokens.MakeButton(bar, "检索", 132, 14, 46, 32, 12, font, OpenSearch);
        searchBtn.TooltipText = "检索国家、战区、节点与线路 (Ctrl/Cmd+F)";

        // 5 interactive KPI pills with breakdown hover tooltips + click-to-navigate
        (string Name, IconKind Icon, int KpiIdx)[] kpis =
        [
            ("仓内粮食", IconKind.Grain, 0),
            ("港口燃油", IconKind.Fuel, 1),
            ("电力余量", IconKind.Power, 2),
            ("工业开工", IconKind.Factory, 3),
            ("民生满意度", IconKind.People, 4)
        ];

        for (int i = 0; i < kpis.Length; i++)
        {
            var k = kpis[i];
            int x = 188 + i * 170;
            var pill = new Panel { Position = new(x, 8), Size = new(162, 45), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
            pill.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113036cc"), new Color("d7b06b38"), 5, 1));
            bar.AddChild(pill);

            var icon = new IconGlyph(k.Icon, ThemeTokens.Gold, 20) { Position = new(9, 12) };
            pill.AddChild(icon);
            kpiNames.Add(ThemeTokens.MakeLabel(pill, k.Name, 34, 2, 78, 16, 11, ThemeTokens.Dim, font));
            kpiValues.Add(ThemeTokens.MakeLabel(pill, "", 34, 15, 84, 22, 18, ThemeTokens.PaperLight, font));
            kpiDeltas.Add(ThemeTokens.MakeLabel(pill, "", 102, 2, 54, 16, 10, ThemeTokens.Mint, font, HorizontalAlignment.Right));

            if (i == 1)
            {
                fuelMiniBar = new SegmentBarWidget { Position = new(34, 40), Size = new(118, 3) };
                pill.AddChild(fuelMiniBar);
            }

            int idx = i;
            if (idx == 4) satisfactionPill = pill; else stockPills.Add(pill);
            pill.MouseEntered += () =>
            {
                watchingKpi = idx;
                pill.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("184248ee"), ThemeTokens.Brass, 5, 1));
                tooltip.ShowAt(BuildKpiTooltip(idx), pill.GlobalPosition + new Vector2(0, 44));
            };
            pill.MouseExited += () =>
            {
                if (watchingKpi == idx) watchingKpi = -1;
                pill.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113036cc"), new Color("d7b06b38"), 5, 1));
                tooltip.HideCard();
            };
            pill.GuiInput += ev =>
            {
                if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
                    OnKpiClicked(idx);
            };
        }

        // Chronometer cluster (date clickable for Date Jump popover!)
        var clockBox = new Panel { Position = new(1086, 8), Size = new(498, 45) };
        clockBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("102c31f0"), ThemeTokens.BrassLine, 6, 1));
        bar.AddChild(clockBox);

        dateBtn = new Button
        {
            Position = new(6, 4),
            Size = new(186, 37),
            Flat = true,
            TooltipText = "点击展开快捷日期跳转（跳转后自动暂停）",
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        dateBtn.Pressed += () =>
        {
            contextMenu.Visible = false;
            if (!dateJumpPanel.Visible) RebuildDateJumpPopover();
            dateJumpPanel.Visible = !dateJumpPanel.Visible;
        };
        clockBox.AddChild(dateBtn);

        dateLabel = ThemeTokens.MakeLabel(clockBox, "", 14, 7, 134, 30, 19, ThemeTokens.PaperLight, font);
        var phasePill = new Panel { Position = new(152, 12), Size = new(34, 21), MouseFilter = MouseFilterEnum.Ignore };
        phasePill.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("d7b06b29"), ThemeTokens.BrassLine, 4, 1));
        clockBox.AddChild(phasePill);
        phaseBadge = ThemeTokens.MakeLabel(phasePill, "晨", 0, 0, 34, 21, 12, ThemeTokens.GoldBright, font, HorizontalAlignment.Center);

        playBtn = ThemeTokens.MakeButton(clockBox, "   运行", 198, 6, 86, 33, 14, font, Toggle, primary: true);
        playBtn.TooltipText = "运行 / 暂停模拟计时 (空格)";
        playGlyph = new IconGlyph(IconKind.Play, ThemeTokens.Ink, 15) { Position = new(11, 9) };
        playBtn.AddChild(playGlyph);

        stepBtn = ThemeTokens.MakeButton(clockBox, "+1日", 292, 6, 54, 33, 13, font, SingleStep);
        stepBtn.TooltipText = "单步推进 1 游戏日并停在当晚 (.)";

        for (int i = 0; i < seconds.Length; i++)
        {
            int s = i;
            var sb = ThemeTokens.MakeButton(clockBox, (s + 1).ToString(), 354 + s * 27, 8, 24, 29, 12, font, () => SetSpeed(s));
            sb.TooltipText = $"流速 {s + 1} 档：每游戏日 {seconds[s]} 秒（快捷键 {s + 1}）";
            speedBtns.Add(sb);
        }
    }

    private void BuildMilestoneStrip()
    {
        var r = scenario.Rules;
        (int Day, string Label, DrawerMode Target)[] milestones =
        [
            (1, "客轮", DrawerMode.Cabinet),
            (7, "观察", DrawerMode.Cabinet),
            (r.ContractDay, "合同", DrawerMode.Dispatch),
            (r.SailDay, "护航", DrawerMode.Dispatch),
            (r.RescueDay, "救援", DrawerMode.Cabinet),
            (r.ReserveDay, "发车", DrawerMode.Dispatch),
            (r.SowDay, "播种", DrawerMode.Dispatch)
        ];

        milestoneStrip = new Control { Position = Vector2.Zero, Size = new(1600, 120), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(milestoneStrip);

        int startX = 330;
        // Subtle connecting track behind milestone pills
        milestoneStrip.AddChild(new ColorRect { Position = new(startX + 44, 86), Size = new(6 * 96, 2), Color = new Color("d7b06b44"), MouseFilter = MouseFilterEnum.Ignore });
        for (int i = 0; i < milestones.Length; i++)
        {
            var m = milestones[i];
            int pillIdx = i;
            int x = startX + i * 96;
            var btn = ThemeTokens.MakeButton(milestoneStrip, "", x, 72, 88, 30, 12, font, () =>
            {
                if (InContinuation)
                {
                    if (pillIdx == 3) SetDrawer(DrawerMode.Theater);
                    else if (pillIdx == 4) SetDrawer(DrawerMode.Military);
                    else if (pillIdx == 5) SetDrawer(DrawerMode.Diplomacy);
                    else OpenGrandCampaign();
                    return;
                }
                if (ScenarioEvents.GetPendingDecision(session) is { } pending && pending.TargetDay == m.Day)
                    OpenTelegram(pending);
                else if (m.Target == DrawerMode.Dispatch)
                    SetDrawer(DrawerMode.Dispatch);
                else
                    SetDrawer(DrawerMode.Cabinet);
            });
            var sub = ThemeTokens.MakeLabel(btn, "", 0, 0, 88, 30, 12, ThemeTokens.Foreground, font, HorizontalAlignment.Center);
            int idx = i;
            btn.MouseEntered += () =>
            {
                int left = Math.Max(0, m.Day - Sim.Day);
                tooltip.ShowAt(new TooltipContent($"关键节点：{m.Label}", $"第 {m.Day} 日 · {scenario.Start.AddDays(m.Day - 1):MM月dd日}",
                [
                    new("状态", Sim.Day >= m.Day ? "已执行" : left <= 5 ? $"紧迫（剩 {left} 日）" : $"距今 {left} 日",
                        Sim.Day >= m.Day ? ThemeTokens.Mint : left <= 5 ? ThemeTokens.Alert : ThemeTokens.Gold),
                    new("点击操作", m.Target == DrawerMode.Dispatch ? "打开调度工作台" : "打开神兽内阁", ThemeTokens.Dim)
                ], null, IconKind.Clock), btn.GlobalPosition + new Vector2(0, 30));
            };
            btn.MouseExited += () => tooltip.HideCard();
            milestonePills.Add((m.Day, m.Label, btn, sub));
        }

        // Symmetric top-strip brass pills flanking the 7 milestone pills:
        // Left: Global 1936 World Map (Tab) + East Asia 15-Zone Theater (T) | Right: Future Archive & National Vision (H)
        worldMapPillBtn = ThemeTokens.MakeButton(milestoneStrip, "世界政区 (Tab)", 100, 72, 114, 30, 12, font, ToggleWorldMap);
        worldMapPillBtn.TooltipText = "切换 1936 全球世界政区图（查看全球国界、各国军力、宣战与攻占）与长三角调度图 (Tab)";
        theaterPillBtn = ThemeTokens.MakeButton(milestoneStrip, "东亚15区 (T)", 220, 72, 98, 30, 12, font,
            () => SetDrawer(drawer == DrawerMode.Theater ? DrawerMode.None : DrawerMode.Theater));
        policyPillBtn = ThemeTokens.MakeButton(milestoneStrip, "国策法案 (P)", 1012, 72, 116, 30, 12, font, OpenNationalPolicy);
        policyPillBtn.TooltipText = "打开国家方针、动员法令、三系政策卡槽、战略国策树与时代进程 (P)";
        visionPillBtn = ThemeTokens.MakeButton(milestoneStrip, "愿景 (H)", 1134, 72, 96, 30, 12, font,
            () => SetDrawer(drawer == DrawerMode.Vision ? DrawerMode.None : DrawerMode.Vision));
        visionPillBtn.TooltipText = "打开未来档案馆与国家战略愿景 (H)";
    }

    private void BuildLeftRail()
    {
        // Streamlined 7-domain command rail (Paradox/GDD09 hierarchy) + clean utility dock
        var rail = new Panel { Position = new(14, 78), Size = new(72, 466), ZIndex = 30 };
        rail.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.InkGlass, ThemeTokens.BrassLine, 8, 1, 12));
        AddChild(rail);

        (DrawerMode Mode, string Label, IconKind Icon, string Tip)[] items =
        [
            (DrawerMode.None, "世界", IconKind.Globe, "返回 1936 全球世界政区图全景并重置视角"),
            (DrawerMode.Dispatch, "调度", IconKind.Rail, "调度工作台：燃油合同、护航、春耕运力与隔离预测 (C)"),
            (DrawerMode.Cabinet, "内阁", IconKind.Cabinet, "神兽内阁：六席晨会简报、五席正式审议与时代百科 (B)"),
            (DrawerMode.Diplomacy, "外交", IconKind.Compass, "七国外交反应与主动公开规划器 (V)"),
            (DrawerMode.Military, "军务", IconKind.Shield, "三军编队调防、多战区排班与防线推演 (G)"),
            (DrawerMode.Governance, "工民", IconKind.Factory, "180 日控制件断供与百户民生治理总控台 (N)")
        ];

        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            int slot = i >= 3 ? i + 1 : i; // reserve slot 3 for 来电 / 复盘
            int y = 8 + slot * 64;
            var btn = ThemeTokens.MakeButton(rail, "", 7, y, 58, 56, 11, font, () =>
            {
                audioManager?.Play(SfxKind.Paper);
                if (item.Mode == DrawerMode.None) ShowWorld();
                else SetDrawer(drawer == item.Mode ? DrawerMode.None : item.Mode);
            });
            btn.TooltipText = item.Tip;
            ThemeTokens.StyleGhostTab(btn, false);
            var glyph = new IconGlyph(item.Icon, ThemeTokens.Gold, 18) { Position = new(20, 7) };
            btn.AddChild(glyph);
            ThemeTokens.MakeLabel(btn, item.Label, 0, 32, 58, 18, 11, ThemeTokens.Foreground, font, HorizontalAlignment.Center);
            btn.SetMeta("glyph", glyph);
            railBtns[item.Mode] = btn;
        }

        // Slot 3: 来电 / 复盘 direct narrative button with unread alert dot
        telegramRailBtn = ThemeTokens.MakeButton(rail, "", 7, 8 + 3 * 64, 58, 56, 11, font, () =>
        {
            audioManager?.Play(SfxKind.Telegraph);
            OpenTelegramOrEpilogue();
        });
        telegramRailBtn.TooltipText = "处理待批急电、浏览本季新闻剪报与执政复盘 (E)";
        ThemeTokens.StyleGhostTab(telegramRailBtn, false);
        var tgGlyph = new IconGlyph(IconKind.Alert, ThemeTokens.Gold, 18) { Position = new(20, 7) };
        telegramRailBtn.AddChild(tgGlyph);
        ThemeTokens.MakeLabel(telegramRailBtn, "来电", 0, 32, 58, 18, 11, ThemeTokens.Foreground, font, HorizontalAlignment.Center);
        telegramRailBtn.SetMeta("glyph", tgGlyph);

        telegramUnreadDot = new Panel { Position = new(44, 6), Size = new(10, 10), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        telegramUnreadDot.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.Alert, ThemeTokens.PaperLight, 5, 1));
        telegramRailBtn.AddChild(telegramUnreadDot);

        // Compact utility rail below primary commands.
        // Low-frequency tools (Mods M, Guide F1, Audio/Display Settings, Restart) now live inside System / Settings.
        var utilRail = new Panel { Position = new(14, 554), Size = new(72, 184), ZIndex = 30 };
        utilRail.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("091c20e8"), ThemeTokens.BrassLine, 8, 1, 8));
        AddChild(utilRail);

        grandQuickBtn = ThemeTokens.MakeButton(utilRail, "规划 Y", 6, 8, 60, 38, 11, font, OpenGrandCampaign);
        grandQuickBtn.TooltipText = "打开 1936–1949 大战略、国家工程与列强危机拍板 (Y)";

        var archBtn = ThemeTokens.MakeButton(utilRail, "档案 L", 6, 52, 60, 38, 11, font,
            () => SetDrawer(drawer == DrawerMode.Archive ? DrawerMode.None : DrawerMode.Archive));
        archBtn.TooltipText = "国家存档与时间线回溯分支 (L)";
        railBtns[DrawerMode.Archive] = archBtn;

        var tradeButton = ThemeTokens.MakeButton(utilRail, "商路 R", 6, 96, 60, 38, 11, font, () => OpenTrade());
        tradeButton.TooltipText = "查看全国商路、调整易货安排和派出外交使团";
        menuQuickBtn = ThemeTokens.MakeButton(utilRail, "系统", 6, 140, 60, 36, 11, font, OpenPauseSystemModal);
        menuQuickBtn.TooltipText = "打开战局系统弹窗：设置、指南(F1)、扩展包(M)、重开或返回主菜单 (Esc)";
    }

    private static bool IsBureauDrawer(DrawerMode m) =>
        m is DrawerMode.Diplomacy or DrawerMode.Military or DrawerMode.Governance
            or DrawerMode.Theater or DrawerMode.Vision or DrawerMode.Grand;

    private static string BureauKeyFor(DrawerMode m) => m switch
    {
        DrawerMode.Diplomacy => "diplomacy",
        DrawerMode.Military => "military",
        DrawerMode.Governance => "governance",
        DrawerMode.Theater => "theater",
        DrawerMode.Vision => "vision",
        DrawerMode.Grand => "grand",
        _ => ""
    };

    private void OnObjectiveAlertClicked(StrategicAlert alert)
    {
        audioManager?.Play(SfxKind.Click);
        switch (alert.Target)
        {
            case ActionTarget.EventModal:
                if (!MaybeOpenPendingEvent()) SetDrawer(DrawerMode.Inbox);
                break;
            case ActionTarget.Dispatch:
                if (alert.TargetArg == "timetable") sheetTab = DispatchSheetTab.Timetable;
                SetDrawer(DrawerMode.Dispatch);
                break;
            case ActionTarget.Cabinet: SetDrawer(DrawerMode.Cabinet); break;
            case ActionTarget.Inbox: SetDrawer(DrawerMode.Inbox); break;
            case ActionTarget.Diplomacy: SetDrawer(DrawerMode.Diplomacy); break;
            case ActionTarget.Military: SetDrawer(DrawerMode.Military); break;
            case ActionTarget.Governance: SetDrawer(DrawerMode.Governance); break;
            case ActionTarget.Theater: SetDrawer(DrawerMode.Theater); break;
            case ActionTarget.Vision: SetDrawer(DrawerMode.Vision); break;
            case ActionTarget.Grand: OpenGrandCampaign(); break;
            case ActionTarget.Epilogue:
                epilogueView.Open(ScenarioEvents.BuildEpilogue(session), session);
                Refresh();
                break;
            case ActionTarget.MapSite when alert.TargetArg != null:
                selected = alert.TargetArg;
                selectedRoute = null;
                inspectorOpen = true;
                mapCanvas.FocusSite(alert.TargetArg);
                Refresh();
                break;
            case ActionTarget.MapRoute when alert.TargetArg != null:
                selectedRoute = alert.TargetArg;
                inspectorOpen = true;
                mapCanvas.FocusRoute(alert.TargetArg);
                Refresh();
                break;
            case ActionTarget.WorldRegion when alert.TargetArg != null:
                worldMapMode = true;
                selectedWorldRegion = alert.TargetArg;
                inspectorOpen = true;
                SetDrawer(DrawerMode.None);
                worldMapCanvas.FocusRegion(alert.TargetArg);
                Refresh();
                break;
            case ActionTarget.WorldDeploy when alert.TargetArg != null:
                worldMapMode = true;
                SetDrawer(DrawerMode.None);
                worldMapCanvas.FocusRegion(alert.TargetArg);
                OpenDeployment(alert.TargetArg);
                break;
        }
    }

    private void BuildRightInspector()
    {
        inspectorPanel = new Panel { Position = new(1250, 78), Size = new(334, 594) };
        inspectorPanel.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.InkPanel, ThemeTokens.Brass, 8, 1, 14));
        AddChild(inspectorPanel);

        // Collapse handle tab
        inspectorToggle = ThemeTokens.MakeButton(this, "收起", 1528, 86, 48, 24, 11, font, () =>
        {
            inspectorOpen = !inspectorOpen;
            Refresh();
        });

        inspKicker = ThemeTokens.MakeLabel(inspectorPanel, "", 18, 14, 240, 18, 11, ThemeTokens.Gold, font);
        inspTitle = ThemeTokens.MakeLabel(inspectorPanel, "", 18, 34, 260, 36, 26, ThemeTokens.PaperLight, font);
        inspSub = ThemeTokens.MakeLabel(inspectorPanel, "", 18, 70, 294, 20, 12, ThemeTokens.Dim, font);

        var artFrame = new Panel { Position = new(18, 98), Size = new(298, 122) };
        artFrame.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.DeepVoid, ThemeTokens.BrassLine, 4, 1));
        inspectorPanel.AddChild(artFrame);

        inspArt = new TextureRect
        {
            Position = new(2, 2),
            Size = new(294, 118),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        artFrame.AddChild(inspArt);

        nationEmblemBanner = new NationEmblemBanner(font)
        {
            Position = new(2, 2),
            Size = new(294, 58),
            Visible = false
        };
        artFrame.AddChild(nationEmblemBanner);

        // Segmented stock / route-load bar
        inspBarLabel = ThemeTokens.MakeLabel(inspectorPanel, "库存与预留结构", 18, 232, 298, 18, 12, ThemeTokens.Brass, font);
        inspBar = new SegmentBarWidget { Position = new(18, 254), Size = new(298, 8) };
        inspectorPanel.AddChild(inspBar);

        (string Name, IconKind Icon)[] rows =
        [
            ("仓内粮食", IconKind.Grain),
            ("燃油实存", IconKind.Fuel),
            ("硬预留量", IconKind.Shield),
            ("工业品", IconKind.Factory),
            ("待收批次", IconKind.Ship)
        ];

        for (int i = 0; i < rows.Length; i++)
        {
            int y = 276 + i * 38;
            inspectorPanel.AddChild(new IconGlyph(rows[i].Icon, i == 2 ? ThemeTokens.Amber : ThemeTokens.Gold, 18) { Position = new(18, y + 8) });
            inspRowLabels.Add(ThemeTokens.MakeLabel(inspectorPanel, rows[i].Name, 44, y + 4, 130, 26, 14, ThemeTokens.Dim, font));
            inspValues.Add(ThemeTokens.MakeLabel(inspectorPanel, "", 168, y + 4, 148, 26, 17,
                i == 2 ? ThemeTokens.Amber : ThemeTokens.PaperLight, font, HorizontalAlignment.Right));
            if (i < rows.Length - 1)
                inspectorPanel.AddChild(new ColorRect { Position = new(18, y + 36), Size = new(298, 1), Color = new Color("d7b06b22") });
        }

        // Context summary card
        var noteCard = new Panel { Position = new(18, 470), Size = new(298, 54) };
        noteCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("13353b"), ThemeTokens.BrassLine, 5, 1));
        inspectorPanel.AddChild(noteCard);
        inspHint = ThemeTokens.MakeLabel(noteCard, "", 12, 5, 274, 44, 12, ThemeTokens.Mint, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        inspActionBtn = ThemeTokens.MakeButton(inspectorPanel, "进入调度工作台 →", 18, 534, 196, 40, 13, font,
            OnInspectorPrimaryAction, primary: true);
        inspSecondaryBtn = ThemeTokens.MakeButton(inspectorPanel, "车次表", 222, 534, 94, 40, 12, font,
            OnInspectorSecondaryAction);

        // World Map Foreign Diplomacy & Warfare Action Panel (replaces domestic note/buttons when in World Map mode)
        worldActionPanel = new WorldOrders(font, worldAtlas) { Position = new(14,464), Visible = false };
        worldActionPanel.Previewed += () => { playing = false; Refresh(); };
        worldActionPanel.Confirmed += (kind, target, region) =>
        {
            var (_, result) = session.ApplyWorldMapAction(worldAtlas, kind, target, region);
            actionFeedback.Push(result.Message, result.Success ? FeedbackTone.Success : FeedbackTone.Warning);
            if (result.Success && session.WorldMap is { } wmNow)
            {
                if (kind == "declare_war")
                {
                    audioManager?.Play(SfxKind.WarHorn);
                    worldMapCanvas.TriggerWarDeclaration(target);
                    if (result.Reactions != null)
                    {
                        foreach (var rx in result.Reactions.Take(4))
                            worldMapCanvas.TriggerForeignReaction(rx.NationCode, rx.Kind);
                    }
                    if (interactiveEvents)
                    {
                        playing = false;
                        worldWarReportModal.OpenWarDeclaration(worldAtlas, wmNow, target, region, result);
                    }
                }
                else if (kind == "strike_region" && result.StartedOperation != null)
                {
                    audioManager?.Play(SfxKind.WarHorn);
                    worldMapCanvas.TriggerOffensiveLaunch(result.StartedOperation.OriginRegionId, region);
                    if (result.Reactions != null)
                    {
                        foreach (var rx in result.Reactions.Take(3))
                            worldMapCanvas.TriggerForeignReaction(rx.NationCode, rx.Kind);
                    }
                }
                else if (kind is "liberate_return" or "peace_withdraw" && result.Reactions != null)
                {
                    audioManager?.Play(SfxKind.Stamp);
                    foreach (var rx in result.Reactions.Take(3))
                        worldMapCanvas.TriggerForeignReaction(rx.NationCode, rx.Kind);
                }
                else
                {
                    audioManager?.Play(SfxKind.Stamp);
                }
            }
            Refresh();
        };
        worldActionPanel.TradeRequested += code => OpenTrade(code);
        worldActionPanel.DeploymentRequested += OpenDeployment;
        worldActionPanel.BuildRequested += OpenRegionBuild;
        worldActionPanel.ContractRequested += OpenContract;
        worldActionPanel.DiplomacyRequested += () =>
        {
            playing = false;
            SetDrawer(DrawerMode.Diplomacy);
            var current = session.EnsureWorldMap(worldAtlas);
            string code = current.RegionControllers[selectedWorldRegion];
            if (code == "CHN") code = worldAtlas.Region(selectedWorldRegion).OwnerCode;
            if (DiplomacyEngine.Powers.Any(p => p.Code == code)) diplomacyView.TargetPower(code);
            else if (code != "CHN") actionFeedback.Push("该势力不在七国之列。请在受众栏选择交涉对象。", FeedbackTone.Info);
        };
        worldActionPanel.MilitaryRequested += () => { playing = false; SetDrawer(DrawerMode.Military); };
        inspectorPanel.AddChild(worldActionPanel);
        objective = ThemeTokens.MakeButton(this, "", 1250, 716, 334, 58, 16, font, FollowObjective, primary:true);
    }

    private void OpenContract()
    {
        playing = false;
        sheetTab = DispatchSheetTab.Comparison;
        forecastHorizon = 90;
        SetDrawer(DrawerMode.Dispatch);
    }

    private ActiveWorldOperation? SelectedFront()
    {
        if (!worldMapMode || session.WorldMap == null) return null;
        if (InContinuation ? session.GrandCampaign?.PendingDecision != null || session.GrandCampaign is { Reached1949End: true }
            : Sim.Complete || ScenarioEvents.GetPendingDecision(session) != null) return null;
        return WorldMapEngine.FindActiveOperationForRegion(session.WorldMap, selectedWorldRegion);
    }

    private void FollowObjective()
    {
        if (SelectedFront() is { } front)
        {
            if (front.IsPlayerAttack) SingleStep();
            else OpenDeployment(front.TargetRegionId);
            return;
        }
        if (InContinuation) { OpenGrandCampaign(); return; }
        if (Sim.Complete || ScenarioEvents.GetPendingDecision(session) != null) OpenTelegramOrEpilogue();
        else if (Sim.Day < scenario.Rules.ContractDay) OpenContract();
        else if (Sim.Day < scenario.Rules.SowDay)
        {
            sheetTab = DispatchSheetTab.Timetable;
            forecastHorizon = 90;
            SetDrawer(DrawerMode.Dispatch);
        }
        else SingleStep();
    }

    private void BuildBottomDock()
    {
        // Bottom-left Advisor Toast featuring real cabinet.png portrait
        var toast = new Panel { Position = new(14, 792), Size = new(368, 92), ZIndex = 30 };
        toast.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.InkPanel, ThemeTokens.Brass, 8, 1, 14));
        AddChild(toast);

        toastPortrait = new CirclePortrait { Position = new(12, 12), Size = new(68, 68), RimColor = ThemeTokens.Gold, RimWidth = 2.2f };
        toast.AddChild(toastPortrait);

        toastName = ThemeTokens.MakeLabel(toast, "应龙", 92, 12, 70, 24, 17, ThemeTokens.GoldBright, font);
        var tagPill = new Panel { Position = new(148, 14), Size = new(74, 20) };
        tagPill.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("8adab922"), ThemeTokens.Mint, 4, 1));
        toast.AddChild(tagPill);
        toastTag = ThemeTokens.MakeLabel(tagPill, "春耕提醒", 0, 0, 74, 20, 11, ThemeTokens.Mint, font, HorizontalAlignment.Center);

        toastText = ThemeTokens.MakeLabel(toast, "", 92, 38, 258, 44, 12, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        var toastBtn = new Button { Position = Vector2.Zero, Size = toast.Size, Flat = true, MouseDefaultCursorShape = CursorShape.PointingHand };
        toastBtn.Pressed += FollowObjective;
        toast.AddChild(toastBtn);

        // Bottom-center floating Map Lens & 90-day Milestone Scrubber (reclaims huge bottom slab!)
        var centerDock = new Panel { Position = new(398, 800), Size = new(836, 84), ZIndex = 30 };
        centerDock.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.InkGlass, ThemeTokens.BrassLine, 8, 1, 14));
        AddChild(centerDock);

        (MapLens Lens, string Text)[] lenses =
        [
            (MapLens.Overview, "综合"),
            (MapLens.Fuel, "燃油"),
            (MapLens.Grain, "粮食"),
            (MapLens.Risk, "风险"),
            (MapLens.Diplomacy, "外交"),
            (MapLens.Military, "军务")
        ];
        for (int i = 0; i < lenses.Length; i++)
        {
            var l = lenses[i];
            lensBtns[l.Lens] = ThemeTokens.MakeButton(centerDock, l.Text, 12 + i * 48, 10, 44, 26, 11, font, () =>
            {
                lens = l.Lens;
                if (worldMapMode)
                {
                    worldMapLens = l.Lens switch
                    {
                        MapLens.Diplomacy => WorldMapLens.Diplomacy,
                        MapLens.Military or MapLens.Risk => WorldMapLens.Military,
                        MapLens.Fuel => WorldMapLens.Oil,
                        _ => WorldMapLens.Political
                    };
                    worldMapCanvas.SetLens(worldMapLens);
                    actionFeedback.Push($"世界地图图层已切换：{l.Text}", FeedbackTone.Info, playSound: false);
                }
                else
                {
                    actionFeedback.Push($"战略地图滤镜已切换：{l.Text}", FeedbackTone.Info, playSound: false);
                }
                Refresh();
            });
        }

        // Camera zoom pills
        ThemeTokens.MakeButton(centerDock, "−", 306, 10, 24, 26, 14, font, () =>
        {
            if (worldMapMode) worldMapCanvas.AdjustZoom(-0.22f);
            else mapCanvas.AdjustZoom(-0.2f);
        });
        zoomLabel = ThemeTokens.MakeLabel(centerDock, "100%", 332, 10, 40, 26, 11, ThemeTokens.Dim, font, HorizontalAlignment.Center);
        ThemeTokens.MakeButton(centerDock, "+", 374, 10, 24, 26, 14, font, () =>
        {
            if (worldMapMode) worldMapCanvas.AdjustZoom(0.22f);
            else mapCanvas.AdjustZoom(0.2f);
        });
        ThemeTokens.MakeButton(centerDock, "复位", 402, 10, 40, 26, 11, font, () =>
        {
            if (worldMapMode) worldMapCanvas.ResetCamera();
            else mapCanvas.ResetCamera();
            actionFeedback.Push("地图视角已复位。", FeedbackTone.Info, playSound: false);
        });

        tickerText = ThemeTokens.MakeLabel(centerDock, "", 448, 10, 374, 26, 12, ThemeTokens.GoldBright, font, HorizontalAlignment.Right);

        timelineBar = new TimelineWidget(scenario.Rules) { Position = new(14, 46), Size = new(564, 12) };
        centerDock.AddChild(timelineBar);
        dayCounter = ThemeTokens.MakeLabel(centerDock, "", 592, 41, 230, 22, 12, ThemeTokens.PaperLight, font);
        statusChips = ThemeTokens.MakeLabel(centerDock, "", 14, 60, 808, 18, 11, ThemeTokens.Mint, font);

        // Bottom-right compact utility capsule (only safe high-frequency actions; Restart moved to System modal)
        var utilDock = new Panel { Position = new(1250, 800), Size = new(334, 84), ZIndex = 30 };
        utilDock.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.InkGlass, ThemeTokens.BrassLine, 8, 1, 14));
        AddChild(utilDock);

        finishBtn = ThemeTokens.MakeButton(utilDock, "下一封来电", 12, 12, 166, 34, 13, font, () =>
        {
            playing = false;
            if (InContinuation) { AdvanceFromMap(365); return; }
            while (!Sim.Complete && !MaybeOpenPendingEvent())
            {
                session.Step();
                if (HandleWorldDayAdvance()) break;
            }
            SyncDraftFromSession();
            if (drawer == DrawerMode.Dispatch) TriggerForecast();
            ShowSeasonEnd();
            Refresh();
        });
        finishBtn.TooltipText = "快进到下一封待处理来电。若没有来电，推进到季末。";
        var quickSaveBtn = ThemeTokens.MakeButton(utilDock, "快速存档", 186, 12, 136, 34, 13, font, QuickSave);
        quickSaveBtn.TooltipText = "立即原子保存当前进度（SHA-256 校验，自动备份）";
        branchTag = ThemeTokens.MakeLabel(utilDock, "", 12, 54, 310, 20, 11, ThemeTokens.Dim, font, HorizontalAlignment.Center);
    }

    private void BuildDispatchWorkbench()
    {
        dispatchPanel = new Panel { Position = new(100, 118), Size = new(546, 656), Visible = false, ZIndex = 34 };
        ((Panel)dispatchPanel).AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f6"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));
        AddChild(dispatchPanel);

        ThemeTokens.MakeLabel(dispatchPanel, "调度工作台  /  隔离预测", 22, 14, 300, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(dispatchPanel, "战略指令与方案对比", 22, 34, 310, 30, 22, ThemeTokens.PaperLight, font);
        dispRevision = ThemeTokens.MakeLabel(dispatchPanel, "", 360, 20, 122, 22, 11, ThemeTokens.Dim, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(dispatchPanel, "×", 494, 18, 32, 32, 18, font, () => SetDrawer(DrawerMode.None));

        // Grouped decision cards (clean spacing, clear deadlines, editable sowing reserve!)
        var cardBg = new Panel { Position = new(20, 72), Size = new(506, 264) };
        cardBg.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("102c32"), ThemeTokens.BrassLine, 6, 1));
        dispatchPanel.AddChild(cardBg);

        ThemeTokens.MakeLabel(cardBg, "基础合同 (D30前)", 16, 10, 148, 26, 12, ThemeTokens.Dim, font);
        btnPort = ThemeTokens.MakeButton(cardBg, "油港扩建", 168, 10, 104, 26, 12, font, () => SetDraftContract("port"));
        btnRail = ThemeTokens.MakeButton(cardBg, "铁路改造", 280, 10, 104, 26, 12, font, () => SetDraftContract("rail"));
        btnSmall = ThemeTokens.MakeButton(cardBg, "快速小单", 392, 10, 98, 26, 12, font, () => SetDraftContract("small"));

        ThemeTokens.MakeLabel(cardBg, "油船护航 (D32前)", 16, 44, 148, 26, 12, ThemeTokens.Dim, font);
        btnEscortOn = ThemeTokens.MakeButton(cardBg, "派舰队护航 (5,000份)", 168, 44, 158, 26, 12, font, () => { draftEscort = true; TriggerForecast(); });
        btnEscortOff = ThemeTokens.MakeButton(cardBg, "留港待命 (2,000份)", 334, 44, 156, 26, 12, font, () => { draftEscort = false; TriggerForecast(); });

        ThemeTokens.MakeLabel(cardBg, "春耕预留 (D61前)", 16, 78, 148, 26, 12, ThemeTokens.Dim, font);
        btnRes0 = ThemeTokens.MakeButton(cardBg, "不预留 (0)", 168, 78, 104, 26, 11, font, () => { draftReserve = 0; TriggerForecast(); });
        btnRes1k = ThemeTokens.MakeButton(cardBg, "半额 (1,000)", 280, 78, 104, 26, 11, font, () => { draftReserve = 1000; TriggerForecast(); });
        btnRes2k = ThemeTokens.MakeButton(cardBg, "全额 (2,000)", 392, 78, 98, 26, 11, font, () => { draftReserve = 2000; TriggerForecast(); });

        ThemeTokens.MakeLabel(cardBg, "发车路线与粮运", 16, 112, 148, 26, 12, ThemeTokens.Dim, font);
        btnDirect = ThemeTokens.MakeButton(cardBg, "主干直达", 168, 112, 76, 26, 11, font, () => { draftViaFactory = false; TriggerForecast(); });
        btnViaF = ThemeTokens.MakeButton(cardBg, "经厂转运", 250, 112, 76, 26, 11, font, () => { draftViaFactory = true; TriggerForecast(); });
        btnGrain0 = ThemeTokens.MakeButton(cardBg, "常规运粮", 334, 112, 74, 26, 11, font, () => { draftExtraGrain = 0; TriggerForecast(); });
        btnGrain1k = ThemeTokens.MakeButton(cardBg, "加运1000", 414, 112, 76, 26, 11, font, () => { draftExtraGrain = 1000; TriggerForecast(); });

        ThemeTokens.MakeLabel(cardBg, "电网优先级", 16, 146, 92, 26, 12, ThemeTokens.Dim, font);
        btnPowRail = ThemeTokens.MakeButton(cardBg, "铁路优先", 112, 146, 84, 26, 11, font, () => { draftFactoryFirst = false; TriggerForecast(); });
        btnPowFac = ThemeTokens.MakeButton(cardBg, "工厂优先", 202, 146, 84, 26, 11, font, () => { draftFactoryFirst = true; TriggerForecast(); });
        ThemeTokens.MakeLabel(cardBg, "备用线分流", 300, 146, 78, 26, 12, ThemeTokens.Dim, font);
        btnReliefOff = ThemeTokens.MakeButton(cardBg, "关闭", 384, 146, 50, 26, 11, font, () => { draftAllowRelief = false; TriggerForecast(); });
        btnReliefOn = ThemeTokens.MakeButton(cardBg, "启用", 440, 146, 50, 26, 11, font, () => { draftAllowRelief = true; TriggerForecast(); });

        cardBg.AddChild(new ColorRect { Position = new(16, 184), Size = new(474, 1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });
        ThemeTokens.MakeLabel(cardBg, "即时手动物流", 16, 198, 120, 26, 12, ThemeTokens.Gold, font);
        btnShipFuel = ThemeTokens.MakeButton(cardBg, "+ 增发 500 份油 (S→A)", 168, 196, 178, 28, 12, font, SubmitManualFuelOrder);
        btnCancelShip = ThemeTokens.MakeButton(cardBg, "撤回末笔未发单", 354, 196, 136, 28, 12, font, WithdrawLastManualOrder, danger: true);
        dispQueueInfo = ThemeTokens.MakeLabel(cardBg, "", 16, 232, 474, 20, 11, ThemeTokens.Dim, font);

        // Archival Parchment Forecast & Two-Train Timetable Sheet
        var sheet = new Panel { Position = new(20, 344), Size = new(506, 244) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 10));
        dispatchPanel.AddChild(sheet);

        btnTabCompare = ThemeTokens.MakeButton(sheet, "方案对比", 16, 10, 64, 24, 12, font, () => { sheetTab = DispatchSheetTab.Comparison; Refresh(); }, onPaper: true);
        btnTabTimetable = ThemeTokens.MakeButton(sheet, "车次时刻表", 85, 10, 76, 24, 12, font, () => { sheetTab = DispatchSheetTab.Timetable; Refresh(); }, onPaper: true);
        btnTabPower = ThemeTokens.MakeButton(sheet, "供电", 166, 10, 48, 24, 12, font, () =>
        {
            sheetTab = DispatchSheetTab.Power;
            TriggerForecast();
        }, onPaper: true);
        fcHeader = ThemeTokens.MakeLabel(sheet, "", 216, 10, 100, 24, 11, ThemeTokens.PaperMuted, font, HorizontalAlignment.Center);
        btnH7 = ThemeTokens.MakeButton(sheet, "7 日", 318, 10, 50, 24, 11, font, () => { forecastHorizon = 7; TriggerForecast(); }, onPaper: true);
        btnH30 = ThemeTokens.MakeButton(sheet, "30 日", 374, 10, 52, 24, 11, font, () => { forecastHorizon = 30; TriggerForecast(); }, onPaper: true);
        btnH90 = ThemeTokens.MakeButton(sheet, "至期末", 432, 10, 58, 24, 11, font, () => { forecastHorizon = 90; TriggerForecast(); }, onPaper: true);

        sheet.AddChild(new ColorRect { Position = new(16, 40), Size = new(474, 1), Color = ThemeTokens.PaperRule, MouseFilter = MouseFilterEnum.Ignore });

        fcBars = new ForecastBarsView(font) { Position = new(16, 46), Size = new(474, 152) };
        sheet.AddChild(fcBars);

        fcTimetable = new TimetableView(font) { Position = new(16, 46), Size = new(474, 154), Visible = false };
        sheet.AddChild(fcTimetable);
        fcPower = new PowerPriorityView(font) { Position = new(16, 46), Visible = false };
        sheet.AddChild(fcPower);

        var diffBanner = new Panel { Position = new(16, 204), Size = new(474, 30) };
        diffBanner.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("e7dcc0"), ThemeTokens.PaperRule, 4, 1));
        sheet.AddChild(diffBanner);
        fcFirstDiff = ThemeTokens.MakeLabel(diffBanner, "", 10, 0, 454, 30, 12, ThemeTokens.Vermilion, font);

        fcReserveTrial = ThemeTokens.MakeButton(diffBanner, "试减预留", 350, 3, 118, 24, 11, font, () =>
        {
            if (!session.CanModify(CommandKind.SetSowing) ||
                CurrentForecast(BuildDraftEnvelopes()) is not { AllDraftCommandsAccepted: true } f) return;
            int target = draftReserve ?? scenario.Rules.FarmDemand;
            draftReserve = f.DraftSchedule?.FirstConflict != null ? (target > 1000 ? 1000 : 0) : Sim.Plan.Reserve;
            TriggerForecast();
        }, onPaper: true);
        fcReserveTrial.Visible = false;

        // Action row
        btnCommit = ThemeTokens.MakeButton(dispatchPanel, "确认执行草案", 20, 598, 326, 36, 15, font, CommitDraft, primary: true);
        btnDiscard = ThemeTokens.MakeButton(dispatchPanel, "放弃草案", 358, 598, 168, 36, 14, font, DiscardDraft);
        dispFeedback = ThemeTokens.MakeLabel(dispatchPanel, "", 22, 636, 502, 18, 11, ThemeTokens.Mint, font);
    }

    private void BuildArchiveDrawer()
    {
        archivePanel = new Panel { Position = new(100, 118), Size = new(470, 656), Visible = false, ZIndex = 34 };
        ((Panel)archivePanel).AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f6"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));
        AddChild(archivePanel);

        ThemeTokens.MakeLabel(archivePanel, "持久化存档  /  世界线分支", 22, 14, 240, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(archivePanel, "国家档案库", 22, 34, 200, 30, 22, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeButton(archivePanel, "预设剧本", 316, 18, 92, 32, 12, font, () => SetDrawer(DrawerMode.Presets));
        ThemeTokens.MakeButton(archivePanel, "×", 418, 18, 32, 32, 18, font, () => SetDrawer(DrawerMode.None));

        var infoCard = new Panel { Position = new(20, 74), Size = new(430, 56) };
        infoCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("102c32"), ThemeTokens.BrassLine, 6, 1));
        archivePanel.AddChild(infoCard);
        archBranch = ThemeTokens.MakeLabel(infoCard, "", 14, 6, 402, 44, 12, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        archiveSaveNameInput = new LineEdit
        {
            Position = new(20, 138),
            Size = new(276, 32),
            PlaceholderText = "输入存档名称（留空则自动命名）"
        };
        archiveSaveNameInput.AddThemeFontOverride("font", font);
        archiveSaveNameInput.AddThemeFontSizeOverride("font_size", 12);
        archiveSaveNameInput.AddThemeColorOverride("font_color", ThemeTokens.PaperLight);
        archiveSaveNameInput.AddThemeColorOverride("font_placeholder_color", ThemeTokens.Dim);
        archiveSaveNameInput.AddThemeStyleboxOverride("normal", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.BrassLine, 5, 1));
        archiveSaveNameInput.AddThemeStyleboxOverride("focus", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.GoldBright, 5, 1));
        archiveSaveNameInput.TextSubmitted += _ => SaveFromArchiveInput();
        archivePanel.AddChild(archiveSaveNameInput);

        ThemeTokens.MakeButton(archivePanel, "原子保存当前", 304, 138, 146, 32, 13, font, SaveFromArchiveInput, primary: true);
        ThemeTokens.MakeButton(archivePanel, "当前另存分支", 20, 178, 152, 32, 12, font, ForkFromCurrent);
        btnForkPrev = ThemeTokens.MakeButton(archivePanel, "从上个决策节点回溯开分支", 180, 178, 270, 32, 12, font, ForkFromPreviousCheckpoint);

        ThemeTokens.MakeLabel(archivePanel, "自动记录的关键决策节点", 20, 220, 300, 20, 12, ThemeTokens.Gold, font);
        checkpointContainer = new Control { Position = new(20, 244), Size = new(430, 62) };
        archivePanel.AddChild(checkpointContainer);

        ThemeTokens.MakeLabel(archivePanel, "已保存档案（可滚动浏览 · 读档自动暂停）", 20, 314, 380, 20, 12, ThemeTokens.Gold, font);
        var saveScroll = new ScrollContainer
        {
            Position = new(20, 338),
            Size = new(430, 282),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        archivePanel.AddChild(saveScroll);
        archiveSavesBox = new VBoxContainer { CustomMinimumSize = new(418, 0), Size = new(418, 0) };
        archiveSavesBox.AddThemeConstantOverride("separation", 6);
        saveScroll.AddChild(archiveSavesBox);

        archFeedback = ThemeTokens.MakeLabel(archivePanel, "", 20, 626, 430, 22, 12, ThemeTokens.Mint, font);
    }

    private void SaveFromArchiveInput()
    {
        string custom = archiveSaveNameInput?.Text.Trim() ?? "";
        if (!TrySaveNamed(custom)) return;
        if (archiveSaveNameInput != null)
        {
            archiveSaveNameInput.Text = "";
            archiveSaveNameInput.ReleaseFocus();
        }
    }

    private string BuildCampaignStatusLine()
    {
        var curDate = InContinuation && session.GrandCampaign != null
            ? session.GrandCampaign.Date
            : Sim.CurrentDate;
        string modeTag = InContinuation ? "1936–1949 大战略" : $"首季 第 {Sim.Day}/{scenario.Duration} 日";
        string perfNote = lastStepMs > 0 ? $" · 日结 {lastStepMs:F2}ms" : "";
        return $"{curDate:yyyy / MM / dd}   ·   {modeTag}   ·   {session.BranchLabel}（#{session.Sequence}{perfNote}）";
    }

    private bool HasActiveProgress() => Sim.Day > 0 || session.Sequence > 0 || InContinuation;

    private void OpenPauseSystemModal()
    {
        playing = false;
        HidePopovers();
        tooltip.HideCard();
        pauseSystemModal.Open(BuildCampaignStatusLine(), userSettings);
        Refresh();
    }

    private void OpenInGameSettingsPage()
    {
        playing = false;
        HidePopovers();
        RefreshSaveList();
        var curDate = InContinuation && session.GrandCampaign != null
            ? session.GrandCampaign.Date
            : Sim.CurrentDate;
        mainMenuView.OpenSettingsPage(
            inGamePauseMode: true,
            listedSaves,
            scenario.Plans.Select(p => p.Name).ToArray(),
            planIndex,
            userSettings.SoundEnabled,
            session.EnsureWorldMap(worldAtlas),
            $"{curDate:yyyy / MM / dd}   ·   当前战局实况（{session.BranchLabel}）");
        mainMenuView.SyncSettings(userSettings);
        Refresh();
    }

    private void ConfirmReturnToTitle()
    {
        if (!interactiveEvents)
        {
            pauseSystemModal.Close();
            OpenMainMenu(inGamePauseMode: false);
            return;
        }
        confirmDialog.Open(
            title: "返回标题主菜单",
            body: $"当前处于 {BuildCampaignStatusLine()}。\n返回标题主菜单将暂停并离开当前战局界面，未保存的进度不会自动写入磁盘。",
            confirmText: "直接返回（不保存）",
            onConfirmAction: () =>
            {
                pauseSystemModal.Close();
                SetDrawer(DrawerMode.None);
                OpenMainMenu(inGamePauseMode: false);
            },
            isDanger: true,
            warningHint: "建议选择「先快存再返回」，以便随时从国家档案库续玩本局。",
            saveAndProceedText: "先快存再返回",
            onSaveAndProceedAction: () =>
            {
                if (!TrySaveBeforeLeaving()) return;
                pauseSystemModal.Close();
                SetDrawer(DrawerMode.None);
                OpenMainMenu(inGamePauseMode: false);
            });
    }

    private void ConfirmQuitGame(bool inGame)
    {
        if (!interactiveEvents)
        {
            GetTree().Quit();
            return;
        }
        if (inGame && HasActiveProgress())
        {
            confirmDialog.Open(
                title: "退出《潮汐 1936》",
                body: $"当前处于 {BuildCampaignStatusLine()}。\n退出游戏将关闭客户端，未保存的决策与推演进度将会丢失。",
                confirmText: "直接退出（不保存）",
                onConfirmAction: () => GetTree().Quit(),
                isDanger: true,
                warningHint: "可选择「先快存再退出」，自动写入带 SHA-256 校验的本地存档。",
                saveAndProceedText: "先快存再退出",
                onSaveAndProceedAction: () =>
                {
                    if (TrySaveBeforeLeaving()) GetTree().Quit();
                });
        }
        else
        {
            confirmDialog.Open(
                title: "退出《潮汐 1936》",
                body: "确定要关闭《潮汐 1936》客户端吗？",
                confirmText: "确认退出",
                onConfirmAction: () => GetTree().Quit(),
                isDanger: true,
                warningHint: "本地存档与系统设置均已安全保留。");
        }
    }

    private void ConfirmRestartCampaign(bool openFirstEventAfter)
    {
        void DoRestart()
        {
            pauseSystemModal.Close();
            epilogueView.Visible = false;
            SetDrawer(DrawerMode.None);
            Restart(planIndex);
            if (openFirstEventAfter) MaybeOpenPendingEvent();
        }
        if (!interactiveEvents || !HasActiveProgress())
        {
            DoRestart();
            return;
        }
        confirmDialog.Open(
            title: "重新开始本局",
            body: $"当前处于 {BuildCampaignStatusLine()}。\n重新开始将清空当前战局进度，并按「{scenario.Plans[planIndex].Name}」重置回 1936 年元旦。",
            confirmText: "确认重开本局",
            onConfirmAction: DoRestart,
            isDanger: true,
            warningHint: "未保存的当前战局进度无法撤销；如需留档请先取消并快速存档。");
    }

    private void ConfirmPresetRestart(int idx)
    {
        void DoPreset()
        {
            Restart(idx);
            SetDrawer(DrawerMode.None);
        }
        if (!interactiveEvents || !HasActiveProgress())
        {
            DoPreset();
            return;
        }
        string presetName = scenario.Plans[idx].Name;
        confirmDialog.Open(
            title: $"切换预设：{presetName}",
            body: $"切换到预设方案「{presetName}」会立即重置当前战局至 1936 年元旦，并覆盖当前未保存的进度。",
            confirmText: "确认切换并重开",
            onConfirmAction: DoPreset,
            isDanger: true,
            warningHint: $"当前战局：{BuildCampaignStatusLine()}。");
    }

    private void ConfirmForkCheckpoint(int cpDay, string label, Action? beforeFork = null)
    {
        void DoFork() => CreateSavedBranch(cpDay, beforeFork);
        if (!interactiveEvents)
        {
            DoFork();
            return;
        }
        confirmDialog.Open(
            title: $"回溯至第 {cpDay} 日开启新分支",
            body: $"即将从「{label}（第 {cpDay} 日）」另开一条新的世界线分支并切换过去继续推演。",
            confirmText: "确认回溯开分支",
            onConfirmAction: DoFork,
            isDanger: false,
            warningHint: "先另存当前进度，再保存新分支。两份均校验通过后才会切换。");
    }

    private void ConfirmLoadSave(SaveEntry entry, bool fromTitleMenu)
    {
        if (!interactiveEvents || fromTitleMenu || !HasActiveProgress())
        {
            LoadSelectedSave(entry);
            return;
        }
        confirmDialog.Open(
            title: $"读取「{entry.Header.Label}」 · D{entry.Header.Day}",
            body: $"当前战局（{BuildCampaignStatusLine()}）正在进行中。\n读取旧存档将替换当前内存中的战局进度，读档后时间保持暂停。",
            confirmText: "确认读取存档",
            onConfirmAction: () => LoadSelectedSave(entry),
            isDanger: true,
            warningHint: "如当前战局尚未保存，请先取消并点击「快速存档」。");
    }

    private void BuildPresetsPopover()
    {
        presetPanel = new Panel { Position = new(100, 290), Size = new(344, 384), Visible = false, ZIndex = 34 };
        ((Panel)presetPanel).AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f6"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));
        AddChild(presetPanel);

        ThemeTokens.MakeLabel(presetPanel, "预设开局路线", 18, 14, 240, 26, 18, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeLabel(presetPanel, "选择任一预设将以该方案重新开始（需确认）", 18, 42, 308, 18, 11, ThemeTokens.Dim, font);
        ThemeTokens.MakeButton(presetPanel, "×", 296, 12, 30, 30, 16, font, () => SetDrawer(DrawerMode.None));

        for (int i = 0; i < scenario.Plans.Length; i++)
        {
            int idx = i;
            var p = scenario.Plans[i];
            string sub = p.ExtraGrain > 0 ? "演示抢道导致春耕延误 50%"
                : p.Contract == "rail" ? "压低日耗，护航时需防断供"
                : p.Contract == "small" ? "低风险小单，无舰队占用"
                : p.Escort ? "稳妥扩港，5,000份满载护航" : "稳妥扩港，省油留港待命";
            var b = ThemeTokens.MakeButton(presetPanel, "", 16, 70 + i * 48, 312, 42, 13, font, () => ConfirmPresetRestart(idx));
            ThemeTokens.MakeLabel(b, p.Name, 12, 3, 288, 20, 13, ThemeTokens.PaperLight, font);
            ThemeTokens.MakeLabel(b, sub, 12, 22, 288, 16, 11, ThemeTokens.Dim, font);
            presetBtns.Add(b);
        }
    }

    private void BuildDateJumpPopover()
    {
        dateJumpPanel = new Panel { Position = new(1086, 66), Size = new(242, 260), Visible = false, ZIndex = 45 };
        dateJumpPanel.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("091e22fa"), ThemeTokens.Gold, 6, 1, 16));
        AddChild(dateJumpPanel);
    }

    private void RebuildDateJumpPopover()
    {
        foreach (var child in dateJumpPanel.GetChildren()) child.QueueFree();
        if (InContinuation)
        {
            ThemeTokens.MakeLabel(dateJumpPanel, "大战略多尺度跳转（自动暂停）", 14, 10, 214, 20, 12, ThemeTokens.Gold, font);
            (string Label, int Days, bool StopOnEvt)[] hops =
            [
                ("推进 +7 日", 7, true),
                ("推进 +30 日", 30, true),
                ("推进 +90 日", 90, true),
                ("推进 +1 年", 365, true),
                ("直达下个历史节点", 5200, true)
            ];
            for (int i = 0; i < hops.Length; i++)
            {
                var h = hops[i];
                ThemeTokens.MakeButton(dateJumpPanel, h.Label, 14, 38 + i * 35, 214, 29, 12, font, () =>
                {
                    dateJumpPanel.Visible = false;
                    AdvanceFromMap(h.Days);
                });
            }
            ThemeTokens.MakeButton(dateJumpPanel, "打开大战略与国家工程 (Y)", 14, 213, 214, 30, 12, font, () =>
            {
                dateJumpPanel.Visible = false;
                OpenGrandCampaign();
            }, primary: true);
            return;
        }

        ThemeTokens.MakeLabel(dateJumpPanel, "推进至指定节点（自动暂停）", 14, 10, 214, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeButton(dateJumpPanel, "跳过来电，按预案直达期末", 14, 213, 214, 30, 12, font, () =>
        {
            dateJumpPanel.Visible = false;
            if (Sim.Complete) return;
            if (!interactiveEvents) { Finish(); return; }
            confirmDialog.Open(
                title: "跳过来电直达第 90 日期末",
                body: $"当前为第 {Sim.Day} 日。此操作将跳过剩余所有待批急电，严格按当前预设方案自动推演至第 {scenario.Duration} 日封账。",
                confirmText: "确认直达期末",
                onConfirmAction: Finish,
                isDanger: true,
                warningHint: "如遇世界地图战报或紧急断供仍会记录；推进完成后无法撤回（可通过档案节点开分支）。");
        }, danger: true);
        var r = scenario.Rules;
        (string Label, Func<int> TargetDay)[] targets =
        [
            ("推进 +7 日", () => Math.Min(scenario.Duration, Sim.Day + 7)),
            ($"合同签约前 (D{r.ContractDay - 1}晚)", () => r.ContractDay - 1),
            ($"油船护航前 (D{r.SailDay - 1}晚)", () => r.SailDay - 1),
            ($"春耕发车前 (D{r.ReserveDay - 1}晚)", () => r.ReserveDay - 1),
            ($"春耕播种前 (D{r.SowDay - 1}晚)", () => r.SowDay - 1)
        ];
        for (int i = 0; i < targets.Length; i++)
        {
            var t = targets[i];
            ThemeTokens.MakeButton(dateJumpPanel, t.Label, 14, 38 + i * 35, 214, 29, 12, font, () =>
            {
                dateJumpPanel.Visible = false;
                JumpToDay(t.TargetDay());
            });
        }
    }

    private void OpenWorldContextMenu(string? regionId, Vector2 globalPos)
    {
        dateJumpPanel.Visible = false;
        foreach (var child in contextMenu.GetChildren()) child.QueueFree();
        contextBtns.Clear();

        var wm = session.EnsureWorldMap(worldAtlas);
        var actions = new List<(string Label, Action Run)>();
        if (regionId != null && worldAtlas.FindRegion(regionId) is { } reg)
        {
            string ctrlCode = WorldMapEngine.GetRegionController(worldAtlas, wm, reg.Id);
            actions.Add(($"聚焦 {reg.Name}", () => { selectedWorldRegion = reg.Id; worldMapCanvas.FocusRegion(reg.Id); Refresh(); }));
            if (ctrlCode == WorldMapEngine.PlayerNationCode)
            {
                actions.Add(("区域建设与资源开发", () => OpenRegionBuild(reg.Id)));
                actions.Add(("选择编队调防", () => OpenDeployment(reg.Id)));
                actions.Add(("查看军务编队 (G)", () => SetDrawer(DrawerMode.Military)));
                actions.Add(("规划国家工程 (Y)", OpenGrandCampaign));
            }
            else
            {
                actions.Add(("商贸外事 (R)", () => OpenTrade(ctrlCode)));
                if (DiplomacyEngine.Powers.Any(p => p.Code == ctrlCode))
                    actions.Add(("七国外交交涉 (V)", () => { SetDrawer(DrawerMode.Diplomacy); diplomacyView.TargetPower(ctrlCode); }));
                actions.Add(("查看军务战备 (G)", () => SetDrawer(DrawerMode.Military)));
            }
        }
        actions.Add(("全球全景复位", () => worldMapCanvas.ResetCamera()));
        actions.Add(("快速检索 (/)", OpenSearch));

        int h = 16 + actions.Count * 34;
        contextMenu.Size = new(196, h);
        Vector2 pos = globalPos + new Vector2(6, 6);
        pos.X = Math.Clamp(pos.X, 12, 1600 - 208);
        pos.Y = Math.Clamp(pos.Y, 68, 900 - h - 12);
        contextMenu.Position = pos;
        for (int i = 0; i < actions.Count; i++)
        {
            var act = actions[i];
            var btn = ThemeTokens.MakeButton(contextMenu, act.Label, 8, 8 + i * 34, 180, 28, 12, font, () =>
            {
                contextMenu.Visible = false;
                act.Run();
            });
            contextBtns.Add(btn);
        }
        contextMenu.Visible = true;
    }

    private void OpenTrade(string? code = null)
    {
        playing = false;
        HidePopovers();
        worldActionPanel.CancelPreview();
        var state = session.EnsureWorldMap(worldAtlas);
        tradeDesk.Open(session, code ?? state.RegionControllers.GetValueOrDefault(selectedWorldRegion, "CHN"));
    }

    private void OpenNationalPolicy()
    {
        playing = false;
        HidePopovers();
        worldActionPanel.CancelPreview();
        policyModal.Open(session.EnsureWorldMap(worldAtlas));
        Refresh();
    }

    private void OnNationalLawRequested(EconomyLawKind? eco, TradeLawKind? trade, ConscriptionLawKind? con)
    {
        var rc = session.SetNationalLaw(worldAtlas, eco, trade, con);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (rc.Status == ReceiptStatus.Accepted)
            policyModal.RefreshState(session.EnsureWorldMap(worldAtlas));
        Refresh();
    }

    private void OnPolicyCardRequested(string cardId)
    {
        var rc = session.EquipPolicyCard(worldAtlas, cardId);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (rc.Status == ReceiptStatus.Accepted)
            policyModal.RefreshState(session.EnsureWorldMap(worldAtlas));
        Refresh();
    }

    private void OnNationalFocusRequested(string focusId)
    {
        var rc = session.StartNationalFocus(worldAtlas, focusId);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (rc.Status == ReceiptStatus.Accepted)
            policyModal.RefreshState(session.EnsureWorldMap(worldAtlas));
        Refresh();
    }

    private void OpenRegionBuild(string regionId)
    {
        playing = false;
        HidePopovers();
        worldActionPanel.CancelPreview();
        selectedWorldRegion = regionId;
        inspectorOpen = true;
        Refresh();
        regionBuildModal.Open(session.EnsureWorldMap(worldAtlas), regionId, session.AvailableWorldSupply, InContinuation);
    }

    private void OnRegionBuildStart(string regionId, RegionBuildingKind kind)
    {
        var state = session.EnsureWorldMap(worldAtlas);
        var stock = session.AvailableWorldSupply;
        var (ok, proposed, cost, message) = RegionDevelopmentEngine.TryStartBuild(
            worldAtlas, state, session.StrategicDay, regionId, kind, stock);
        if (!ok) { SetFeedback(message, true); return; }
        string hint = "工程按日推进，竣工次日开始计入生产。中止仅返还一半工业品。";
        bool risk = false;
        if (!InContinuation && !Sim.Complete)
        {
            var outcome = ForecastEngine.ProjectEconomy(session, worldAtlas, proposed, cost);
            risk = !outcome.ContractSigned || outcome.FuelGap > 0 || outcome.Planted < scenario.Rules.FarmDemand;
            hint = $"{TradeDesk.ContractStatus(session, outcome)}    累计缺油 {outcome.FuelGap:N0}    春耕 {outcome.Planted:N0}/{scenario.Rules.FarmDemand:N0}";
        }
        var effect = RegionBuildModal.FormatYieldLine(worldAtlas, state, worldAtlas.Region(regionId), kind, InContinuation);
        var quotedSession = session;
        var quotedRevision = session.CurrentRevision;
        confirmDialog.Open($"建设确认  ·  {RegionDevelopmentEngine.Spec(kind).Name}",
            $"{worldAtlas.Region(regionId).Name}    工期 {cost.Days} 日，预计第 {session.StrategicDay + cost.Days} 日竣工。\n" +
            $"工业品  {stock.Goods:N0} → {stock.Goods - cost.Goods:N0}      自由燃油  {stock.Fuel:N0} → {stock.Fuel - cost.Fuel:N0}\n{effect}",
            "确认开工", () =>
            {
                if (CivilInvestmentPlanningReader.IsCivilKind(kind) &&
                    (!ReferenceEquals(session, quotedSession) || session.CurrentRevision != quotedRevision))
                {
                    SetFeedback("区域民用建设报价已失效：当前状态已变化，请重新查看成本与收益后确认。", true);
                    regionBuildModal.RefreshState(session.EnsureWorldMap(worldAtlas), session.AvailableWorldSupply, InContinuation);
                    Refresh();
                    return;
                }
                CommitRegionBuild(regionId, kind);
            }, isDanger: risk, warningHint: hint);
    }

    private void CommitRegionBuild(string regionId, RegionBuildingKind kind)
    {
        var rc = session.StartRegionBuild(worldAtlas, regionId, kind);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (rc.Status == ReceiptStatus.Accepted)
            regionBuildModal.RefreshState(session.EnsureWorldMap(worldAtlas), session.AvailableWorldSupply, InContinuation);
        Refresh();
    }

    private void OnRegionBuildCancel(string buildId)
    {
        var build = RegionDevelopmentEngine.GetActiveBuilds(session.WorldMap).FirstOrDefault(b => b.Id == buildId);
        if (build == null) return;
        confirmDialog.Open("中止建设", $"{worldAtlas.Region(build.RegionId).Name}  ·  {RegionDevelopmentEngine.Spec(build.Kind).Name}\n" +
            $"已完成 {build.ProgressPct}%，还需 {build.DaysRemaining} 日。中止后本次进度清零。", "确认中止",
            () => CommitRegionCancel(buildId), warningHint: $"最多返还 {build.GoodsSpent / 2} 件工业品，受仓容量限制。已消耗的燃油不返还。");
    }

    private void CommitRegionCancel(string buildId)
    {
        var rc = session.CancelRegionBuild(worldAtlas, buildId);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (rc.Status == ReceiptStatus.Accepted)
            regionBuildModal.RefreshState(session.EnsureWorldMap(worldAtlas), session.AvailableWorldSupply, InContinuation);
        Refresh();
    }

    private void OpenDeployment(string regionId)
    {
        playing = false;
        HidePopovers();
        worldActionPanel.CancelPreview();
        selectedWorldRegion = regionId;
        inspectorOpen = true;
        Refresh();
        deploymentView.Open(session.EnsureWorldMap(worldAtlas), regionId);
    }

    private void OnFormationRedeploy(string formationId, string targetRegionId)
    {
        var rc = session.RedeployFormation(worldAtlas, formationId, targetRegionId);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        Refresh();
    }

    private void BuildContextMenu()
    {
        contextMenu = new Panel { Position = Vector2.Zero, Size = new(186, 128), Visible = false, ZIndex = 48 };
        contextMenu.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("091e22fa"), ThemeTokens.Brass, 6, 1, 16));
        AddChild(contextMenu);
    }

    private void HidePopovers()
    {
        dateJumpPanel.Visible = false;
        contextMenu.Visible = false;
    }

    private void OpenContextMenu(string? nodeId, string? routeId, Vector2 globalPos)
    {
        dateJumpPanel.Visible = false;
        foreach (var child in contextMenu.GetChildren()) child.QueueFree();
        contextBtns.Clear();

        var actions = new List<(string Label, Action Run)>();
        if (nodeId != null)
        {
            var site = scenario.Site(nodeId);
            actions.Add(($"聚焦 {site.Name}", () => { selected = nodeId; selectedRoute = null; mapCanvas.FocusSite(nodeId); Refresh(); }));
            actions.Add(("查看车次时刻表", () => { selected = nodeId; selectedRoute = null; sheetTab = DispatchSheetTab.Timetable; SetDrawer(DrawerMode.Dispatch); }));
            if (nodeId == "S")
                actions.Add(("增发 500 份油 (S→A)", SubmitManualFuelOrder));
        }
        else if (routeId != null)
        {
            var edge = scenario.Routes.Single(e => e.Id == routeId);
            bool closed = session.ActivePolicy.Closed?.Contains(routeId) ?? false;
            actions.Add(($"检视 {edge.Name}", () => { selectedRoute = routeId; inspectorOpen = true; Refresh(); }));
            actions.Add(("查看线路车次表", () => { selectedRoute = routeId; sheetTab = DispatchSheetTab.Timetable; SetDrawer(DrawerMode.Dispatch); }));
            if (!edge.Sea)
                actions.Add((closed ? "恢复该线路通行" : "临时封闭该线路", () => ToggleRouteClosed(routeId)));
        }
        else
        {
            actions.Add(("复位地图视角", () => mapCanvas.ResetCamera()));
            actions.Add(("打开快速检索", OpenSearch));
        }

        int h = 16 + actions.Count * 34;
        contextMenu.Size = new(188, h);
        Vector2 pos = globalPos + new Vector2(6, 6);
        pos.X = Math.Clamp(pos.X, 12, 1600 - 200);
        pos.Y = Math.Clamp(pos.Y, 68, 900 - h - 12);
        contextMenu.Position = pos;

        for (int i = 0; i < actions.Count; i++)
        {
            var act = actions[i];
            var btn = ThemeTokens.MakeButton(contextMenu, act.Label, 8, 8 + i * 34, 172, 28, 12, font, () =>
            {
                contextMenu.Visible = false;
                act.Run();
            });
            contextBtns.Add(btn);
        }
        contextMenu.Visible = true;
    }

    private void OnKpiClicked(int idx)
    {
        HidePopovers();
        if (idx == 4)
        {
            watchingKpi = -1;
            tooltip.HideCard();
            SetDrawer(DrawerMode.Governance);
            governanceView.OpenHouseholds();
            return;
        }
        if (InContinuation) { OpenStockLedger(idx); return; }
        switch (idx)
        {
            case 0: worldMapMode = false; selected = "A"; selectedRoute = null; lens = MapLens.Grain; inspectorOpen = true; mapCanvas.FocusSite("A"); break;
            case 1: worldMapMode = false; selected = "S"; selectedRoute = null; lens = MapLens.Fuel; inspectorOpen = true; mapCanvas.FocusSite("S"); break;
            case 2:
            case 3: sheetTab = DispatchSheetTab.Power; selected = "F"; selectedRoute = null; inspectorOpen = true; SetDrawer(DrawerMode.Dispatch); return;
        }
        Refresh();
    }

    private void OpenTelegramOrEpilogue()
    {
        HidePopovers();
        if (Sim.Complete)
        {
            epilogueView.Open(ScenarioEvents.BuildEpilogue(session), session);
            return;
        }
        if (ScenarioEvents.GetPendingDecision(session) is { } ev)
        {
            playing = false;
            OpenTelegram(ev);
            Refresh();
            return;
        }
        SetDrawer(drawer == DrawerMode.Inbox ? DrawerMode.None : DrawerMode.Inbox);
    }

    private void OpenGrandCampaign()
    {
        playing = false;
        if (Sim.Complete && session.GrandCampaign is not { Active: true })
        {
            var rc = session.EnterGrandCampaignMode(eastAsiaMap);
            SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        }
        SetDrawer(DrawerMode.Grand);
    }

    private void OnGrandDecisionChosen(string choiceId)
    {
        var rc = session.ResolveGrandDecision(choiceId);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        grandView.ShowNotice(rc.Message, rc.Status == ReceiptStatus.Rejected);
        Refresh();
    }

    private void OnGrandProjectStart(string projectId)
    {
        if (!NationalProjectCatalog.IsCivilianInvestment(projectId))
        {
            if (session.GrandCampaign is not { Active: true })
                session.EnterGrandCampaignMode(eastAsiaMap);
            var rc = session.StartNationalProject(projectId);
            ShowGrandProjectFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
            return;
        }

        if (session.GrandCampaign is not { Active: true } gc)
        {
            ShowGrandProjectFeedback("请先进入 1936–1949 大战略阶段后再立项国家工程。", true);
            return;
        }

        var preview = GrandCampaignEngine.PreviewNationalProject(gc, projectId,
            allowAfter1949: session.StrategyDirective.Mode == VictoryMode.Sandbox);
        if (!preview.CanStart)
        {
            ShowGrandProjectFeedback(preview.RejectionReason!, true);
            return;
        }

        playing = false;
        var quotedSession = session;
        var quotedRevision = session.CurrentRevision;
        var def = preview.Definition!;
        var after = preview.After!;
        string completion = $"{preview.ExpectedCompletionDate:yyyy-MM-dd}";
        confirmDialog.Open(
            title: $"立项确认 · {def.Name}",
            body: $"工业品：{preview.Before.Goods:N0} → {after.Goods:N0}（拨付 {def.GoodsCost:N0}）\n"
                + $"财政：{preview.Before.Treasury:N0} → {after.Treasury:N0}（拨付 {def.TreasuryCost:N0}）\n"
                + $"控制件：{preview.Before.ControlUnits:N0} → {after.ControlUnits:N0}（拨付 {def.ControlCost:N0}）\n"
                + $"预计竣工：{completion}（需推进 {def.DurationDays} 日）",
            confirmText: "确认拨付并开工",
            onConfirmAction: () =>
            {
                if (!ReferenceEquals(session, quotedSession) || session.CurrentRevision != quotedRevision)
                {
                    ShowGrandProjectFeedback("国家工程报价已失效：当前进度或余额已变化，请重新核对再确认。", true);
                    return;
                }

                var rc = session.Submit(CommandEnvelope.StartProject(session.NextRequestId(), projectId), quotedRevision);
                bool rejected = rc.Status == ReceiptStatus.Rejected;
                ShowGrandProjectFeedback(rejected ? rc.Message : $"{rc.Message} 预计 {completion} 竣工。", rejected);
            },
            isDanger: false,
            warningHint: preview.CompletionRequiresSandbox
                ? "预计日期超过 1949 年末；需转入沙盒继续推进才能竣工。"
                : "确认即一次性扣除以上资源；取消不会拨款或开工。");
    }

    private void ShowGrandProjectFeedback(string message, bool isError)
    {
        audioManager?.Play(isError ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(message, isError);
        grandView.ShowNotice(message, isError);
        Refresh();
    }

    private void OnGrandAdvance(int days, bool stopOnEvent)
    {
        if (!Sim.Complete && !InContinuation && interactiveEvents)
        {
            confirmDialog.Open(
                title: "提前结束首季并转入 14 年大战略",
                body: $"当前仅推进至首季第 {Sim.Day}/{scenario.Duration} 日。\n提前转入续局将永久结束首季 90 天精细物流调度，直接按今日库存接续 1936–1949 大战略。",
                confirmText: "确认结束首季并转入",
                onConfirmAction: () => ExecuteGrandAdvance(days, stopOnEvent),
                isDanger: true,
                warningHint: "转入后无法退回首季调度；建议先在档案库保存一份首季进度。");
            return;
        }
        ExecuteGrandAdvance(days, stopOnEvent);
    }

    private void ExecuteGrandAdvance(int days, bool stopOnEvent)
    {
        if (session.GrandCampaign?.PendingDecision is { } pending)
        {
            string msg = $"请先在右侧批复《{pending.Title.Trim('《', '》')}》后再继续推进至下个节点。";
            SetFeedback(msg, true);
            grandView.ShowNotice(msg, true);
            Refresh();
            return;
        }
        bool sandbox = session.StrategyDirective.Mode == VictoryMode.Sandbox;
        int effDays = sandbox && days >= 5200 ? 365 * 3 : days;
        bool warInProgress = session.WorldMap is { } world && WorldMapEngine.GetAtWarNations(world).Length > 0;
        var rc = session.AdvanceGrandCampaignDays(eastAsiaMap, effDays, stopOnEvent || warInProgress, pauseForDecision: true);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (rc.Status == ReceiptStatus.Rejected)
            grandView.ShowNotice(rc.Message, true);
        else
            HandleWorldDayAdvance();
        Refresh();
    }

    private void OnGrandEnableSandbox()
    {
        if (session.StrategyDirective.Mode == VictoryMode.Sandbox) return;
        void ApplySandbox()
        {
            var next = session.StrategyDirective with { Mode = VictoryMode.Sandbox };
            var rc = session.Submit(CommandEnvelope.StrategyVision(session.NextRequestId("grand"), next), session.CurrentRevision);
            SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
            grandView.ShowNotice(rc.Message, rc.Status == ReceiptStatus.Rejected);
            Refresh();
        }
        if (!interactiveEvents) { ApplySandbox(); return; }
        confirmDialog.Open(
            title: "切入完全自由沙盒模式",
            body: "切换至自由沙盒模式将关闭胜负评分与 1949 年底时限约束，允许世界跨越 1950 年代无限演化。",
            confirmText: "确认切入自由沙盒",
            onConfirmAction: ApplySandbox,
            isDanger: false,
            warningHint: "未来档案馆与动态历史事件仍会继续演化，你也可随时在愿景面板切回动态战役。");
    }

    private void OnTheaterCommitted(TheaterDirective directive)
    {
        var env = CommandEnvelope.TheaterOrder(session.NextRequestId("theater"), directive);
        var rc = session.Submit(env, session.CurrentRevision);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        Refresh();
    }

    private void OnStrategyCommitted(StrategyDirective directive)
    {
        void ApplyStrat()
        {
            var env = CommandEnvelope.StrategyVision(session.NextRequestId("vision"), directive);
            var rc = session.Submit(env, session.CurrentRevision);
            SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
            Refresh();
        }
        if (interactiveEvents && directive.Mode == VictoryMode.Sandbox && session.StrategyDirective.Mode != VictoryMode.Sandbox)
        {
            confirmDialog.Open(
                title: "切入完全自由沙盒模式",
                body: "确认将当前战役模式切换为「完全自由沙盒」？胜负评定与 1949 年底时限将同步解除。",
                confirmText: "确认切入自由沙盒",
                onConfirmAction: ApplyStrat,
                isDanger: false,
                warningHint: "未来档案馆与世界演化将继续运行。");
            return;
        }
        ApplyStrat();
    }

    private void OpenStockLedger(int index)
    {
        if (!InContinuation || session.GrandCampaign is not { } state) return;
        playing = false;
        watchingKpi = -1;
        playBtn.Text = "   运行";
        playGlyph.Kind = IconKind.Play;
        HidePopovers();
        tooltip.HideCard();
        var reading = GrandStockReading.Read(state)[index];
        civilInvestmentPlanning.Open(CivilInvestmentPlanningReader.Read(session, worldAtlas),
            reading.Settlement == null ? null : reading.Resource, fromHud: true);
    }

    private void OpenCivilInvestmentPlanning()
    {
        civilEconomyOverview.Close();
        civilInvestmentPlanning.Open(CivilInvestmentPlanningReader.Read(session, worldAtlas));
    }

    private void OpenCivilInvestmentOpportunity()
    {
        if (!session.InContinuation || session.GrandCampaign == null) return;
        playing = false;
        playBtn.Text = "   运行";
        playGlyph.Kind = IconKind.Play;
        // Keep the selected real ledger day, filter, region and origin behind the comparison.
        civilInvestmentPlanning.Visible = false;
        var baseSession = session;
        var rev = session.CurrentRevision;
        civilInvestmentOpportunity.Open(session, eastAsiaMap, worldAtlas,
            () => ReferenceEquals(session, baseSession) && session.CurrentRevision == rev);
    }

    private void OpenComparedProjectQuote(string projectId)
    {
        if (!NationalProjectCatalog.IsCivilianInvestment(projectId) || !session.InContinuation ||
            !civilInvestmentOpportunity.Visible || civilInvestmentOpportunity.LatestResult is not { Available: true } result ||
            result.BaseRevision != session.CurrentRevision ||
            (projectId != result.ProjectId && projectId != result.BaselineProjectId)) return;
        governanceView.PreserveDraftForQuote(session);
        SetDrawer(DrawerMode.Grand);
        grandView.ShowProjects();
        OnGrandProjectStart(projectId);
    }

    private void ReturnFromCivilOpportunity()
    {
        bool current = civilInvestmentOpportunity.SourceIsCurrent;
        civilInvestmentOpportunity.Close();
        if (current && civilInvestmentPlanning.Resume()) return;
        civilInvestmentPlanning.Open(CivilInvestmentPlanningReader.Read(session, worldAtlas),
            fromHud: civilInvestmentPlanning.FromHud);
    }

    private void ReturnFromCivilPlanning()
    {
        civilInvestmentPlanning.Close();
        if (!civilInvestmentPlanning.FromHud) OpenCivilEconomyOverview();
    }

    private void OpenCivilEconomyOverview()
    {
        playing = false;
        playBtn.Text = "   运行";
        playGlyph.Kind = IconKind.Play;
        HidePopovers();
        tooltip.HideCard();
        civilEconomyOverview.Open(CivilEconomyOverviewReader.Read(session, worldAtlas));
    }

    private void OpenCivilFacilityPreview()
    {
        // Preserve the user's uncommitted governance draft: do not re-bind the underlying
        // governance view merely to open the independent sand table.
        playing = false;
        playBtn.Text = "   运行";
        playGlyph.Kind = IconKind.Play;
        HidePopovers();
        tooltip.HideCard();
        civilFacilityPreview.Open();
    }

    private void ShowBankReceipt(RequestId order)
    {
        var source = session;
        var revision = source.CurrentRevision;
        var orders = source.BankOrderHistory();
        void Show(int index)
        {
            if (session != source || source.CurrentRevision != revision || index < 0 || index >= orders.Length) return;
            var id = orders[index];
            if (source.LookupBankReceipt(id) is not { } r) return;
            confirmDialog.OpenRecord($"窗口补回执 · 第 {r.Day} 日",
                $"单行清算试算   /   原单 #{id.Branch} · {id.Issuer} · {id.Sequence}\n"
                + $"请求 {r.Requested}，实际付出 {r.Paid}，收款人到账 {r.RecipientCredit}。\n"
                + $"付款行存款 {r.DepositBefore} → {r.DepositAfter}，其中待付 {r.Pending}。\n"
                + $"借款未偿 {r.Debt}，期末资本 {r.Capital}。",
                "按原单核对。各次为独立试算，不能累加。翻查不扣款、不追付，也不执行草案。", index, orders.Length, Show);
        }
        Show(Array.IndexOf(orders, order));
    }

    private void OnGovernanceDirectiveCommitted(GovernanceDirective directive)
    {
        var prior = session.GovernanceDirective;
        var env = CommandEnvelope.GovernanceOrder(session.NextRequestId("governance"), directive);
        var rc = session.Submit(env, session.CurrentRevision);
        SetFeedback(GovernanceDraft.Feedback(prior, session.GovernanceDirective, rc, session.InContinuation),
            rc.Status == ReceiptStatus.Rejected);
        Refresh();
    }

    private void OnMilitaryDirectiveCommitted(MilitaryDirective directive)
    {
        var env = CommandEnvelope.MilitaryOrder(session.NextRequestId("military"), directive);
        var rc = session.Submit(env, session.CurrentRevision);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        Refresh();
    }

    private void OnScheduleDisclosure(DisclosurePlan plan)
    {
        var env = CommandEnvelope.ScheduleDisclosure(session.NextRequestId("diplomacy"), plan);
        var rc = session.Submit(env, session.CurrentRevision);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        Refresh();
    }

    private void OnCancelDisclosure(string disclosureId)
    {
        var env = CommandEnvelope.CancelDisclosure(session.NextRequestId("diplomacy"), disclosureId);
        var rc = session.Submit(env, session.CurrentRevision);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        Refresh();
    }

    private void OnCouncilProposalEnact(string proposalId, string title, CommandEnvelope rawCmd)
    {
        if (ScenarioEvents.IsProposalActive(session, proposalId))
        {
            SetFeedback($"《{title}》已是当前生效预案，无需重复颁布。", false);
            Refresh();
            return;
        }
        var env = rawCmd with { RequestId = session.NextRequestId("council") };
        var rc = session.Submit(env, session.CurrentRevision);
        SetFeedback(rc.Status == ReceiptStatus.Accepted
            ? $"内阁审议颁布《{title}》：{rc.Message}"
            : $"审议颁布被拒：{rc.Message}", rc.Status == ReceiptStatus.Rejected);
        SyncDraftFromSession();
        if (drawer == DrawerMode.Dispatch) TriggerForecast();
        Refresh();
    }

    private bool MaybeOpenPendingEvent()
    {
        if (!interactiveEvents || Sim.Complete || eventModal.Visible) return false;
        if (ScenarioEvents.GetPendingDecision(session) is not { } ev) return false;
        playing = false;
        audioManager?.Play(SfxKind.Telegraph);
        OpenTelegram(ev);
        Refresh();
        return true;
    }

    private (CampaignSession Source, Revision Revision, ScenarioEvent Event)? reactiveReview;

    private void OpenTelegram(ScenarioEvent ev, int preselectIndex = -1, bool instantReveal = false)
    {
        reactiveReview = null;
        if (ev.Id.StartsWith(SupplyCouncil.Prefix, StringComparison.Ordinal))
        {
            if (ScenarioEvents.GetPendingDecision(session) is not { } current || current.Id != ev.Id)
            {
                SetFeedback("该保供会议题已失效。", true);
                return;
            }
            ev = current;
            playing = false;
            reactiveReview = (session, session.CurrentRevision, ev);
        }
        else if (ev.Id == "evt_sowing")
        {
            if (ScenarioEvents.GetPendingDecision(session)?.Id != ev.Id)
            {
                SetFeedback("该春耕来电已失效，请核对当前待办。", true);
                return;
            }
            playing = false;
            ev = ScenarioEvents.PreviewSowing(session);
            reactiveReview = (session, session.CurrentRevision, ev);
        }
        else if (ev.Id == "evt_shortage_alert")
        {
            if (session.IsEventIdResolved(ev.Id) || ev.TargetDay != Sim.Day || Sim.FirstFuelGap != Sim.Day || Sim.Complete)
            {
                SetFeedback("该交通急报已过期。", true);
                return;
            }
            playing = false;
            ev = ScenarioEvents.PreviewShortage(session, ev);
            reactiveReview = (session, session.CurrentRevision, ev);
        }
        eventModal.Open(ev, preselectIndex, instantReveal);
    }

    private void OnEventOptionConfirmed(ScenarioEvent ev, EventOption opt)
    {
        bool meeting = ev.Id.StartsWith(SupplyCouncil.Prefix, StringComparison.Ordinal);
        if (meeting || ev.Id is "evt_shortage_alert" or "evt_sowing")
        {
            if (reactiveReview is not { } review || !ReferenceEquals(review.Source, session) ||
                review.Revision != session.CurrentRevision || !ReferenceEquals(review.Event, ev) ||
                session.IsEventIdResolved(ev.Id) || !ev.Options.Contains(opt) || !opt.Enabled ||
                ev.Id == "evt_sowing" && ScenarioEvents.GetPendingDecision(session)?.Id != ev.Id)
            {
                SetFeedback("该议题已失效，请核对当前日账。", true);
                Refresh();
                return;
            }
            reactiveReview = null;
        }
        if (opt.Command != null)
        {
            var env = opt.Command with { RequestId = session.NextRequestId("event") };
            var rc = session.Submit(env, session.CurrentRevision);
            if (rc.Status == ReceiptStatus.Rejected)
            {
                SetFeedback($"指令被拒：{rc.Message}", true);
                Refresh();
                return;
            }
            SetFeedback($"已回复《{ev.Title}》：{rc.Message}", false);
        }
        else
        {
            SetFeedback($"已批复《{ev.Title}》：{opt.Title}", false);
        }

        if (ev.AdvancesDayOnConfirm)
        {
            session.MarkEventResolved(ev.TargetDay);
            if (Sim.Day == ev.TargetDay - 1 && !Sim.Complete)
            {
                session.Step();
                HandleWorldDayAdvance();
            }
        }
        else
        {
            session.MarkEventIdResolved(ev.Id);
            if (meeting && opt.Id == "check_grid")
            {
                sheetTab = DispatchSheetTab.Power;
                SetDrawer(DrawerMode.Dispatch);
                return;
            }
        }

        SyncDraftFromSession();
        if (drawer == DrawerMode.Dispatch) TriggerForecast();
        ShowSeasonEnd();
        Refresh();
    }

    private void JumpToDay(int targetDay)
    {
        playing = false;
        elapsed = 0;
        if (InContinuation) { AdvanceFromMap(Math.Max(1, targetDay - Sim.Day)); return; }
        if (targetDay <= Sim.Day || Sim.Complete)
        {
            SetFeedback($"当前已过第 {targetDay} 日或已封账。", true);
            Refresh();
            return;
        }
        int startGap = Sim.TotalFuelGap;
        while (Sim.Day < targetDay && !Sim.Complete)
        {
            if (MaybeOpenPendingEvent()) break;
            var rep = session.Step();
            if (HandleWorldDayAdvance()) break;
            if (rep.FuelGap > 0 && Sim.TotalFuelGap > startGap && startGap == 0)
            {
                SetFeedback($"第 {rep.Day} 日突发基础供油缺口 {rep.FuelGap} 份，已自动暂停！", true);
                break;
            }
        }
        SyncDraftFromSession();
        if (drawer == DrawerMode.Dispatch) TriggerForecast();
        ShowSeasonEnd();
        Refresh();
    }

    private void ToggleRouteClosed(string routeId)
    {
        var edge = scenario.Routes.Single(e => e.Id == routeId);
        if (edge.Sea) return;
        var current = (session.ActivePolicy.Closed ?? []).ToList();
        bool closing = !current.Contains(routeId);
        if (closing) current.Add(routeId);
        else current.Remove(routeId);
        var nextPolicy = session.ActivePolicy with { Closed = current.Count > 0 ? current.ToArray() : null };
        var rc = session.Submit(CommandEnvelope.Policy(session.NextRequestId("player"), nextPolicy), session.CurrentRevision);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (drawer == DrawerMode.Dispatch) TriggerForecast();
        Refresh();
    }

    private void OnInspectorPrimaryAction()
    {
        if (InContinuation) { OpenStockLedger(1); return; }
        if (selectedRoute != null)
            sheetTab = DispatchSheetTab.Timetable;
        SetDrawer(DrawerMode.Dispatch);
    }

    private void OnInspectorSecondaryAction()
    {
        if (InContinuation) { SetDrawer(DrawerMode.Archive); return; }
        if (selectedRoute is string rid)
        {
            var edge = scenario.Routes.Single(e => e.Id == rid);
            if (!edge.Sea) ToggleRouteClosed(rid);
            else { selectedRoute = null; selected = "S"; Refresh(); }
            return;
        }
        sheetTab = DispatchSheetTab.Timetable;
        SetDrawer(DrawerMode.Dispatch);
    }

    private List<SearchHit> BuildSearchCatalog()
    {
        var list = new List<SearchHit>();
        foreach (var r in worldAtlas.Regions)
        {
            var country = worldAtlas.Nation(r.OwnerCode);
            list.Add(new("世界", r.Id, $"{country.Name} · {r.Name}", "定位战区，查看外交、商贸与作战指令", () =>
            {
                selectedWorldRegion = r.Id;
                ShowWorld();
                worldMapCanvas.FocusRegion(r.Id);
            }));
        }
        foreach (var site in scenario.Nodes)
        {
            string sid = site.Id;
            list.Add(new("节点", sid, $"{sid} · {site.Name}",
                sid == "O" ? "境外合同油港" : $"实存油 {Sim.Stocks.Single(s => s.Id == sid).Fuel:N0} · 粮 {Sim.Stocks.Single(s => s.Id == sid).Grain:N0}",
                () => { worldMapMode = false; selected = sid; selectedRoute = null; inspectorOpen = true; mapCanvas.FocusSite(sid); Refresh(); }));
        }
        foreach (var edge in scenario.Routes)
        {
            string rid = edge.Id;
            bool closed = session.ActivePolicy.Closed?.Contains(rid) ?? false;
            list.Add(new("线路", rid, $"{rid} · {edge.Name}",
                $"{edge.From}→{edge.To} · 共享载量 {edge.Capacity:N0}/日 · {(closed ? "已封闭" : $"{edge.Days}天")}",
                () => { worldMapMode = false; selectedRoute = rid; inspectorOpen = true; mapCanvas.FocusRoute(rid); Refresh(); }));
        }
        foreach (var m in CabinetView.BuildLiveProfiles(session))
        {
            list.Add(new("内阁", m.Name, $"{m.Name} · {m.Title}", m.Headline,
                () => SetDrawer(DrawerMode.Cabinet)));
        }
        foreach (var f in Sim.PendingFreight)
        {
            list.Add(new("运单", f.Order, $"{f.Order} ({f.Origin}→{f.Target})", $"待发 {f.Left:N0} 份 {f.Item}",
                () => { sheetTab = DispatchSheetTab.Timetable; SetDrawer(DrawerMode.Dispatch); }));
        }
        return list;
    }

    private void OpenSearch()
    {
        HidePopovers();
        searchOverlay.Open(BuildSearchCatalog());
    }

    private void SetDrawer(DrawerMode mode)
    {
        if (mode != DrawerMode.Governance)
        {
            civilFacilityPreview?.Close();
            civilEconomyOverview?.Close();
            civilInvestmentPlanning?.Close();
            civilInvestmentOpportunity?.Close();
        }
        if (mode is DrawerMode.Grand or DrawerMode.Governance or DrawerMode.Dispatch) playing = false;
        if (drawer == DrawerMode.Dispatch && mode != DrawerMode.Dispatch) ClearForecast();
        if (mode != DrawerMode.None) worldActionPanel.CancelPreview();
        if (drawer != mode)
            audioManager?.Play(mode == DrawerMode.None ? SfxKind.Click : SfxKind.Paper);
        drawer = mode;
        if (mode == DrawerMode.Dispatch)
        {
            SyncDraftFromSession();
            TriggerForecast();
        }
        else if (mode == DrawerMode.Archive)
        {
            RefreshSaveList();
        }
        else if (mode == DrawerMode.Mods)
        {
            modManagerView.Bind(GetModSearchRoots(), compiledContent, activeModDirs);
        }
        Refresh();
    }

    private string[] GetModSearchRoots()
    {
        var roots = new List<string>();
        string devMods = ProjectSettings.GlobalizePath("res://../content/mods");
        if (Directory.Exists(devMods)) roots.Add(devMods);
        if (Directory.Exists(userModsDir)) roots.Add(userModsDir);
        return roots.ToArray();
    }

    private void EnsureBundledReliefPack()
    {
        string devRelief = Path.Combine(ProjectSettings.GlobalizePath("res://../content/mods"), "relief", "manifest.json");
        if (File.Exists(devRelief)) return;
        string targetDir = Path.Combine(userModsDir, "relief");
        if (File.Exists(Path.Combine(targetDir, "manifest.json"))) return;
        Directory.CreateDirectory(targetDir);
        File.WriteAllBytes(Path.Combine(targetDir, "manifest.json"), ResourceBytes("mods/relief/manifest.json"));
        File.WriteAllBytes(Path.Combine(targetDir, "routes.json"), ResourceBytes("mods/relief/routes.json"));
    }

    private void ApplyCompiledMods(CompiledContent nextCompiled, string[] selectedDirs)
    {
        void ExecuteApply()
        {
            compiledContent = nextCompiled;
            activeModDirs = selectedDirs;
            mapCanvas.UpdateScenario(scenario);
            selectedRoute = null;
            Restart(planIndex);
            SetDrawer(DrawerMode.None);
            string msg = nextCompiled.LoadedPacks.Length == 0
                ? "已切换至「仅基础内容」并重新开局。"
                : $"已加载 {nextCompiled.LoadedPacks.Length} 个扩展包（{string.Join(", ", nextCompiled.LoadedPacks.Select(p => p.Name))}）并重新开局。";
            SetFeedback(msg, false);
            Refresh();
        }
        if (!interactiveEvents || !HasActiveProgress())
        {
            ExecuteApply();
            return;
        }
        string combo = nextCompiled.LoadedPacks.Length == 0
            ? "仅基础内容"
            : string.Join("、", nextCompiled.LoadedPacks.Select(p => p.Name));
        confirmDialog.Open(
            title: "应用扩展包并重载新局",
            body: $"将切换内容组合为「{combo}」并立即重启新局（当前未保存战局进度将被重置）。",
            confirmText: "确认应用并重载",
            onConfirmAction: ExecuteApply,
            isDanger: true,
            warningHint: "扩展包改动内容指纹，旧组合的存档仍保留在磁盘上不受影响。");
    }

    private void SetDraftContract(string contractId)
    {
        draftContract = contractId;
        if (contractId == "small") draftEscort = false;
        TriggerForecast();
    }

    private void SyncDraftFromSession()
    {
        draftContract = Sim.Plan.Contract;
        draftEscort = Sim.Plan.Escort;
        draftReserve = Sim.Plan.Reserve;
        draftViaFactory = Sim.Plan.ViaFactory;
        draftExtraGrain = Sim.Plan.ExtraGrain;
        draftAllowRelief = Sim.Plan.AllowRelief;
        draftFactoryFirst = session.ActivePolicy.FactoryFirst;
    }

    private CommandEnvelope[] BuildDraftEnvelopes()
    {
        var list = new List<CommandEnvelope>();
        long seq = 0;
        RequestId NextDraftId() => new(session.BranchId, "ui-draft", ++seq);

        if (session.CanModify(CommandKind.SetContract) && draftContract != Sim.Plan.Contract)
            list.Add(CommandEnvelope.Contract(NextDraftId(), draftContract));
        if (session.CanModify(CommandKind.SetEscort) && draftEscort != Sim.Plan.Escort)
            list.Add(CommandEnvelope.Escort(NextDraftId(), draftEscort));
        if (session.CanModify(CommandKind.SetSowing)
            && (draftReserve != Sim.Plan.Reserve || draftViaFactory != Sim.Plan.ViaFactory
                || draftExtraGrain != Sim.Plan.ExtraGrain || draftAllowRelief != Sim.Plan.AllowRelief))
            list.Add(CommandEnvelope.Sowing(NextDraftId(), draftReserve, draftViaFactory, draftExtraGrain, allowRelief: draftAllowRelief));
        if (draftFactoryFirst != session.ActivePolicy.FactoryFirst)
            list.Add(CommandEnvelope.Policy(NextDraftId(), session.ActivePolicy with { FactoryFirst = draftFactoryFirst }));
        return list.ToArray();
    }

    private void ClearForecast()
    {
        forecastCts?.Cancel();
        forecastCts?.Dispose();
        forecastCts = null;
        forecastSource = null;
        forecastRequest = null;
        activeForecast = null;
        forecastPending = false;
        fcBars.SetComparison(null);
        fcTimetable.SetComparison(null);
        fcPower.Display(null);
    }

    private ForecastRequest PrepareForecast(string label)
    {
        ClearForecast();
        forecastSource = session;
        return forecastRequest = new(++forecastToken, forecastHorizon, BuildDraftEnvelopes(), label, sheetTab == DispatchSheetTab.Power);
    }

    private ForecastComparison? CurrentForecast(CommandEnvelope[] commands)
    {
        if (forecastPending || drawer != DrawerMode.Dispatch || !ReferenceEquals(forecastSource, session)
            || forecastRequest is not { } req || activeForecast is not { } result
            || req.DraftToken != result.DraftToken || req.HorizonDays != forecastHorizon
            || commands.Length != result.DraftReceipts.Length || !result.MatchesCurrent(session)
            || !commands.Select(c => c.PayloadHash()).SequenceEqual(req.DraftCommands.Select(c => c.PayloadHash())))
            return null;
        return result;
    }

    private void TriggerForecast()
    {
        var req = PrepareForecast("界面草案");
        forecastCts = new CancellationTokenSource();
        forecastPending = true;
        Refresh();
        _ = RunForecastAsync(req, req.DraftToken, forecastCts.Token);
    }

    private async Task RunForecastAsync(ForecastRequest req, long myToken, CancellationToken ct)
    {
        try
        {
            var result = await ForecastEngine.CompareAsync(session, req, ct);
            Callable.From(() =>
            {
                if (ct.IsCancellationRequested || !IsInstanceValid(this) || !IsInsideTree() || myToken != forecastToken) return;
                if (drawer != DrawerMode.Dispatch || !ReferenceEquals(forecastSource, session) || !result.MatchesCurrent(session))
                {
                    ClearForecast();
                    Refresh();
                    return;
                }
                activeForecast = result;
                forecastPending = false;
                Refresh();
            }).CallDeferred();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Callable.From(() =>
            {
                if (ct.IsCancellationRequested || !IsInstanceValid(this) || !IsInsideTree() || myToken != forecastToken) return;
                forecastPending = false;
                SetFeedback($"预测失败：{ex.Message}", true);
                Refresh();
            }).CallDeferred();
        }
    }

    private void CommitDraft()
    {
        var cmds = BuildDraftEnvelopes();
        if (cmds.Length == 0 || Sim.Complete || CurrentForecast(cmds) is not { AllDraftCommandsAccepted: true }) return;
        int ok = 0;
        string lastMsg = "";
        foreach (var raw in cmds)
        {
            var rc = session.Submit(raw with { RequestId = session.NextRequestId("player") }, session.CurrentRevision);
            if (rc.Status == ReceiptStatus.Rejected)
            {
                SetFeedback($"被拒绝：{rc.Message}", true);
                Refresh();
                return;
            }
            ok++;
            lastMsg = rc.Message;
        }
        SyncDraftFromSession();
        SetFeedback($"已提交 {ok} 项指令 · {lastMsg}", false);
        TriggerForecast();
        Refresh();
    }

    private void DiscardDraft()
    {
        SyncDraftFromSession();
        SetFeedback("已放弃未提交草案，正式账目保持不变。", false);
        TriggerForecast();
        Refresh();
    }

    private void SubmitManualFuelOrder()
    {
        if (confirmDialog.Visible || !session.CanModify(CommandKind.ScheduleFreight)) return;
        playing = false;
        var q = new ManualFuelPreview(session);
        var f = q.Forecast;
        if (!f.AllDraftCommandsAccepted)
        {
            SetFeedback($"未登记 · 上海港自由燃油 {q.Free:N0} 份，需 500 份。{f.DraftReceipts[0].Message}", true);
            Refresh();
            return;
        }
        string Gap(int total, int? day) => day is int d ? $"{total:N0} (首缺 D{d})" : "无";
        string travel = q.FirstDeparture is int dep ? $"D{dep} 起发 {q.Sent:N0} 份" : "未能发车";
        travel += q.FirstUsable is int ready ? $" · 农区入库 {q.Received:N0}，首批 D{ready} 晨可用" : " · 期内农区未见入库";
        int sow = scenario.Rules.SowDay;
        string risk = q.Sent < ManualFuelPreview.Quantity && Sim.Day < sow
            ? $"D{sow} 播种前预计有 {ManualFuelPreview.Quantity - q.Sent} 份未发，到期释放预留。"
            : q.Late > 0 ? $"本单 {q.Late:N0} 份赶不上 D{sow} 晨播种。"
            : q.Received < ManualFuelPreview.Quantity ? "期末尚未全数入库。" : "发车前可撤回未发部分。";
        string basis = BuildDraftEnvelopes().Length == 0 ? "按当前正式计划" : "仅按正式计划，未计左侧未签草案";
        confirmDialog.Open($"增发核对  ·  {q.Code}  上海港 → 农区",
            $"锁定 500 份燃油  ·  港口自由量 {q.Free:N0} → {q.Free - 500:N0}，实存暂不变\n" +
            $"{travel}\n交通缺油  {Gap(q.OriginalGap, q.OriginalFirstGap)} → {Gap(q.ProposedGap, q.ProposedFirstGap)}\n" +
            $"播种用油 {f.Baseline.Planted:N0} → {f.Draft.Planted:N0}    期末港油 {f.Baseline.PortFuel:N0} → {f.Draft.PortFuel:N0}",
            "确认增发 500 份", () =>
            {
                var rc = q.Confirm(session);
                if (rc?.Status == ReceiptStatus.Accepted)
                {
                    SetFeedback($"已登记 {q.Code} · 上海港 → 农区 · 预留燃油 500 份，尚未发车", false);
                    TriggerForecast();
                }
                else SetFeedback(rc?.Message ?? "计划或日期已变化，未登记。请重新核对增发。", true);
                Refresh();
            }, isDanger: q.Risk, warningHint: $"{risk}\n{basis}，预计 D{Sim.Day + 1} 至 D{f.Draft.EndDay}，左侧为不增发。");
    }

    private void WithdrawLastManualOrder()
    {
        string? target = session.PendingManualFreight.LastOrDefault()?.Order;
        if (target == null)
        {
            SetFeedback("没有可撤回的待发运单。", true);
            Refresh();
            return;
        }
        var rc = session.Submit(CommandEnvelope.CancelFreight(session.NextRequestId("player"), target), session.CurrentRevision);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (rc.Status == ReceiptStatus.Accepted)
        {
            TriggerForecast();
        }
        Refresh();
    }

    private void QuickSave() => QuickSaveNamed("");

    private void ForkFromCurrent() => CreateSavedBranch(null);

    private void CreateSavedBranch(int? checkpointDay, Action? onSaved = null)
    {
        CampaignSession child;
        try
        {
            child = BranchArchive.Create(saveDir, session, nextBranchId, new UiBookmark(selected, speed), checkpointDay);
        }
        catch (Exception ex)
        {
            SetFeedback($"分支保存失败，仍在原局：{ex.Message}", true);
            Refresh();
            return;
        }

        session = child;
        nextBranchId = child.BranchId == long.MaxValue ? long.MaxValue : child.BranchId + 1;
        playing = false;
        elapsed = 0;
        SyncDraftFromSession();
        onSaved?.Invoke();
        SetFeedback($"已另存原局 #{child.ParentBranchId}，进入分支 #{child.BranchId} · D{child.StrategicDay}", false);
        RefreshSaveList();
        Refresh();
    }

    private void ForkFromPreviousCheckpoint()
    {
        var prev = session.Checkpoints.LastOrDefault(c => c.Day < session.StrategicDay) ?? session.Checkpoints.FirstOrDefault();
        if (prev == null) { SetFeedback("暂无可回溯节点。", true); Refresh(); return; }
        ConfirmForkCheckpoint(prev.Day, prev.Label);
    }

    private void RefreshSaveList()
    {
        listedSaves = SaveStore.ListSaves(saveDir);
        if (mainMenuView != null && mainMenuView.Visible)
            mainMenuView.UpdateSaves(listedSaves);
    }

    private void SetFeedback(string message, bool alert)
    {
        lastFeedback = message;
        feedbackIsAlert = alert;
        if (actionFeedback != null && !string.IsNullOrWhiteSpace(message))
            actionFeedback.Push(message, alert ? FeedbackTone.Error : FeedbackTone.Success);
    }

    private void OpenMainMenu(bool inGamePauseMode)
    {
        playing = false;
        HidePopovers();
        RefreshSaveList();
        var liveWm = inGamePauseMode ? session.EnsureWorldMap(worldAtlas) : null;
        string? liveHeader = null;
        if (inGamePauseMode)
        {
            var curDate = InContinuation && session.GrandCampaign != null
                ? session.GrandCampaign.Date
                : Sim.CurrentDate;
            liveHeader = $"{curDate:yyyy / MM / dd}   ·   当前战局实况（{session.BranchLabel}）";
        }
        mainMenuView.Open(
            inGamePauseMode,
            listedSaves,
            scenario.Plans.Select(p => p.Name).ToArray(),
            planIndex,
            userSettings.SoundEnabled,
            liveWm,
            liveHeader);
        mainMenuView.SyncSettings(userSettings);
        Refresh();
    }

    private void LoadSelectedSave(SaveEntry entry)
    {
        try
        {
            var loaded = SaveStore.LoadSelected(entry, compiledContent);
            loaded.Session.EnsureWorldMap(worldAtlas);
            session = loaded.Session;
            if (mainMenuView.Visible) ResetWorld();
            nextBranchId = Math.Max(nextBranchId, session.BranchId + 1);
            selected = loaded.Ui.SelectedSite;
            speed = loaded.Ui.Speed;
            playing = false;
            elapsed = 0;
            mainMenuView.Visible = false;
            SyncDraftFromSession();
            SetFeedback(loaded.Warning ?? $"已读档：{loaded.Header.Label}（第 {session.StrategicDay} 日，已暂停）", false);
            if (drawer == DrawerMode.Dispatch) TriggerForecast();
        }
        catch (Exception ex)
        {
            SetFeedback($"读档失败：{ex.Message}", true);
        }
        Refresh();
    }

    private void DeleteSaveByPath(string path)
    {
        if (SaveStore.DeleteSave(path))
        {
            RefreshSaveList();
            actionFeedback.Push("已永久删除所选存档及其备份文件。", FeedbackTone.Warning);
        }
        else
        {
            actionFeedback.Push("未找到待删除的存档文件。", FeedbackTone.Error);
        }
        Refresh();
    }

    private void QuickSaveNamed(string label) => TrySaveNamed(label);

    private bool TrySaveBeforeLeaving()
    {
        if (TrySaveNamed("")) return true;
        confirmDialog.Open("未能保存，已留在当前战局", lastFeedback, "返回战局", () => { },
            isDanger: false, warningHint: "请检查磁盘空间和存档目录权限，再重新保存。");
        return false;
    }

    private bool TrySaveNamed(string label)
    {
        try
        {
            string finalLabel = string.IsNullOrWhiteSpace(label) ? $"{session.BranchLabel} · D{session.StrategicDay}" : label.Trim();
            var header = BranchArchive.SaveCopy(saveDir, session, finalLabel, new UiBookmark(selected, speed));
            RefreshSaveList();
            SetFeedback($"已安全保存：{header.Label}（SHA-256 校验通过）", false);
        }
        catch (Exception ex)
        {
            SetFeedback($"保存失败：{ex.Message}", true);
            Refresh();
            return false;
        }
        Refresh();
        return true;
    }

    private void StartNewGameFromMenu(int chosenPlan, bool sandboxMode, bool startTutorial)
    {
        mainMenuView.Visible = false;
        SetDrawer(DrawerMode.None);
        Restart(chosenPlan);
        if (sandboxMode)
        {
            session.Submit(CommandEnvelope.StrategyVision(session.NextRequestId("player"),
                session.StrategyDirective with { Mode = VictoryMode.Sandbox }), session.CurrentRevision);
        }
        if (startTutorial) tutorialOverlay.Start(scenario, "进入战局");
        Refresh();
    }

    private void ResetWorld()
    {
        worldMapMode = true;
        selectedWorldRegion = "CHN_EAST";
        selectedRoute = null;
        inspectorOpen = true;
        lens = MapLens.Overview;
        worldMapLens = WorldMapLens.Political;
        ClearForecast();
        drawer = DrawerMode.None;
        worldMapCanvas.ResetCamera();
        worldActionPanel.CancelPreview();
        playtestGuideView.Visible = false;
        tooltip.HideCard();
    }

    private void ShowWorld()
    {
        worldMapMode = inspectorOpen = true;
        selectedRoute = null;
        worldMapCanvas.ResetCamera();
        playtestGuideView.Visible = false;
        HidePopovers();
        tooltip.HideCard();
        SetDrawer(DrawerMode.None);
    }

    private void ToggleWorldMap()
    {
        if (!worldMapMode) { ShowWorld(); return; }
        worldActionPanel.CancelPreview();
        worldMapMode = false;
        inspectorOpen = true;
        HidePopovers();
        tooltip.HideCard();
        SetDrawer(DrawerMode.None);
    }

    private void Restart(int index)
    {
        if (interactiveEvents) ResetWorld();
        planIndex = (index + scenario.Plans.Length) % scenario.Plans.Length;
        session = new CampaignSession(scenario, scenario.Plans[planIndex], packOrder: compiledContent.PackOrder);
        session.EnsureWorldMap(worldAtlas);
        playing = false;
        elapsed = 0;
        lastDeltaDay = -1;
        SyncDraftFromSession();
        activeForecast = null;
        if (drawer == DrawerMode.Dispatch) TriggerForecast();
        Refresh();
    }

    private void SetSpeed(int value)
    {
        speed = value;
        elapsed = 0;
        if (actionFeedback != null)
            actionFeedback.Push($"推演速度已调至 {value + 1} 档（每游戏日 {seconds[value]:0.##} 秒）。", FeedbackTone.Info, playSound: false);
        Refresh();
    }

    private bool InContinuation => session.InContinuation;

    private void AdvanceFromMap(int days)
    {
        if (session.GrandCampaign?.PendingDecision != null) { OpenGrandCampaign(); return; }
        OnGrandAdvance(days, true);
        if (session.GrandCampaign?.PendingDecision != null && !worldWarReportModal.Visible) OpenGrandCampaign();
    }

    private void Toggle()
    {
        if (InContinuation)
        {
            if (session.GrandCampaign?.PendingDecision != null)
            {
                playing = false;
                OpenGrandCampaign();
                return;
            }
            bool sandbox = session.StrategyDirective.Mode == VictoryMode.Sandbox;
            if (!sandbox && session.GrandCampaign is { Reached1949End: true })
            {
                playing = false;
                OpenGrandCampaign();
                return;
            }
            playing = !playing;
            actionFeedback?.Push(playing ? $"大战略实时推演已启动（{speed + 1} 档）。" : "大战略推演已暂停。", FeedbackTone.Info, playSound: false);
            Refresh();
            return;
        }
        if (!Sim.Complete)
        {
            playing = !playing;
            if (actionFeedback != null)
                actionFeedback.Push(playing ? $"时间已开始流动（{speed + 1} 档速度）。" : "时间已暂停。", FeedbackTone.Info, playSound: false);
        }
        Refresh();
    }

    private void SingleStep()
    {
        playing = false;
        elapsed = 0;
        if (InContinuation) { AdvanceFromMap(1); return; }
        if (Sim.Complete) return;
        if (MaybeOpenPendingEvent()) return;
        var swStep = System.Diagnostics.Stopwatch.StartNew();
        session.Step();
        swStep.Stop();
        lastStepMs = swStep.Elapsed.TotalMilliseconds;
        HandleWorldDayAdvance();
        SyncDraftFromSession();
        if (drawer == DrawerMode.Dispatch) TriggerForecast();
        ShowSeasonEnd();
        if (actionFeedback != null)
            actionFeedback.Push($"已推进至 {Sim.CurrentDate:yyyy-MM-dd}（第 {Sim.Day} 日晚）。", FeedbackTone.Info, playSound: false);
        Refresh();
    }

    private void Finish()
    {
        playing = false;
        if (InContinuation) { AdvanceFromMap(365); return; }
        while (!Sim.Complete)
        {
            session.Step();
            if (HandleWorldDayAdvance() && interactiveEvents) break;
        }
        SyncDraftFromSession();
        if (drawer == DrawerMode.Dispatch) TriggerForecast();
        ShowSeasonEnd();
        if (Sim.Complete && actionFeedback != null)
            actionFeedback.Push($"已推演至第 {Sim.Day} 日期末结账。", FeedbackTone.Success);
        Refresh();
    }

    private bool HandleWorldDayAdvance()
    {
        if (session.LastWorldDayResult is not { } wAdv || session.WorldMap is not { } wm)
            return false;

        foreach (var tick in wAdv.Ticks)
            worldMapCanvas.TriggerBattleTick(tick.RegionId, tick.EnemyLoss, tick.PlayerLoss);
        foreach (var rx in wAdv.Reactions.Take(4))
            worldMapCanvas.TriggerForeignReaction(rx.NationCode, rx.Kind);
        foreach (var battle in wAdv.CompletedBattles)
        {
            bool victory = battle.IsPlayerAttack == battle.AttackerWon;
            if (battle.AttackerWon) worldMapCanvas.TriggerCaptureBurst(battle.TargetRegionId, victory);
            audioManager?.Play(victory ? SfxKind.Victory : SfxKind.Alert);
            actionFeedback?.Push(battle.Headline, victory ? FeedbackTone.Success : FeedbackTone.Error, playSound: false);
            if (interactiveEvents) worldReports.Enqueue(() => worldWarReportModal.OpenBattleReport(worldAtlas, wm, battle));
        }
        var severe = wAdv.Reactions.Where(r => r.IsSevere && !wAdv.CompletedBattles.Any(b => b.Reactions.Contains(r))).ToArray();
        if (severe.Length > 0 && interactiveEvents)
            worldReports.Enqueue(() => worldWarReportModal.OpenForeignCrisis(worldAtlas, wm, severe));
        foreach (var log in wAdv.NewLogs.Where(l => l.ActionLabel is "建设竣工" or "国策完成"))
        {
            audioManager?.Play(SfxKind.Stamp);
            actionFeedback?.Push(log.Summary, FeedbackTone.Success, playSound: false);
        }
        foreach (var doneReg in wAdv.CompletedBuildRegions)
            worldMapCanvas.TriggerBuildCompleteBurst(doneReg);
        foreach (var log in wAdv.NewLogs.Where(l => l.ActionLabel is "等待补给" or "战役中止"))
            SetFeedback(log.Summary, true);
        if (!interactiveEvents || !wAdv.ShouldPause) return false;
        playing = false;
        ShowNextWorldReport();
        return true;
    }

    private void ShowNextWorldReport()
    {
        if (!eventModal.Visible && !worldWarReportModal.Visible && !epilogueView.Visible &&
            worldReports.TryDequeue(out var show)) show();
    }

    private void ShowSeasonEnd()
    {
        if (!interactiveEvents || !Sim.Complete) return;
        worldReports.Enqueue(() => epilogueView.Open(ScenarioEvents.BuildEpilogue(session), session));
        ShowNextWorldReport();
    }

    public override void _Process(double delta)
    {
        if (deploymentView.Visible || tradeDesk.Visible || regionBuildModal.Visible || policyModal.Visible || confirmDialog.Visible || pauseSystemModal.Visible || civilFacilityPreview.Visible || civilEconomyOverview.Visible || civilInvestmentPlanning.Visible || civilInvestmentOpportunity.Visible) return;
        if (worldReports.Count > 0) ShowNextWorldReport();
        zoomLabel.Text = $"{Math.Round((worldMapMode ? worldMapCanvas.ZoomLevel : mapCanvas.ZoomLevel) * 100)}%";

        // GDD 09 §5.1: Smooth WASD / Arrow camera pan when no modal/text box has focus
        bool typingInBox = searchOverlay.IsEditing || (archiveSaveNameInput != null && archiveSaveNameInput.HasFocus());
        if (!typingInBox && !eventModal.Visible && !worldWarReportModal.Visible && !epilogueView.Visible
            && !mainMenuView.Visible && !tutorialOverlay.Visible && !prologueView.Visible && !grandEpilogueModal.Visible)
        {
            Vector2 pan = Vector2.Zero;
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) pan.Y -= 1;
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) pan.Y += 1;
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) pan.X -= 1;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) pan.X += 1;
            if (pan != Vector2.Zero && !Input.IsKeyPressed(Key.Ctrl) && !Input.IsKeyPressed(Key.Meta))
            {
                if (worldMapMode) worldMapCanvas.PanWorld(pan.Normalized() * 480f * (float)delta);
                else mapCanvas.PanWorld(pan.Normalized() * 480f * (float)delta);
            }
        }

        if (!playing || mainMenuView.Visible || tutorialOverlay.Visible || worldWarReportModal.Visible) return;
        elapsed += delta;
        if (elapsed < seconds[speed]) return;
        elapsed -= seconds[speed];
        if (InContinuation)
        {
            if (session.GrandCampaign?.PendingDecision != null)
            {
                playing = false;
                OpenGrandCampaign();
                return;
            }
            bool sandbox = session.StrategyDirective.Mode == VictoryMode.Sandbox;
            if (!sandbox && session.GrandCampaign is { Reached1949End: true })
            {
                playing = false;
                Refresh();
                return;
            }
            int prevChronicle = session.GrandCampaign?.Chronicle.Length ?? 0;
            var swGrand = System.Diagnostics.Stopwatch.StartNew();
            session.AdvanceGrandCampaignDays(eastAsiaMap, 1, stopOnEvent: true);
            swGrand.Stop();
            lastStepMs = swGrand.Elapsed.TotalMilliseconds;
            bool worldStopped = HandleWorldDayAdvance();
            if (worldStopped && userSettings.AutoPauseOnBattle) playing = false;
            if (session.GrandCampaign?.PendingDecision != null)
            {
                audioManager?.Play(SfxKind.Telegraph);
                if (userSettings.AutoPauseOnEvent)
                {
                    playing = false;
                    OpenGrandCampaign();
                }
            }
            else if ((session.GrandCampaign?.Chronicle.Length ?? 0) > prevChronicle)
            {
                var latestEv = session.GrandCampaign!.Chronicle[^1];
                if (latestEv.EraTag.Contains("工程")) audioManager?.Play(SfxKind.Victory);
                actionFeedback?.Push(latestEv.Title, latestEv.IsAlert ? FeedbackTone.Warning : FeedbackTone.Success, playSound: false);
            }
            Refresh();
            return;
        }
        if (MaybeOpenPendingEvent()) return;
        int prevGapCount = Sim.TotalFuelGap;
        var swStep = System.Diagnostics.Stopwatch.StartNew();
        var stepRep = session.Step();
        swStep.Stop();
        lastStepMs = swStep.Elapsed.TotalMilliseconds;
        HandleWorldDayAdvance();

        // Auto-pause on first fuel shortage during auto-play so crises never fly by unnoticed!
        if (stepRep.FuelGap > 0 && prevGapCount == 0)
        {
            playing = false;
            feedbackOverlay.TriggerCrisisPulse(1.0f);
            SetFeedback($"第 {stepRep.Day} 日突发基础供油缺口 {stepRep.FuelGap} 份，已自动暂停！", true);
        }

        if (Sim.Complete)
        {
            playing = false;
            audioManager?.Play(Sim.Won ? SfxKind.Victory : SfxKind.Alert);
            ShowSeasonEnd();
        }
        if (drawer == DrawerMode.Dispatch)
        {
            SyncDraftFromSession();
            TriggerForecast();
        }
        Refresh();
    }

    public override void _Input(InputEvent input)
    {
        // Click outside DateJump / ContextMenu popovers dismisses them immediately
        if (input is InputEventMouseButton { Pressed: true } mb)
        {
            if (dateJumpPanel.Visible
                && !dateJumpPanel.GetGlobalRect().HasPoint(mb.Position)
                && !dateBtn.GetGlobalRect().HasPoint(mb.Position))
            {
                dateJumpPanel.Visible = false;
            }
            if (contextMenu.Visible && !contextMenu.GetGlobalRect().HasPoint(mb.Position))
            {
                contextMenu.Visible = false;
            }
            return;
        }

        if (input is not InputEventKey { Pressed: true, Echo: false } key) return;

        if (confirmDialog.Visible)
        {
            if (key.Keycode == Key.Escape) confirmDialog.Close();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (civilInvestmentOpportunity.Visible)
        {
            if (key.Keycode == Key.Escape) ReturnFromCivilOpportunity();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (civilInvestmentPlanning.Visible)
        {
            if (key.Keycode == Key.Escape) ReturnFromCivilPlanning();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (civilEconomyOverview.Visible)
        {
            if (key.Keycode == Key.Escape) civilEconomyOverview.Close();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (civilFacilityPreview.Visible)
        {
            if (key.Keycode == Key.Escape) civilFacilityPreview.Close();
            GetViewport().SetInputAsHandled();
            return; // do not allow campaign shortcuts or time advance through the sandbox
        }

        if (deploymentView.Visible)
        {
            if (key.Keycode == Key.Escape)
            {
                deploymentView.Close();
                GetViewport().SetInputAsHandled();
            }
            else if (key.Keycode is not (Key.Enter or Key.KpEnter))
            {
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (key.Keycode == Key.Escape)
        {
            if (prologueView.Visible) { prologueView.CompletePrologue(); GetViewport().SetInputAsHandled(); return; }
            if (grandEpilogueModal.Visible) { grandEpilogueModal.Visible = false; GetViewport().SetInputAsHandled(); return; }
            if (tutorialOverlay.Visible) { if (!tutorialOverlay.CloseDeployment()) tutorialOverlay.Close(); Refresh(); GetViewport().SetInputAsHandled(); return; }
            if (pauseSystemModal.Visible) { pauseSystemModal.Close(); Refresh(); GetViewport().SetInputAsHandled(); return; }
            if (tradeDesk.Visible) { tradeDesk.Close(); Refresh(); GetViewport().SetInputAsHandled(); return; }
            if (policyModal.Visible) { policyModal.Close(); Refresh(); GetViewport().SetInputAsHandled(); return; }
            if (regionBuildModal.Visible) { regionBuildModal.Close(); Refresh(); GetViewport().SetInputAsHandled(); return; }
            if (mainMenuView.Visible)
            {
                mainMenuView.Back();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (playtestGuideView.Visible) { playtestGuideView.Visible = false; Refresh(); GetViewport().SetInputAsHandled(); return; }
            if (worldWarReportModal.Visible) { worldWarReportModal.HideModal(); Refresh(); GetViewport().SetInputAsHandled(); return; }
            if (eventModal.Visible) { eventModal.HideModal(); GetViewport().SetInputAsHandled(); return; }
            if (epilogueView.Visible) { epilogueView.Visible = false; GetViewport().SetInputAsHandled(); return; }
            if (searchOverlay.Visible) { searchOverlay.Close(); GetViewport().SetInputAsHandled(); return; }
            if (contextMenu.Visible || dateJumpPanel.Visible) { HidePopovers(); GetViewport().SetInputAsHandled(); return; }
            if (worldActionPanel.CancelPreview()) { Refresh(); GetViewport().SetInputAsHandled(); return; }
            if (drawer != DrawerMode.None) { SetDrawer(DrawerMode.None); GetViewport().SetInputAsHandled(); return; }
            if (selectedRoute != null) { selectedRoute = null; Refresh(); GetViewport().SetInputAsHandled(); return; }
            OpenPauseSystemModal();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (pauseSystemModal.Visible || tradeDesk.Visible || policyModal.Visible || regionBuildModal.Visible || mainMenuView.Visible || tutorialOverlay.Visible || eventModal.Visible || worldWarReportModal.Visible || epilogueView.Visible || prologueView.Visible || grandEpilogueModal.Visible) return;

        // Ctrl/Cmd+F toggles search even while editing
        if (key.Keycode == Key.F && (key.CtrlPressed || key.MetaPressed))
        {
            if (searchOverlay.Visible) searchOverlay.Close();
            else OpenSearch();
            GetViewport().SetInputAsHandled();
            return;
        }

        // GDD 09 §5.1: Do not bleed single-key shortcuts while typing in search or save-name box
        if (searchOverlay.IsEditing || (archiveSaveNameInput != null && archiveSaveNameInput.HasFocus())) return;

        switch (key.Keycode)
        {
            case Key.Slash: OpenSearch(); break;
            case Key.Space: Toggle(); break;
            case Key.Period: SingleStep(); break;
            case >= Key.Key1 and <= Key.Key5: SetSpeed((int)key.Keycode - (int)Key.Key1); break;
            case Key.C: SetDrawer(drawer == DrawerMode.Dispatch ? DrawerMode.None : DrawerMode.Dispatch); break;
            case Key.B: SetDrawer(drawer == DrawerMode.Cabinet ? DrawerMode.None : DrawerMode.Cabinet); break;
            case Key.E: OpenTelegramOrEpilogue(); break;
            case Key.L: SetDrawer(drawer == DrawerMode.Archive ? DrawerMode.None : DrawerMode.Archive); break;
            case Key.M: SetDrawer(drawer == DrawerMode.Mods ? DrawerMode.None : DrawerMode.Mods); break;
            case Key.V: SetDrawer(drawer == DrawerMode.Diplomacy ? DrawerMode.None : DrawerMode.Diplomacy); break;
            case Key.G: SetDrawer(drawer == DrawerMode.Military ? DrawerMode.None : DrawerMode.Military); break;
            case Key.N: SetDrawer(drawer == DrawerMode.Governance ? DrawerMode.None : DrawerMode.Governance); break;
            case Key.H: SetDrawer(drawer == DrawerMode.Vision ? DrawerMode.None : DrawerMode.Vision); break;
            case Key.T: SetDrawer(drawer == DrawerMode.Theater ? DrawerMode.None : DrawerMode.Theater); break;
            case Key.Y: OpenGrandCampaign(); break;
            case Key.R: OpenTrade(); break;
            case Key.P: OpenNationalPolicy(); break;
            case Key.Tab: ToggleWorldMap(); break;
            case Key.F1: TogglePlaytestGuide(); break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    private TooltipContent BuildKpiTooltip(int idx)
    {
        if (idx == 4 && session.GrandCampaign is { Active: true } grand && InContinuation)
            return SatisfactionTooltip.Grand(grand);
        if (InContinuation && session.GrandCampaign is { } gc)
            return GrandStockTooltip.Read(gc, idx, GrandKpis[idx]);
        var d = Sim.Latest;
        var r = scenario.Rules;
        var port = Sim.Stocks.Single(s => s.Id == "S");
        var devB = RegionDevelopmentEngine.EvaluateNationalBonus(worldAtlas, session.WorldMap);
        int tradeCost = -(d?.NetChange(Cargo.Goods, reference: "TRD") ?? 0);
        int received = d?.NetChange(Cargo.Fuel, reference: "TRD") ?? 0;
        int developed = d?.NetChange(Cargo.Fuel, reference: "DEV") ?? 0;
        int policyOil = d?.NetChange(Cargo.Fuel, reference: "POL") ?? 0;
        var policy = NationalPolicyEngine.EvaluateModifiers(session.WorldMap);
        return idx switch
        {
            0 => new("仓内粮食", "全国三地储粮合计（不含在途）",
            [
                new("上海港 S", $"{Sim.Stocks.Single(s => s.Id == "S").Grain:N0} 份"),
                new("江淮工厂 F", $"{Sim.Stocks.Single(s => s.Id == "F").Grain:N0} 份"),
                new("内陆农区 A", $"{Sim.Stocks.Single(s => s.Id == "A").Grain:N0} 份"),
                new("今日农垦与商路", $"+{(d?.NetChange(Cargo.Grain, reference: "DEV") ?? 0) + (d?.NetChange(Cargo.Grain, reference: "TRD") ?? 0)} 份", ThemeTokens.Mint),
                new("日口粮消耗", $"-{scenario.Nodes.Sum(n => n.Ration)} 份/日", ThemeTokens.Amber)
            ], "农业产地每日产粮 140 份，建设现代农垦粮仓或签署粮贸协定可额外增产。", IconKind.Grain),

            1 => new("港口燃油", "上海港实存与可用结构",
            [
                new("燃油实存", $"{port.Fuel:N0} 份", ThemeTokens.Gold),
                new("其中硬预留", $"{port.Held:N0} 份", ThemeTokens.Amber),
                new("可调拨自由油", $"{port.Fuel - port.Held:N0} 份", ThemeTokens.Mint),
                new("今日炼化 / 开发 / 商路", $"+{d?.FuelOutput ?? 0} / +{developed} / +{received}", ThemeTokens.Mint),
                new("交通需求 / 政策增产", $"{d?.FuelDemand ?? 0} / +{policyOil}"),
                new("今日港存净变化", $"{d?.NetChange(Cargo.Fuel, "S") ?? 0:+0;-0;0} 份")
            ], "净变化包括今天实际到货、发车、消耗与战役补给。即时建设费用单独扣减。", IconKind.Fuel),

            2 => new("电力余量", "全国共享电网富余容量",
            [
                new("总供电", $"{(session.ActivePolicy.Power ?? r.Power) + devB.PowerMwBonus + policy.PowerMwBonus} MW（开发+{devB.PowerMwBonus} MW）", ThemeTokens.Gold),
                new("民生保障", $"-{r.CivilPower} MW"),
                new("炼化 / 制造", $"-{r.Refining} / -{r.Manufacturing} MW"),
                new("电气化铁路", d?.Electric == true ? $"-{r.RailPower} MW" : "未启用", d?.Electric == true ? ThemeTokens.Mint : ThemeTokens.Dim)
            ], "建设「区域发电与特高压网」可直接提升电网余量并节约日常交通燃油。", IconKind.Power),

            3 => new("工业开工", "江淮工厂产能利用率",
            [
                new("今日实际生产", $"+{d?.Entries.Where(e => e.Phase == Phase.Production && e.Item == Cargo.Goods).Sum(e => e.Change) ?? 0} 件"),
                new("今日易货支出", $"{tradeCost} 件", tradeCost > 0 ? ThemeTokens.Amber : ThemeTokens.Dim),
                new("厂存工业品", $"{Sim.Stocks.Single(s => s.Id == "F").Goods:N0} 件", ThemeTokens.Gold)
            ], "用于支付海外合同设备、本土区域建设与双边石油易货。", IconKind.Factory),

            _ => SatisfactionTooltip.Season(Sim)
        };
    }

    private void Refresh()
    {
        var d = Sim.Latest;
        var port = Sim.Stocks.Single(s => s.Id == "S");
        var r = scenario.Rules;
        int margin = d?.PowerMargin ?? r.Power - r.CivilPower - r.Refining - r.Manufacturing;
        int netFuel = d?.NetChange(Cargo.Fuel, "S") ?? 0;
        int netGrain = d?.NetChange(Cargo.Grain) ?? 0;
        string[] vals =
        [
            Sim.Stocks.Sum(s => s.Grain).ToString("N0"),
            port.Fuel.ToString("N0"),
            margin.ToString("+0;-0;0"),
            d == null ? "100%" : $"{100 * d.GoodsOutput / r.Manufacturing}%",
            Sim.Satisfaction.ToString("F2")
        ];
        decimal? satisfactionDelta = Sim.LastSatisfactionChange;
        string[] deltas =
        [
            d == null ? "初始" : netGrain.ToString("+0;-0;0"),
            d == null ? "初始" : netFuel.ToString("+0;-0;0"),
            d?.Electric == true ? "电气" : "标准",
            $"{Sim.Stocks.Single(s => s.Id == "F").Goods:N0}件",
            Sim.LastSatisfactionChange?.ToString("+0.00;-0.00;0.00") ?? (Sim.Day == 0 ? "初始" : "")
        ];
        GrandStockReading[]? readings = null;
        if (InContinuation && session.GrandCampaign is { } ledger)
        {
            readings = GrandStockReading.Read(ledger);
            for (int i = 0; i < readings.Length; i++)
            {
                var reading = readings[i];
                vals[i] = reading.Current.ToString("N0");
                deltas[i] = reading.Settlement switch
                {
                    null => "—",
                    { Unmet: > 0 } line => $"缺 {line.Unmet}",
                    { Overflow: > 0 } line => $"溢 {line.Overflow}",
                    { Closing: 0 } => "空仓",
                    var line => line.Stored.ToString("+0;-0;0")
                };
            }
            vals[4] = ledger.Satisfaction.ToString("F2");
            satisfactionDelta = GrandSatisfaction.Read(ledger)?.LatestNet / 100m;
            deltas[4] = satisfactionDelta?.ToString("+0.00;-0.00;0.00") ?? "";
        }
        for (int i = 0; i < 5; i++)
        {
            kpiNames[i].Text = (InContinuation ? GrandKpis : SeasonKpis)[i];
            kpiValues[i].Text = vals[i];
            kpiDeltas[i].Text = deltas[i];
            var tint = readings != null && i < 4 ? readings[i].Settlement switch
            {
                null => ThemeTokens.Dim,
                { Unmet: > 0 } => ThemeTokens.Alert,
                { Closing: 0 } or { Overflow: > 0 } or { Stored: < 0 } => ThemeTokens.Amber,
                _ => ThemeTokens.Mint
            } : (i == 1 && netFuel < 0) || (i == 0 && netGrain < 0) || (i == 4 && satisfactionDelta < 0)
                ? ThemeTokens.Alert : ThemeTokens.Mint;
            kpiDeltas[i].AddThemeColorOverride("font_color", tint);
        }
        if (watchingKpi >= 0 && tooltip.Visible)
        {
            var hovered = watchingKpi == 4 ? satisfactionPill : stockPills[watchingKpi];
            tooltip.ShowAt(BuildKpiTooltip(watchingKpi), hovered.GlobalPosition + new Vector2(0, 44));
        }
        if (InContinuation) ((SegmentBarWidget)fuelMiniBar).SetValues(session.AvailableWorldSupply.Fuel, 0, 80000);
        else ((SegmentBarWidget)fuelMiniBar).SetValues(port.Fuel - port.Held, port.Held, Math.Max(10000, port.Fuel));

        dateLabel.Text = Sim.CurrentDate.ToString("yyyy / MM / dd");
        phaseBadge.Text = Sim.Complete ? "终" : Sim.Day == 0 ? "晨" : "晚";
        playBtn.Text = playing ? "   暂停" : "   运行";
        playGlyph.Kind = playing ? IconKind.Pause : IconKind.Play;
        bool grandFinished = InContinuation && session.StrategyDirective.Mode != VictoryMode.Sandbox
            && session.GrandCampaign is { Reached1949End: true };
        playBtn.Disabled = (Sim.Complete && !InContinuation) || grandFinished;
        stepBtn.Disabled = finishBtn.Disabled = (Sim.Complete && !InContinuation) || grandFinished;
        finishBtn.Text = InContinuation ? "下一事件" : "下一封来电";
        finishBtn.TooltipText = InContinuation ? "推进至下一事件，最多 365 天" : "推进至来电、战况变化或季末";
        if (InContinuation)
        {
            dateLabel.Text = session.GrandCampaign!.Date.ToString("yyyy / MM / dd");
            phaseBadge.Text = "续";
        }
        for (int i = 0; i < speedBtns.Count; i++) ThemeTokens.StyleButton(speedBtns[i], i == speed);

        // Context-aware top milestone strip (D1–D65 during First Season vs Live Grand Strategy indicators in 1936–1949+)
        if (InContinuation && session.GrandCampaign is { } gcStrip)
        {
            int projActive = gcStrip.ActiveProjects?.Length ?? 0;
            int projDone = gcStrip.CountBuiltNationalProjects();
            int blkCount = session.TheaterDirective.BlockedZones?.Length ?? 0;
            bool hasPending = gcStrip.PendingDecision != null;
            int atWarCnt = session.WorldMap != null ? WorldMapEngine.GetAtWarNations(session.WorldMap).Length : 0;
            (string Text, Color Col, Color Bg, Color Border)[] grandPills =
            [
                ($"{gcStrip.Date.Year} 年", ThemeTokens.GoldBright, ThemeTokens.InkGlass, ThemeTokens.Brass),
                (gcStrip.SubstitutionComplete ? "替代达产 ✓" : $"替代 {gcStrip.DomesticSubstitutionProgress}%", gcStrip.SubstitutionComplete ? ThemeTokens.Mint : ThemeTokens.Amber, ThemeTokens.InkGlass, ThemeTokens.BrassLine),
                (projActive > 0 ? $"在建工程 {projActive}" : $"工程 {projDone}/6", projActive > 0 ? ThemeTokens.GoldBright : ThemeTokens.Mint, ThemeTokens.InkGlass, ThemeTokens.BrassLine),
                (blkCount > 0 ? $"海区封锁 {blkCount}" : "航道畅通", blkCount > 0 ? ThemeTokens.Alert : ThemeTokens.Mint, blkCount > 0 ? new Color("4f291ee8") : ThemeTokens.InkGlass, blkCount > 0 ? ThemeTokens.Alert : ThemeTokens.BrassLine),
                (atWarCnt > 0 ? $"交战 {atWarCnt} 国" : "全局和平", atWarCnt > 0 ? ThemeTokens.Alert : ThemeTokens.Mint, atWarCnt > 0 ? new Color("4f291ee8") : ThemeTokens.InkGlass, atWarCnt > 0 ? ThemeTokens.Alert : ThemeTokens.BrassLine),
                ($"联署 {gcStrip.CoalitionStageIndex} 阶", gcStrip.CoalitionStageIndex >= 3 ? ThemeTokens.Amber : ThemeTokens.Foreground, ThemeTokens.InkGlass, ThemeTokens.BrassLine),
                (hasPending ? "待批提案 !" : "无待批提案", hasPending ? ThemeTokens.GoldBright : ThemeTokens.Dim, hasPending ? new Color("4f291ee8") : ThemeTokens.InkGlass, hasPending ? ThemeTokens.GoldBright : ThemeTokens.BrassLine)
            ];
            for (int mi = 0; mi < milestonePills.Count && mi < grandPills.Length; mi++)
            {
                var gp = grandPills[mi];
                milestonePills[mi].Sub.Text = gp.Text;
                milestonePills[mi].Sub.AddThemeColorOverride("font_color", gp.Col);
                milestonePills[mi].Btn.AddThemeStyleboxOverride("normal", ThemeTokens.MakeFlat(gp.Bg, gp.Border, 14, 1));
            }
        }
        else
        {
            foreach (var m in milestonePills)
            {
                bool done = Sim.Day >= m.Day;
                int left = m.Day - Sim.Day;
                bool urgent = !done && left <= 5;
                m.Sub.Text = done ? $"{m.ShortName} ✓" : $"{m.ShortName} D{m.Day}";
                m.Sub.AddThemeColorOverride("font_color", done ? ThemeTokens.Mint : urgent ? ThemeTokens.GoldBright : ThemeTokens.Foreground);
                if (done)
                    m.Btn.AddThemeStyleboxOverride("normal", ThemeTokens.MakeFlat(new Color("0d2d2b"), new Color("8adab955"), 14, 1));
                else if (urgent)
                    m.Btn.AddThemeStyleboxOverride("normal", ThemeTokens.MakeFlat(new Color("4f291ee8"), ThemeTokens.Amber, 14, 1));
                else
                    m.Btn.AddThemeStyleboxOverride("normal", ThemeTokens.MakeFlat(ThemeTokens.InkGlass, ThemeTokens.BrassLine, 14, 1));
            }
        }

        // Spawn crisp floating KPI deltas ONLY on live single-day advances (never on multi-day jumps or behind wide overlays)
        int curGrain = Sim.Stocks.Sum(s => s.Grain);
        int curGoods = Sim.Stocks.Single(s => s.Id == "F").Goods;
        bool inBureauOverlay = IsBureauDrawer(drawer) || drawer == DrawerMode.Cabinet || playtestGuideView.Visible || prologueView.Visible;
        if (lastDeltaDay >= 0 && Sim.Day - lastDeltaDay == 1 && !inBureauOverlay && feedbackOverlay != null)
        {
            int dGrain = curGrain - lastGrainSnap;
            int dFuel = port.Fuel - lastFuelSnap;
            int dGoods = curGoods - lastGoodsSnap;
            decimal dSat = Sim.Satisfaction - lastSatSnap;
            if (Math.Abs(dGrain) >= 50)
                feedbackOverlay.SpawnKpiDelta(0, dGrain.ToString("+0;-0"), dGrain > 0 ? ThemeTokens.Mint : ThemeTokens.Alert);
            if (Math.Abs(dFuel) >= 150)
                feedbackOverlay.SpawnKpiDelta(1, dFuel.ToString("+0;-0"), dFuel > 0 ? ThemeTokens.GoldBright : ThemeTokens.Alert);
            if (Math.Abs(dGoods) >= 100)
                feedbackOverlay.SpawnKpiDelta(3, dGoods.ToString("+0;-0"), dGoods > 0 ? ThemeTokens.Mint : ThemeTokens.Amber);
            if (Math.Abs(dSat) >= 0.5m)
                feedbackOverlay.SpawnKpiDelta(4, dSat.ToString("+0.00;-0.00"), dSat > 0 ? ThemeTokens.Mint : ThemeTokens.Alert);
        }
        lastDeltaDay = Sim.Day;
        lastGrainSnap = curGrain;
        lastFuelSnap = port.Fuel;
        lastGoodsSnap = curGoods;
        lastSatSnap = Sim.Satisfaction;

        // Left rail active state + unread telegram badge + unified bureau hub state
        foreach (var (mode, btn) in railBtns)
        {
            bool active = drawer == mode && (mode != DrawerMode.None || worldMapMode) && !eventModal.Visible && !epilogueView.Visible;
            if (btn.HasMeta("glyph"))
            {
                ThemeTokens.StyleGhostTab(btn, active);
                var glyph = (IconGlyph)btn.GetMeta("glyph");
                btn.GetChild<Label>(1).AddThemeColorOverride("font_color", active ? ThemeTokens.Ink : ThemeTokens.PaperLight);
                glyph.Tint = active ? ThemeTokens.Ink : ThemeTokens.Gold;
                glyph.QueueRedraw();
            }
            else
            {
                ThemeTokens.StyleButton(btn, active: active);
            }
        }
        bool tgActive = eventModal.Visible || epilogueView.Visible || drawer == DrawerMode.Inbox;
        ThemeTokens.StyleGhostTab(telegramRailBtn, tgActive);
        var tgGlyphObj = (IconGlyph)telegramRailBtn.GetMeta("glyph");
        telegramRailBtn.GetChild<Label>(1).AddThemeColorOverride("font_color",tgActive ? ThemeTokens.Ink : ThemeTokens.PaperLight);
        tgGlyphObj.Tint = tgActive ? ThemeTokens.Ink : ThemeTokens.Gold;
        tgGlyphObj.QueueRedraw();
        telegramUnreadDot.Visible = !tgActive && (ScenarioEvents.GetPendingDecision(session) != null || Sim.Complete);

        bool inBureau = IsBureauDrawer(drawer);
        bureauNavBar.Visible = inBureau;
        if (inBureau) bureauNavBar.Bind(BureauKeyFor(drawer), session);

        bool wideOverlay = inBureau || drawer == DrawerMode.Cabinet || playtestGuideView.Visible;
        bureauBackdrop.Visible = wideOverlay;
        milestoneStrip.Visible = !wideOverlay;

        bool thActive = drawer == DrawerMode.Theater;
        int blkCnt = session.TheaterDirective.BlockedZones?.Length ?? 0;
        theaterPillBtn.Text = blkCnt > 0 ? $"东亚·封{blkCnt}(T)" : "东亚15区(T)";
        ThemeTokens.StyleButton(theaterPillBtn, active: thActive, primary: thActive);

        var polNow = NationalPolicyEngine.GetState(session.WorldMap);
        policyPillBtn.Text = polNow.ActiveFocus != null
            ? $"国策 {polNow.ActiveFocus.ProgressPct}% (P)"
            : $"国策·{polNow.PoliticalPower}PP (P)";
        ThemeTokens.StyleButton(policyPillBtn, active: policyModal.Visible,
            primary: !policyModal.Visible && polNow.ActiveFocus == null && (polNow.CompletedFocusIds?.Length ?? 0) < 9);

        bool visActive = drawer == DrawerMode.Vision;
        string modeTag = session.StrategyDirective.Mode == VictoryMode.Sandbox ? "沙盒" : "愿景";
        visionPillBtn.Text = $"档案馆 · {modeTag} (H)";
        ThemeTokens.StyleButton(visionPillBtn, active: visActive, primary: visActive);

        worldMapPillBtn.Text = worldMapMode ? "去长三角 (Tab)" : "回世界图 (Tab)";
        ThemeTokens.StyleButton(worldMapPillBtn);

        ThemeTokens.StyleButton(grandQuickBtn, active: drawer == DrawerMode.Grand, primary: Sim.Complete && drawer != DrawerMode.Grand);
        ThemeTokens.StyleButton(menuQuickBtn, active: pauseSystemModal.Visible || mainMenuView.Visible);
        if (playtestGuideView.Visible)
            playtestGuideView.Bind(session);

        // Toggle active map canvas layer (1936 Global Political World Map vs Yangtze Dispatch Map)
        var wmState = session.EnsureWorldMap(worldAtlas);
        audioManager?.SetWarMood(WorldMapEngine.GetAtWarNations(wmState).Length > 0);
        worldMapCanvas.Visible = worldMapMode;
        mapCanvas.Visible = !worldMapMode;
        if (worldMapMode) worldMapCanvas.BindState(wmState, selectedWorldRegion, worldMapLens, session.TheaterDirective.BlockedZones);

        objectiveHud.Visible = !worldMapMode && drawer == DrawerMode.None && !pauseSystemModal.Visible && !confirmDialog.Visible
            && !mainMenuView.Visible && !tutorialOverlay.Visible
            && !eventModal.Visible && !worldWarReportModal.Visible && !epilogueView.Visible && !playtestGuideView.Visible
            && !prologueView.Visible && !grandEpilogueModal.Visible;
        if (objectiveHud.Visible)
            objectiveHud.Bind(SituationDirector.Evaluate(session, eastAsiaMap));

        // Right inspector (tri-mode: World Nation/Warfare Inspector vs Route Inspector vs Domestic Node Inspector)
        inspectorPanel.Size = new(334, worldMapMode ? 700 : 594);
        var decision = ScenarioEvents.GetPendingDecision(session);
        objective.Text = InContinuation
            ? (session.GrandCampaign?.PendingDecision != null ? "待批提案  ·  点击打开拍板" : "大战略续局  ·  空格实时推演 / Y 工程")
            : decision != null ? $"处理来电  ·  {decision.Title}" : Sim.Complete ? "查看首季结算"
            : Sim.Day < r.ContractDay ? $"第 {r.ContractDay} 日前  ·  规划燃油合同"
            : Sim.Day < r.SowDay ? $"第 {r.SowDay} 日前  ·  核对春耕油车" : "推进一天  ·  查看供油情况";
        objective.Position = worldMapMode ? new(1268,245) : new(1250,716);
        objective.Size = worldMapMode ? new(298,48) : new(334,58);
        inspArt.GetParent<Panel>().Size = new(298,worldMapMode ? 62 : 122);
        inspArt.Size = new(294,worldMapMode ? 58 : 118);
        objective.Visible = (!worldMapMode || inspectorOpen) && !wideOverlay && !objectiveHud.Visible;
        inspectorPanel.Visible = inspectorOpen && !wideOverlay;
        inspectorToggle.Visible = !wideOverlay;
        inspectorToggle.Text = inspectorOpen ? "收起" : "检视";
        inspectorToggle.Position = inspectorOpen ? new(1528, 86) : new(1524, 78);

        worldActionPanel.Visible = worldMapMode;
        inspArt.Visible = !worldMapMode;
        nationEmblemBanner.Visible = worldMapMode;
        inspActionBtn.Visible = !worldMapMode;
        inspSecondaryBtn.Visible = !worldMapMode;
        inspHint.GetParent<Panel>().Visible = !worldMapMode;

        if (worldMapMode)
        {
            var reg = worldAtlas.FindRegion(selectedWorldRegion) ?? worldAtlas.Regions[0];
            string ctrlCode = WorldMapEngine.GetRegionController(worldAtlas, wmState, reg.Id);
            var ownerNat = worldAtlas.Nation(reg.OwnerCode);
            var ctrlNat = worldAtlas.Nation(ctrlCode);
            bool isOwn = ctrlCode == WorldMapEngine.PlayerNationCode;
            bool isForeignOccupiedByUs = isOwn && reg.OwnerCode != WorldMapEngine.PlayerNationCode;
            string dipTargetCode = isOwn ? reg.OwnerCode : ctrlCode;
            var dipTarget = worldAtlas.Nation(dipTargetCode);
            var rel = wmState.NationRelations.GetValueOrDefault(dipTargetCode, WorldDiplomaticStatus.Neutral);
            int opinion = wmState.NationOpinions.GetValueOrDefault(dipTargetCode, 0);
            int enemyStr = wmState.NationStrength.GetValueOrDefault(dipTargetCode, dipTarget.MilitaryPower);
            int chnStr = wmState.NationStrength.GetValueOrDefault("CHN", 950);


            inspKicker.Text = $"世界地图  /  {ctrlNat.EraLabel}";
            inspTitle.Text = reg.Name;
            inspTitle.AddThemeFontSizeOverride("font_size", reg.Name.Length > 7 ? 19 : 24);
            inspSub.Text = ctrlCode == reg.OwnerCode
                ? $"{ownerNat.Name} · 首都 {ownerNat.CapitalName} · {(reg.IsCoastal ? "临海" : "内陆")}"
                : $"原属 {ownerNat.Name} · 现由 {ctrlNat.Name} 军事控制";
            inspBarLabel.Text = dipTargetCode == "CHN"
                ? $"我方军力    {chnStr} / {ctrlNat.MilitaryPower}"
                : $"军力    我方 {chnStr}    /    {dipTarget.Name} {enemyStr}";
            inspArt.Texture = reg.IsCoastal ? portArt : train;
            inspArt.Visible = false;
            nationEmblemBanner.Visible = true;
            nationEmblemBanner.Bind(ctrlNat, rel, isForeignOccupiedByUs, ownerNat.Name);
            if (dipTargetCode == "CHN") ((SegmentBarWidget)inspBar).SetValues(chnStr, 0, ctrlNat.MilitaryPower);
            else ((SegmentBarWidget)inspBar).SetValues(chnStr, enemyStr, chnStr + enemyStr);

            string[] wLabels = ["实控 / 威胁", "外交与好感", "全国军力", "石油 / 工业", "战局态势"];
            var opOnReg = WorldMapEngine.FindActiveOperationForRegion(wmState, reg.Id);
            if (isOwn) wLabels[2] = "驻防兵力";
            if (dipTargetCode == "CHN") wLabels[1] = "区域开发";
            if (opOnReg != null)
            {
                var (ours, enemy) = WorldMapEngine.FrontlineBalance(worldAtlas, wmState, opOnReg);
                inspBarLabel.Text = $"前线兵力    我方 {ours}    /    {dipTarget.Name} {enemy}";
                ((SegmentBarWidget)inspBar).SetValues(ours, enemy, Math.Max(1, ours + enemy));
                if (SelectedFront() is { } front)
                    objective.Text = front.IsPlayerAttack
                        ? front.SupplyDelayDays > 0 ? "等待补给  ·  推进 1 日" : $"跟进攻势  ·  推进 1 日（余 {front.DaysRemaining} 日）"
                        : $"增援守军  ·  距决战 {front.DaysRemaining} 日";
            }
            int thVal = WorldMapEngine.GetNationThreat(wmState, dipTargetCode);
            bool inCoal = WorldMapEngine.IsInCoalition(wmState, dipTargetCode);
            int readyDay = WorldMapEngine.GetWarReadyDay(wmState, dipTargetCode);
            int truceDay = WorldMapEngine.GetTruceUntilDay(wmState, dipTargetCode);
            string statusLine = opOnReg != null
                ? $"{(opOnReg.IsPlayerAttack ? "强攻" : "反扑")} {opOnReg.ProgressPct}% (剩{opOnReg.DaysRemaining}日)"
                : isForeignOccupiedByUs ? "已占领控制"
                : isOwn ? "我方核心防区"
                : rel == WorldDiplomaticStatus.AtWar && wmState.CurrentDay < readyDay ? $"战备中 (剩{readyDay - wmState.CurrentDay}日)"
                : wmState.CurrentDay < truceDay ? $"休战中 (剩{truceDay - wmState.CurrentDay}日)"
                : WorldMapEngine.CanStrikeRegion(worldAtlas, wmState, reg.Id) ? "海空/陆地可达" : "内陆暂不可达";
            int effOil = RegionDevelopmentEngine.GetEffectiveRegionOilYield(worldAtlas, wmState, reg.Id);
            int effInd = RegionDevelopmentEngine.GetEffectiveRegionIndustryYield(worldAtlas, wmState, reg.Id);
            int regLv = RegionDevelopmentEngine.GetRegionDev(wmState, reg.Id).TotalLevels;
            string[] wVals =
            [
                dipTargetCode == "CHN" ? ctrlNat.Name : $"{ctrlNat.Name} · 威{thVal}",
                dipTargetCode == "CHN" ? $"本土 · 开发 {regLv} 级" : $"{WorldMapCanvas.StatusLabel(rel)}{(inCoal ? "·联防" : "")} ({opinion:+0;-0;0})",
                isOwn ? $"{WorldMapEngine.GarrisonPower(worldAtlas, wmState, reg.Id)} · {WorldMapEngine.GetFormations(wmState).Count(f => WorldMapEngine.IsStationed(wmState, f, reg.Id))} 支编队" : $"{chnStr} vs {enemyStr}",
                $"油 {effOil} · 工 {effInd}",
                statusLine
            ];
            for (int i = 0; i < 5; i++)
            {
                inspRowLabels[i].Text = wLabels[i];
                inspValues[i].Text = wVals[i];
            }

            worldActionPanel.Bind(wmState, reg.Id, supply: session.AvailableWorldSupply);
        }
        else if (selectedRoute is string routeId)
        {
            var edge = scenario.Routes.Single(e => e.Id == routeId);
            bool closed = session.ActivePolicy.Closed?.Contains(routeId) ?? false;
            var onEdge = (d?.Transit ?? []).Where(b => (b.RouteId ?? scenario.Edge(b.From, b.To).Id) == routeId).ToArray();
            int fuelOnEdge = onEdge.Where(b => b.Cargo == Cargo.Fuel).Sum(b => b.Amount);
            int grainOnEdge = onEdge.Where(b => b.Cargo == Cargo.Grain).Sum(b => b.Amount);
            int totalOnEdge = onEdge.Sum(b => b.Amount);

            inspKicker.Text = edge.Relief
                ? $"扩展备用线  /  {edge.SourcePack ?? "MOD"}"
                : edge.Sea ? "远洋航线  /  线路档案" : "干线铁路  /  线路档案";
            inspTitle.Text = edge.Name;
            inspTitle.AddThemeFontSizeOverride("font_size", edge.Name.Length > 7 ? 20 : 26);
            string dirSym = edge.Sea || edge.OneWay ? "→" : "↔";
            inspSub.Text = $"{edge.Id} · {scenario.Site(edge.From).Name} {dirSym} {scenario.Site(edge.To).Name}";
            inspBarLabel.Text = "在途载量占比（绿粮 / 琥珀油）";
            inspArt.Texture = edge.Sea ? portArt : train;
            ((SegmentBarWidget)inspBar).SetValues(grainOnEdge, fuelOnEdge, Math.Max(edge.Capacity, totalOnEdge));

            string[] rLabels = [edge.Relief ? "备用日载量" : "共享日载量", "单向运期", "当前在途量", "在途批次数", "线路状态"];
            string[] rVals =
            [
                $"{edge.Capacity:N0} 份/日",
                edge.Sea ? "按合同航期" : $"{edge.Days} 天",
                $"{totalOnEdge:N0} 份",
                $"{onEdge.Length} 批",
                closed ? "已封闭" : edge.Relief && !Sim.Plan.AllowRelief ? "待启用分流" : "畅通"
            ];
            for (int i = 0; i < 5; i++)
            {
                inspRowLabels[i].Text = rLabels[i];
                inspValues[i].Text = rVals[i];
            }
            inspHint.Text = closed
                ? "该线路已封闭：非锁线粮运将自动绕行，锁线春耕油车将原地待命。"
                : edge.Relief
                    ? (Sim.Plan.AllowRelief
                        ? $"已启用备用线分流：主线满载时每日可额外发运 {edge.Capacity:N0} 份燃油，保住春耕窗口。"
                        : "未开启备用线分流：不影响原有基准路线；需在「调度工作台」启用分流方投入运营。")
                    : edge.Sea
                        ? (Sim.ExpectedArrival is DateOnly eta ? $"已签合同油船预计 {eta:MM月dd日} 抵上海港卸货。" : "尚未签订海外燃油合同。")
                        : $"双向列车共用 {edge.Capacity:N0} 份/日载量池，对向加运会直接挤占车次。";
            inspActionBtn.Text = "查看车次时刻表 →";
            inspSecondaryBtn.Text = edge.Sea ? "返回港口" : closed ? "恢复通行" : "封闭线路";
            ThemeTokens.StyleButton(inspSecondaryBtn, active: closed, danger: !edge.Sea && !closed);
        }
        else
        {
            string[] nLabels = ["仓内粮食", "燃油实存", "硬预留量", "工业品", "待收批次"];
            for (int i = 0; i < 5; i++) inspRowLabels[i].Text = nLabels[i];

            var site = scenario.Site(selected);
            inspKicker.Text = selected == "O" ? "境外海域  /  供应端点" : "东亚战区  /  长三角网络";
            inspTitle.Text = site.Name;
            inspTitle.AddThemeFontSizeOverride("font_size", site.Name.Length > 7 ? 20 : 26);
            inspBarLabel.Text = "库存与预留结构";
            inspSub.Text = selected switch
            {
                "S" => "S · 现代化港口与铁路核心枢纽",
                "A" => "A · 主粮产地与春耕用油受援区",
                "F" => "F · 工业品制造与对外设备交付",
                _ => "O · 境外合同油港（卸货前不计入资产）"
            };
            inspArt.Texture = selected == "O" ? portArt : train;

            int incoming = d?.Transit.Count(b => b.To == selected) ?? 0;
            if (selected == "O")
            {
                foreach (var l in inspValues) l.Text = "境外未知";
                inspValues[4].Text = incoming.ToString();
                ((SegmentBarWidget)inspBar).SetValues(0, 0, 1);
                inspHint.Text = Sim.ExpectedArrival is DateOnly eta
                    ? $"已签合同油船预计 {eta:MM月dd日} 抵港，完成卸货后方计入国内可用库存。"
                    : "尚未签署海外扩建合同。可前往「调度」比较三种合同方案。";
                inspActionBtn.Text = "比较合同方案 →";
            }
            else
            {
                var st = Sim.Stocks.Single(s => s.Id == selected);
                int[] nums = [st.Grain, st.Fuel, st.Held, st.Goods, incoming];
                for (int i = 0; i < 5; i++) inspValues[i].Text = nums[i].ToString("N0");
                ((SegmentBarWidget)inspBar).SetValues(st.Fuel - st.Held, st.Held, Math.Max(st.Fuel, selected == "A" ? 3000 : 10000));
                inspHint.Text = selected switch
                {
                    "S" => $"自由可调拨 {st.Fuel - st.Held:N0} 份 · 点击主干铁路线可查载量与封路",
                    "A" => $"春耕需 {r.FarmDemand:N0} 份（D{r.SowDay}晨播种，晚到一天即失半数）",
                    _ => $"额定日产 {r.Manufacturing} 件 · 供电优先级可在调度工作台调整"
                };
                inspActionBtn.Text = selected == "A" ? "调度春耕油车 →" : "进入调度工作台 →";
            }
            inspSecondaryBtn.Text = "车次表";
            ThemeTokens.StyleButton(inspSecondaryBtn);
        }

        if (!worldMapMode && InContinuation && session.GrandCampaign is { } national)
        {
            inspKicker.Text = $"首季档案  /  第 {Sim.Day} 日快照";
            inspBarLabel.Text = selectedRoute == null ? "历史库存与预留" : "历史线路记录";
            inspHint.Text = $"以上为首季记录，不再调拨。续局 D{national.Day} 全国燃油实存 {national.Fuel:N0} 份。";
            inspActionBtn.Text = "查看续局全国日账 →";
            inspSecondaryBtn.Text = "档案库";
            ThemeTokens.StyleButton(inspSecondaryBtn);
        }

        // Bottom-left Advisor Toast (live portrait & contextual message across First Season AND Grand Campaign!)
        int mIdx = CabinetView.SuggestMinisterIndex(session);
        var mp = CabinetView.BuildLiveProfiles(session)[mIdx];
        if (InContinuation && session.GrandCampaign is { } gcToast)
        {
            if (gcToast.PendingDecision is { } pd)
            {
                int adv = Math.Clamp(pd.AdvisorIndex, 0, cabinetPortraits.Length - 1);
                var advProf = CabinetView.BuildLiveProfiles(session)[adv];
                toastPortrait.SetTexture(cabinetPortraits[adv]);
                toastName.Text = advProf.Name;
                toastTag.Text = "待批提案";
                toastText.Text = $"点击批复《{pd.Title.Trim('《', '》')}》（{pd.TriggerDate:yyyy-MM-dd}）。";
            }
            else if (WorldMapEngine.GetAtWarNations(wmState).Length > 0)
            {
                toastPortrait.SetTexture(cabinetPortraits[3]);
                toastName.Text = "白虎";
                toastTag.Text = "战时简报";
                toastText.Text = $"当前与 {WorldMapEngine.GetAtWarNations(wmState).Length} 国交战，按空格实时推进战线或点军务调遣编队。";
            }
            else if (gcToast.ActiveProjects is { Length: > 0 } ap)
            {
                toastPortrait.SetTexture(cabinetPortraits[1]);
                toastName.Text = "精卫";
                toastTag.Text = "国家工程";
                toastText.Text = $"「{ap[0].Name}」施工进度 {ap[0].ProgressPct}%（剩 {ap[0].DaysRemaining} 日），点击查看工程队列。";
            }
            else
            {
                toastPortrait.SetTexture(cabinetPortraits[0]);
                toastName.Text = "麒麟";
                toastTag.Text = "大战略";
                toastText.Text = $"{gcToast.Date:yyyy年M月} · {gcToast.WorldOrderTitle}。空格可实时推进，按 Y 立项国家工程。";
            }
        }
        else
        {
            toastPortrait.SetTexture(cabinetPortraits[mIdx]);
            toastName.Text = mp.Name;
            toastTag.Text = decision != null ? "待处理" : "首季目标";
            toastText.Text = decision != null ? $"点击处理《{decision.Title}》。先选方案，查看影响后确认回电。"
                : Sim.Complete ? "点击查看本季结算与复盘。"
                : Sim.Day < r.ContractDay ? "调度台可预演买油方案。空格运行，遇到来电会自动暂停。"
                : Sim.Day < r.SowDay ? $"保持交通供油，确保第 {r.SowDay} 日前送达 {r.FarmDemand:N0} 份春耕油。点击查车次。"
                : mp.Headline;
        }

        // Bottom-center lenses & timeline (context-aware labels & 14-year progress bar!)
        int slot = 0;
        foreach (var (l, b) in lensBtns)
        {
            b.Visible = !worldMapMode || l is not (MapLens.Grain or MapLens.Risk);
            if (!b.Visible) continue;
            b.Text = worldMapMode
                ? l switch { MapLens.Overview => "政区", MapLens.Fuel => "石油", MapLens.Diplomacy => "外交", _ => "军事" }
                : l switch { MapLens.Overview => "综合", MapLens.Fuel => "燃油", MapLens.Grain => "粮食", MapLens.Risk => "风险", MapLens.Diplomacy => "外交", _ => "军务" };
            b.Position = new(12 + slot++ * (worldMapMode ? 72 : 48), 10);
            b.Size = new(worldMapMode ? 68 : 44, 26);
            var mapped = l switch { MapLens.Fuel => WorldMapLens.Oil, MapLens.Diplomacy => WorldMapLens.Diplomacy,
                MapLens.Military => WorldMapLens.Military, _ => WorldMapLens.Political };
            ThemeTokens.StyleButton(b, worldMapMode ? worldMapLens == mapped : lens == l);
        }
        tickerText.Text = worldMapMode && d == null ? "先处理来电，再安排燃油合同" : DailyMessage(d);
        ((TimelineWidget)timelineBar).SetProgress(Sim.Day, scenario.Duration);
        dayCounter.Text = $"第 {Sim.Day:00} / {scenario.Duration} 日";
        statusChips.Text = $"累计缺油 {Sim.TotalFuelGap:N0}   ·   春耕完成 {(r.FarmDemand > 0 ? 100 * Sim.Planted / r.FarmDemand : 100)}%   ·   在途燃油 {d?.DomesticTransit(Cargo.Fuel) ?? 0:N0}   ·   信任 {Sim.Trust} / 危机 {Sim.Crisis}";
        if (InContinuation && session.GrandCampaign is { } grand)
        {
            ((TimelineWidget)timelineBar).SetProgress(Math.Min(grand.Day, 5114), 5114);
            dayCounter.Text = $"{grand.Date:yyyy年} · 第 {grand.Day} 日";
            tickerText.Text = grand.PendingDecision?.Title ?? grand.WorldOrderTitle;
            int activeProj = grand.ActiveProjects?.Length ?? 0;
            statusChips.Text = $"大战略  ·  财政 {grand.Treasury:N0}  ·  燃油 {grand.Fuel:N0}  ·  工程 {(activeProj > 0 ? $"在建 {activeProj}" : $"{grand.CountBuiltNationalProjects()}/6")}  ·  空格实时推演 / Y 规划";
        }
        statusChips.AddThemeColorOverride("font_color", Sim.TotalFuelGap > 0 || (Sim.Complete && !Sim.Won) ? ThemeTokens.Alert : ThemeTokens.Mint);
        branchTag.Text = compiledContent.LoadedPacks.Length > 0
            ? $"{session.BranchLabel}  ·  MOD+{compiledContent.LoadedPacks.Length}  ·  #{session.Sequence}"
            : $"{session.BranchLabel}  ·  指令 #{session.Sequence}";

        // Workbenches
        dispatchPanel.Visible = drawer == DrawerMode.Dispatch;
        cabinetView.Visible = drawer == DrawerMode.Cabinet;
        newsInboxView.Visible = drawer == DrawerMode.Inbox;
        diplomacyView.Visible = drawer == DrawerMode.Diplomacy;
        militaryView.Visible = drawer == DrawerMode.Military;
        governanceView.Visible = drawer == DrawerMode.Governance;
        visionView.Visible = drawer == DrawerMode.Vision;
        theaterView.Visible = drawer == DrawerMode.Theater;
        grandView.Visible = drawer == DrawerMode.Grand;
        archivePanel.Visible = drawer == DrawerMode.Archive;
        presetPanel.Visible = drawer == DrawerMode.Presets;
        modManagerView.Visible = drawer == DrawerMode.Mods;

        if (dispatchPanel.Visible) RefreshDispatch();
        if (cabinetView.Visible) cabinetView.Bind(session);
        if (newsInboxView.Visible) newsInboxView.Bind(session);
        if (diplomacyView.Visible) diplomacyView.Bind(session);
        if (militaryView.Visible) militaryView.Bind(session);
        if (governanceView.Visible) governanceView.Bind(session);
        if (visionView.Visible) visionView.Bind(session);
        if (theaterView.Visible) theaterView.Bind(session);
        if (grandView.Visible) grandView.Bind(session);
        if (archivePanel.Visible) RefreshArchive();
        if (presetPanel.Visible)
        {
            for (int i = 0; i < presetBtns.Count; i++) ThemeTokens.StyleButton(presetBtns[i], i == planIndex);
        }

        // Push state to living map canvas (including live draft route preview & selected route!)
        var preview = new DraftMapPreview(dispatchPanel.Visible, draftViaFactory, draftExtraGrain, draftContract, draftEscort, draftAllowRelief);
        mapCanvas.BindState(session, selected, selectedRoute, lens, preview, playing);
    }

    private void RefreshDispatch()
    {
        bool canContract = session.CanModify(CommandKind.SetContract);
        bool canEscort = session.CanModify(CommandKind.SetEscort);
        bool canSowing = session.CanModify(CommandKind.SetSowing);
        bool active = !Sim.Complete;

        dispRevision.Text = $"版本 D{Sim.Day:00}#{session.Sequence}";

        btnPort.Disabled = btnRail.Disabled = btnSmall.Disabled = !canContract;
        ThemeTokens.StyleButton(btnPort, draftContract == "port");
        ThemeTokens.StyleButton(btnRail, draftContract == "rail");
        ThemeTokens.StyleButton(btnSmall, draftContract == "small");

        btnEscortOn.Disabled = !canEscort || draftContract == "small";
        btnEscortOff.Disabled = !canEscort;
        ThemeTokens.StyleButton(btnEscortOn, draftEscort);
        ThemeTokens.StyleButton(btnEscortOff, !draftEscort);

        int effRes = draftReserve ?? scenario.Rules.FarmDemand;
        btnRes0.Disabled = btnRes1k.Disabled = btnRes2k.Disabled = !canSowing;
        ThemeTokens.StyleButton(btnRes0, effRes == 0);
        ThemeTokens.StyleButton(btnRes1k, effRes == 1000);
        ThemeTokens.StyleButton(btnRes2k, effRes >= 2000);

        btnDirect.Disabled = btnViaF.Disabled = btnGrain0.Disabled = btnGrain1k.Disabled = !canSowing;
        ThemeTokens.StyleButton(btnDirect, !draftViaFactory);
        ThemeTokens.StyleButton(btnViaF, draftViaFactory);
        ThemeTokens.StyleButton(btnGrain0, draftExtraGrain == 0);
        ThemeTokens.StyleButton(btnGrain1k, draftExtraGrain > 0);

        btnPowRail.Disabled = btnPowFac.Disabled = !active;
        ThemeTokens.StyleButton(btnPowRail, !draftFactoryFirst);
        ThemeTokens.StyleButton(btnPowFac, draftFactoryFirst);

        bool hasRelief = scenario.HasReliefRoutes;
        btnReliefOff.Disabled = !canSowing;
        btnReliefOn.Disabled = !canSowing || !hasRelief;
        btnReliefOn.TooltipText = hasRelief ? "在主线满载时启用备用燃油专线分流" : "需先在左侧「扩展」启用备用燃油专线 MOD";
        ThemeTokens.StyleButton(btnReliefOff, !draftAllowRelief);
        ThemeTokens.StyleButton(btnReliefOn, draftAllowRelief && hasRelief);

        btnShipFuel.Disabled = !active;
        btnShipFuel.TooltipText = "核对发车、预计入库与交通缺口。确认后才锁定港口燃油。";
        var manual = session.PendingManualFreight;
        var target = manual.LastOrDefault();
        int other = Sim.PendingFreight.Length - manual.Length;
        btnCancelShip.Disabled = !active || target == null;
        btnCancelShip.Text = target == null ? "无手动单可撤" : target.Order.Length <= 12 ? $"撤回 {target.Order}" : "撤回末笔手动单";
        btnCancelShip.TooltipText = target == null ? "计划车、已发车及换乘批次不可撤回。"
            : $"只撤回 {target.Order} 在 {target.Origin} 尚未发出的 {target.Left:N0} 份。已发车的批次仍将到站。";
        dispQueueInfo.Text = target == null
            ? other == 0 ? "当前无待发运单。" : $"另有 {other} 笔计划或转运任务，不能作为手动单撤回。"
            : $"手动待发 {manual.Length} 笔 · 末笔 {target.Order} 余 {target.Left:N0} 份    另有计划或转运 {other} 笔";

        ThemeTokens.StyleButton(btnTabCompare, sheetTab == DispatchSheetTab.Comparison, onPaper: true);
        ThemeTokens.StyleButton(btnTabTimetable, sheetTab == DispatchSheetTab.Timetable, onPaper: true);
        ThemeTokens.StyleButton(btnTabPower, sheetTab == DispatchSheetTab.Power, onPaper: true);
        fcPower.Visible = sheetTab == DispatchSheetTab.Power;
        fcBars.Visible = sheetTab == DispatchSheetTab.Comparison;
        fcTimetable.Visible = sheetTab == DispatchSheetTab.Timetable;

        ThemeTokens.StyleButton(btnH7, forecastHorizon == 7, onPaper: true);
        ThemeTokens.StyleButton(btnH30, forecastHorizon == 30, onPaper: true);
        ThemeTokens.StyleButton(btnH90, forecastHorizon == 90, onPaper: true);

        var commands = BuildDraftEnvelopes();
        var current = CurrentForecast(commands);
        bool ready = current is { AllDraftCommandsAccepted: true };
        btnCommit.Disabled = !active || commands.Length == 0 || !ready;
        btnDiscard.Disabled = commands.Length == 0;
        btnCommit.Text = commands.Length == 0 ? "与当前正式计划一致"
            : forecastPending ? "等待本案推演" : !ready ? "请先复核草案" : $"确认执行草案 ({commands.Length} 项)";

        fcBars.SetComparison(ready ? current : null, scenario.Rules.SowDay);
        fcTimetable.SetComparison(ready ? current : null);
        if (fcPower.Visible) fcPower.Display(ready ? current?.PowerTrial : null);
        fcReserveTrial.Visible = false;
        fcFirstDiff.Size = new(454, 30);
        if (current is not { AllDraftCommandsAccepted: true } f)
        {
            fcHeader.Text = forecastPending ? "推演中…" : "待复核";
            fcFirstDiff.Text = forecastPending ? "正在独立推演，可继续改案或放弃草案。"
                : current?.DraftReceipts.FirstOrDefault(r => r.Status == ReceiptStatus.Rejected)?.Message
                    ?? "结果已失效，点击上方时间窗重新推演。";
            fcFirstDiff.AddThemeColorOverride("font_color", forecastPending ? ThemeTokens.PaperMuted : ThemeTokens.Vermilion);
        }
        else
        {
            fcHeader.Text = $"至 D{f.Draft.EndDay} ({f.Draft.EndDate:MM/dd})";
            if (f.DraftSchedule?.FirstConflict is { } conflict)
            {
                fcFirstDiff.Text = $"D{conflict.Day} 实存 {conflict.Total} − 预留 {conflict.Held} ＝ 可用 {conflict.Available} / 需 {conflict.Demand} · 缺 {conflict.Gap}";
                fcFirstDiff.AddThemeColorOverride("font_color", ThemeTokens.Vermilion);
                fcReserveTrial.Visible = canSowing && effRes > 0 && conflict.Day == scenario.Rules.ReserveDay;
                fcReserveTrial.Text = effRes > 1000 ? "试减至 1,000" : "试不预留";
            }
            else if (f.BaselineSchedule?.FirstConflict is { } prior && f.DraftSchedule?.OnReserveDay is { } changed
                && prior.Day == changed.Day && draftReserve != Sim.Plan.Reserve)
            {
                string sowing = f.Draft.EndDay < scenario.Rules.SowDay ? "尚未播种"
                    : $"春耕 {f.Baseline.SowingPercent}% → {f.Draft.SowingPercent}%";
                fcFirstDiff.Text = $"D{prior.Day} 交通缺油 {prior.Gap} → {changed.Gap}   ·   {sowing}";
                fcFirstDiff.AddThemeColorOverride("font_color", ThemeTokens.PaperInk);
                fcReserveTrial.Visible = canSowing;
                fcReserveTrial.Text = "还原预留";
            }
            else
            {
                fcFirstDiff.Text = f.SowingSatisfactionDelta(scenario.Rules) is decimal impact && impact != 0
                    ? $"D{scenario.Rules.SowDay} 播种用油 {f.Baseline.Planted:N0} → {f.Draft.Planted:N0} · 春耕满意度 {impact:+0.00;-0.00} · 详见车次"
                    : f.FirstDifference is { } fd
                    ? $"首处差异 · {fd.Summary}"
                    : "草案与基线在当前预测期内结果一致。";
                fcFirstDiff.AddThemeColorOverride("font_color",
                    f.Draft.TotalFuelGap > f.Baseline.TotalFuelGap || f.Draft.SowingPercent < f.Baseline.SowingPercent
                        ? ThemeTokens.Vermilion : new Color("1f6b56"));
            }
        }
        if (fcReserveTrial.Visible) fcFirstDiff.Size = new(336, 30);
        dispFeedback.Text = lastFeedback;
        dispFeedback.AddThemeColorOverride("font_color", feedbackIsAlert ? ThemeTokens.Alert : ThemeTokens.Mint);
    }

    private void RefreshArchive()
    {
        string parentText = session.ParentBranchId is long pb
            ? $"源自 #{pb}" + (session.ForkDay is int fork ? $" (D{fork})" : "") : "初始世界线";
        archBranch.Text = $"当前：{session.BranchLabel} · {parentText}\n已记录 {session.Checkpoints.Count} 个节点 · 已提交 {session.CommandLog.Count} 条正式指令";

        var prev = session.Checkpoints.LastOrDefault(c => c.Day < session.StrategicDay);
        btnForkPrev.Disabled = prev == null;
        btnForkPrev.Text = prev == null ? "暂无更早的历史节点" : $"从第 {prev.Day} 日（{prev.Label}）开新分支";

        // Rebuild compact checkpoint chips
        foreach (var child in checkpointContainer.GetChildren()) child.QueueFree();
        checkpointBtns.Clear();
        var cps = session.Checkpoints.ToArray();
        for (int i = 0; i < Math.Min(cps.Length, 6); i++)
        {
            var cp = cps[i];
            int col = i % 3;
            int row = i / 3;
            string shortLbl = cp.Label
                .Replace("开局晨间", "开局")
                .Replace("观察团决定前", "观察")
                .Replace("合同签约前", "合同")
                .Replace("护航决定前", "护航")
                .Replace("近海救援前", "救援")
                .Replace("春耕发车前", "春耕")
                .Replace("开局客轮前", "客轮");
            var cb = ThemeTokens.MakeButton(checkpointContainer, $"D{cp.Day} · {shortLbl}", col * 146, row * 32, 138, 26, 11, font,
                () => ConfirmForkCheckpoint(cp.Day, cp.Label));
            cb.ClipText = true;
            checkpointBtns.Add(cb);
        }

        foreach (var child in archiveSavesBox.GetChildren())
        {
            archiveSavesBox.RemoveChild(child);
            child.QueueFree();
        }
        if (listedSaves.Length == 0)
        {
            var emptyRow = new Panel { CustomMinimumSize = new(416, 56) };
            emptyRow.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("102a30"), new Color("d7b06b30"), 5, 1));
            archiveSavesBox.AddChild(emptyRow);
            ThemeTokens.MakeLabel(emptyRow, "暂无已保存档案。输入名称后点击「原子保存当前」即可归档。", 12, 6, 392, 44, 12, ThemeTokens.Dim, font,
                HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
        }
        else
        {
            for (int i = 0; i < listedSaves.Length; i++)
            {
                var entry = listedSaves[i];
                var h = entry.Header;
                string path = entry.Path;
                bool confirmDel = pendingArchiveDeletePath == path;

                var row = new Panel { CustomMinimumSize = new(416, 48) };
                row.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("123238"),
                    confirmDel ? ThemeTokens.Alert : new Color("d7b06b35"), 5, 1));
                archiveSavesBox.AddChild(row);

                var info = ThemeTokens.MakeLabel(row,
                    $"{h.Label}\n第 {h.Day:00} 日 · 分支 #{h.BranchId} · 序号 #{h.Sequence}",
                    12, 4, 266, 40, 11, ThemeTokens.PaperLight, font,
                    HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
                info.MouseFilter = MouseFilterEnum.Stop;
                info.TooltipText = $"{h.Label}\n游戏日期 {entry.GameDate} · D{h.Day} · 档案号 {entry.ArchiveId}\n保存时间：{entry.SavedAt}";

                ThemeTokens.MakeButton(row, "读档", 284, 9, 58, 30, 12, font, () =>
                {
                    pendingArchiveDeletePath = null;
                    if (interactiveEvents && HasActiveProgress())
                    {
                        confirmDialog.Open(
                            title: $"读取存档：{h.Label}",
                            body: $"将读取第 {h.Day} 日档案「{h.Label}」，当前内存中未保存的进度会被替换。",
                            confirmText: "确认读档",
                            onConfirmAction: () => LoadSelectedSave(entry),
                            isDanger: true,
                            warningHint: "读档后时间保持暂停，可安全核对局面。");
                    }
                    else
                    {
                        LoadSelectedSave(entry);
                    }
                });
                ThemeTokens.MakeButton(row, confirmDel ? "确认删" : "删除", 348, 9, 60, 30, 11, font, () =>
                {
                    if (pendingArchiveDeletePath == path)
                    {
                        pendingArchiveDeletePath = null;
                        DeleteSaveByPath(path);
                    }
                    else
                    {
                        pendingArchiveDeletePath = path;
                        RefreshArchive();
                    }
                }, danger: true);
            }
        }
        archFeedback.Text = lastFeedback;
        archFeedback.AddThemeColorOverride("font_color", feedbackIsAlert ? ThemeTokens.Alert : ThemeTokens.Mint);
    }

    private string DailyMessage(DayReport? d)
    {
        if (d == null) return "欢迎回来。按空格运行，点击地图节点检视库存。";
        if (Sim.Complete) return Sim.Won ? "达成目标：基础供应足额且春耕完成。" :
            d.FirstSupplyGap is int day ? $"未达标：第 {day} 日首次断供。" : "未达标：春耕燃油未能按时到位。";
        if (d.FuelGap > 0) return $"警告：上海港今日交通短缺 {d.FuelGap} 份！";
        var key = d.Entries.FirstOrDefault(e => e.Phase == Phase.Orders || e.Phase == Phase.Arrival && e.Item != Cargo.Grain);
        if (d.Day == scenario.Rules.SowDay) return $"内陆农区：春耕完成 {100 * d.Planted / scenario.Rules.FarmDemand}%";
        if (key != null) return key.Reason + (key.Change != 0 ? $" {key.Change:+0;-0}" : "");
        return $"炼化 +{d.FuelOutput}  ·  交通 −{d.FuelDemand}  ·  工业 {d.GoodsOutput}件";
    }

    private void TogglePlaytestGuide()
    {
        playtestGuideView.Visible = !playtestGuideView.Visible;
        if (playtestGuideView.Visible)
        {
            HidePopovers();
            playtestGuideView.Bind(session);
        }
        Refresh();
    }

    private void NavigateFromGuide(string target)
    {
        switch (target)
        {
            case "world": ShowWorld(); break;
            case "dispatch": OpenContract(); break;
            case "cabinet": SetDrawer(DrawerMode.Cabinet); break;
            case "inbox": OpenTelegramOrEpilogue(); break;
            case "diplomacy": SetDrawer(DrawerMode.Diplomacy); break;
            case "military": SetDrawer(DrawerMode.Military); break;
            case "governance": SetDrawer(DrawerMode.Governance); break;
            case "theater": SetDrawer(DrawerMode.Theater); break;
            case "vision": SetDrawer(DrawerMode.Vision); break;
            case "grand": OpenGrandCampaign(); break;
            case "archive": SetDrawer(DrawerMode.Archive); break;
            case "mods": SetDrawer(DrawerMode.Mods); break;
        }
    }

}

// --- Lightweight procedural UI widgets ---

internal sealed partial class CrestWidget(Color color) : Control
{
    public override void _Draw() => ThemeTokens.DrawSunWaveCrest(this, Size * 0.5f, MathF.Min(Size.X, Size.Y) * 0.45f, color);
}

internal sealed partial class SegmentBarWidget : Control
{
    private float freeFrac, heldFrac;
    public SegmentBarWidget() { MouseFilter = MouseFilterEnum.Ignore; }
    public void SetValues(int free, int held, int max)
    {
        float m = MathF.Max(1f, max);
        freeFrac = Math.Clamp(free / m, 0f, 1f);
        heldFrac = Math.Clamp(held / m, 0f, 1f - freeFrac);
        QueueRedraw();
    }
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("07181b"));
        if (freeFrac > 0)
            DrawRect(new Rect2(Vector2.Zero, new Vector2(Size.X * freeFrac, Size.Y)), ThemeTokens.Mint);
        if (heldFrac > 0)
            DrawRect(new Rect2(new Vector2(Size.X * freeFrac, 0), new Vector2(Size.X * heldFrac, Size.Y)), ThemeTokens.Amber);
    }
}

internal sealed partial class TimelineWidget : Control
{
    private readonly Rules rules;
    private int day, duration = 90;
    public TimelineWidget(Rules rules)
    {
        this.rules = rules;
        MouseFilter = MouseFilterEnum.Ignore;
    }
    public void SetProgress(int currentDay, int total) { day = currentDay; duration = Math.Max(1, total); QueueRedraw(); }
    public override void _Draw()
    {
        float trackY = Size.Y * 0.5f;
        DrawRect(new Rect2(0, trackY - 2, Size.X, 4), new Color("1a3c40"));
        float frac = Math.Clamp(day / (float)duration, 0f, 1f);
        DrawRect(new Rect2(0, trackY - 2, Size.X * frac, 4), ThemeTokens.Gold);
        foreach (int m in new[] { rules.ContractDay, rules.SailDay, rules.RescueDay, rules.ReserveDay, rules.SowDay })
        {
            float mx = Size.X * m / duration;
            DrawLine(new(mx, 0), new(mx, Size.Y), day >= m ? ThemeTokens.Mint : ThemeTokens.Brass, 1.5f);
        }
        DrawCircle(new(Size.X * frac, trackY), 4.5f, ThemeTokens.GoldBright);
    }
}

/// <summary>Dual horizontal bar chart comparing Baseline vs Draft on warm archival parchment.</summary>
internal sealed partial class ForecastBarsView : Control
{
    private readonly Font font;
    private ForecastComparison? data;
    public ForecastBarsView(Font font)
    {
        this.font = font;
        MouseFilter = MouseFilterEnum.Ignore;
    }
    private int sowDay;
    public void SetComparison(ForecastComparison? cmp, int sowDay = 0)
    {
        data = cmp;
        this.sowDay = sowDay;
        QueueRedraw();
    }
    public override void _Draw()
    {
        if (data == null) return;
        var b = data.Baseline;
        var d = data.Draft;

        (string Title, float BVal, float DVal, float Max, string BText, string DText, bool LowerIsBetter)[] metrics =
        [
            ("港口余油", b.PortFuel, d.PortFuel, MathF.Max(2000f, MathF.Max(b.PortFuel, d.PortFuel)), $"{b.PortFuel:N0}", $"{d.PortFuel:N0}", false),
            ("累计缺油", b.TotalFuelGap, d.TotalFuelGap, MathF.Max(2000f, MathF.Max(b.TotalFuelGap, d.TotalFuelGap)), $"{b.TotalFuelGap:N0}", $"{d.TotalFuelGap:N0}", true),
            ("春耕保障", b.SowingPercent, d.SowingPercent, 100f, $"{b.SowingPercent}%", $"{d.SowingPercent}%", false),
            ("满意度", (float)b.Satisfaction, (float)d.Satisfaction, 100f, $"{b.Satisfaction:F1}", $"{d.Satisfaction:F1}", false)
        ];

        float rowH = 36f;
        float barX = 86f;
        float barW = 248f;
        for (int i = 0; i < metrics.Length; i++)
        {
            var m = metrics[i];
            float y = i * rowH + 6f;
            DrawString(font, new Vector2(0, y + 18), m.Title, HorizontalAlignment.Left, 80, 13, ThemeTokens.PaperInk);

            if (i == 2 && d.EndDay < sowDay)
            {
                DrawString(font, new Vector2(barX, y + 18), $"未到 D{sowDay} 播种日 · 选择「至期末」查看结果",
                    HorizontalAlignment.Left, 380, 13, ThemeTokens.PaperMuted);
                continue;
            }

            // Baseline bar (slate teal)
            DrawRect(new Rect2(barX, y + 2, barW, 9), new Color("dfd3b5"));
            DrawRect(new Rect2(barX, y + 2, barW * Math.Clamp(m.BVal / m.Max, 0f, 1f), 9), new Color("476c68"));

            // Draft bar (semantic green/vermilion/gold)
            bool worse = m.LowerIsBetter ? m.DVal > m.BVal : m.DVal < m.BVal;
            bool better = m.LowerIsBetter ? m.DVal < m.BVal : m.DVal > m.BVal;
            Color dCol = worse ? ThemeTokens.Vermilion : better ? new Color("257a62") : new Color("c18c3c");
            DrawRect(new Rect2(barX, y + 14, barW, 9), new Color("dfd3b5"));
            DrawRect(new Rect2(barX, y + 14, barW * Math.Clamp(m.DVal / m.Max, 0f, 1f), 9), dCol);

            // Tabular comparison readout
            DrawString(font, new Vector2(barX + barW + 10, y + 18), $"{m.BText} → {m.DText}",
                HorizontalAlignment.Left, 126, 13, worse ? ThemeTokens.Vermilion : better ? new Color("1f6b56") : ThemeTokens.PaperInk);
        }
    }
}
