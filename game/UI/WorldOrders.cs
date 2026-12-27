using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

// The live game and the drill share the same buttons and the same non-mutating preview.
public sealed partial class WorldOrders : Panel
{
    private readonly WorldAtlas atlas;
    private readonly Button trade, deter, war, strike, confirm, cancel, withdraw, redeployBtn, buildBtn;
    private readonly Button[] tradeSubBtns;
    private readonly Button[] deterSubBtns;
    private readonly Label note, homePrompt, homeGarrisonLabel;
    private readonly Button[] shortcuts;
    private WorldMapState state = null!;
    private string region = "", target = "";
    private string? pending, lesson, subMenu;
    private WorldSupplyCost available;
    public event Action<string, string, string>? Confirmed;
    public event Action<string>? DeploymentRequested;
    public event Action<string>? BuildRequested;
    public event Action? Previewed;
    public event Action? ContractRequested;
    public event Action? DiplomacyRequested;
    public event Action? MilitaryRequested;

    public WorldOrders(Font font, WorldAtlas atlas)
    {
        this.atlas = atlas;
        Size = new(306, 225);
        AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0b2025"), ThemeTokens.BrassLine, 2));
        Button Order(string title, int x, int y, int w, Action run) =>
            ThemeTokens.MakeButton(this, title, x, y, w, 36, 12, font, run);
        trade = Order("商贸外事", 8, 9, 92, () =>
        {
            if (lesson != null) Preview("trade");
            else OpenSubMenu("trade");
        });
        deter = Order("威慑通牒", 107, 9, 92, () =>
        {
            if (lesson != null) Preview("deter");
            else OpenSubMenu("deter");
        });
        war = Order("宣战", 206, 9, 92, () =>
        {
            subMenu = null;
            Preview(AtWar ? "peace" : "declare_war");
        });
        strike = Order("", 8, 52, 290, () =>
        {
            subMenu = null;
            if (HasPlayerOpOnRegion) Preview("abort_operation");
            else Preview(Occupied ? "liberate_return" : "strike_region");
        });

        tradeSubBtns =
        [
            ThemeTokens.MakeButton(this, "石油易货", 8, 52, 69, 34, 11, font, () => Preview("trade_oil")),
            ThemeTokens.MakeButton(this, "工业互惠", 82, 52, 69, 34, 11, font, () =>
            {
                var rel = state.NationRelations.GetValueOrDefault(target);
                Preview(rel == WorldDiplomaticStatus.TradePartner ? "form_alliance"
                    : rel == WorldDiplomaticStatus.Allied ? "trade_grain" : "trade");
            }),
            ThemeTokens.MakeButton(this, "外交斡旋", 156, 52, 69, 34, 11, font, () => Preview("diplomatic_charm")),
            ThemeTokens.MakeButton(this, "粮贸互换", 230, 52, 68, 34, 11, font, () =>
            {
                bool hasDeal = WorldMapEngine.FindTradeDeal(state, target) != null;
                Preview(hasDeal ? "cancel_trade" : "trade_grain");
            })
        ];
        deterSubBtns =
        [
            ThemeTokens.MakeButton(this, "前沿威慑", 8, 52, 69, 34, 11, font, () => Preview("deter")),
            ThemeTokens.MakeButton(this, "破封通牒", 82, 52, 69, 34, 11, font, () => Preview("ultimatum_embargo")),
            ThemeTokens.MakeButton(this, "能源特许", 156, 52, 69, 34, 11, font, () => Preview("ultimatum_oil")),
            ThemeTokens.MakeButton(this, "情报渗透", 230, 52, 68, 34, 11, font, () => Preview("covert_intel"))
        ];

        note = ThemeTokens.MakeLabel(this, "", 10, 92, 286, 82, 11, ThemeTokens.Paper, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
        confirm = Order("确认", 8, 178, 194, Commit);
        cancel = Order("取消", 210, 178, 88, Cancel);
        withdraw = Order("", 8, 52, 290, () => Preview(pending == "peace_withdraw" ? "peace" : "peace_withdraw"));
        shortcuts =
        [
            Order("燃油合同", 8, 178, 92, () =>
            {
                if (Occupied) BuildRequested?.Invoke(region);
                else ContractRequested?.Invoke();
            }),
            Order("七国交涉", 107, 178, 92, () =>
            {
                if (Occupied) Preview("pacify_region");
                else DiplomacyRequested?.Invoke();
            }),
            Order("军务部署", 206, 178, 92, () =>
            {
                if (Occupied) DeploymentRequested?.Invoke(region);
                else MilitaryRequested?.Invoke();
            })
        ];
        homePrompt = ThemeTokens.MakeLabel(this,
            "本土与实控防区指挥",
            10, 6, 286, 22, 13, ThemeTokens.GoldBright, font);
        homeGarrisonLabel = ThemeTokens.MakeLabel(this,
            "",
            10, 28, 286, 26, 11, ThemeTokens.Mint, font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        buildBtn = Order("本土建设开发", 8, 56, 142, () => BuildRequested?.Invoke(region));
        redeployBtn = Order("编队调防", 156, 56, 142, () => DeploymentRequested?.Invoke(region));
    }

    private bool AtWar => state.NationRelations.GetValueOrDefault(target) == WorldDiplomaticStatus.AtWar;
    private bool Occupied => target != "CHN" && state.RegionControllers[region] == "CHN";
    private ActiveWorldOperation? ActiveOpOnRegion => WorldMapEngine.FindActiveOperationForRegion(state, region);
    private bool HasPlayerOpOnRegion => ActiveOpOnRegion is { IsPlayerAttack: true };

    public void Bind(WorldMapState next, string id, string? required = null, WorldSupplyCost supply = default)
    {
        if (next != state || region != id || required != lesson)
        {
            pending = null;
            subMenu = null;
        }
        state = next;
        region = id;
        lesson = required;
        available = supply;
        target = state.RegionControllers[id] == "CHN" ? atlas.Region(id).OwnerCode : state.RegionControllers[id];
        Render();
    }

    public bool CancelPreview()
    {
        if (pending == null && subMenu == null) return false;
        Cancel();
        return true;
    }

    private void Cancel() { pending = null; subMenu = null; Render(); }
    private void OpenSubMenu(string menu)
    {
        if (subMenu == menu && pending == null)
        {
            subMenu = null;
            Render();
            return;
        }
        subMenu = menu;
        pending = null;
        Previewed?.Invoke();
        Render();
    }
    private void Preview(string kind)
    {
        pending = kind;
        Previewed?.Invoke();
        Render();
    }

    private void Commit()
    {
        if (pending == null || confirm.Disabled) return;
        var kind = pending;
        pending = null;
        subMenu = null;
        Confirmed?.Invoke(kind, target, region);
        Render();
    }

    private void Render()
    {
        int curDay = state.CurrentDay;
        bool home = target == "CHN", reviewing = pending != null;
        bool showTradeSub = !home && lesson == null && subMenu == "trade";
        bool showDeterSub = !home && lesson == null && subMenu == "deter";
        confirm.Visible = cancel.Visible = reviewing;
        foreach (var shortcut in shortcuts) shortcut.Visible = !reviewing && lesson == null;
        homePrompt.Visible = home;
        homeGarrisonLabel.Visible = home;
        buildBtn.Visible = home && lesson == null;
        redeployBtn.Visible = home && lesson == null;
        trade.Visible = deter.Visible = war.Visible = !home;
        foreach (var b in tradeSubBtns) b.Visible = showTradeSub;
        foreach (var b in deterSubBtns) b.Visible = showDeterSub;

        if (home)
        {
            var regDef = atlas.Region(region);
            var forms = WorldMapEngine.GetFormations(state);
            var stationed = forms.Where(f => WorldMapEngine.IsStationed(state, f, region)).ToArray();
            var dev = RegionDevelopmentEngine.GetRegionDev(state, region);
            var builds = RegionDevelopmentEngine.GetActiveBuilds(state);
            int maxSlots = RegionDevelopmentEngine.GetMaxBuildSlots(state);
            homePrompt.Text = $"驻防 {WorldMapEngine.GarrisonPower(atlas, state, region)} · {regDef.Name} (开发Lv.{dev.TotalLevels})";
            homeGarrisonLabel.Text = stationed.Length > 0
                ? $"部队 {string.Join(" ", stationed.Select(f => f.Id))}  ·  防+{RegionDevelopmentEngine.GetRegionFortBonusPct(state, region)}%"
                : $"基础守备 · 地质：{RegionDevelopmentEngine.RegionSpecialtyLabel(regDef)}";
            int countReady = forms.Count(f => WorldMapEngine.TransferBlock(state, f, regDef) == null);
            buildBtn.Text = builds.Length > 0 ? $"建设开发 ({builds.Length}/{maxSlots})" : "本土建设开发";
            buildBtn.TooltipText = "打开区域建设与资源勘探面板（油气勘探、工业园、电网、粮仓、兵工、要塞）";
            ThemeTokens.StyleButton(buildBtn, primary: builds.Length < maxSlots);
            redeployBtn.Text = $"编队调防 ({countReady}支)";
            ThemeTokens.StyleButton(redeployBtn, primary: countReady > 0 && stationed.Length == 0);
        }
        if (lesson == "deploy") shortcuts[2].Visible = !reviewing;
        shortcuts[0].Text = Occupied ? "区域建设" : "燃油合同";
        ThemeTokens.StyleButton(shortcuts[0], primary: Occupied && lesson == null);
        shortcuts[1].Text = Occupied ? "安抚治理" : "七国交涉";
        ThemeTokens.StyleButton(shortcuts[1], primary: Occupied && lesson == null && WorldMapEngine.GetRegionCompliance(atlas, state, region) < 80);
        shortcuts[2].Text = Occupied ? "调防增援" : "军务部署";
        ThemeTokens.StyleButton(shortcuts[2], primary: Occupied && (lesson == "deploy" || ActiveOpOnRegion != null));

        var relStatus = state.NationRelations.GetValueOrDefault(target);
        bool embargo = relStatus == WorldDiplomaticStatus.Embargoed;
        bool allied = relStatus == WorldDiplomaticStatus.Allied;
        bool partner = relStatus is WorldDiplomaticStatus.TradePartner or WorldDiplomaticStatus.Allied;
        var activeDeal = !home ? WorldMapEngine.FindTradeDeal(state, target) : null;
        var est = !home && !Occupied ? WorldMapEngine.EstimateOperationPlan(atlas, state, region) : null;
        bool reachable = est is { Reachable: true };
        bool eliminated = !home && !state.RegionControllers.ContainsValue(target);
        int declareCooldownLeft = Math.Max(0, state.NextWarDeclareDay - curDay);
        int truceLeft = Math.Max(0, WorldMapEngine.GetTruceUntilDay(state, target) - curDay);
        int prepLeft = AtWar ? Math.Max(0, WorldMapEngine.GetWarReadyDay(state, target) - curDay) : 0;
        int playerOpsCount = WorldMapEngine.GetPlayerActiveOperations(state).Length;
        int maxFronts = WorldMapEngine.GetMaxConcurrentPlayerOps(state);
        bool frontFull = playerOpsCount >= maxFronts;
        var opHere = ActiveOpOnRegion;

        bool Allows(string kind) => lesson == null || lesson == kind;
        if (lesson != null)
        {
            trade.Disabled = home || eliminated || embargo || partner || AtWar || !Allows("trade");
            trade.Text = embargo ? "贸易禁运" : partner ? "已签约" : "商贸协定";
        }
        else
        {
            trade.Disabled = home || eliminated || AtWar;
            trade.Text = activeDeal != null ? $"商路·{WorldMapEngine.TradeDealKindLabel(activeDeal.Kind)[..2]}"
                : allied ? "同盟外事"
                : embargo ? "禁运斡旋"
                : partner ? "商贸升级"
                : "商贸外事";
            trade.TooltipText = AtWar ? "交战状态无法开展商贸外事"
                : "展开商贸与外事选项：石油易货、工业互惠、粮贸互换、外交斡旋与缔结同盟";
        }

        bool deterredToday = state.RecentOps.Any(o => o.Day == curDay && o.TargetCode == target && o.ActionLabel == "战略威慑");
        if (lesson != null)
        {
            deter.Disabled = home || AtWar || !Allows("deter") || deterredToday;
            deter.Text = "海空威慑";
        }
        else
        {
            deter.Disabled = home || eliminated || AtWar;
            bool isDeterred = WorldMapEngine.IsNationDeterred(state, target);
            deter.Text = isDeterred ? "威慑·通牒" : "威慑通牒";
            deter.TooltipText = AtWar ? "已处于交战状态，请直接进攻或停战谈判"
                : "展开军事威慑与强硬通牒：前沿海空威慑（压制联防10日）、破封解禁通牒、能源特许施压";
        }

        if (showTradeSub)
        {
            var oilRes = WorldMapEngine.ApplyAction(atlas, state, curDay, "trade_oil", target, region);
            tradeSubBtns[0].Disabled = !oilRes.Success;
            tradeSubBtns[0].TooltipText = oilRes.Success ? "以工业品每日换取原油/燃油进口" : oilRes.Message;
            ThemeTokens.StyleButton(tradeSubBtns[0], active: pending == "trade_oil", primary: oilRes.Success && activeDeal?.Kind != TradeDealKind.OilBarter);

            string slot1Kind = relStatus == WorldDiplomaticStatus.TradePartner ? "form_alliance"
                : allied ? "trade_grain" : "trade";
            var s1Res = WorldMapEngine.ApplyAction(atlas, state, curDay, slot1Kind, target, region);
            tradeSubBtns[1].Text = slot1Kind == "form_alliance" ? "缔结同盟" : slot1Kind == "trade_grain" ? "粮贸互换" : "工业互惠";
            tradeSubBtns[1].Disabled = !s1Res.Success;
            tradeSubBtns[1].TooltipText = s1Res.Success ? "提升双边战略合作等级" : s1Res.Message;
            ThemeTokens.StyleButton(tradeSubBtns[1], active: pending == slot1Kind);

            var charmRes = WorldMapEngine.ApplyAction(atlas, state, curDay, "diplomatic_charm", target, region);
            tradeSubBtns[2].Disabled = !charmRes.Success;
            tradeSubBtns[2].TooltipText = charmRes.Success ? "派遣使团：好感+14、威胁-10、紧张-2，可推动解除禁运" : charmRes.Message;
            ThemeTokens.StyleButton(tradeSubBtns[2], active: pending == "diplomatic_charm", primary: embargo && charmRes.Success);

            string slot3Kind = activeDeal != null ? "cancel_trade" : "trade_grain";
            var s3Res = WorldMapEngine.ApplyAction(atlas, state, curDay, slot3Kind, target, region);
            tradeSubBtns[3].Text = activeDeal != null ? "中止商路" : "粮贸互换";
            tradeSubBtns[3].Disabled = !s3Res.Success;
            tradeSubBtns[3].TooltipText = s3Res.Success ? (activeDeal != null ? "中止当前定向商路释放槽位" : "以少量工业品每日换取主粮进口") : s3Res.Message;
            ThemeTokens.StyleButton(tradeSubBtns[3], active: pending == slot3Kind, danger: activeDeal != null);
        }

        if (showDeterSub)
        {
            var dRes = WorldMapEngine.ApplyAction(atlas, state, curDay, "deter", target, region);
            deterSubBtns[0].Disabled = !dRes.Success;
            deterSubBtns[0].TooltipText = dRes.Success ? "海空代差威慑：压制对方联防与参战意愿 10 日并提高通牒成功率" : dRes.Message;
            ThemeTokens.StyleButton(deterSubBtns[0], active: pending == "deter", primary: dRes.Success && !WorldMapEngine.IsNationDeterred(state, target));

            var embEval = WorldMapEngine.EvaluateUltimatum(atlas, state, target, "ultimatum_embargo");
            deterSubBtns[1].Disabled = !embEval.CanIssue;
            deterSubBtns[1].TooltipText = embEval.CanIssue ? $"{embEval.VerdictLabel}（{embEval.Reason}）" : embEval.Reason;
            ThemeTokens.StyleButton(deterSubBtns[1], active: pending == "ultimatum_embargo", primary: embEval.CanIssue && embEval.WillYield, danger: embEval.CanIssue && !embEval.WillYield);

            var oilEval = WorldMapEngine.EvaluateUltimatum(atlas, state, target, "ultimatum_oil");
            deterSubBtns[2].Disabled = !oilEval.CanIssue;
            deterSubBtns[2].TooltipText = oilEval.CanIssue ? $"{oilEval.VerdictLabel}（{oilEval.Reason}）" : oilEval.Reason;
            ThemeTokens.StyleButton(deterSubBtns[2], active: pending == "ultimatum_oil", primary: oilEval.CanIssue && oilEval.WillYield, danger: oilEval.CanIssue && !oilEval.WillYield);

            var intelRes = WorldMapEngine.ApplyAction(atlas, state, curDay, "covert_intel", target, region);
            deterSubBtns[3].Disabled = !intelRes.Success;
            deterSubBtns[3].TooltipText = intelRes.Success ? "建立 12 日情报优势：我方进攻 +15%、敌方防御 -10%，交战时同步破袭后勤" : intelRes.Message;
            ThemeTokens.StyleButton(deterSubBtns[3], active: pending == "covert_intel", primary: intelRes.Success && !WorldMapEngine.IsIntelActive(state, target));
        }

        if (AtWar)
        {
            war.Disabled = home || !Allows("peace");
            war.Text = "停战谈判";
            war.TooltipText = $"与对方停战并设立 {WorldMapEngine.PeaceTruceDays} 日休战期（可选保留或撤军归还占领区）";
        }
        else if (eliminated)
        {
            war.Disabled = true;
            war.Text = "无实控区";
            war.TooltipText = "该势力已无实控战略区";
        }
        else if (declareCooldownLeft > truceLeft)
        {
            war.Disabled = true;
            war.Text = $"冷却·剩{declareCooldownLeft}日";
            war.TooltipText = $"全局宣战冷却中，还需推进 {declareCooldownLeft} 日方可再次宣战";
        }
        else if (truceLeft > 0)
        {
            war.Disabled = true;
            war.Text = $"休战·剩{truceLeft}日";
            war.TooltipText = $"停战休战期内不可宣战，还剩 {truceLeft} 日";
        }
        else
        {
            war.Disabled = home || !Allows("declare_war");
            war.Text = "正式宣战";
            war.TooltipText = $"预览宣战后果与各国反应（需 {WorldMapEngine.WarPrepDays} 日战备展开后方可进攻）";
        }

        if (home)
        {
            strike.Disabled = true;
            strike.Text = "点击地图上的外国领土或国名";
            strike.TooltipText = "当前选中的是我方实控区，请在地图上点击外国地区下达外事或作战命令";
        }
        else if (HasPlayerOpOnRegion && opHere != null)
        {
            strike.Disabled = !Allows("abort_operation") && lesson != null;
            strike.Text = $"中止进攻 · 进度 {opHere.ProgressPct}%（剩{opHere.DaysRemaining}日）";
            strike.TooltipText = "预览并中止当前攻势，撤回部队并立即释放 1 条战线槽位";
        }
        else if (Occupied)
        {
            strike.Disabled = !Allows("liberate_return");
            strike.Text = "撤军归还该区  ·  好感 +25";
            strike.TooltipText = "主动撤军归还占领区以换取双边好感 +25 并缓和全球紧张度";
        }
        else if (!AtWar)
        {
            strike.Disabled = true;
            strike.Text = "先宣战，再进攻临海或接壤地区";
            strike.TooltipText = "尚未与该国交战：请先点击「正式宣战」并等待 2 日战备展开";
        }
        else if (prepLeft > 0)
        {
            strike.Disabled = true;
            strike.Text = $"战备展开中 · 还需 {prepLeft} 日";
            strike.TooltipText = $"宣战后部队正在前沿展开，推进 {prepLeft} 日后即可发动进攻";
        }
        else if (!reachable)
        {
            strike.Disabled = true;
            strike.Text = "无法进攻，需先控制相邻地区";
            strike.TooltipText = "内陆地区需先控制陆路接壤防区，临海地区可通过海军投送";
        }
        else if (frontFull)
        {
            strike.Disabled = true;
            strike.Text = $"战线已满 ({playerOpsCount}/{maxFronts}) · 请推进时间";
            strike.TooltipText = $"同时最多开展 {maxFronts} 条进攻战线，请先结束/中止现有战役或启用全民国防/蓝水威慑扩容";
        }
        else
        {
            strike.Disabled = est?.AttackPower <= 0 || !Allows("strike_region");
            int days = est?.TotalDays ?? 6;
            strike.Text = est?.BlockedReason ?? $"进攻  ·  {atlas.Region(region).Name}（预计{days}日）";
            strike.TooltipText = est?.BlockedReason ?? "预览兵力对比、每日油/工业品补给与预计战损";
        }

        ThemeTokens.StyleButton(trade, active: showTradeSub, primary: lesson == "trade");
        ThemeTokens.StyleButton(deter, active: showDeterSub);
        ThemeTokens.StyleButton(war, primary: AtWar || lesson == "declare_war", danger: !AtWar && !war.Disabled);
        ThemeTokens.StyleButton(strike, primary: !strike.Disabled && !Occupied && !HasPlayerOpOnRegion, danger: HasPlayerOpOnRegion);

        int count = atlas.Regions.Count(r => r.OwnerCode == target && state.RegionControllers[r.Id] == "CHN");
        withdraw.Visible = (pending is "peace" or "peace_withdraw") && count > 0;
        strike.Visible = !home && !withdraw.Visible && !showTradeSub && !showDeterSub;
        withdraw.Text = pending == "peace_withdraw" ? "改为保留占领区" : $"改为撤军归还 {count} 区  ·  每区好感 +25";

        if (lesson != null && !reviewing)
        {
            note.Text = lesson switch
            {
                "advance" => $"当前可用燃油 {available.Fuel}，工业品 {available.Goods}。\n军需在民用基础交通之后扣除。",
                "deploy" => $"当前驻防 {WorldMapEngine.GarrisonPower(atlas, state, region)}。调防后立即守备，组织度下降 {WorldMapEngine.RedeployOrgCost}，需整备 {WorldMapEngine.RedeployDays} 日才能出击。",
                "select" => "试着点击日本或澳大利亚。",
                "trade" => "协定有效时不能重复签约。",
                "declare_war" => "宣战会中止贸易、触发 2 日展开并引发各国反应。",
                "strike_region" => "陆路投入陆军和空军，跨海投入陆军和海军。作战后的编队需要休整。",
                _ => "点上方「停战谈判」，再选择停战条件。"
            };
            return;
        }

        if (reviewing)
        {
            var result = WorldMapEngine.ApplyAction(atlas, state, curDay, pending!, target, region);
            confirm.Disabled = !result.Success;
            confirm.Text = pending switch
            {
                "peace" => count > 0 ? "确认停战并保留占领区" : "确认停战",
                "peace_withdraw" => "确认撤军并停战",
                "declare_war" => "确认宣战",
                "trade" => "确认签约",
                "trade_oil" => "确认石油易货",
                "trade_grain" => "确认粮贸互换",
                "cancel_trade" => "确认中止商路",
                "diplomatic_charm" => "确认派出使团",
                "form_alliance" => "确认缔结同盟",
                "deter" => "确认海空威慑",
                "ultimatum_embargo" => "确认下达破封通牒",
                "ultimatum_oil" => "确认施压能源特许",
                "covert_intel" => "确认情报渗透",
                "pacify_region" => "确认安抚治理",
                "strike_region" => "确认进攻",
                "abort_operation" => "确认中止进攻",
                _ => "确认撤军"
            };
            ThemeTokens.StyleButton(confirm, primary: pending is not ("declare_war" or "abort_operation" or "cancel_trade" or "ultimatum_oil"),
                danger: pending is "declare_war" or "abort_operation" or "cancel_trade" or "ultimatum_oil");
            note.Text = result.Success ? PreviewText(pending!, result, count, est) : result.Message;
        }
        else if (showTradeSub)
        {
            int usedDeals = WorldMapEngine.GetActiveTradeDeals(state).Length;
            int maxDeals = WorldMapEngine.GetMaxActiveTradeDeals(state);
            int allyMin = NationalPolicyEngine.EvaluateModifiers(state).AllianceOpinionThreshold;
            string dealLine = activeDeal != null
                ? $"当前商路：{WorldMapEngine.TradeDealKindLabel(activeDeal.Kind)}（油+{activeDeal.DailyFuelIn}/粮+{activeDeal.DailyGrainIn}/工-{activeDeal.DailyGoodsOut}）"
                : $"活跃双边商路 {usedDeals}/{maxDeals} 条 · 请选择上方商贸或外事方案";
            note.Text = $"{dealLine}\n石油易货可实时换取燃油；外交斡旋可缓和禁运并冲击同盟（好感≥{allyMin}）。";
        }
        else if (showDeterSub)
        {
            int deterredUntil = WorldMapEngine.GetDeterredUntilDay(state, target);
            int intelUntil = WorldMapEngine.GetIntelUntilDay(state, target);
            string detLine = deterredUntil > curDay
                ? $"威慑受抑至第 {deterredUntil} 日（无法加入联防/参战）"
                : "前沿威慑可压制联防并提升通牒成功率";
            string intLine = intelUntil > curDay
                ? $"情报破译中（至 D{intelUntil}：攻+15% / 敌防-10%）"
                : "情报渗透可低风险获取 12 日战场攻防优势";
            note.Text = $"{detLine}。\n{intLine}。";
        }
        else
        {
            if (home)
            {
                var regDef = atlas.Region(region);
                var buildHere = RegionDevelopmentEngine.GetActiveBuilds(state).FirstOrDefault(b => b.RegionId == region);
                var natBonus = RegionDevelopmentEngine.EvaluateNationalBonus(atlas, state);
                if (buildHere != null)
                {
                    var spec = RegionDevelopmentEngine.Spec(buildHere.Kind);
                    note.Text = $"本区施工中：{spec.Name} Lv.{buildHere.TargetLevel}（{buildHere.ProgressPct}%，剩 {buildHere.DaysRemaining} 日）\n全国开发总产出：油+{natBonus.DailyFuel} · 工+{natBonus.DailyGoods} · 粮+{natBonus.DailyGrain} · 电+{natBonus.PowerMwBonus}MW";
                }
                else
                {
                    note.Text = $"地质：{RegionDevelopmentEngine.RegionSpecialtyLabel(regDef)}\n点上方「本土建设开发」可勘探油气、扩建工业园、电网、粮仓与要塞。";
                }
            }
            else if (opHere != null)
            {
                string tag = opHere.IsPlayerAttack ? "我方强攻" : "敌军反扑";
                int mine = opHere.IsPlayerAttack ? opHere.AttackerLossSoFar : opHere.DefenderLossSoFar;
                int enemy = opHere.IsPlayerAttack ? opHere.DefenderLossSoFar : opHere.AttackerLossSoFar;
                var cost = WorldSupplyCost.For(atlas.Region(region), opHere.OriginRegionId);
                string tip = opHere.IsPlayerAttack
                    ? $"每日油 {cost.Fuel} / 工 {cost.Goods}，连续断供 {WorldMapEngine.SupplyDelayLimit} 日撤退"
                    : $"驻防 {WorldMapEngine.GarrisonPower(atlas, state, region)} 对敌 {state.NationStrength[target]}  ·  点「调防增援」";
                if (opHere.SupplyDelayDays > 0) tip = $"断供 {opHere.SupplyDelayDays}/{WorldMapEngine.SupplyDelayLimit} 日，需油 {cost.Fuel}、工 {cost.Goods}";
                note.Text = $"{tag} {opHere.DaysElapsed}/{opHere.TotalDays}  ·  {opHere.CurrentPhaseLabel}\n我方损失 {mine}  /  敌军损失 {enemy}    +1日 查看战况\n{tip}";
            }
            else
            {
                string? rxNote = WorldMapEngine.GetNationReactionNote(state, target);
                int th = WorldMapEngine.GetNationThreat(state, target);
                bool inCoal = WorldMapEngine.IsInCoalition(state, target);
                string statusHint = inCoal ? "【联防成员】" : "";
                if (Occupied)
                {
                    var sup = WorldMapEngine.ComputeSupplyStatus(atlas, state, region);
                    string supTag = sup.IsEncircled ? "【孤立断供 -35%】" : "补给畅通";
                    int comp = WorldMapEngine.GetRegionCompliance(atlas, state, region);
                    string compTag = comp >= 80 ? $"顺从 {comp}%（产率+25%）" : $"顺从 {comp}%（可点安抚）";
                    note.Text = $"驻防 {WorldMapEngine.GarrisonPower(atlas, state, region)}（{supTag}）· {compTag}\n下方可建设、安抚治理或调防增援；归还本区将撤走驻军。";
                }
                else if (AtWar && prepLeft == 0 && est?.BlockedReason is { } blocked)
                    note.Text = $"{blocked}。需要空闲、已完成调防且战备达到 {WorldMapEngine.MinAttackReadiness}% 的部队。";
                else if (AtWar)
                {
                    note.Text = prepLeft > 0
                        ? $"战前动员展开中（还需 {prepLeft} 日，D{WorldMapEngine.GetWarReadyDay(state, target)} 可进攻）。\n请推进时间完成展开，或先点击停战谈判。"
                        : $"停战后将有 {WorldMapEngine.PeaceTruceDays} 日休战期。\n{statusHint}威胁 {th} · {rxNote ?? "正持续对峙中"}。";
                }
                else if (state.InterventionDays?.TryGetValue(target, out var deadline) == true)
                    note.Text = $"第 {deadline} 日可能参战。结束全部战争或将紧张度降至 70 以下，可解除警告。";
                else if (embargo)
                    note.Text = $"禁运中 · 威胁 {th}，好感 {state.NationOpinions[target]}\n可点「禁运斡旋→外交斡旋」和平解冻，或点「威慑通牒→破封通牒」强硬破封。";
                else if (partner)
                {
                    string dealTxt = activeDeal != null
                        ? $"{WorldMapEngine.TradeDealKindLabel(activeDeal.Kind)}运行中（油+{activeDeal.DailyFuelIn} 粮+{activeDeal.DailyGrainIn} 工-{activeDeal.DailyGoodsOut}）"
                        : "商贸伙伴生效中 · 可点上方切换石油易货或冲刺同盟";
                    note.Text = $"{dealTxt}\n{statusHint}威胁 {th} · {rxNote ?? "双边关系稳定"}。";
                }
                else
                {
                    int detUntil = WorldMapEngine.GetDeterredUntilDay(state, target);
                    string detTag = detUntil > curDay ? $"【威慑受抑至D{detUntil}】" : "";
                    note.Text = $"{detTag}点「商贸外事」可签石油易货/工业互惠/派使团；点「威慑通牒」可压制联防。\n{statusHint}威胁 {th} · {rxNote ?? "尚未表态"}。";
                }
            }
        }
    }

    private string StrikePreview(WorldOperationEstimate est)
    {
        var cost = est.Supply;
        int fuel = cost.Fuel * est.TotalDays, goods = cost.Goods * est.TotalDays;
        string risk = available.Fuel < fuel || available.Goods < goods ? "现存不足全程" :
            est.AttackPower <= est.DefensePower ? "强攻风险高" : "兵力占优";
        string bonus = (est.StagedAtOrigin ? " · 同区集结+10%" : "") + (est.TargetEncircled ? " · 敌被围-25%" : "");
        return $"{est.GroundId} + {est.SupportId}   {atlas.Region(est.OriginRegionId).Name} · {est.TotalDays}日{bonus}\n" +
            $"每日油 {cost.Fuel} / 工 {cost.Goods}   合计 {fuel} / {goods}\n" +
            $"可用 {available.Fuel} / {available.Goods}   {risk}\n" +
            $"前线 {est.AttackPower} 对 {est.DefensePower}   估损 我 {est.EstAttackerLoss} / 敌 {est.EstDefenderLoss}";
    }

    private string PreviewText(string kind, WorldActionResult result, int count, WorldOperationEstimate? est)
    {
        var next = result.State;
        string opinion = $"好感 {state.NationOpinions[target]} → {next.NationOpinions[target]}";
        string name = atlas.Nation(target).Name;
        int tDelta = next.WorldTension - state.WorldTension;
        string rxPreview = result.Reactions is { Length: > 0 } rx
            ? $"预计引发：{string.Join("、", rx.Take(2).Select(r => $"{r.NationName}{WorldMapEngine.ReactionKindLabel(r.Kind)}"))}"
            : "各国暂持观望态度";

        if (kind is "ultimatum_embargo" or "ultimatum_oil")
        {
            var eval = WorldMapEngine.EvaluateUltimatum(atlas, state, target, kind);
            string outcome = kind == "ultimatum_embargo"
                ? (eval.WillYield ? "立即解除禁运并退出联防（受抑15日）" : "对方将拒绝并拉高紧张度 +8")
                : (eval.WillYield ? $"迫使对方每日供油 +{WorldMapEngine.BuildTradeDealOffer(atlas, state, state.CurrentDay, target, TradeDealKind.ForcedOilConcession).DailyFuelIn} 份（20日免工业品）" : "对方将抗议并立即实施贸易禁运！");
            return $"{name} · {eval.VerdictLabel}（{eval.Reason}）\n预计后果：{outcome}。";
        }
        if (kind is "trade_oil" or "trade_grain")
        {
            var deal = WorldMapEngine.FindTradeDeal(next, target);
            string flow = deal != null
                ? (kind == "trade_oil" ? $"每日 -工业品 {deal.DailyGoodsOut} → +燃油 {deal.DailyFuelIn} 份（即刻生效！）" : $"每日 -工业品 {deal.DailyGoodsOut} → +主粮 {deal.DailyGrainIn} 份")
                : "确立定向双边商路";
            return $"{name}  {opinion}\n{flow}\n和平贸易每 10 日额外 +1 好感，可随时切换或中止。";
        }

        return kind switch
        {
            "trade" => $"{name}  {opinion}\n建立商贸伙伴并开辟工业互惠商路（每日主粮与财政增益，续局扩大出口）。",
            "cancel_trade" => $"中止与 {name} 的当前定向商路（{opinion}），立即释放 1 个商路槽位。",
            "diplomatic_charm" => $"{name}  {opinion}  紧张{tDelta:+0;-0;0}\n派遣工业外事使团（5日冷却），威胁降至 {WorldMapEngine.GetNationThreat(next, target)}。",
            "form_alliance" => $"{name}  {opinion}\n缔结战略互助同盟：双边商路产出 +25%，对方永不加入对华联防！",
            "declare_war" => $"{name}  {opinion}  紧张{tDelta:+0;-0;0}\n展开{WorldMapEngine.WarPrepDays}日 · 冷却{WorldMapEngine.WarDeclareCooldownDays}日。{rxPreview}。",
            "deter" => $"{name}  {opinion}  紧张{tDelta:+0;-0;0}\n压制联防与参战意愿至 D{WorldMapEngine.GetDeterredUntilDay(next, target)}，并提升通牒成功率！",
            "covert_intel" => $"{name} · 情报渗透（紧张+1）\n建立 12 日情报优势：我方进攻 +15% · 敌方防御 -10%（交战破袭敌后勤 / 和平降温威胁）。",
            "pacify_region" => $"安抚治理 {atlas.Region(region).Name}：顺从度 {WorldMapEngine.GetRegionCompliance(atlas, state, region)}% → {WorldMapEngine.GetRegionCompliance(atlas, next, region)}%\n顺从度 ≥ 80% 时海外资源提取永久 +25%，并略微缓和紧张度。",
            "peace" => $"{name}  {opinion}\n休战{WorldMapEngine.PeaceTruceDays}日，保留 {count} 个占领区并中止进行中战役。",
            "peace_withdraw" => $"{name}  {opinion}  紧张{tDelta:+0;-0;0}\n休战{WorldMapEngine.PeaceTruceDays}日，归还全部 {count} 区。{rxPreview}。",
            "strike_region" => est != null
                ? StrikePreview(est)
                : $"准备向{atlas.Region(region).Name}发起进攻。",
            "abort_operation" => $"中止对{atlas.Region(region).Name}的进攻战役。\n部队撤回出发阵地，立即释放 1 条战线槽位。",
            _ => $"归还{atlas.Region(region).Name}  {opinion}  紧张{tDelta:+0;-0;0}\n撤军仅改变控制权，{rxPreview}。"
        };
    }
}
