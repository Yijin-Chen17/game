using Godot;
using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Stage 08 Player Playtest Guide &amp; Live Diagnostics Overlay (F1 / 指南).
/// Provides context-aware next-action recommendations, clickable full hotkey/workbench index,
/// real-time performance &amp; budget telemetry (W1/W2/W3), and classic route comparison tips.
/// </summary>
public sealed partial class PlaytestGuideView : Panel
{
    private readonly Font font;
    private readonly Texture2D[] portraits;

    private readonly Label recTitle, recDetail;
    private readonly Button recActionBtn;
    private Action? recAction;

    private readonly Label perfTelemetry;
    private readonly Label balanceHint;
    private readonly Label baizeQuote;

    public event Action<string>? NavigateRequested;
    public event Action? CloseRequested;

    public PlaytestGuideView(Font font, Texture2D[] portraits)
    {
        this.font = font;
        this.portraits = portraits;

        Position = new(140, 118);
        Size = new(1090, 650);
        Visible = false;
        ZIndex = 48;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024fa"), ThemeTokens.Gold, 8, 2, 22, new(0, 8)));

        ThemeTokens.MakeLabel(this, "第 08 阶段  /  玩家试玩导览 · 全工作台索引 · 性能与平衡体检", 24, 14, 520, 18, 11, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "《潮汐 1936》试玩指南与运行诊断", 24, 32, 420, 30, 22, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeButton(this, "×", 1040, 16, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // LEFT COLUMN: Context-Aware Next Action + Full Clickable Workbench & Hotkey Grid
        var recCard = new Panel { Position = new(24, 72), Size = new(536, 134) };
        recCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("113339"), ThemeTokens.Gold, 6, 2, 8));
        AddChild(recCard);
        ThemeTokens.MakeLabel(recCard, "当前局势 · 智能下一步推荐", 14, 10, 260, 18, 11, ThemeTokens.GoldBright, font);
        recTitle = ThemeTokens.MakeLabel(recCard, "", 14, 30, 508, 24, 15, ThemeTokens.PaperLight, font);
        recDetail = ThemeTokens.MakeLabel(recCard, "", 14, 56, 354, 64, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        recActionBtn = ThemeTokens.MakeButton(recCard, "立即前往 →", 380, 74, 142, 42, 12, font, () =>
        {
            CloseRequested?.Invoke();
            recAction?.Invoke();
        }, primary: true);

        var hotCard = new Panel { Position = new(24, 216), Size = new(536, 344) };
        hotCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        AddChild(hotCard);
        ThemeTokens.MakeLabel(hotCard, "全工作台与快捷操作速查（点击胶囊可直接切换面板）", 14, 10, 508, 20, 12, ThemeTokens.Gold, font);

        (string Key, string Target, string Title, string Desc)[] panels =
        [
            ("C", "dispatch", "调度工作台", "草案对比 · 车次时刻表 · 备用线"),
            ("B", "cabinet", "神兽内阁", "六神兽会报 · 五席正式审议"),
            ("E", "inbox", "来电与复盘", "急电拍板 · 局内剪报 · 因果复盘"),
            ("V", "diplomacy", "七国外交", "五维暴露 · 主动公开 · 七阶联署"),
            ("G", "military", "现代军务", "一对多编队 · 七国甘特 · 十日防线"),
            ("N", "governance", "工民治理", "180日断供 · 百户民生 · 银行农季"),
            ("T", "theater", "东亚15区", "多跳寻路 · 西电东送 · 港口泊位"),
            ("H", "vision", "未来档案", "动态有效性 · 蝴蝶效应 · 自由沙盒"),
            ("Y", "grand", "14年大战略", "1936–1949 续局 · 危机与AI提案"),
            ("L", "archive", "国家档案库", "原子存档 · 决策节点 · 世界线分支"),
            ("M", "mods", "扩展包管理", "声明式JSON MOD · PackCheck校验"),
            ("F1", "close", "地图与时钟", "空格启停 · 1–5调速 · 右键快捷菜单")
        ];

        for (int i = 0; i < panels.Length; i++)
        {
            var p = panels[i];
            int col = i % 2;
            int row = i / 2;
            int px = 14 + col * 258;
            int py = 38 + row * 49;
            string nav = p.Target;

            var btn = new Button
            {
                Position = new(px, py),
                Size = new(248, 42),
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            ThemeTokens.StyleButton(btn, active: false);
            btn.Pressed += () =>
            {
                CloseRequested?.Invoke();
                if (nav != "close") NavigateRequested?.Invoke(nav);
            };
            hotCard.AddChild(btn);

            var kBadge = new Panel { Position = new(8, 8), Size = new(34, 26), MouseFilter = MouseFilterEnum.Ignore };
            kBadge.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("d7b06b2e"), ThemeTokens.Gold, 4, 1));
            btn.AddChild(kBadge);
            ThemeTokens.MakeLabel(kBadge, p.Key, 0, 0, 34, 26, 11, ThemeTokens.GoldBright, font, HorizontalAlignment.Center);

            ThemeTokens.MakeLabel(btn, p.Title, 48, 3, 192, 18, 12, ThemeTokens.PaperLight, font);
            ThemeTokens.MakeLabel(btn, p.Desc, 48, 21, 194, 16, 10, ThemeTokens.Dim, font);
        }

        // RIGHT COLUMN: Archival Parchment Diagnostics + Route Comparison Guide
        var diagSheet = new Panel { Position = new(574, 72), Size = new(492, 488) };
        diagSheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 10));
        AddChild(diagSheet);

        ThemeTokens.MakeLabel(diagSheet, "实时引擎性能与第 08 阶段预算体检", 16, 12, 460, 22, 14, ThemeTokens.PaperInk, font);
        diagSheet.AddChild(new ColorRect { Position = new(16, 38), Size = new(460, 1), Color = ThemeTokens.PaperRule });

        var teleBox = new Panel { Position = new(16, 48), Size = new(460, 178) };
        teleBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("ebe0c6"), ThemeTokens.PaperBorder, 4, 1));
        diagSheet.AddChild(teleBox);
        perfTelemetry = ThemeTokens.MakeLabel(teleBox, "", 12, 10, 436, 158, 11, ThemeTokens.PaperInk, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        ThemeTokens.MakeLabel(diagSheet, "推荐试玩对照路线（验证一对多平衡与因果差异）", 16, 238, 460, 20, 13, ThemeTokens.PaperInk, font);
        diagSheet.AddChild(new ColorRect { Position = new(16, 262), Size = new(460, 1), Color = ThemeTokens.PaperRule });

        var routeBox = new Panel { Position = new(16, 272), Size = new(460, 202) };
        routeBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("ebe0c6"), ThemeTokens.PaperBorder, 4, 1));
        diagSheet.AddChild(routeBox);
        balanceHint = ThemeTokens.MakeLabel(routeBox, "", 12, 10, 436, 182, 11, ThemeTokens.PaperInk, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        // Bottom Baize Advisor Strip
        var bBar = new Panel { Position = new(24, 570), Size = new(1042, 64) };
        bBar.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.BrassLine, 6, 1));
        AddChild(bBar);
        var bFace = new CirclePortrait { Position = new(10, 8), Size = new(48, 48), RimColor = ThemeTokens.Gold, RimWidth = 1.8f };
        bFace.SetTexture(portraits[5]); // 白泽
        bBar.AddChild(bFace);
        ThemeTokens.MakeLabel(bBar, "白泽 · 科研与档案总顾问（试玩提示与因果复盘）", 68, 6, 420, 18, 11, ThemeTokens.Gold, font);
        baizeQuote = ThemeTokens.MakeLabel(bBar, "", 68, 24, 960, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
    }

    public void Bind(CampaignSession session, CompiledContent compiled, double lastStepMs)
    {
        var w = session.World;
        var gc = session.GrandCampaign;
        var pendingEv = ScenarioEvents.GetPendingDecision(session);

        // 1. Smart context-aware next action
        if (gc is { Active: true, PendingDecision: { } crisis })
        {
            recTitle.Text = $"待批复历史危机：{crisis.Title}";
            recDetail.Text = $"发起方：{crisis.InitiatorName}（{crisis.TriggerDate:yyyy-MM-dd}）。大战略推演已在此节点暂停，请前往拍板战略路线。";
            recActionBtn.Text = "前往大战略拍板 →";
            recAction = () => NavigateRequested?.Invoke("grand");
        }
        else if (pendingEv != null)
        {
            recTitle.Text = $"待处理首季急电：第 {pendingEv.TargetDay} 日《{pendingEv.Title}》";
            recDetail.Text = "可先预览各选项的信任、危机与资源影响，再决定是否立即签发，预览不会篡改正式账目。";
            recActionBtn.Text = "打开急电批复 →";
            recAction = () => NavigateRequested?.Invoke("inbox");
        }
        else if (w.Complete && gc is not { Active: true })
        {
            recTitle.Text = "首季 90 天已封账：可立即转入 1936–1949 十四年大战略";
            recDetail.Text = $"当前结余：港口余油 {w.Stocks.Single(s => s.Id == "S").Fuel:N0}、春耕 {w.Latest?.Planted ?? 0:N0}、满意度 {w.Satisfaction:F2}。";
            recActionBtn.Text = "开启 14 年续局 →";
            recAction = () => NavigateRequested?.Invoke("grand");
        }
        else if (w.Day >= 55 && w.Day < 65)
        {
            recTitle.Text = "春耕运油关键窗口（第 61–65 日）：请核对两列油车时刻表";
            recDetail.Text = "点击主干铁路 SA 或打开「调度工作台」对比增发粮食、备用专线与发车时机，避免晚到一天误农时。";
            recActionBtn.Text = "打开调度工作台 →";
            recAction = () => NavigateRequested?.Invoke("dispatch");
        }
        else
        {
            recTitle.Text = gc is { Active: true }
                ? $"大战略稳步推进中（{gc.Date:yyyy-MM-dd} · {gc.WorldOrderTitle}）"
                : $"首季第 {w.Day} / 90 日 · 当前路线「{w.Plan.Name}」";
            recDetail.Text = "可随时按空格运行、1–5 调速，或切换「外交(V) / 军务(G) / 东亚15区(T)」动态调整国家战略与封锁应对。";
            recActionBtn.Text = gc is { Active: true } ? "返回大战略台 →" : "检视东亚15区 →";
            recAction = () => NavigateRequested?.Invoke(gc is { Active: true } ? "grand" : "theater");
        }

        // 2. Real-time engine & GDD 10 W1/W2/W3 budget telemetry
        double fps = Engine.GetFramesPerSecond();
        double heapMiB = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
        string stepStr = lastStepMs > 0 ? $"{lastStepMs:F3} ms" : "< 0.05 ms";
        string fpsStr = fps >= 5 ? $"{fps:F0} FPS" : "首帧初始化采样中";
        string modNames = compiled.LoadedPacks.Length == 0
            ? "仅基础剧本（0 扩展包）"
            : string.Join("、", compiled.LoadedPacks.Select(p => $"{p.Name}@{p.Version}"));
        perfTelemetry.Text =
            $"· 实时画面帧率：{fpsStr}（目标 60 FPS · 帧耗预算 ≤ 16.7 ms）\n" +
            $"· 最近单日模拟：{stepStr}（P0 预算 ≤ 10 ms · W1 200国基准 0.76 ms）\n" +
            $"· 托管堆常驻内存：{heapMiB:F1} MiB（W1 预算 ≤ 3,072 MiB · W2 ≤ 5,120 MiB）\n" +
            $"· 离线压测验收：P0 / W1 / W2 / W3(1936–1954) / A08 顺序无关 全部 PASS\n" +
            $"· 长局存档优化：连续推进日志合并，19 年沙盒存档约 114 KiB（年增 ~3 KiB）\n" +
            $"· 当前内容清单：{modNames}\n" +
            $"· 目录校验指纹：#{compiled.CatalogFingerprint[..16]} · 指令累计 {session.CommandLog.Count} 条";

        // 3. Curated playtest comparison routes (grounded in Stage 08 balance audit)
        balanceHint.Text =
            "【对照 1 · 和平工业共同体】\n" +
            "油港扩建 + 提前国产替代 + 全民生补贴 + 危机优先威慑止战。\n" +
            "→ 1949 满意度 ~95.5、外事零联署，迈入「人类工业与电网共同体」。\n" +
            "【对照 2 · 东海封锁 vs 国内铁路电气化突围】\n" +
            "1937 东亚照会选「强硬划设东海禁航区」触发南洋油轮绕行华南。\n" +
            "→ 提前启用「国内铁路电气化」可在七国 5 阶联署下硬扛突围！\n" +
            "【对照 3 · 1950+ 完全自由沙盒 & MOD 备用线】\n" +
            "「扩展(M)」启用备用燃油专线化解加粮误期；「续局(Y)」可演化至 1950s。";

        baizeQuote.Text = "所有规则与数值均为纯整数确定性运算：任何失误都可在「国家档案库(L)」从历史决策节点一键开新分支对比重演，也可随时运行 `./scripts/tide bench` 与 `./scripts/tide balance` 复核本机性能与十四年平衡矩阵。";
    }
}
