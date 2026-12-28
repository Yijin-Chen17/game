using System;
using System.Linq;
using Godot;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Unified Hearts of Iron IV (Political Power, Mobilization Laws, 3x3 National Focus Tree) +
/// Civilization VI (3 Policy Card Slots, Era Score &amp; Golden Age Progress) governance modal.
/// </summary>
public sealed partial class NationalPolicyModal : ColorRect
{
    private enum PolicyTab { LawsAndCards, FocusTree, EraAndSummary }

    private readonly Font font;
    private readonly Panel sheet;
    private readonly Label ppLabel, eraBadgeLabel, subtitleLabel;
    private readonly Button tabLawsBtn, tabFocusBtn, tabEraBtn;
    private readonly Control contentRoot;

    private WorldMapState? state;
    private PolicyTab activeTab = PolicyTab.LawsAndCards;

    public event Action<EconomyLawKind?, TradeLawKind?, ConscriptionLawKind?>? LawRequested;
    public event Action<string>? CardRequested;
    public event Action<string>? FocusRequested;

    public NationalPolicyModal(Font font)
    {
        this.font = font;

        Size = new(1600, 900);
        Visible = false;
        Color = new Color("020c11b6");
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 65;

        sheet = new Panel { Position = new(180, 74), Size = new(1240, 752) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2026"), ThemeTokens.Brass, 8, 2, 24));
        AddChild(sheet);

        ThemeTokens.MakeLabel(sheet, "国家协调委员会  /  政务总署（国家法案 · 政策卡槽 · 战略国策 · 时代进程）", 26, 14, 720, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(sheet, "国家方针、法令与国策树", 26, 36, 420, 34, 24, ThemeTokens.PaperLight, font);
        ppLabel = ThemeTokens.MakeLabel(sheet, "", 450, 42, 390, 24, 14, ThemeTokens.GoldBright, font, HorizontalAlignment.Right);
        eraBadgeLabel = ThemeTokens.MakeLabel(sheet, "", 854, 42, 314, 24, 13, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(sheet, "×", 1184, 18, 36, 36, 19, font, Close);

        tabLawsBtn = ThemeTokens.MakeButton(sheet, "国家法令与政策卡槽", 26, 80, 240, 34, 13, font, () => SwitchTab(PolicyTab.LawsAndCards));
        tabFocusBtn = ThemeTokens.MakeButton(sheet, "国家战略国策树 (0/9)", 276, 80, 240, 34, 13, font, () => SwitchTab(PolicyTab.FocusTree));
        tabEraBtn = ThemeTokens.MakeButton(sheet, "时代进程与全局修正", 526, 80, 240, 34, 13, font, () => SwitchTab(PolicyTab.EraAndSummary));
        subtitleLabel = ThemeTokens.MakeLabel(sheet, "", 780, 86, 434, 24, 12, ThemeTokens.Dim, font, HorizontalAlignment.Right);

        contentRoot = new Control { Position = new(26, 124), Size = new(1188, 606) };
        sheet.AddChild(contentRoot);
    }

    public void Open(WorldMapState mapState)
    {
        state = mapState;
        Visible = true;
        Render();
    }

    public void RefreshState(WorldMapState mapState)
    {
        if (!Visible) return;
        state = mapState;
        Render();
    }

    public void Close() => Visible = false;

    private void SwitchTab(PolicyTab tab)
    {
        activeTab = tab;
        Render();
    }

    private void Render()
    {
        if (state == null) return;
        var pol = NationalPolicyEngine.GetState(state);
        var mods = NationalPolicyEngine.EvaluateModifiers(state);
        var (_, era, nextEra) = NationalPolicyEngine.EvaluateEra(pol.EraScore);
        int dailyPp = Math.Max(1, NationalPolicyEngine.BaseDailyPp + mods.DailyPpBonus);
        int doneFocus = pol.CompletedFocusIds?.Length ?? 0;

        ppLabel.Text = $"政务点 {pol.PoliticalPower}/{NationalPolicyEngine.MaxPoliticalPower}（+{dailyPp}/日）";
        eraBadgeLabel.Text = nextEra != null
            ? $"时代：{era.Name}（{pol.EraScore}/{nextEra.MinScore} 时代分）"
            : $"时代：{era.Name}（{pol.EraScore} 分 · 满阶）";

        tabFocusBtn.Text = pol.ActiveFocus != null
            ? $"战略国策树 ({doneFocus}/9 · 推进中)"
            : $"战略国策树 ({doneFocus}/9)";

        ThemeTokens.StyleButton(tabLawsBtn, active: activeTab == PolicyTab.LawsAndCards);
        ThemeTokens.StyleButton(tabFocusBtn, active: activeTab == PolicyTab.FocusTree);
        ThemeTokens.StyleButton(tabEraBtn, active: activeTab == PolicyTab.EraAndSummary);

        int lawCdLeft = Math.Max(0, pol.LastLawChangeDay + NationalPolicyEngine.LawSwitchCooldownDays - state.CurrentDay);
        subtitleLabel.Text = activeTab switch
        {
            PolicyTab.LawsAndCards => lawCdLeft > 0 ? $"法令切换冷却剩 {lawCdLeft} 日 · 政策卡可随时换装（12政务点）" : "法令切换 20 政务点 · 政策卡换装 12 政务点 · 即刻生效",
            PolicyTab.FocusTree => pol.ActiveFocus != null
                ? $"当前推进：{NationalPolicyEngine.FindFocus(pol.ActiveFocus.Id)?.Name}（{pol.ActiveFocus.ProgressPct}%，剩 {pol.ActiveFocus.DaysRemaining} 日）"
                : "国策免费启动 · 完成后永久解锁国家精神与高额时代分",
            _ => "完成建设/国策/同盟/战役均可累积时代分，跨入黄金时代！"
        };

        foreach (var ch in contentRoot.GetChildren())
        {
            contentRoot.RemoveChild(ch);
            ch.QueueFree();
        }

        switch (activeTab)
        {
            case PolicyTab.LawsAndCards: RenderLawsAndCards(pol, lawCdLeft); break;
            case PolicyTab.FocusTree: RenderFocusTree(pol); break;
            case PolicyTab.EraAndSummary: RenderEraAndSummary(pol, mods); break;
        }
    }

    private void RenderLawsAndCards(NationalPolicyState pol, int lawCdLeft)
    {
        // --- TOP HALF: 3 HoI4 Mobilization Law Columns ---
        ThemeTokens.MakeLabel(contentRoot, "国家法令    /    每次调整一项，消耗 20 政务点，所有法令共用 5 日冷却", 0, 0, 1188, 22, 13, ThemeTokens.GoldBright, font);

        RenderLawColumn(0, "经济体制", NationalPolicyEngine.EconomyLaws, pol.EconomyLaw.ToString(), pol.PoliticalPower, lawCdLeft,
            id => LawRequested?.Invoke(Enum.Parse<EconomyLawKind>(id), null, null));
        RenderLawColumn(1, "贸易法令", NationalPolicyEngine.TradeLaws, pol.TradeLaw.ToString(), pol.PoliticalPower, lawCdLeft,
            id => LawRequested?.Invoke(null, Enum.Parse<TradeLawKind>(id), null));
        RenderLawColumn(2, "战备体制", NationalPolicyEngine.ConscriptionLaws, pol.ConscriptionLaw.ToString(), pol.PoliticalPower, lawCdLeft,
            id => LawRequested?.Invoke(null, null, Enum.Parse<ConscriptionLawKind>(id)));

        // --- BOTTOM HALF: 3 Civ VI Policy Card Slots ---
        ThemeTokens.MakeLabel(contentRoot, "政策卡    /    每类只能启用一张，更换消耗 12 政务点，原效果随即失效", 0, 316, 1188, 22, 13, ThemeTokens.GoldBright, font);

        RenderCardSlotColumn(0, "经济内政卡槽", PolicyCardSlot.Economy, pol.EcoCardId, pol.PoliticalPower);
        RenderCardSlotColumn(1, "外交商贸卡槽", PolicyCardSlot.Diplomacy, pol.DipCardId, pol.PoliticalPower);
        RenderCardSlotColumn(2, "军事国防卡槽", PolicyCardSlot.Military, pol.MilCardId, pol.PoliticalPower);
    }

    private void RenderLawColumn(int colIndex, string heading, LawSpec[] specs, string currentId, int pp, int cdLeft, Action<string> onPick)
    {
        var box = new Panel { Position = new(colIndex * 400, 26), Size = new(388, 280) };
        box.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262c"), ThemeTokens.BrassLine, 6, 1));
        contentRoot.AddChild(box);
        ThemeTokens.MakeLabel(box, heading, 12, 8, 364, 20, 13, ThemeTokens.Gold, font);

        int rowH = specs.Length >= 4 ? 58 : 78;
        for (int i = 0; i < specs.Length; i++)
        {
            var s = specs[i];
            bool active = s.Id == currentId;
            var check = NationalPolicyEngine.TrySetLaw(state!, state!.CurrentDay,
                eco: colIndex == 0 ? Enum.Parse<EconomyLawKind>(s.Id) : null,
                trade: colIndex == 1 ? Enum.Parse<TradeLawKind>(s.Id) : null,
                con: colIndex == 2 ? Enum.Parse<ConscriptionLawKind>(s.Id) : null);
            bool canSwitch = check.Ok;

            var card = new Panel { Position = new(10, 32 + i * (rowH + 4)), Size = new(368, rowH) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                active ? new Color("163d3a") : new Color("0a1f24"),
                active ? ThemeTokens.Mint : ThemeTokens.BrassLine, 5, active ? 2 : 1));
            box.AddChild(card);

            ThemeTokens.MakeLabel(card, s.Name, 10, 5, 210, 20, 13, active ? ThemeTokens.Mint : ThemeTokens.PaperLight, font);
            string tag = active ? "生效中" : cdLeft > 0 ? $"冷却 {cdLeft} 日" :
                pp < NationalPolicyEngine.LawSwitchPpCost ? "政务点不足" : !canSwitch ? "请先减少商路" : "颁布  20 点";
            string captureId = s.Id;
            var btn = ThemeTokens.MakeButton(card, tag, 246, 3, 112, 23, 11, font, () => onPick(captureId), primary: canSwitch);
            btn.Disabled = !canSwitch;
            btn.TooltipText = check.Message;

            string detail = s.TradeOff == "无修正" ? s.Summary : $"{s.Summary} · {s.TradeOff}";
            ThemeTokens.MakeLabel(card, detail, 10, 28, 348, rowH - 28, 11,
                active ? ThemeTokens.Foreground : ThemeTokens.Dim, font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        }
    }

    private void RenderCardSlotColumn(int colIndex, string heading, PolicyCardSlot slot, string? equippedId, int pp)
    {
        var box = new Panel { Position = new(colIndex * 400, 342), Size = new(388, 260) };
        box.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262c"), ThemeTokens.BrassLine, 6, 1));
        contentRoot.AddChild(box);
        var equippedSpec = NationalPolicyEngine.FindCard(equippedId);
        ThemeTokens.MakeLabel(box, $"{heading}：{equippedSpec?.Name ?? "未装配"}", 12, 8, 364, 20, 13,
            equippedSpec != null ? ThemeTokens.Mint : ThemeTokens.Gold, font);

        var cards = NationalPolicyEngine.PolicyCards.Where(c => c.Slot == slot).ToArray();
        for (int i = 0; i < cards.Length; i++)
        {
            var c = cards[i];
            bool active = c.Id == equippedId;
            bool canEquip = !active && pp >= c.PpCost;

            var card = new Panel { Position = new(10, 34 + i * 74), Size = new(368, 68) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                active ? new Color("173d38") : new Color("0a1f24"),
                active ? ThemeTokens.GoldBright : ThemeTokens.BrassLine, 5, active ? 2 : 1));
            box.AddChild(card);

            ThemeTokens.MakeLabel(card, c.Name, 10, 6, 224, 20, 13, active ? ThemeTokens.GoldBright : ThemeTokens.PaperLight, font);
            string captureId = c.Id;
            var btn = ThemeTokens.MakeButton(card, active ? "已装配 ✓" : $"装配 ({c.PpCost}PP)", 250, 6, 108, 26, 11, font,
                () => CardRequested?.Invoke(captureId), primary: canEquip);
            btn.Disabled = !canEquip;

            ThemeTokens.MakeLabel(card, c.Summary, 10, 32, 348, 32, 11,
                active ? ThemeTokens.Mint : ThemeTokens.Foreground, font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        }
    }

    private void RenderFocusTree(NationalPolicyState pol)
    {
        var activeBar = new Panel { Position = Vector2.Zero, Size = new(1188, 66) };
        activeBar.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("102f36"),
            pol.ActiveFocus != null ? ThemeTokens.GoldBright : ThemeTokens.BrassLine, 6, 1));
        contentRoot.AddChild(activeBar);

        if (pol.ActiveFocus is { } af)
        {
            var spec = NationalPolicyEngine.FindFocus(af.Id);
            ThemeTokens.MakeLabel(activeBar, $"正在推进国家国策：[{spec?.Branch}] {spec?.Name}（进度 {af.ProgressPct}% · 剩余 {af.DaysRemaining} 日）",
                16, 8, 1156, 22, 14, ThemeTokens.GoldBright, font);
            activeBar.AddChild(new ColorRect { Position = new(16, 36), Size = new(740, 10), Color = new Color("07181d"), MouseFilter = MouseFilterEnum.Ignore });
            activeBar.AddChild(new ColorRect { Position = new(16, 36), Size = new(740f * af.ProgressPct / 100f, 10), Color = ThemeTokens.Mint, MouseFilter = MouseFilterEnum.Ignore });
            ThemeTokens.MakeLabel(activeBar, spec?.EffectSummary ?? "", 770, 32, 402, 24, 11, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        }
        else
        {
            ThemeTokens.MakeLabel(activeBar, "当前国家战略国策槽位空闲 — 请在下方三条战略主线中选择一项国策立即启动（无需消耗资源，完成后永久生效）。",
                16, 20, 1156, 26, 14, ThemeTokens.GoldBright, font, HorizontalAlignment.Center);
        }

        string[] branches = ["工业能源线", "外事商贸线", "国防军工线"];
        for (int bi = 0; bi < branches.Length; bi++)
        {
            string branch = branches[bi];
            var col = new Panel { Position = new(bi * 400, 78), Size = new(388, 524) };
            col.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262c"), ThemeTokens.BrassLine, 6, 1));
            contentRoot.AddChild(col);
            ThemeTokens.MakeLabel(col, branch, 14, 10, 360, 24, 15, ThemeTokens.GoldBright, font, HorizontalAlignment.Center);

            var nodes = NationalPolicyEngine.FocusTree.Where(f => f.Branch == branch).OrderBy(f => f.Tier).ToArray();
            for (int ni = 0; ni < nodes.Length; ni++)
            {
                var f = nodes[ni];
                bool done = pol.HasFocus(f.Id);
                bool running = pol.ActiveFocus?.Id == f.Id;
                bool prereqMet = f.PrerequisiteId == null || pol.HasFocus(f.PrerequisiteId);
                bool canStart = !done && !running && pol.ActiveFocus == null && prereqMet;

                int y = 44 + ni * 160;
                if (ni > 0)
                {
                    ThemeTokens.MakeLabel(col, "▼", 0, y - 20, 388, 18, 12,
                        prereqMet ? ThemeTokens.Mint : ThemeTokens.Dim, font, HorizontalAlignment.Center);
                }

                var card = new Panel { Position = new(14, y), Size = new(360, 138) };
                Color border = done ? ThemeTokens.Mint : running ? ThemeTokens.GoldBright : prereqMet ? ThemeTokens.Brass : new Color("355459");
                card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                    done ? new Color("153a36") : running ? new Color("1d3a3a") : new Color("0a1f24"),
                    border, 6, done || running ? 2 : 1));
                col.AddChild(card);

                ThemeTokens.MakeLabel(card, $"第 {f.Tier} 阶 · {f.Name}", 12, 8, 250, 22, 14,
                    done ? ThemeTokens.Mint : running ? ThemeTokens.GoldBright : ThemeTokens.PaperLight, font);
                ThemeTokens.MakeLabel(card, $"{f.DurationDays}日 · +{f.EraScoreReward}时代分", 252, 10, 96, 20, 10, ThemeTokens.Gold, font, HorizontalAlignment.Right);

                ThemeTokens.MakeLabel(card, f.EffectSummary, 12, 34, 336, 56, 12,
                    done || prereqMet ? ThemeTokens.Foreground : ThemeTokens.Dim, font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

                string btnTxt = done ? "国策已落地 ✓"
                    : running ? $"推进中 · {pol.ActiveFocus!.ProgressPct}%（剩{pol.ActiveFocus.DaysRemaining}日）"
                    : !prereqMet ? "需先完成上一阶国策"
                    : pol.ActiveFocus != null ? "等待当前国策完成"
                    : "启动该国策  →";
                string captureId = f.Id;
                var btn = ThemeTokens.MakeButton(card, btnTxt, 12, 96, 336, 32, 12, font,
                    () => FocusRequested?.Invoke(captureId), primary: canStart);
                btn.Disabled = !canStart;
            }
        }
    }

    private void RenderEraAndSummary(NationalPolicyState pol, PolicyModifiers mods)
    {
        // Top Era Track (Civ VI style)
        var eraBox = new Panel { Position = Vector2.Zero, Size = new(1188, 236) };
        eraBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262c"), ThemeTokens.Gold, 6, 1));
        contentRoot.AddChild(eraBox);

        ThemeTokens.MakeLabel(eraBox, $"国家时代进程（当前时代分：{pol.EraScore} 分  ·  当前时代：{mods.EraLabel}）", 16, 12, 740, 24, 15, ThemeTokens.GoldBright, font);
        ThemeTokens.MakeLabel(eraBox, "获取途径：完成国策 +10~20 · 缔结同盟 +10 · 攻占政区 +8 · 区域设施竣工 +4", 560, 14, 610, 20, 11, ThemeTokens.Mint, font, HorizontalAlignment.Right);

        float pct = Math.Clamp(pol.EraScore / 120f, 0f, 1f);
        eraBox.AddChild(new ColorRect { Position = new(16, 46), Size = new(1156, 12), Color = new Color("07181d"), MouseFilter = MouseFilterEnum.Ignore });
        eraBox.AddChild(new ColorRect { Position = new(16, 46), Size = new(1156f * pct, 12), Color = ThemeTokens.GoldBright, MouseFilter = MouseFilterEnum.Ignore });

        for (int i = 0; i < NationalPolicyEngine.Eras.Length; i++)
        {
            var e = NationalPolicyEngine.Eras[i];
            bool reached = pol.EraScore >= e.MinScore;
            var card = new Panel { Position = new(16 + i * 292, 72), Size = new(280, 148) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                reached ? new Color("153a36") : new Color("0a1f24"),
                reached ? ThemeTokens.GoldBright : ThemeTokens.BrassLine, 6, reached ? 2 : 1));
            eraBox.AddChild(card);

            ThemeTokens.MakeLabel(card, e.Name, 12, 10, 170, 24, 15, reached ? ThemeTokens.GoldBright : ThemeTokens.Dim, font);
            ThemeTokens.MakeLabel(card, reached ? "已达成 ✓" : $"需 {e.MinScore} 分", 180, 12, 88, 20, 11,
                reached ? ThemeTokens.Mint : ThemeTokens.Dim, font, HorizontalAlignment.Right);
            ThemeTokens.MakeLabel(card, e.BonusSummary, 12, 42, 256, 94, 12,
                reached ? ThemeTokens.Foreground : ThemeTokens.Dim, font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        }

        // Bottom Left: Aggregated Live Policy Modifiers
        var modBox = new Panel { Position = new(0, 248), Size = new(700, 354) };
        modBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262c"), ThemeTokens.BrassLine, 6, 1));
        contentRoot.AddChild(modBox);
        ThemeTokens.MakeLabel(modBox, "当前国家综合政令修正汇总（法令 + 政策卡 + 已完国策 + 时代加成）", 16, 12, 668, 24, 14, ThemeTokens.Gold, font);

        string[] lines =
        [
            $"• 资源与基建：每日燃油 {mods.DailyFuelBonus:+0;-0;0} · 交通节油 -{mods.DailyFuelSaving} · 工业品 {mods.DailyGoodsDelta:+0;-0;0} · 主粮 +{mods.DailyGrainBonus}",
            $"• 能源与建造：供电 +{mods.PowerMwBonus} MW · 建造提速 {mods.BuildSpeedBonusPct:+0;-0;0}% · 造价减免 -{mods.BuildCostDiscountPct}% · 额外施工槽 +{mods.ExtraBuildSlots}",
            $"• 本土开发倍率：区域设施产出 +{mods.RegionalDevYieldBonusPct}% · 续局财政 +{mods.DailyTreasuryBonus}/日 · 满意度 {mods.DailySatisfactionPermille / 100.0:+0.00;-0.00;0.00}/日",
            $"• 外事与商贸：活跃商路上限 {WorldMapEngine.GetMaxActiveTradeDeals(state)} 席 · 商路产出 +{mods.TradeYieldBonusPct}% · 易货工业品耗费 -{mods.TradeGoodsDiscountPct}%",
            $"• 斡旋与同盟：使团冷却 {Math.Max(2, WorldMapEngine.DiplomaticCharmCooldownDays - mods.CharmCooldownReductionDays)} 日 · 单次好感 +{14 + mods.CharmOpinionBonus} · 同盟门槛好感 ≥ {mods.AllianceOpinionThreshold}",
            $"• 国防与作战：军力上限 +{mods.MilitaryCapBonus} · 前线进攻 +{mods.AttackBonusPct}% · 全境驻防 +{mods.DefenseBonusPct}% · 同时战线 {WorldMapEngine.GetMaxConcurrentPlayerOps(state)} 条",
            $"• 后勤与威慑：战役补给 -{mods.SupplyCostDiscountPct}% · 调防组织度损耗 -{mods.RedeployOrgDiscountPct}% · 威慑压制 {WorldMapEngine.DeterrenceDurationDays + mods.DeterDurationBonusDays} 日 · 通牒分 +{mods.UltimatumScoreBonus}"
        ];
        for (int i = 0; i < lines.Length; i++)
            ThemeTokens.MakeLabel(modBox, lines[i], 16, 46 + i * 42, 668, 36, 12, ThemeTokens.Foreground, font,
                HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        // Bottom Right: Policy Decree Chronicle
        var logBox = new Panel { Position = new(714, 248), Size = new(474, 354) };
        logBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262c"), ThemeTokens.BrassLine, 6, 1));
        contentRoot.AddChild(logBox);
        ThemeTokens.MakeLabel(logBox, "近期政令与国策公报", 16, 12, 442, 24, 14, ThemeTokens.Gold, font);
        var logs = pol.PolicyLogs ?? [];
        if (logs.Length == 0)
        {
            ThemeTokens.MakeLabel(logBox, "尚未颁布额外法令或国策。\n可切回上方标签，使用初始 45 政务点立即装配政策卡或启动首项战略国策！",
                16, 48, 442, 90, 12, ThemeTokens.Dim, font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        }
        else
        {
            int y = 46;
            foreach (var entry in logs.Reverse().Take(10))
            {
                ThemeTokens.MakeLabel(logBox, $"· {entry}", 16, y, 442, 26, 11, ThemeTokens.Mint, font);
                y += 28;
            }
        }
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (Visible && ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb
            && !sheet.GetRect().HasPoint(mb.Position))
        {
            Close();
            AcceptEvent();
        }
    }
}
