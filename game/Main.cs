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
    private enum DispatchSheetTab { Comparison, Timetable }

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
    private Button policyPillBtn = null!;
    private WorldOrders worldActionPanel = null!;
    private Button objective = null!;
    private bool tutorialFromMenu;
    private CabinetView cabinetView = null!;
    private NewsInboxView newsInboxView = null!;
    private DiplomacyView diplomacyView = null!;
    private MilitaryView militaryView = null!;
    private GovernanceView governanceView = null!;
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
    private ForecastBarsView fcBars = null!;
    private TimetableView fcTimetable = null!;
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
    private int manualOrderSeq;
    private readonly List<string> manualOrders = [];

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
            else if (args.Contains("--capture-prologue")) CapturePrologue();
            else if (args.Contains("--capture-cabinet-lore")) CaptureCabinetLore();
            else if (args.Contains("--capture-grand-epilogue")) CaptureGrandEpilogue();
            else if (args.Contains("--capture-opening")) CaptureOpening();
            else if (args.Contains("--capture-mainmenu")) CaptureMainMenu();
            else if (args.Contains("--capture-worldmap") || args.Contains("--capture-deployment")) CaptureWorldMap(args.Contains("--capture-deployment"));
            else if (args.Contains("--capture-tutorial")) CaptureTutorial();
            else if (args.Contains("--capture-playtest")) CapturePlaytest();
            else if (args.Contains("--capture-grand-crisis")) CaptureGrandCrisis();
            else if (args.Contains("--capture-grand")) CaptureGrand();
            else if (args.Contains("--capture-theater")) CaptureTheater();
            else if (args.Contains("--capture-vision")) CaptureVision();
            else if (args.Contains("--capture-governance")) CaptureGovernance();
            else if (args.Contains("--capture-military")) CaptureMilitary();
            else if (args.Contains("--capture-diplomacy")) CaptureDiplomacy();
            else if (args.Contains("--capture-mods")) CaptureMods();
            else if (args.Contains("--capture-council")) CaptureCouncil();
            else if (args.Contains("--capture-inbox")) CaptureInbox();
            else if (args.Contains("--capture-telegram")) CaptureTelegram();
            else if (args.Contains("--capture-epilogue")) CaptureEpilogue();
            else if (args.Contains("--capture-m3")) CaptureM3();
            else if (args.Contains("--capture-cabinet")) CaptureCabinet();
            else if (args.Contains("--capture-saves")) CaptureSaves();
            else if (args.Contains("--capture-m2")) CaptureM2();
            else if (args.Contains("--capture")) Capture();
            else OpenMainMenu(inGamePauseMode: false);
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
        newsInboxView.OpenEventRequested += ev => { SetDrawer(DrawerMode.None); eventModal.Open(ev); Refresh(); };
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

        governanceView = new GovernanceView(font, cabinetPortraits[1], cabinetPortraits[4]);
        governanceView.DirectiveCommitted += OnGovernanceDirectiveCommitted;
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

        deploymentView = new FormationDeploymentView(font, worldAtlas);
        deploymentView.Confirmed += OnFormationRedeploy;
        AddChild(deploymentView);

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
        mainMenuView.LoadSaveRequested += path => ConfirmLoadSave(path, fromTitleMenu: mainMenuView.Visible && !mainMenuView.IsPauseMode);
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
            pill.MouseEntered += () =>
            {
                pill.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("184248ee"), ThemeTokens.Brass, 5, 1));
                tooltip.ShowAt(BuildKpiTooltip(idx), pill.GlobalPosition + new Vector2(0, 44));
            };
            pill.MouseExited += () =>
            {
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
                    eventModal.Open(pending);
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

        // Compact 3-button utility rail below primary commands (Grand Strategy, Archives, System Modal)
        // Low-frequency tools (Mods M, Guide F1, Audio/Display Settings, Restart) now live inside System / Settings.
        var utilRail = new Panel { Position = new(14, 554), Size = new(72, 140), ZIndex = 30 };
        utilRail.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("091c20e8"), ThemeTokens.BrassLine, 8, 1, 8));
        AddChild(utilRail);

        grandQuickBtn = ThemeTokens.MakeButton(utilRail, "规划 Y", 6, 8, 60, 38, 11, font, OpenGrandCampaign);
        grandQuickBtn.TooltipText = "打开 1936–1949 大战略、国家工程与列强危机拍板 (Y)";

        var archBtn = ThemeTokens.MakeButton(utilRail, "档案 L", 6, 52, 60, 38, 11, font,
            () => SetDrawer(drawer == DrawerMode.Archive ? DrawerMode.None : DrawerMode.Archive));
        archBtn.TooltipText = "国家存档与时间线回溯分支 (L)";
        railBtns[DrawerMode.Archive] = archBtn;

        menuQuickBtn = ThemeTokens.MakeButton(utilRail, "系统", 6, 96, 60, 36, 11, font, OpenPauseSystemModal);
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
            case ActionTarget.Dispatch: SetDrawer(DrawerMode.Dispatch); break;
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

        btnTabCompare = ThemeTokens.MakeButton(sheet, "方案对比", 16, 10, 82, 24, 12, font, () => { sheetTab = DispatchSheetTab.Comparison; Refresh(); }, onPaper: true);
        btnTabTimetable = ThemeTokens.MakeButton(sheet, "车次时刻表", 104, 10, 92, 24, 12, font, () => { sheetTab = DispatchSheetTab.Timetable; Refresh(); }, onPaper: true);
        fcHeader = ThemeTokens.MakeLabel(sheet, "", 202, 10, 112, 24, 11, ThemeTokens.PaperMuted, font, HorizontalAlignment.Center);
        btnH7 = ThemeTokens.MakeButton(sheet, "7 日", 318, 10, 50, 24, 11, font, () => { forecastHorizon = 7; TriggerForecast(); }, onPaper: true);
        btnH30 = ThemeTokens.MakeButton(sheet, "30 日", 374, 10, 52, 24, 11, font, () => { forecastHorizon = 30; TriggerForecast(); }, onPaper: true);
        btnH90 = ThemeTokens.MakeButton(sheet, "至期末", 432, 10, 58, 24, 11, font, () => { forecastHorizon = 90; TriggerForecast(); }, onPaper: true);

        sheet.AddChild(new ColorRect { Position = new(16, 40), Size = new(474, 1), Color = ThemeTokens.PaperRule, MouseFilter = MouseFilterEnum.Ignore });

        fcBars = new ForecastBarsView(font) { Position = new(16, 46), Size = new(474, 152) };
        sheet.AddChild(fcBars);

        fcTimetable = new TimetableView(font) { Position = new(16, 46), Size = new(474, 154), Visible = false };
        sheet.AddChild(fcTimetable);

        var diffBanner = new Panel { Position = new(16, 204), Size = new(474, 30) };
        diffBanner.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("e7dcc0"), ThemeTokens.PaperRule, 4, 1));
        sheet.AddChild(diffBanner);
        fcFirstDiff = ThemeTokens.MakeLabel(diffBanner, "", 10, 0, 454, 30, 12, ThemeTokens.Vermilion, font);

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
        QuickSaveNamed(custom);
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
                QuickSave();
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
                    QuickSave();
                    GetTree().Quit();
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
        void DoFork()
        {
            beforeFork?.Invoke();
            ForkFromCheckpoint(cpDay, label);
        }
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
            warningHint: "新分支将自动落盘保存；若需保留当前分支最新进展，请确认已快速存档。");
    }

    private void ConfirmLoadSave(string path, bool fromTitleMenu)
    {
        if (!interactiveEvents || fromTitleMenu || !HasActiveProgress())
        {
            LoadSaveByPath(path);
            return;
        }
        confirmDialog.Open(
            title: "读取历史存档",
            body: $"当前战局（{BuildCampaignStatusLine()}）正在进行中。\n读取旧存档将替换当前内存中的战局进度，读档后时间保持暂停。",
            confirmText: "确认读取存档",
            onConfirmAction: () => LoadSaveByPath(path),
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
        regionBuildModal.Open(session.EnsureWorldMap(worldAtlas), regionId, session.AvailableWorldSupply);
    }

    private void OnRegionBuildStart(string regionId, RegionBuildingKind kind)
    {
        var rc = session.StartRegionBuild(worldAtlas, regionId, kind);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (rc.Status == ReceiptStatus.Accepted)
            regionBuildModal.RefreshState(session.EnsureWorldMap(worldAtlas), session.AvailableWorldSupply);
        Refresh();
    }

    private void OnRegionBuildCancel(string buildId)
    {
        var rc = session.CancelRegionBuild(worldAtlas, buildId);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        if (rc.Status == ReceiptStatus.Accepted)
            regionBuildModal.RefreshState(session.EnsureWorldMap(worldAtlas), session.AvailableWorldSupply);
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
        if (InContinuation) { OpenGrandCampaign(); return; }
        switch (idx)
        {
            case 0: worldMapMode = false; selected = "A"; selectedRoute = null; lens = MapLens.Grain; inspectorOpen = true; mapCanvas.FocusSite("A"); break;
            case 1: worldMapMode = false; selected = "S"; selectedRoute = null; lens = MapLens.Fuel; inspectorOpen = true; mapCanvas.FocusSite("S"); break;
            case 2:
            case 3: selected = "F"; selectedRoute = null; inspectorOpen = true; SetDrawer(DrawerMode.Dispatch); return;
            default: SetDrawer(DrawerMode.Cabinet); return;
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
            eventModal.Open(ev);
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
        if (session.GrandCampaign is not { Active: true })
            session.EnterGrandCampaignMode(eastAsiaMap);
        var rc = session.StartNationalProject(projectId);
        audioManager?.Play(rc.Status == ReceiptStatus.Rejected ? SfxKind.Error : SfxKind.Stamp);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
        grandView.ShowNotice(rc.Message, rc.Status == ReceiptStatus.Rejected);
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

    private void OnGovernanceDirectiveCommitted(GovernanceDirective directive)
    {
        var env = CommandEnvelope.GovernanceOrder(session.NextRequestId("governance"), directive);
        var rc = session.Submit(env, session.CurrentRevision);
        SetFeedback(rc.Message, rc.Status == ReceiptStatus.Rejected);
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
        eventModal.Open(ev);
        Refresh();
        return true;
    }

    private void OnEventOptionConfirmed(ScenarioEvent ev, EventOption opt)
    {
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
        if (selectedRoute != null)
            sheetTab = DispatchSheetTab.Timetable;
        SetDrawer(DrawerMode.Dispatch);
    }

    private void OnInspectorSecondaryAction()
    {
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
        if (mode == DrawerMode.Grand) playing = false;
        if (drawer == DrawerMode.Dispatch && mode != DrawerMode.Dispatch) forecastCts?.Cancel();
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

    private void TriggerForecast()
    {
        forecastCts?.Cancel();
        forecastCts?.Dispose();
        forecastCts = new CancellationTokenSource();
        var token = forecastCts.Token;
        long myToken = ++forecastToken;
        var req = new ForecastRequest(myToken, forecastHorizon, BuildDraftEnvelopes(), "界面草案");

        forecastPending = true;
        Refresh();
        _ = RunForecastAsync(req, myToken, token);
    }

    private async Task RunForecastAsync(ForecastRequest req, long myToken, CancellationToken ct)
    {
        try
        {
            var result = await ForecastEngine.CompareAsync(session, req, ct);
            Callable.From(() =>
            {
                if (ct.IsCancellationRequested || !IsInstanceValid(this) || !IsInsideTree() || myToken != forecastToken || !result.MatchesCurrent(session)) return;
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
        if (cmds.Length == 0) return;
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
        string code = $"MAN-{++manualOrderSeq}";
        var env = CommandEnvelope.Freight(session.NextRequestId("player"), code, "S", "A", Cargo.Fuel, 500, priority: 2);
        var rc = session.Submit(env, session.CurrentRevision);
        if (rc.Status == ReceiptStatus.Accepted)
        {
            manualOrders.Add(code);
            SetFeedback(rc.Message, false);
            TriggerForecast();
        }
        else
        {
            manualOrderSeq--;
            SetFeedback(rc.Message, true);
        }
        Refresh();
    }

    private void WithdrawLastManualOrder()
    {
        string? target = manualOrders.LastOrDefault(code => Sim.PendingFreight.Any(f => f.Order == code))
            ?? Sim.PendingFreight.LastOrDefault()?.Order;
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
            manualOrders.Remove(target);
            TriggerForecast();
        }
        Refresh();
    }

    private void QuickSave()
    {
        try
        {
            string stamp = DateTime.Now.ToString("HHmmss");
            string file = Path.Combine(saveDir, $"b{session.BranchId}_d{Sim.Day:00}_{stamp}{SaveStore.Extension}");
            var header = SaveStore.Save(file, session, $"{session.BranchLabel} · D{Sim.Day}", new UiBookmark(selected, speed));
            SetFeedback($"已安全保存：{header.Label}（校验通过）", false);
            RefreshSaveList();
        }
        catch (Exception ex)
        {
            SetFeedback($"保存失败：{ex.Message}", true);
        }
        Refresh();
    }

    private void ForkFromCurrent()
    {
        long id = nextBranchId++;
        session = session.ForkBranch(id, $"分支 #{id}（D{Sim.Day}）");
        playing = false;
        SyncDraftFromSession();
        SaveStore.Save(Path.Combine(saveDir, $"b{id}_fork_d{Sim.Day:00}{SaveStore.Extension}"), session, session.BranchLabel, new UiBookmark(selected, speed));
        SetFeedback($"已创建世界线分支 #{id}", false);
        RefreshSaveList();
        Refresh();
    }

    private void ForkFromCheckpoint(int cpDay, string label)
    {
        long id = nextBranchId++;
        session = session.ForkBranch(id, $"分支 #{id}（自{label}）", fromCheckpointDay: cpDay);
        playing = false;
        elapsed = 0;
        SyncDraftFromSession();
        SaveStore.Save(Path.Combine(saveDir, $"b{id}_cp_d{cpDay:00}{SaveStore.Extension}"), session, session.BranchLabel, new UiBookmark(selected, speed));
        SetFeedback($"已回溯第 {cpDay} 日并开启分支 #{id}", false);
        RefreshSaveList();
        Refresh();
    }

    private void ForkFromPreviousCheckpoint()
    {
        var prev = session.Checkpoints.LastOrDefault(c => c.Day < Sim.Day) ?? session.Checkpoints.FirstOrDefault();
        if (prev == null) { SetFeedback("暂无可回溯节点。", true); Refresh(); return; }
        ConfirmForkCheckpoint(prev.Day, prev.Label);
    }

    private void LoadListedSave(int idx)
    {
        if (idx < 0 || idx >= listedSaves.Length) return;
        try
        {
            var loaded = SaveStore.Load(listedSaves[idx].Path, compiledContent);
            session = loaded.Session;
            session.EnsureWorldMap(worldAtlas);
            if (mainMenuView.Visible) ResetWorld();
            nextBranchId = Math.Max(nextBranchId, session.BranchId + 1);
            selected = loaded.Ui.SelectedSite;
            speed = loaded.Ui.Speed;
            playing = false;
            elapsed = 0;
            SyncDraftFromSession();
            SetFeedback(loaded.Warning ?? $"已读档：{loaded.Header.Label}（已暂停）", false);
            if (drawer == DrawerMode.Dispatch) TriggerForecast();
        }
        catch (Exception ex)
        {
            SetFeedback($"读档失败：{ex.Message}", true);
        }
        Refresh();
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

    private void LoadSaveByPath(string path)
    {
        try
        {
            var loaded = SaveStore.Load(path, compiledContent);
            session = loaded.Session;
            session.EnsureWorldMap(worldAtlas);
            if (mainMenuView.Visible) ResetWorld();
            nextBranchId = Math.Max(nextBranchId, session.BranchId + 1);
            selected = loaded.Ui.SelectedSite;
            speed = loaded.Ui.Speed;
            playing = false;
            elapsed = 0;
            mainMenuView.Visible = false;
            SyncDraftFromSession();
            SetFeedback(loaded.Warning ?? $"已读档：{loaded.Header.Label}（第 {session.World.Day} 日，已暂停）", false);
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

    private void QuickSaveNamed(string label)
    {
        try
        {
            string stamp = DateTime.Now.ToString("HHmmss");
            string file = Path.Combine(saveDir, $"b{session.BranchId}_d{Sim.Day:00}_{stamp}{SaveStore.Extension}");
            string finalLabel = string.IsNullOrWhiteSpace(label) ? $"{session.BranchLabel} · D{Sim.Day}" : label.Trim();
            var header = SaveStore.Save(file, session, finalLabel, new UiBookmark(selected, speed));
            RefreshSaveList();
            SetFeedback($"已安全保存：{header.Label}（SHA-256 校验通过）", false);
        }
        catch (Exception ex)
        {
            SetFeedback($"保存失败：{ex.Message}", true);
        }
        Refresh();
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
        manualOrders.Clear();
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
        if (deploymentView.Visible || regionBuildModal.Visible || policyModal.Visible || confirmDialog.Visible || pauseSystemModal.Visible) return;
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

        if (pauseSystemModal.Visible || policyModal.Visible || regionBuildModal.Visible || mainMenuView.Visible || tutorialOverlay.Visible || eventModal.Visible || worldWarReportModal.Visible || epilogueView.Visible || prologueView.Visible || grandEpilogueModal.Visible) return;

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
            case Key.P: OpenNationalPolicy(); break;
            case Key.Tab: ToggleWorldMap(); break;
            case Key.F1: TogglePlaytestGuide(); break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    private TooltipContent BuildKpiTooltip(int idx)
    {
        if (InContinuation && session.GrandCampaign is { } gc)
            return new(GrandKpis[idx], "续局全国账本，点击进入大战略",
                [new("今日军事用油", $"{gc.LastFlow.MilitaryFuelUpkeep:N0}"), new("今日海运到油", $"{gc.LastFlow.MaritimeFuelImport:N0}")]);
        var d = Sim.Latest;
        var r = scenario.Rules;
        var port = Sim.Stocks.Single(s => s.Id == "S");
        var devB = RegionDevelopmentEngine.EvaluateNationalBonus(worldAtlas, session.WorldMap);
        var trFlow = WorldMapEngine.EvaluateDailyTradeFlow(worldAtlas, session.WorldMap);
        return idx switch
        {
            0 => new("仓内粮食", "全国三地储粮合计（不含在途）",
            [
                new("上海港 S", $"{Sim.Stocks.Single(s => s.Id == "S").Grain:N0} 份"),
                new("江淮工厂 F", $"{Sim.Stocks.Single(s => s.Id == "F").Grain:N0} 份"),
                new("内陆农区 A", $"{Sim.Stocks.Single(s => s.Id == "A").Grain:N0} 份"),
                new("农垦开发 / 粮贸", $"+{devB.DailyGrain + trFlow.GrainIn} 份/日", ThemeTokens.Mint),
                new("日口粮消耗", $"-{scenario.Nodes.Sum(n => n.Ration)} 份/日", ThemeTokens.Amber)
            ], "农业产地每日产粮 140 份，建设现代农垦粮仓或签署粮贸协定可额外增产。", IconKind.Grain),

            1 => new("港口燃油", "上海港实存与可用结构",
            [
                new("燃油实存", $"{port.Fuel:N0} 份", ThemeTokens.Gold),
                new("其中硬预留", $"{port.Held:N0} 份", ThemeTokens.Amber),
                new("可调拨自由油", $"{port.Fuel - port.Held:N0} 份", ThemeTokens.Mint),
                new("日炼化 + 开发 + 商路", $"+{(d?.FuelOutput ?? r.Refining) + devB.DailyFuel + trFlow.FuelIn} 份/日（开发+{devB.DailyFuel} / 商路+{trFlow.FuelIn}）", ThemeTokens.Mint),
                new("日基础交通", $"-{d?.FuelDemand ?? (r.Refining + 100)} 份/日", ThemeTokens.Alert)
            ], "硬预留油不可用于日常交通；本土能源勘探与海外石油易货均可实时增油。", IconKind.Fuel),

            2 => new("电力余量", "全国共享电网富余容量",
            [
                new("总供电", $"{r.Power + devB.PowerMwBonus} MW（开发+{devB.PowerMwBonus} MW）", ThemeTokens.Gold),
                new("民生保障", $"-{r.CivilPower} MW"),
                new("炼化 / 制造", $"-{r.Refining} / -{r.Manufacturing} MW"),
                new("电气化铁路", d?.Electric == true ? $"-{r.RailPower} MW" : "未启用", d?.Electric == true ? ThemeTokens.Mint : ThemeTokens.Dim)
            ], "建设「区域发电与特高压网」可直接提升电网余量并节约日常交通燃油。", IconKind.Power),

            3 => new("工业开工", "江淮工厂产能利用率",
            [
                new("实际日产 + 园区", $"+{(d?.GoodsOutput ?? r.Manufacturing) + devB.DailyGoods} 件/日（园区+{devB.DailyGoods}）"),
                new("商路易货支出", trFlow.GoodsOut > 0 ? $"-{trFlow.GoodsOut} 件/日" : "无", trFlow.GoodsOut > 0 ? ThemeTokens.Amber : ThemeTokens.Dim),
                new("厂存工业品", $"{Sim.Stocks.Single(s => s.Id == "F").Goods:N0} 件", ThemeTokens.Gold)
            ], "用于支付海外合同设备、本土区域建设与双边石油易货。", IconKind.Factory),

            _ => new("民生满意度", "全国社会稳定与保障评价",
            [
                new("当前评分", $"{Sim.Satisfaction:F2} / 100", ThemeTokens.Gold),
                new("基础缺油累计", $"{Sim.TotalFuelGap:N0} 份", Sim.TotalFuelGap > 0 ? ThemeTokens.Alert : ThemeTokens.Mint),
                new("外交信任 / 危机", $"{Sim.Trust} / {Sim.Crisis}")
            ], "足额保供每日 +0.05；断供或误春耕将重扣满意度。", IconKind.People)
        };
    }

    private void Refresh()
    {
        var d = Sim.Latest;
        var port = Sim.Stocks.Single(s => s.Id == "S");
        var r = scenario.Rules;
        int margin = d?.PowerMargin ?? r.Power - r.CivilPower - r.Refining - r.Manufacturing;
        int netFuel = (d?.FuelOutput ?? r.Refining) - (d?.FuelDemand ?? (r.Refining + 100))
            + (d?.Entries.Where(e => e.Item == Cargo.Fuel && e.Reason == "战役补给").Sum(e => e.Change) ?? 0);

        string[] vals =
        [
            Sim.Stocks.Sum(s => s.Grain).ToString("N0"),
            port.Fuel.ToString("N0"),
            margin.ToString("+0;-0;0"),
            d == null ? "100%" : $"{100 * d.GoodsOutput / r.Manufacturing}%",
            Sim.Satisfaction.ToString("F2")
        ];
        string[] deltas =
        [
            $"+{r.Harvest - scenario.Nodes.Sum(n => n.Ration)}",
            netFuel.ToString("+0;-0;0"),
            d?.Electric == true ? "电气" : "标准",
            $"{Sim.Stocks.Single(s => s.Id == "F").Goods:N0}件",
            d?.FuelGap > 0 ? "短缺" : Sim.Day == 0 ? "初始" : "+0.05"
        ];
        if (InContinuation && session.GrandCampaign is { } ledger)
        {
            var flow = ledger.LastFlow;
            vals = [$"{ledger.Grain:N0}", $"{ledger.Fuel:N0}", $"{ledger.ControlUnits:N0}",
                $"{ledger.Goods:N0}", $"{ledger.Satisfaction:F2}"];
            netFuel = flow.FuelDelta;
            deltas = ["", $"{netFuel:+0;-0;0}", $"{flow.ControlDelta:+0;-0;0}", $"{flow.GoodsDelta:+0;-0;0}", ""];
        }
        for (int i = 0; i < 5; i++)
        {
            kpiNames[i].Text = (InContinuation ? GrandKpis : SeasonKpis)[i];
            kpiValues[i].Text = vals[i];
            kpiDeltas[i].Text = deltas[i];
            kpiDeltas[i].AddThemeColorOverride("font_color",
                (i == 1 && netFuel < 0) || (i == 4 && d?.FuelGap > 0) ? ThemeTokens.Alert : ThemeTokens.Mint);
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
                dipTargetCode == "CHN" ? $"本土核心 · 开发Lv.{regLv}" : $"{WorldMapCanvas.StatusLabel(rel)}{(inCoal ? "·联防" : "")} ({opinion:+0;-0;0})",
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
        btnCancelShip.Disabled = !active || Sim.PendingFreight.Length == 0;
        dispQueueInfo.Text = Sim.PendingFreight.Length == 0
            ? "当前无排队中的待发手动运单。"
            : $"待发队列：{Sim.PendingFreight.Length} 笔，合计 {Sim.PendingFreight.Sum(f => f.Left):N0} 份";

        ThemeTokens.StyleButton(btnTabCompare, sheetTab == DispatchSheetTab.Comparison, onPaper: true);
        ThemeTokens.StyleButton(btnTabTimetable, sheetTab == DispatchSheetTab.Timetable, onPaper: true);
        fcBars.Visible = sheetTab == DispatchSheetTab.Comparison;
        fcTimetable.Visible = sheetTab == DispatchSheetTab.Timetable;

        ThemeTokens.StyleButton(btnH7, forecastHorizon == 7, onPaper: true);
        ThemeTokens.StyleButton(btnH30, forecastHorizon == 30, onPaper: true);
        ThemeTokens.StyleButton(btnH90, forecastHorizon == 90, onPaper: true);

        int draftCount = BuildDraftEnvelopes().Length;
        btnCommit.Disabled = !active || draftCount == 0;
        btnDiscard.Disabled = draftCount == 0;
        btnCommit.Text = draftCount > 0 ? $"确认执行草案 ({draftCount} 项)" : "与当前正式计划一致";

        if (forecastPending)
        {
            fcHeader.Text = "推演中…";
            fcFirstDiff.Text = "正在独立沙盒推演（不影响正式账目）";
        }
        else if (activeForecast is { } f && f.MatchesCurrent(session))
        {
            fcHeader.Text = $"至 D{f.Draft.EndDay} ({f.Draft.EndDate:MM/dd})";
            fcBars.SetComparison(f);
            fcTimetable.SetComparison(f);
            if (f.DraftSchedule is { HasReserveConflict: true } conflict)
            {
                fcFirstDiff.Text = $"预留冲突 · 第 {conflict.ReserveConflictDay} 日缺油 {conflict.ReserveConflictShortage} 份（建议比较减预留保交通 vs 保春耕）";
                fcFirstDiff.AddThemeColorOverride("font_color", ThemeTokens.Vermilion);
            }
            else
            {
                fcFirstDiff.Text = f.FirstDifference is { } fd
                    ? $"首处差异 · {fd.Summary}"
                    : "草案与基线在当前预测期内结果一致。";
                fcFirstDiff.AddThemeColorOverride("font_color",
                    f.Draft.TotalFuelGap > f.Baseline.TotalFuelGap || f.Draft.SowingPercent < f.Baseline.SowingPercent
                        ? ThemeTokens.Vermilion : new Color("1f6b56"));
            }
        }
        dispFeedback.Text = lastFeedback;
        dispFeedback.AddThemeColorOverride("font_color", feedbackIsAlert ? ThemeTokens.Alert : ThemeTokens.Mint);
    }

    private void RefreshArchive()
    {
        string parentText = session.ParentBranchId is long pb ? $"源自 #{pb} (D{session.ForkDay})" : "初始世界线";
        archBranch.Text = $"当前：{session.BranchLabel} · {parentText}\n已记录 {session.Checkpoints.Count} 个节点 · 已提交 {session.CommandLog.Count} 条正式指令";

        var prev = session.Checkpoints.LastOrDefault(c => c.Day < Sim.Day);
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
                info.TooltipText = $"{h.Label}\n保存时间：{h.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}";

                int idx = i;
                ThemeTokens.MakeButton(row, "读档", 284, 9, 58, 30, 12, font, () =>
                {
                    pendingArchiveDeletePath = null;
                    if (interactiveEvents && HasActiveProgress())
                    {
                        confirmDialog.Open(
                            title: $"读取存档：{h.Label}",
                            body: $"将读取第 {h.Day} 日档案「{h.Label}」，当前内存中未保存的进度会被替换。",
                            confirmText: "确认读档",
                            onConfirmAction: () => LoadListedSave(idx),
                            isDanger: true,
                            warningHint: "读档后时间保持暂停，可安全核对局面。");
                    }
                    else
                    {
                        LoadListedSave(idx);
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
        eventModal.Open(ev1);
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
        foreach (string label in new[] { "商贸协定", "取消", "商贸协定", "确认签约", "正式宣战", "确认宣战",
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

    private async void AuditUiButtons()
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
        regionBuildModal.Close();
        OpenNationalPolicy();
        await CheckScreen("NationalPolicyModal_Laws", policyModal);
        policyModal.Close();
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
        SetDrawer(DrawerMode.Dispatch); await CheckScreen("Dispatch_WholeScreen");
        sheetTab = DispatchSheetTab.Timetable; await CheckScreen("Dispatch_Timetable", dispatchPanel);
        SetDrawer(DrawerMode.Cabinet);
        cabinetView.SetTab(CabinetView.CabinetTab.Briefing); await CheckScreen("Cabinet_Briefing_WholeScreen");
        cabinetView.SetTab(CabinetView.CabinetTab.Deliberation); await CheckScreen("Cabinet_Delib", cabinetView);
        cabinetView.SetTab(CabinetView.CabinetTab.Lore); await CheckScreen("Cabinet_Lore", cabinetView);
        SetDrawer(DrawerMode.Inbox); await CheckScreen("NewsInbox_WholeScreen");
        SetDrawer(DrawerMode.Archive); await CheckScreen("Archive_WholeScreen");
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
        // Also verify persistent HUD chrome remains clickable while a wide bureau is open!
        SetDrawer(DrawerMode.Diplomacy);
        await CheckScreen("Diplomacy_WholeScreen");

        // Also test GrandCampaignView pending decision + projects tab + epilogue
        CloseAll();
        session.StepTo(90);
        session.EnterGrandCampaignMode(eastAsiaMap);
        session.AdvanceGrandCampaignDays(eastAsiaMap, 500, stopOnEvent: true);
        SetDrawer(DrawerMode.Grand);
        await CheckScreen("Grand_Crisis", grandView);
        var projectsTab = grandView.FindChildren("*", "Button", true, false).OfType<Button>()
            .Single(b => b.Text.StartsWith("国家战略工程", StringComparison.Ordinal));
        projectsTab.EmitSignal(BaseButton.SignalName.Pressed);
        await CheckScreen("Grand_Projects", grandView);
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
            eventModal.Open(ev); await CheckScreen("EventModal", eventModal);
            eventModal.HideModal();
        }
        session.StepTo(90);
        epilogueView.Open(ScenarioEvents.BuildEpilogue(session), session);
        await CheckScreen("Epilogue", epilogueView);
        epilogueView.Visible = false;

        session.EnterGrandCampaignMode(eastAsiaMap);
        session.AdvanceGrandCampaignDays(eastAsiaMap, 5200, false);
        grandEpilogueModal.Open(NarrativeLore.BuildGrandEpilogue(session));
        await CheckScreen("GrandEpilogue", grandEpilogueModal);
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

        GD.Print($"AUDIT_SUMMARY checked={totalChecked} blocked={totalBlocked} tiny={totalZeroSize} overlaps={totalOverlaps}");
        GetTree().Quit(totalBlocked + totalZeroSize + totalOverlaps > 0 ? 1 : 0);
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
        activeForecast = ForecastEngine.Compare(session, new ForecastRequest(1, 30, BuildDraftEnvelopes(), "春耕对比"));
        forecastPending = false;
        SetFeedback("已预览「加运 1,000 份粮」草案（尚未提交，地图已高亮预警）。", false);
        Refresh();
        await SaveShot("prototype-m2.png");
    }

    private async void CaptureM3()
    {
        interactiveEvents = false;
        session.StepTo(60);
        selectedRoute = "SA";
        drawer = DrawerMode.Dispatch;
        sheetTab = DispatchSheetTab.Timetable;
        SyncDraftFromSession();
        draftExtraGrain = 1000;
        forecastHorizon = 30;
        activeForecast = ForecastEngine.Compare(session, new ForecastRequest(1, 30, BuildDraftEnvelopes(), "两列油车时刻表"));
        forecastPending = false;
        SetFeedback("已选中主干铁路 SA 并展开《两列油车》车次时刻表。", false);
        Refresh();
        await SaveShot("prototype-m3.png");
    }

    private async void CaptureTelegram()
    {
        interactiveEvents = false;
        Restart(0);
        var ev = ScenarioEvents.GetPendingDecision(session)!;
        eventModal.Open(ev, preselectIndex: 0, instantReveal: true);
        Refresh();
        await SaveShot("prototype-telegram.png");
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

    private async void CaptureGovernance()
    {
        interactiveEvents = false;
        Restart(0);
        session.StepTo(65); // Day 65: sowing completed with 2,000 fuel feeding right into harvest processing!
        drawer = DrawerMode.Governance;
        governanceView.Bind(session);
        Refresh();
        await SaveShot("prototype-governance.png");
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
        Restart(2); // rail-escort at Day 60 (shows tight fuel conflict during formal 5-minister deliberation!)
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

    private async void CaptureSaves()
    {
        session.StepTo(60);
        QuickSave();
        drawer = DrawerMode.Archive;
        RefreshSaveList();
        Refresh();
        await SaveShot("prototype-saves.png");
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
    public void SetComparison(ForecastComparison cmp) { data = cmp; QueueRedraw(); }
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
