using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Full-screen (1600x900) atmospheric Main Menu &amp; In-Game Pause Menu overlay for 《潮汐 1936》.
/// Features Title Mode, Pause Mode, Campaign Setup, Save Manager, Archival Parchment Story Lore
/// (3 tabs + 6 Mythological Beast dossiers), and Audio/Controls Settings.
/// </summary>
public sealed partial class MainMenuView : Control
{
    private sealed partial class SunCrestBadge : Control
    {
        public override void _Draw()
        {
            ThemeTokens.DrawSunWaveCrest(this, Size * 0.5f, MathF.Min(Size.X, Size.Y) * 0.44f, ThemeTokens.Gold);
        }
    }

    private sealed record BeastLore(
        int PortraitIndex,
        string Name,
        string Title,
        string Portfolio,
        Color Accent,
        string Summary);

    private static readonly BeastLore[] BeastDossiers =
    [
        new(0, "麒麟", "国家协调委员会主席", "全局统筹", ThemeTokens.Gold,
            "主持中枢晨会与正式审议，负责总览五项国本账目、平衡春耕保供与战略储备，并在关键历史节点拍板定调。"),
        new(1, "精卫", "工业建设主管", "工业基建", new Color("e59b5c"),
            "掌管江淮工业区、电网负荷、铁路电气化与港口扩建。面对全球原料断供，主导 180 日国产替代与产能稳态。"),
        new(2, "青鸟", "外交事务主管", "外交外贸", new Color("74c3d4"),
            "统筹七国电报往来、油贸谈判、舆论透明度与国际信任。以最小危机代价打通 1936 海外补给线与多边联署。"),
        new(3, "白虎", "国防事务主管", "国防舰队", new Color("9ab2cc"),
            "统率现代海空编队、近海护航与应急救援。在代差优势与有限油料之间精密筹划威慑、防线与一对多反击。"),
        new(4, "应龙", "农业与民生主管", "农业民生", ThemeTokens.Mint,
            "守护华北农区春耕窗口、百户民生满意度与城乡粮运节奏。铁腕监督主干油车准点入库，严防农时延误。"),
        new(5, "白泽", "科研教育主管 · 档案", "科研档案", new Color("e6d8ad"),
            "执掌未来历史档案、动态有效性推演与时间线分支复盘。完整记录每一条命令的因果链，支持任意节点另开新线。")
    ];

    private static readonly string[] DefaultPlanNames =
    [
        "稳健保供方案（默认）",
        "扩港抢运方案",
        "电气化优先方案",
        "外贸急单方案"
    ];

    private static readonly string[] PlanHints =
    [
        "推荐开局。支付护航油费，争取二月底运回 5,000 份燃油。",
        "舰队保留救援能力，油船只运回 2,000 份燃油。",
        "高风险。四月底才能到油，提前支付护航费可能导致断供。",
        "先节油再等船。铁路降低日耗，舰队留港承担救援。",
        "用 1,000 件设备换 2,000 份油，二月中旬先到货。",
        "粮车与春耕油车争用运力。注意核对发车顺序。"
    ];

    private readonly Font font;
    private readonly WorldAtlas atlas;
    private readonly Texture2D relief;
    private readonly Texture2D portArtTex;
    private WorldMapCanvas chart = null!;
    private Label chartCaption = null!;
    private Label welcomeHeaderRight = null!;
    private WorldMapState? livePreviewState;
    private readonly Texture2D[] portraits;

    private bool pauseMode;
    public bool IsPauseMode => pauseMode;
    private bool directSettingsMode;
    private SaveEntry[] currentSaves = [];
    private string[] currentPlanNames = DefaultPlanNames;
    private int selectedPlanIndex;
    private bool sandboxMode;
    private bool startTutorial = true;
    private bool soundEnabled = true;
    private string activeSubTab = "welcome";
    private int activeLoreTab;
    private string? pendingDeletePath;

    private Label modeBadgeLabel = null!;
    private VBoxContainer navContainer = null!;
    private readonly Dictionary<string, Button> navButtons = new(StringComparer.Ordinal);

    private Control stageRoot = null!;
    private Control welcomePane = null!;
    private Control newCampaignPane = null!;
    private Control savesPane = null!;
    private Control lorePane = null!;
    private Control settingsPane = null!;

    // New Campaign widgets
    private Control planCardsHost = null!;
    private Button modeDynamicBtn = null!, modeSandboxBtn = null!;
    private Panel modeDynamicCard = null!, modeSandboxCard = null!;
    private Button tutorialToggleBtn = null!;

    // Save Manager widgets
    private Label savesCountBadge = null!;
    private Panel pauseQuickSaveBar = null!;
    private LineEdit saveLabelInput = null!;
    private VBoxContainer savesListBox = null!;
    private ScrollContainer savesScroll = null!;

    // Lore widgets
    private readonly Button[] loreTabBtns = new Button[3];
    private ScrollContainer loreScroll = null!;
    private Control loreContentHost = null!;

    // Settings widgets
    private UserSettings currentSettings = new();
    private Button soundToggleBtn = null!;
    private Button musicStepBtn = null!;
    private Button sfxStepBtn = null!;
    private Button autoPauseEventBtn = null!;
    private Button autoPauseBattleBtn = null!;
    private Button mapAnimBtn = null!;
    private Button fullscreenBtn = null!;
    private Label soundStatusLabel = null!;

    public event Action? ResumeGameRequested;
    public event Action<string>? LoadSaveRequested;
    public event Action<string>? DeleteSaveRequested;
    public event Action<string>? QuickSaveNamedRequested;
    public event Action<int, bool, bool>? StartNewGameRequested;
    public event Action? StartTutorialRequested;
    public event Action? ReplayPrologueRequested;
    public event Action<bool>? SoundToggled;
    public event Action<UserSettings>? SettingsChanged;
    public event Action? OpenGuideRequested;
    public event Action? OpenModsRequested;
    public event Action? ReturnToTitleRequested;
    public event Action? QuitRequested;

    public MainMenuView(Font font, WorldAtlas atlas, Texture2D relief, Texture2D portArt, Texture2D[] portraits)
    {
        this.font = font;
        this.atlas = atlas;
        this.relief = relief;
        portArtTex = portArt;
        this.portraits = portraits ?? [];

        SetAnchorsPreset(LayoutPreset.FullRect);
        ZIndex = 75;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;

        Build();
    }

