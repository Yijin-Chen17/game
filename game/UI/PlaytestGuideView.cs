using Godot;
using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Stage 08 Player Playtest Guide &amp; Live Diagnostics Overlay (F1 / 指南).
/// Provides context-aware next-action recommendations, clickable full hotkey/workbench index,
/// and step-by-step instructions for logistics, diplomacy and warfare.
/// </summary>
public sealed partial class PlaytestGuideView : Panel
{
    private readonly Font font;
    private readonly Texture2D[] portraits;

    private readonly Label recTitle, recDetail;
    private readonly Button recActionBtn;
    private Action? recAction;

    private readonly Label supplyGuide;
    private readonly Label worldGuide;
    private readonly Label baizeQuote;

    public event Action<string>? NavigateRequested;
    public event Action? CloseRequested;

    public PlaytestGuideView(Font font, Texture2D[] portraits)
    {
        this.font = font;
        this.portraits = portraits;

        Position = new(265, 118);
        Size = new(1090, 650);
        Visible = false;
        ZIndex = 48;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024fa"), ThemeTokens.Gold, 8, 2, 22, new(0, 8)));

        ThemeTokens.MakeLabel(this, "首季目标    /    保障交通供油，按时完成春耕", 24, 14, 520, 18, 11, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "行动指南", 24, 32, 420, 30, 22, ThemeTokens.PaperLight, font);
        ThemeTokens.MakeButton(this, "×", 1040, 16, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // LEFT COLUMN: Context-Aware Next Action + Full Clickable Workbench & Hotkey Grid
        var recCard = new Panel { Position = new(24, 72), Size = new(536, 134) };
        recCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("113339"), ThemeTokens.Gold, 6, 2, 8));
        AddChild(recCard);
        ThemeTokens.MakeLabel(recCard, "当前局势 · 下一步", 14, 10, 260, 18, 11, ThemeTokens.GoldBright, font);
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
        ThemeTokens.MakeLabel(hotCard, "点击下方按钮前往对应界面", 14, 10, 508, 20, 12, ThemeTokens.Gold, font);

        (string Key, string Target, string Title, string Desc)[] panels =
        [
            ("C", "dispatch", "燃油合同与调度", "选合同与护航 → 看预测 → 确认执行"),
            ("B", "cabinet", "神兽内阁", "六神兽会报 · 五席正式审议"),
            ("E", "inbox", "来电与复盘", "急电拍板 · 局内剪报 · 因果复盘"),
            ("V", "diplomacy", "七国外交", "选立场与对象 → 预览 → 排入日程"),
            ("G", "military", "现代军务", "选换防与排班 → 查看战报 → 签发"),
            ("N", "governance", "工民治理", "180日断供 · 百户民生 · 银行农季"),
            ("T", "theater", "东亚15区", "多跳寻路 · 西电东送 · 港口泊位"),
            ("H", "vision", "未来档案", "动态有效性 · 蝴蝶效应 · 自由沙盒"),
            ("Y", "grand", "14年大战略", "1936–1949 续局 · 危机与AI提案"),
            ("L", "archive", "国家档案库", "原子存档 · 决策节点 · 世界线分支"),
            ("M", "mods", "扩展包管理", "声明式JSON MOD · PackCheck校验"),
            ("Tab", "world", "世界地图", "选地区 → 签约、进攻或停战谈判")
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

        ThemeTokens.MakeLabel(diagSheet, "买油与调度    /    先算到货时间", 16, 12, 460, 22, 14, ThemeTokens.PaperInk, font);
        diagSheet.AddChild(new ColorRect { Position = new(16, 38), Size = new(460, 1), Color = ThemeTokens.PaperRule });

        var teleBox = new Panel { Position = new(16, 48), Size = new(460, 178) };
        teleBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("ebe0c6"), ThemeTokens.PaperBorder, 4, 1));
        diagSheet.AddChild(teleBox);
        supplyGuide = ThemeTokens.MakeLabel(teleBox, "", 12, 10, 436, 158, 14, ThemeTokens.PaperInk, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        ThemeTokens.MakeLabel(diagSheet, "外交与战争    /    先选地图上的地区", 16, 238, 460, 20, 13, ThemeTokens.PaperInk, font);
        diagSheet.AddChild(new ColorRect { Position = new(16, 262), Size = new(460, 1), Color = ThemeTokens.PaperRule });

        var routeBox = new Panel { Position = new(16, 272), Size = new(460, 202) };
        routeBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("ebe0c6"), ThemeTokens.PaperBorder, 4, 1));
        diagSheet.AddChild(routeBox);
        worldGuide = ThemeTokens.MakeLabel(routeBox, "", 12, 10, 436, 182, 14, ThemeTokens.PaperInk, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        // Bottom Baize Advisor Strip
        var bBar = new Panel { Position = new(24, 570), Size = new(1042, 64) };
        bBar.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.BrassLine, 6, 1));
        AddChild(bBar);
        var bFace = new CirclePortrait { Position = new(10, 8), Size = new(48, 48), RimColor = ThemeTokens.Gold, RimWidth = 1.8f };
        bFace.SetTexture(portraits[5]); // 白泽
        bBar.AddChild(bFace);
        ThemeTokens.MakeLabel(bBar, "白泽    /    复盘建议", 68, 6, 420, 18, 11, ThemeTokens.Gold, font);
        baizeQuote = ThemeTokens.MakeLabel(bBar, "", 68, 24, 960, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
    }

    public void Bind(CampaignSession session)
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
        else if (w.Day < session.Scenario.Rules.ContractDay)
        {
            recTitle.Text = "签约前比较油港扩建与铁路改造";
            recDetail.Text = "点「至期末」查看预计缺油与春耕完成度。保留现有方案时，直接按空格运行到下一封来电。";
            recActionBtn.Text = "规划燃油合同 →";
            recAction = () => NavigateRequested?.Invoke("dispatch");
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

        supplyGuide.Text = """
            ① 按 E 回复来电。空格启停，句号走一天。
            ② 第 30 日前按 C 选合同。小单二月中旬到油，扩港二月底到油，铁路节油但四月才到货。
            ③ 第 32 日前决定护航。铁路方案建议留港。点「至期末」看缺油预测，再确认。
            ④ 第 61 日前预留 2,000 份油，查车次避免误农时。
            """;
        worldGuide.Text = """
            ① 点左侧「世界」返回全景，再点外国领土或国名。灰色区域不参与本剧本。
            ② 商贸协定提升好感。要进口燃油，点「燃油合同」。要影响七国态度，点「七国交涉」选受众、立场和日期，再确认排入日程。
            ③ 宣战后点两次「+1日」，选接壤或临海地区，点「进攻」核对每日油耗和工业品。
            ④ 连续断供 3 日会撤退。点「停战谈判」可保留占领区，或撤军改善好感。
            """;
        baizeQuote.Text = "重要决定前按 L 存档。可以从历史节点另开分支，试试另一组合同与护航方案。想重练攻防时，按 Esc 选择「新手演练」。";
    }
}