    public void Open(
        bool inGamePauseMode,
        SaveEntry[] saves,
        string[] planNames,
        int selectedPlanIdx,
        bool soundEnabled,
        WorldMapState? liveWorldState = null,
        string? liveHeaderText = null)
    {
        pauseMode = inGamePauseMode;
        directSettingsMode = false;
        currentSaves = saves ?? [];
        currentPlanNames = (planNames is { Length: > 0 }) ? planNames : DefaultPlanNames;
        selectedPlanIndex = Math.Clamp(selectedPlanIdx, 0, currentPlanNames.Length - 1);
        this.soundEnabled = soundEnabled;
        pendingDeletePath = null;
        livePreviewState = inGamePauseMode ? liveWorldState : null;

        // Default tutorial ON only on fresh runs without saves unless toggled otherwise
        if (!inGamePauseMode && currentSaves.Length == 0)
            startTutorial = true;

        modeBadgeLabel.Text = pauseMode ? "战 局 暂 停" : "主 菜 单";
        welcomeHeaderRight.Text = pauseMode && !string.IsNullOrWhiteSpace(liveHeaderText)
            ? liveHeaderText
            : "1936   /   01   /   01      ·      开局预览";
        chart.ResetCamera();
        PreviewRegion("CHN_EAST");

        RebuildNavigationMenu();
        RebuildPlanCards();
        RefreshCampaignModeVisuals();
        RebuildSaveList();
        RefreshSoundVisuals();

        OpenSubTab("welcome");
        Visible = true;
    }

    public void OpenSettingsPage(
        bool inGamePauseMode,
        SaveEntry[] saves,
        string[] planNames,
        int selectedPlanIdx,
        bool soundEnabled,
        WorldMapState? liveWorldState = null,
        string? liveHeaderText = null)
    {
        Open(inGamePauseMode, saves, planNames, selectedPlanIdx, soundEnabled, liveWorldState, liveHeaderText);
        directSettingsMode = inGamePauseMode;
        OpenSubTab("settings");
    }

    /// <summary>Updates the displayed save list in-place without leaving the active sub-tab.</summary>
    public void UpdateSaves(SaveEntry[] saves)
    {
        currentSaves = saves ?? [];
        pendingDeletePath = null;
        RebuildNavigationMenu();
        RebuildSaveList();
    }

    public void OpenSubTab(string tab)
    {
        string normalized = string.IsNullOrWhiteSpace(tab) ? "welcome" : tab.Trim().ToLowerInvariant();
        if (normalized is not ("welcome" or "new" or "saves" or "lore" or "settings"))
            normalized = "welcome";

        activeSubTab = normalized;
        pendingDeletePath = null;

        welcomePane.Visible = normalized == "welcome";
        newCampaignPane.Visible = normalized == "new";
        savesPane.Visible = normalized == "saves";
        lorePane.Visible = normalized == "lore";
        settingsPane.Visible = normalized == "settings";

        if (normalized == "saves")
            RebuildSaveList();
        else if (normalized == "lore")
            RefreshLoreContent();
        else if (normalized == "new")
        {
            RebuildPlanCards();
            RefreshCampaignModeVisuals();
        }
        else if (normalized == "settings")
            RefreshSoundVisuals();

        UpdateNavHighlight();
    }

    public void Back()
    {
        if (directSettingsMode && activeSubTab == "settings")
        {
            directSettingsMode = false;
            ResumeGameRequested?.Invoke();
            return;
        }
        if (activeSubTab != "welcome") OpenSubTab("welcome");
        else if (pauseMode) ResumeGameRequested?.Invoke();
    }

    private void Build()
    {
        AddChild(new TextureRect
        {
            Texture = portArtTex, Size = new(1600,900), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, Modulate = new Color("788885"),
            MouseFilter = MouseFilterEnum.Ignore
        });
        var veil = new GradientTexture2D
        {
            Width = 1600, Height = 1,
            Gradient = new Gradient
            {
                Offsets = [0, .28f, .56f, 1],
                Colors = [new("061317fc"),new("0b1b20ed"),new("091e22a8"),new("141e21a8")]
            }
        };
        AddChild(new TextureRect { Texture = veil, Size = new(1600,900), MouseFilter = MouseFilterEnum.Ignore });
        foreach (int y in new[] { 34, 865 })
            AddChild(new ColorRect { Position = new(55,y), Size = new(1490,1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });
        AddChild(new SunCrestBadge { Position = new(78,80), Size = new(62,62), MouseFilter = MouseFilterEnum.Ignore });
        ThemeTokens.MakeLabel(this, "T I D E     /     1 9 3 6", 157,90,300,40,19,ThemeTokens.Gold,font);
        ThemeTokens.MakeLabel(this, "潮 汐", 76,136,390,124,88,ThemeTokens.PaperLight,font);
        ThemeTokens.MakeLabel(this, "1 9 3 6", 310,178,180,66,35,ThemeTokens.Gold,font);
        modeBadgeLabel = ThemeTokens.MakeLabel(this, "", 84,284,340,30,16,ThemeTokens.Brass,font);
        AddChild(new ColorRect { Position = new(182,300), Size = new(228,1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });
        navContainer = new VBoxContainer { Position = new(82,331), Size = new(354,490) };
        navContainer.AddThemeConstantOverride("separation", 7);
        AddChild(navContainer);
        BuildRightStage();
    }

    private void RebuildNavigationMenu()
    {
        foreach (Node child in navContainer.GetChildren())
        {
            navContainer.RemoveChild(child);
            child.QueueFree();
        }
        navButtons.Clear();
        void Add(string key, string title, Action click)
        {
            var btn = ThemeTokens.MakeButton(navContainer, title,0,0,354,50,21,font,click);
            btn.CustomMinimumSize = new(354,50);
            btn.Alignment = HorizontalAlignment.Left;
            navButtons[key] = btn;
        }
        if (pauseMode)
        {
            Add("resume","继续游戏", () => ResumeGameRequested?.Invoke());
            Add("quicksave","快速保存", () => QuickSaveNamedRequested?.Invoke($"快存 {DateTime.Now:MM-dd HH:mm}"));
        }
        else
        {
            Add("new","开始新战役", () => OpenSubTab("new"));
            if (currentSaves.FirstOrDefault() is { } latest)
                Add("continue",$"继续游戏    ·    第 {latest.Header.Day} 日", () => LoadSaveRequested?.Invoke(latest.Path));
        }
        Add("tutorial","新手演练", () => StartTutorialRequested?.Invoke());
        Add("saves","存档管理", () => OpenSubTab("saves"));
        Add("lore","世界背景", () => OpenSubTab("lore"));
        Add("settings","游戏设置", () => OpenSubTab("settings"));
        if (pauseMode) Add("title","返回主菜单", () => ReturnToTitleRequested?.Invoke());
        Add("quit","退出游戏", () => QuitRequested?.Invoke());
        UpdateNavHighlight();
    }

    private void UpdateNavHighlight()
    {
        string active = activeSubTab == "welcome" ? (pauseMode ? "resume" : "new") : activeSubTab;
        foreach (var (key, btn) in navButtons)
        {
            bool lit = key == active;
            var normal = ThemeTokens.MakeButtonBox(lit ? new Color("eace8b19") : Colors.Transparent, ThemeTokens.Gold, 0, 0);
            normal.BorderWidthLeft = lit ? 4 : 0;
            normal.ContentMarginLeft = 22;
            btn.AddThemeStyleboxOverride("normal", normal);
            var hover = ThemeTokens.MakeButtonBox(new Color("efcd8b33"), ThemeTokens.Gold, 0, 0);
            hover.ContentMarginLeft = 29;
            hover.BorderWidthLeft = 4;
            foreach (var state in new[] { "hover", "pressed", "focus" }) btn.AddThemeStyleboxOverride(state, hover);
            btn.AddThemeColorOverride("font_color", lit ? ThemeTokens.GoldBright : ThemeTokens.PaperLight);
        }
    }

    private void BuildRightStage()
    {
        stageRoot = new Control
        {
            Position = new Vector2(534, 42),
            Size = new Vector2(1020, 814),
            MouseFilter = MouseFilterEnum.Pass
        };
        AddChild(stageRoot);

        BuildWelcomePane();
        BuildNewCampaignPane();
        BuildSavesPane();
        BuildLorePane();
        BuildSettingsPane();
    }

    private void BuildWelcomePane()
    {
        welcomePane = new Control { Position = Vector2.Zero, Size = stageRoot.Size, MouseFilter = MouseFilterEnum.Pass };
        stageRoot.AddChild(welcomePane);

        ThemeTokens.MakeLabel(welcomePane, "世 界 局 势", 0,43,380,56,32,ThemeTokens.PaperLight,font);
        welcomeHeaderRight = ThemeTokens.MakeLabel(welcomePane, "1936   /   01   /   01      ·      开局预览",540,52,470,42,17,ThemeTokens.Gold,font,HorizontalAlignment.Right);
        chart = new WorldMapCanvas(atlas,font,relief,preview:true) { Position = new(-30,117), Visible = true };
        welcomePane.AddChild(chart);
        chart.RegionSelected += PreviewRegion;
        chartCaption = ThemeTokens.MakeLabel(welcomePane,"", -26,701,825,40,18,ThemeTokens.PaperLight,font);
        ThemeTokens.MakeButton(welcomePane,"全球全景",884,703,128,38,15,font,chart.ResetCamera);
        ThemeTokens.MakeLabel(welcomePane,"点击彩色区域查看势力  ·  滚轮缩放，拖动平移  ·  灰色区域不参与本剧本", -26,746,990,34,15,ThemeTokens.Dim,font);
    }

    private void PreviewRegion(string id)
    {
        var r = atlas.Region(id);
        var previewState = livePreviewState ?? WorldMapEngine.CreateInitial(atlas);
        string ctrlCode = WorldMapEngine.GetRegionController(atlas, previewState, id);
        var n = atlas.Nation(ctrlCode);
        int str = previewState.NationStrength.GetValueOrDefault(ctrlCode, n.MilitaryPower);
        chart.BindState(previewState, id, WorldMapLens.Political);
        chartCaption.Text = $"{n.Name}    /    {r.Name}      ·      军力 {str}      石油 {r.OilYield}      工业 {r.IndustryYield}";
    }

    private void BuildNewCampaignPane()
    {
        newCampaignPane = new Panel { Position = Vector2.Zero, Size = stageRoot.Size, Visible = false };
        ((Panel)newCampaignPane).AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0b2227f5"), ThemeTokens.Brass, 8, 2, 16, new(0, 6)));
        stageRoot.AddChild(newCampaignPane);

        ThemeTokens.MakeLabel(newCampaignPane, "新战役整备  /  1936.01.01 启航配置", 30, 20, 480, 22, 13, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(newCampaignPane, "开始新战役", 30, 44, 400, 38, 28, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeButton(newCampaignPane, "返回", 884, 28, 106, 36, 13, font, () => OpenSubTab("welcome"));

        newCampaignPane.AddChild(new ColorRect { Position = new Vector2(30, 92), Size = new Vector2(960, 1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });

        // Section 1: Scenario Preset
        ThemeTokens.MakeLabel(newCampaignPane, "1. 选择初始执政方案预设", 30, 108, 420, 26, 16, ThemeTokens.GoldBright, font);
        planCardsHost = new Control { Position = new Vector2(30, 144), Size = new Vector2(960, 244), MouseFilter = MouseFilterEnum.Pass };
        newCampaignPane.AddChild(planCardsHost);

        // Section 2: Campaign Mode
        ThemeTokens.MakeLabel(newCampaignPane, "2. 选择战役推演模式", 30, 404, 420, 26, 16, ThemeTokens.GoldBright, font);

        modeDynamicCard = new Panel { Position = new Vector2(30, 440), Size = new Vector2(468, 154) };
        newCampaignPane.AddChild(modeDynamicCard);
        ThemeTokens.MakeLabel(modeDynamicCard, "动态演进模式（推荐 · 完整大战略）", 20, 16, 428, 26, 16, ThemeTokens.GoldBright, font);
        ThemeTokens.MakeLabel(
            modeDynamicCard,
            "完整经历首季 90 日能源保供与春耕考核、七国多维外交博弈、180 日工业断供替代与 1936–1949 历史大事件动态演进，每一步决策都影响世界线走向。",
            20, 48, 428, 92, 13, ThemeTokens.Foreground, font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        modeDynamicBtn = CreateOverlaySelectButton(modeDynamicCard, () =>
        {
            sandboxMode = false;
            RefreshCampaignModeVisuals();
        });

        modeSandboxCard = new Panel { Position = new Vector2(522, 440), Size = new Vector2(468, 154) };
        newCampaignPane.AddChild(modeSandboxCard);
        ThemeTokens.MakeLabel(modeSandboxCard, "自由沙盒模式（无约束 · 无限统筹）", 20, 16, 428, 26, 16, ThemeTokens.Mint, font);
        ThemeTokens.MakeLabel(
            modeSandboxCard,
            "解除硬性败局判定与首季时间锁，自由试验跨代海空威慑、外交联署、东亚十五区路网与工业产能扩张，适合深度测试与多世界线推演。",
            20, 48, 428, 92, 13, ThemeTokens.Foreground, font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        modeSandboxBtn = CreateOverlaySelectButton(modeSandboxCard, () =>
        {
            sandboxMode = true;
            RefreshCampaignModeVisuals();
        });

        // Section 3: Interactive Tutorial toggle
        var tutCard = new Panel { Position = new Vector2(30, 616), Size = new Vector2(960, 70) };
        tutCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.BrassLine, 6, 1));
        newCampaignPane.AddChild(tutCard);

        tutorialToggleBtn = ThemeTokens.MakeButton(tutCard, "", 18, 14, 340, 42, 14, font, () =>
        {
            startTutorial = !startTutorial;
            RefreshCampaignModeVisuals();
        });
        ThemeTokens.MakeLabel(
            tutCard,
            "在世界地图上练习签约、宣战、进攻与停战。演练不消耗资源，也不会改变正式战局。",
            378, 12, 562, 46, 13, ThemeTokens.Dim, font, HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        // Big Launch Gold Button
        ThemeTokens.MakeButton(
            newCampaignPane,
            "启航 · 进入 1936 年元旦 →",
            260, 718, 500, 62, 20, font,
            () => StartNewGameRequested?.Invoke(selectedPlanIndex, sandboxMode, startTutorial),
            primary: true);
    }

    private void RebuildPlanCards()
    {
        foreach (Node child in planCardsHost.GetChildren())
            child.QueueFree();

        int count = currentPlanNames.Length;
        int cols = 2;
        int cardW = 468;
        int cardH = count <= 4 ? 112 : 72;
        int gapX = 24;
        int gapY = 12;

        for (int i = 0; i < count; i++)
        {
            int idx = i;
            int col = i % cols;
            int row = i / cols;
            int x = col * (cardW + gapX);
            int y = row * (cardH + gapY);
            if (y + cardH > planCardsHost.Size.Y + 4) break;

            bool selected = idx == selectedPlanIndex;
            var card = new Panel { Position = new Vector2(x, y), Size = new Vector2(cardW, cardH) };
            card.AddThemeStyleboxOverride(
                "panel",
                ThemeTokens.MakeFlat(
                    selected ? new Color("184147") : ThemeTokens.InkCard,
                    selected ? ThemeTokens.GoldBright : ThemeTokens.BrassLine,
                    6,
                    selected ? 2 : 1));
            planCardsHost.AddChild(card);

            string titlePrefix = selected ? "● " : "○ ";
            ThemeTokens.MakeLabel(card, $"{titlePrefix}{currentPlanNames[i]}", 18, 12, cardW - 36, 26, 15, selected ? ThemeTokens.GoldBright : ThemeTokens.PaperLight, font);

            string hint = i < PlanHints.Length
                ? PlanHints[i]
                : "自定义开局预设，进入 1936 年元旦后仍可在调度工作台随时动态调整策略。";
            ThemeTokens.MakeLabel(card, hint, 18, 37, cardW - 36, cardH - 40, 12, selected ? ThemeTokens.Foreground : ThemeTokens.Dim, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

            CreateOverlaySelectButton(card, () =>
            {
                selectedPlanIndex = idx;
                RebuildPlanCards();
            });
        }
    }

    private void RefreshCampaignModeVisuals()
    {
        modeDynamicCard.AddThemeStyleboxOverride(
            "panel",
            ThemeTokens.MakeFlat(
                !sandboxMode ? new Color("184147") : ThemeTokens.InkCard,
                !sandboxMode ? ThemeTokens.GoldBright : ThemeTokens.BrassLine,
                6,
                !sandboxMode ? 2 : 1));

        modeSandboxCard.AddThemeStyleboxOverride(
            "panel",
            ThemeTokens.MakeFlat(
                sandboxMode ? new Color("153d3b") : ThemeTokens.InkCard,
                sandboxMode ? ThemeTokens.Mint : ThemeTokens.BrassLine,
                6,
                sandboxMode ? 2 : 1));

        tutorialToggleBtn.Text = startTutorial
            ? "☑  进入战役前演练（开）"
            : "☐  进入战役前演练（关）";
        ThemeTokens.StyleButton(tutorialToggleBtn, active: startTutorial);
    }

    private static Button CreateOverlaySelectButton(Panel card, Action onClick)
    {
        var btn = new Button
        {
            Position = Vector2.Zero,
            Size = card.Size,
            Flat = true,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        btn.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        btn.AddThemeStyleboxOverride("hover", ThemeTokens.MakeFlat(new Color("f2cf8812"), ThemeTokens.Gold, 6, 1));
        btn.AddThemeStyleboxOverride("pressed", ThemeTokens.MakeFlat(new Color("f2cf8820"), ThemeTokens.GoldBright, 6, 1));
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.Pressed += onClick;
        card.AddChild(btn);
        return btn;
    }

    private void BuildSavesPane()
    {
        savesPane = new Panel { Position = Vector2.Zero, Size = stageRoot.Size, Visible = false };
        ((Panel)savesPane).AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0b2227f5"), ThemeTokens.Brass, 8, 2, 16, new(0, 6)));
        stageRoot.AddChild(savesPane);

        ThemeTokens.MakeLabel(savesPane, "国家档案库  /  本地原子校验存档", 30, 20, 420, 22, 13, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(savesPane, "存档管理", 30, 44, 240, 38, 28, ThemeTokens.PaperLight, font);
        savesCountBadge = ThemeTokens.MakeLabel(savesPane, "共 0 份存档", 220, 54, 240, 24, 14, ThemeTokens.Dim, font);
        ThemeTokens.MakeButton(savesPane, "返回", 884, 28, 106, 36, 13, font, () => OpenSubTab("welcome"));

        savesPane.AddChild(new ColorRect { Position = new Vector2(30, 92), Size = new Vector2(960, 1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });

        // Pause-mode inline quick-save creation bar
        pauseQuickSaveBar = new Panel { Position = new Vector2(30, 106), Size = new Vector2(960, 68), Visible = false };
        pauseQuickSaveBar.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("14363c"), ThemeTokens.Gold, 6, 1));
        savesPane.AddChild(pauseQuickSaveBar);

        ThemeTokens.MakeLabel(pauseQuickSaveBar, "新建命名存档", 18, 8, 160, 20, 12, ThemeTokens.GoldBright, font);
        saveLabelInput = new LineEdit
        {
            Position = new Vector2(18, 28),
            Size = new Vector2(736, 32),
            PlaceholderText = "输入本局存档备注名称（留空则自动记录日期与节点）..."
        };
        saveLabelInput.AddThemeFontOverride("font", font);
        saveLabelInput.AddThemeFontSizeOverride("font_size", 13);
        saveLabelInput.AddThemeStyleboxOverride("normal", ThemeTokens.MakeFlat(ThemeTokens.DeepVoid, ThemeTokens.BrassLine, 4, 1));
        saveLabelInput.AddThemeStyleboxOverride("focus", ThemeTokens.MakeFlat(ThemeTokens.DeepVoid, ThemeTokens.GoldBright, 4, 1));
        saveLabelInput.AddThemeColorOverride("font_color", ThemeTokens.PaperLight);
        saveLabelInput.AddThemeColorOverride("font_placeholder_color", ThemeTokens.Dim);
        pauseQuickSaveBar.AddChild(saveLabelInput);

        ThemeTokens.MakeButton(pauseQuickSaveBar, "立即新建存档", 770, 15, 172, 40, 14, font, () =>
        {
            string label = saveLabelInput.Text.Trim();
            if (string.IsNullOrEmpty(label))
                label = $"手动存档 {DateTime.Now:MM-dd HH:mm}";
            saveLabelInput.Text = "";
            QuickSaveNamedRequested?.Invoke(label);
        }, primary: true);

        savesScroll = new ScrollContainer
        {
            Position = new Vector2(30, 108),
            Size = new Vector2(960, 678),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        savesPane.AddChild(savesScroll);

        savesListBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(944, 0)
        };
        savesListBox.AddThemeConstantOverride("separation", 10);
        savesScroll.AddChild(savesListBox);
    }

    private void RebuildSaveList()
    {
        savesCountBadge.Text = $"共 {currentSaves.Length} 份本地档案";
        pauseQuickSaveBar.Visible = pauseMode;
        savesScroll.Position = pauseMode ? new Vector2(30, 188) : new Vector2(30, 108);
        savesScroll.Size = pauseMode ? new Vector2(960, 598) : new Vector2(960, 678);

        foreach (Node child in savesListBox.GetChildren())
            child.QueueFree();

        if (currentSaves.Length == 0)
        {
            var emptyCard = new Panel { CustomMinimumSize = new Vector2(944, 200) };
            emptyCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.BrassLine, 6, 1));
            savesListBox.AddChild(emptyCard);

            ThemeTokens.MakeLabel(emptyCard, "国家档案库暂无历史存档", 0, 54, 944, 34, 20, ThemeTokens.Gold, font, HorizontalAlignment.Center);
            ThemeTokens.MakeLabel(
                emptyCard,
                "开启新战役后，可随时使用底部快存或按 Esc 打开本界面创建命名存档，所有档案均带 SHA-256 完整性校验与自动备份。",
                120, 98, 704, 54, 13, ThemeTokens.Dim, font, HorizontalAlignment.Center, VerticalAlignment.Top, wrap: true);
            return;
        }

        for (int i = 0; i < currentSaves.Length; i++)
        {
            var entry = currentSaves[i];
            var h = entry.Header;
            string path = entry.Path;
            bool confirmingDelete = string.Equals(pendingDeletePath, path, StringComparison.Ordinal);

            var row = new Panel { CustomMinimumSize = new Vector2(944, 88) };
            row.AddThemeStyleboxOverride(
                "panel",
                ThemeTokens.MakeFlat(
                    i == 0 ? new Color("15383e") : ThemeTokens.InkCard,
                    i == 0 ? ThemeTokens.Gold : ThemeTokens.BrassLine,
                    6,
                    1));
            savesListBox.AddChild(row);

            string latestTag = i == 0 ? "【最新】" : "";
            ThemeTokens.MakeLabel(row, $"{latestTag}{h.Label}", 18, 12, 540, 26, 16, ThemeTokens.GoldBright, font);

            string modeName = h.Mode.Equals("sandbox", StringComparison.OrdinalIgnoreCase) ? "自由沙盒" : "动态战役";
            string metaLine = $"日期：{h.Date:yyyy-MM-dd}（第 {h.Day} 日）  ·  分支：{h.BranchLabel}  ·  指令序号 #{h.Sequence}  ·  {modeName}";
            ThemeTokens.MakeLabel(row, metaLine, 18, 42, 680, 20, 12, ThemeTokens.Foreground, font);

            string timeLine = $"保存时间：{h.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}  ·  档案号 {h.SaveId}"
                + (entry.HasBackup ? "  ·  已含 .bak 热备" : "");
            ThemeTokens.MakeLabel(row, timeLine, 18, 63, 680, 18, 11, ThemeTokens.Dim, font);

            ThemeTokens.MakeButton(row, "读取存档", 714, 22, 112, 44, 14, font, () =>
            {
                pendingDeletePath = null;
                LoadSaveRequested?.Invoke(path);
            }, primary: i == 0);

            ThemeTokens.MakeButton(
                row,
                confirmingDelete ? "确认删除?" : "删除",
                836, 22, 92, 44, 13, font,
                () =>
                {
                    if (string.Equals(pendingDeletePath, path, StringComparison.Ordinal))
                    {
                        pendingDeletePath = null;
                        DeleteSaveRequested?.Invoke(path);
                    }
                    else
                    {
                        pendingDeletePath = path;
                        RebuildSaveList();
                    }
                },
                danger: true);
        }
    }

    private void BuildLorePane()
    {
        lorePane = new Panel { Position = Vector2.Zero, Size = stageRoot.Size, Visible = false };
        ((Panel)lorePane).AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0b2227f5"), ThemeTokens.Brass, 8, 2, 16, new(0, 6)));
        stageRoot.AddChild(lorePane);

        ThemeTokens.MakeLabel(lorePane, "《潮汐 1936》世界观与序章卷宗", 30, 18, 420, 22, 13, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(lorePane, "故事背景 · 1936 序章", 30, 42, 340, 38, 28, ThemeTokens.PaperLight, font);
        var prologueBtn = ThemeTokens.MakeButton(lorePane, "演播 1936 序幕 →", 714, 28, 158, 36, 13, font, () => ReplayPrologueRequested?.Invoke(), primary: true);
        prologueBtn.TooltipText = "播放 1936 年元旦三幕序章过场动画";
        ThemeTokens.MakeButton(lorePane, "返回", 884, 28, 106, 36, 13, font, () => OpenSubTab("welcome"));

        string[] tabTitles = ["元旦异变", "代差与断供", "神兽内阁"];
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            loreTabBtns[i] = ThemeTokens.MakeButton(lorePane, tabTitles[i], 30 + i * 172, 96, 160, 38, 14, font, () =>
            {
                activeLoreTab = idx;
                RefreshLoreContent();
            });
        }

        // Warm archival parchment sheet
        var sheet = new Panel { Position = new Vector2(30, 148), Size = new Vector2(960, 638) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 8, 2, 12));
        lorePane.AddChild(sheet);

        loreScroll = new ScrollContainer
        {
            Position = new Vector2(18, 16),
            Size = new Vector2(924, 606),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        sheet.AddChild(loreScroll);

        loreContentHost = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(904, 0)
        };
        loreContentHost.AddThemeConstantOverride("separation", 14);
        loreScroll.AddChild(loreContentHost);

        RefreshLoreContent();
    }

    private void RefreshLoreContent()
    {
        for (int i = 0; i < loreTabBtns.Length; i++)
            ThemeTokens.StyleButton(loreTabBtns[i], active: i == activeLoreTab);

        foreach (Node child in loreContentHost.GetChildren())
            child.QueueFree();

        loreScroll.ScrollVertical = 0;

        if (activeLoreTab == 0)
        {
            AddParchmentHeading("卷一 · 元旦异变（1936 年 1 月 1 日 00:00）", "吴淞口岸绝密纪要 · 档案编号 T-1936-01");
            AddParchmentParagraph(
                "零时整，东海与黄海沿岸所有卫星定位与国际海底光缆同步中断。气象雷达屏幕上，越过领海线的云图衔接上一片陌生的冬季气压带；短波监听站从静电噪声里捕获的，不再是二十一世纪的广播，而是民国廿五年元旦的上海租界商讯、东京内阁公报、伦敦海事电报与华盛顿金融行情。");
            AddParchmentParagraph(
                "短短两小时内，多支近海巡航编队与陆疆哨所发回同一核验结论：现代本土疆域、工业城市、干线铁路与十四亿国民整体切入了 1936 年元旦的历史时空。此时欧洲战争阴云正在积聚，东亚局势剑拔弩张，全世界的无线电波尚未意识到东方海岸已悄然矗立起一座领先九十年的现代文明。");
            AddParchmentQuote(
                "「外锚地发现悬挂旧式商旗的远洋客轮正在灯号求靠，船上载有各国记者与商界代表。允许其进港采访，还是在外港礼貌接驳？这封元旦第一回电，将决定世界最初如何认识我们。」");
            AddParchmentParagraph(
                "面对史无前例的历史大变局，国家协调委员会连夜启动最高统筹机制，由麒麟主持，联合精卫、青鸟、白虎、应龙、白泽五位神兽主管，展开首季九十日破局行动——先稳民生、再通外贸、继而改写 1936 至 1949 的全球大战略。");
        }
        else if (activeLoreTab == 1)
        {
            AddParchmentHeading("卷二 · 代差与断供（九十日生死账与百八十日替代战）", "工业能源与海运运力核查报告");
            AddParchmentParagraph(
                "跨越九十年的技术代差，是最耀眼的王牌，也是最尖锐的考题。我们的发电装机、精密机床、电气化干线与现代海空力量对 1936 年列强形成压倒性优势，但现代工业对高标号燃油、特种原料与海运周转的胃口同样空前庞大。");
            AddParchmentParagraph(
                "穿越瞬间的全球断供，让原本源源不断的海外原油长约骤然清零。上海港油库中的现有储备必须同时支撑基础民生交通、江淮工厂运转、近海舰队执勤，以及第 38 日华北农区春耕播种前的燃油抢运——而连通港口、工厂与农区的主干铁路双向共享每日 1,060 份运力，多装一列粮车，就可能挤掉决定春耕成败的油车。");
            AddParchmentQuote(
                "「真正的战略艺术，不在于纸面上的绝对碾压，而在于用最稀缺的每一桶燃油，撬动电气化改建、海外油贸合同、180 日国产替代与跨代和平威慑。」");
            AddParchmentParagraph(
                "若能在九十日内守住基础交通不断档并完成春耕播种，国家便赢得从容回旋的战略纵深：既可通过七国外交联署以工业品换取全球石油与矿产，也能在列强试探挑衅时以现代编队一举定乾坤，并无缝步入 1936–1949 年十四年全球大战略。");
        }
        else
        {
            AddParchmentHeading("卷三 · 神兽内阁（国家协调委员会六席履历）", "统筹 · 工业 · 外交 · 国防 · 民生 · 档案");

            var grid = new GridContainer
            {
                Columns = 2,
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            grid.AddThemeConstantOverride("h_separation", 16);
            grid.AddThemeConstantOverride("v_separation", 14);
            loreContentHost.AddChild(grid);

            for (int i = 0; i < BeastDossiers.Length; i++)
            {
                var b = BeastDossiers[i];
                var card = new Panel { CustomMinimumSize = new Vector2(442, 162) };
                card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("ebe0c6"), ThemeTokens.PaperBorder, 6, 1));
                grid.AddChild(card);

                var avatar = new CirclePortrait
                {
                    Position = new Vector2(14, 18),
                    Size = new Vector2(68, 68),
                    RimColor = b.Accent,
                    RimWidth = 2.4f
                };
                if (b.PortraitIndex < portraits.Length && portraits[b.PortraitIndex] != null)
                    avatar.SetTexture(portraits[b.PortraitIndex]);
                card.AddChild(avatar);

                ThemeTokens.MakeLabel(card, b.Name, 94, 14, 120, 28, 20, ThemeTokens.PaperInk, font);

                var tag = new Panel { Position = new Vector2(342, 16), Size = new Vector2(84, 24) };
                tag.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.Ink, b.Accent, 4, 1));
                card.AddChild(tag);
                ThemeTokens.MakeLabel(tag, b.Portfolio, 0, 0, 84, 24, 11, ThemeTokens.GoldBright, font, HorizontalAlignment.Center);

                ThemeTokens.MakeLabel(card, b.Title, 94, 42, 242, 22, 13, new Color("7d5b2d"), font);
                ThemeTokens.MakeLabel(card, b.Summary, 16, 94, 410, 62, 12, ThemeTokens.PaperInk, font,
                    HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
            }
        }
    }

    private void AddParchmentHeading(string title, string subtitle)
    {
        var box = new Control { CustomMinimumSize = new Vector2(900, 66), MouseFilter = MouseFilterEnum.Ignore };
        ThemeTokens.MakeLabel(box, title, 4, 4, 892, 32, 22, ThemeTokens.PaperInk, font);
        ThemeTokens.MakeLabel(box, subtitle, 4, 38, 892, 20, 12, ThemeTokens.Vermilion, font);
        box.AddChild(new ColorRect { Position = new Vector2(4, 62), Size = new Vector2(892, 1), Color = ThemeTokens.PaperRule, MouseFilter = MouseFilterEnum.Ignore });
        loreContentHost.AddChild(box);
    }

    private void AddParchmentParagraph(string text)
    {
        int lines = Math.Max(2, (int)Math.Ceiling(text.Length / 48.0));
        int h = lines * 26 + 10;
        var host = new Control { CustomMinimumSize = new Vector2(900, h), MouseFilter = MouseFilterEnum.Ignore };
        ThemeTokens.MakeLabel(host, text, 4, 2, 892, h - 4, 15, ThemeTokens.PaperInk, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        loreContentHost.AddChild(host);
    }

    private void AddParchmentQuote(string quote)
    {
        int lines = Math.Max(2, (int)Math.Ceiling(quote.Length / 44.0));
        int h = lines * 25 + 24;
        var card = new Panel { CustomMinimumSize = new Vector2(900, h) };
        card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("e8dcc0"), ThemeTokens.PaperBorder, 5, 1));
        card.AddChild(new ColorRect { Position = new Vector2(0, 0), Size = new Vector2(5, h), Color = ThemeTokens.Vermilion, MouseFilter = MouseFilterEnum.Ignore });
        ThemeTokens.MakeLabel(card, quote, 20, 10, 864, h - 20, 14, new Color("3b271c"), font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
        loreContentHost.AddChild(card);
    }

    public void SyncSettings(UserSettings next)
    {
        currentSettings = next;
        soundEnabled = next.SoundEnabled;
        RefreshSoundVisuals();
    }

    private void EmitSettings(UserSettings next)
    {
        currentSettings = next;
        soundEnabled = next.SoundEnabled;
        RefreshSoundVisuals();
        SettingsChanged?.Invoke(next);
    }

    private void BuildSettingsPane()
    {
        settingsPane = new Panel { Position = Vector2.Zero, Size = stageRoot.Size, Visible = false };
        ((Panel)settingsPane).AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0b2227f5"), ThemeTokens.Brass, 8, 2, 16, new(0, 6)));
        stageRoot.AddChild(settingsPane);

        ThemeTokens.MakeLabel(settingsPane, "指挥终端配置  /  音频、推演与显示设置", 30, 20, 460, 22, 13, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(settingsPane, "声音与系统设置", 30, 44, 320, 38, 28, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeButton(settingsPane, "返回", 884, 28, 106, 36, 13, font, Back);

        settingsPane.AddChild(new ColorRect { Position = new Vector2(30, 92), Size = new Vector2(960, 1), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });

        // Audio & Preferences Card
        var audioCard = new Panel { Position = new Vector2(30, 108), Size = new Vector2(960, 198) };
        audioCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.InkCard, ThemeTokens.BrassLine, 6, 1));
        settingsPane.AddChild(audioCard);

        ThemeTokens.MakeLabel(audioCard, "多轨音频与推演偏好（自动持久化保存）", 22, 14, 420, 24, 16, ThemeTokens.GoldBright, font);
        soundStatusLabel = ThemeTokens.MakeLabel(
            audioCard,
            "当前状态：已开启多轨历史氛围音乐与拟音反馈。",
            22, 42, 650, 24, 13, ThemeTokens.Foreground, font);

        soundToggleBtn = ThemeTokens.MakeButton(audioCard, "总音频：开启", 22, 76, 180, 40, 13, font, () =>
        {
            var next = currentSettings with { SoundEnabled = !currentSettings.SoundEnabled };
            EmitSettings(next);
            SoundToggled?.Invoke(next.SoundEnabled);
        });
        musicStepBtn = ThemeTokens.MakeButton(audioCard, "背景氛围：40%", 214, 76, 180, 40, 13, font, () =>
        {
            float v = currentSettings.MusicVolume switch { < 0.1f => 0.35f, < 0.55f => 0.70f, < 0.85f => 1.0f, _ => 0f };
            EmitSettings(currentSettings with { MusicVolume = v });
        });
        sfxStepBtn = ThemeTokens.MakeButton(audioCard, "拟音音效：80%", 406, 76, 180, 40, 13, font, () =>
        {
            float v = currentSettings.SfxVolume switch { < 0.1f => 0.40f, < 0.65f => 0.80f, < 0.90f => 1.0f, _ => 0f };
            EmitSettings(currentSettings with { SfxVolume = v });
        });
        fullscreenBtn = ThemeTokens.MakeButton(audioCard, "显示：窗口模式", 598, 76, 180, 40, 13, font, () =>
            EmitSettings(currentSettings with { Fullscreen = !currentSettings.Fullscreen }));

        autoPauseEventBtn = ThemeTokens.MakeButton(audioCard, "重大危机自动暂停：开", 22, 132, 236, 40, 13, font, () =>
            EmitSettings(currentSettings with { AutoPauseOnEvent = !currentSettings.AutoPauseOnEvent }));
        autoPauseBattleBtn = ThemeTokens.MakeButton(audioCard, "战报与断供自动暂停：开", 270, 132, 246, 40, 13, font, () =>
            EmitSettings(currentSettings with { AutoPauseOnBattle = !currentSettings.AutoPauseOnBattle }));
        mapAnimBtn = ThemeTokens.MakeButton(audioCard, "地图航线与动态特效：开", 528, 132, 250, 40, 13, font, () =>
            EmitSettings(currentSettings with { MapAnimations = !currentSettings.MapAnimations }));

        // Controls Overview Card
        var ctrlCard = new Panel { Position = new Vector2(30, 320), Size = new Vector2(960, 396) };
        ctrlCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        settingsPane.AddChild(ctrlCard);

        ThemeTokens.MakeLabel(ctrlCard, "全局指挥快捷键与交互概览", 22, 14, 420, 24, 15, ThemeTokens.GoldBright, font);

        (string Key, string Name, string Desc)[] hotkeys =
        [
            ("Space", "暂停 / 继续推演", "首季与 1936–1949 大战略均可实时启停"),
            ("1 — 5", "调节推演倍率", "在五档时间流速之间平滑切换"),
            ("Esc", "主菜单 / 暂停中枢", "暂停战局、快存读档、系统设置或退出"),
            ("C", "调度工作台", "草案预演、干线排班与备用运力"),
            ("B", "神兽内阁", "晨会咨询六席与正式五席审议"),
            ("E", "来电与复盘", "处理急电拍板与每日局内简报"),
            ("V", "七国外交", "五维暴露、定向公开与国际联防同步"),
            ("G", "现代军务", "7 支现役编队战备、部署与防线推演"),
            ("N / T", "工民 / 东亚十五区", "断供替代、民生账单、电网与港口泊位"),
            ("H / Y", "档案馆 / 14年大战略", "未来档案、国家工程队列与列强危机拍板"),
            ("Tab", "世界图 / 长三角", "在 1936 全球疆界图与长三角调度图间切换"),
            ("L / F1", "档案分支 / 指南", "历史回溯分支、MOD 管理与操作导览")
        ];

        for (int i = 0; i < hotkeys.Length; i++)
        {
            var hk = hotkeys[i];
            int col = i % 2;
            int row = i / 2;
            int x = 22 + col * 468;
            int y = 46 + row * 56;

            var item = new Panel { Position = new Vector2(x, y), Size = new Vector2(448, 48) };
            item.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.InkCard, new Color("355758"), 5, 1));
            ctrlCard.AddChild(item);

            var keyPill = new Panel { Position = new Vector2(10, 9), Size = new Vector2(76, 28) };
            keyPill.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.DeepVoid, ThemeTokens.Gold, 4, 1));
            item.AddChild(keyPill);
            ThemeTokens.MakeLabel(keyPill, hk.Key, 0, 0, 76, 28, 12, ThemeTokens.GoldBright, font, HorizontalAlignment.Center);

            ThemeTokens.MakeLabel(item, hk.Name, 98, 4, 336, 19, 13, ThemeTokens.PaperLight, font);
            ThemeTokens.MakeLabel(item, hk.Desc, 98, 24, 336, 18, 11, ThemeTokens.Dim, font);
        }

        ThemeTokens.MakeButton(settingsPane, "开始地图演练 →", 30, 734, 286, 50, 15, font, () => StartTutorialRequested?.Invoke(), primary: true);
        ThemeTokens.MakeButton(settingsPane, "打开行动指南 (F1)", 334, 734, 316, 50, 15, font, () => OpenGuideRequested?.Invoke());
        ThemeTokens.MakeButton(settingsPane, "扩展包管理 / MOD (M)", 668, 734, 322, 50, 15, font, () => OpenModsRequested?.Invoke());
    }

    private void RefreshSoundVisuals()
    {
        if (soundToggleBtn == null) return;
        soundToggleBtn.Text = currentSettings.SoundEnabled ? "总音频：开启" : "总音频：静音";
        ThemeTokens.StyleButton(soundToggleBtn, active: currentSettings.SoundEnabled);

        musicStepBtn.Text = $"背景氛围：{Mathf.RoundToInt(currentSettings.MusicVolume * 100)}%";
        ThemeTokens.StyleButton(musicStepBtn, active: currentSettings.MusicVolume > 0.01f);

        sfxStepBtn.Text = $"拟音音效：{Mathf.RoundToInt(currentSettings.SfxVolume * 100)}%";
        ThemeTokens.StyleButton(sfxStepBtn, active: currentSettings.SfxVolume > 0.01f);

        fullscreenBtn.Text = currentSettings.Fullscreen ? "显示：全屏模式" : "显示：窗口模式";
        ThemeTokens.StyleButton(fullscreenBtn, active: currentSettings.Fullscreen);

        autoPauseEventBtn.Text = currentSettings.AutoPauseOnEvent ? "重大危机自动暂停：开" : "重大危机自动暂停：关";
        ThemeTokens.StyleButton(autoPauseEventBtn, active: currentSettings.AutoPauseOnEvent);

        autoPauseBattleBtn.Text = currentSettings.AutoPauseOnBattle ? "战报与断供自动暂停：开" : "战报与断供自动暂停：关";
        ThemeTokens.StyleButton(autoPauseBattleBtn, active: currentSettings.AutoPauseOnBattle);

        mapAnimBtn.Text = currentSettings.MapAnimations ? "地图航线与动态特效：开" : "地图航线与动态特效：关";
        ThemeTokens.StyleButton(mapAnimBtn, active: currentSettings.MapAnimations);

        soundStatusLabel.Text = currentSettings.SoundEnabled
            ? $"当前状态：多轨音频已开启（氛围 {Mathf.RoundToInt(currentSettings.MusicVolume * 100)}% · 拟音 {Mathf.RoundToInt(currentSettings.SfxVolume * 100)}%），设置实时自动保存。"
            : "当前状态：已静音。所有操作与事件提示仍以界面横幅静默呈现。";
    }
}
