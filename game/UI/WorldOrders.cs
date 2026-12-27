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
    private readonly Button trade, deter, war, strike, confirm, cancel, withdraw, redeployBtn;
    private readonly Label note, homePrompt, homeGarrisonLabel;
    private readonly Button[] shortcuts;
    private WorldMapState state = null!;
    private string region = "", target = "";
    private string? pending, lesson;
    private WorldSupplyCost available;
    public event Action<string, string, string>? Confirmed;
    public event Action<string>? DeploymentRequested;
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
        trade = Order("商贸协定", 8, 9, 92, () => Preview("trade"));
        deter = Order("海空威慑", 107, 9, 92, () => Preview("deter"));
        war = Order("宣战", 206, 9, 92, () => Preview(AtWar ? "peace" : "declare_war"));
        strike = Order("", 8, 52, 290, () =>
        {
            if (HasPlayerOpOnRegion) Preview("abort_operation");
            else Preview(Occupied ? "liberate_return" : "strike_region");
        });
        note = ThemeTokens.MakeLabel(this, "", 10, 94, 286, 78, 12, ThemeTokens.Paper, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);
        confirm = Order("确认", 8, 178, 194, Commit);
        cancel = Order("取消", 210, 178, 88, Cancel);
        withdraw = Order("", 8, 52, 290, () => Preview(pending == "peace_withdraw" ? "peace" : "peace_withdraw"));
        shortcuts =
        [
            Order("燃油合同", 8, 178, 92, () => ContractRequested?.Invoke()),
            Order("七国交涉", 107, 178, 92, () => DiplomacyRequested?.Invoke()),
            Order("军务部署", 206, 178, 92, () =>
            {
                if (Occupied) DeploymentRequested?.Invoke(region);
                else MilitaryRequested?.Invoke();
            })
        ];
        homePrompt = ThemeTokens.MakeLabel(this,
            "本土与实控防区指挥",
            10, 8, 286, 22, 13, ThemeTokens.GoldBright, font);
        homeGarrisonLabel = ThemeTokens.MakeLabel(this,
            "",
            10, 30, 286, 32, 11, ThemeTokens.Mint, font, HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        redeployBtn = Order("选择编队调防", 8, 61, 290, () => DeploymentRequested?.Invoke(region));
    }

    private bool AtWar => state.NationRelations.GetValueOrDefault(target) == WorldDiplomaticStatus.AtWar;
    private bool Occupied => target != "CHN" && state.RegionControllers[region] == "CHN";
    private ActiveWorldOperation? ActiveOpOnRegion => WorldMapEngine.FindActiveOperationForRegion(state, region);
    private bool HasPlayerOpOnRegion => ActiveOpOnRegion is { IsPlayerAttack: true };

    public void Bind(WorldMapState next, string id, string? required = null, WorldSupplyCost supply = default)
    {
        if (next != state || region != id || required != lesson) pending = null;
        state = next;
        region = id;
        lesson = required;
        available = supply;
        target = state.RegionControllers[id] == "CHN" ? atlas.Region(id).OwnerCode : state.RegionControllers[id];
        Render();
    }

    public bool CancelPreview()
    {
        if (pending == null) return false;
        Cancel();
        return true;
    }

    private void Cancel() { pending = null; Render(); }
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
        Confirmed?.Invoke(kind, target, region);
        Render();
    }

    private void Render()
    {
        int curDay = state.CurrentDay;
        bool home = target == "CHN", reviewing = pending != null;
        confirm.Visible = cancel.Visible = reviewing;
        foreach (var shortcut in shortcuts) shortcut.Visible = !reviewing && lesson == null;
        homePrompt.Visible = home;
        homeGarrisonLabel.Visible = home;
        redeployBtn.Visible = home && lesson == null;
        trade.Visible = deter.Visible = war.Visible = !home;

        if (home)
        {
            var regDef = atlas.Region(region);
            var forms = WorldMapEngine.GetFormations(state);
            var stationed = forms.Where(f => WorldMapEngine.IsStationed(state, f, region)).ToArray();
            homePrompt.Text = $"驻防兵力 {WorldMapEngine.GarrisonPower(atlas, state, region)}  ·  {regDef.Name}";
            homeGarrisonLabel.Text = stationed.Length > 0
                ? "部队   " + string.Join("  ", stationed.Select(f => f.Id))
                : "仅有基础守备，暂无常驻编队";
            int countReady = forms.Count(f => WorldMapEngine.TransferBlock(state, f, regDef) == null);
            redeployBtn.Text = $"选择编队调防  ·  可调入 {countReady} 支";
            ThemeTokens.StyleButton(redeployBtn, primary: countReady > 0 && stationed.Length == 0);
        }
        if (lesson == "deploy") shortcuts[2].Visible = !reviewing;
        shortcuts[2].Text = Occupied ? "调防增援" : "军务部署";
        ThemeTokens.StyleButton(shortcuts[2], primary: Occupied && (lesson == "deploy" || ActiveOpOnRegion != null));

        bool embargo = state.NationRelations.GetValueOrDefault(target) == WorldDiplomaticStatus.Embargoed;
        bool partner = state.NationRelations.GetValueOrDefault(target) is WorldDiplomaticStatus.TradePartner or WorldDiplomaticStatus.Allied;
        var est = !home && !Occupied ? WorldMapEngine.EstimateOperationPlan(atlas, state, region) : null;
        bool reachable = est is { Reachable: true };
        bool eliminated = !home && !state.RegionControllers.ContainsValue(target);
        int declareCooldownLeft = Math.Max(0, state.NextWarDeclareDay - curDay);
        int truceLeft = Math.Max(0, WorldMapEngine.GetTruceUntilDay(state, target) - curDay);
        int prepLeft = AtWar ? Math.Max(0, WorldMapEngine.GetWarReadyDay(state, target) - curDay) : 0;
        int playerOpsCount = WorldMapEngine.GetPlayerActiveOperations(state).Length;
        bool frontFull = playerOpsCount >= WorldMapEngine.MaxConcurrentPlayerOps;
        var opHere = ActiveOpOnRegion;

        bool Allows(string kind) => lesson == null || lesson == kind;
        trade.Disabled = home || eliminated || embargo || partner || AtWar || !Allows("trade");
        trade.Text = embargo ? "贸易禁运" : partner ? "已签约" : "商贸协定";
        deter.Disabled = home || AtWar || !Allows("deter") ||
            state.RecentOps.Any(o => o.Day == curDay && o.TargetCode == target && o.ActionLabel == "战略威慑");

        if (AtWar)
        {
            war.Disabled = home || !Allows("peace");
            war.Text = "停战谈判";
        }
        else if (eliminated)
        {
            war.Disabled = true;
            war.Text = "无实控区";
        }
        else if (declareCooldownLeft > truceLeft)
        {
            war.Disabled = true;
            war.Text = $"冷却·剩{declareCooldownLeft}日";
        }
        else if (truceLeft > 0)
        {
            war.Disabled = true;
            war.Text = $"休战·剩{truceLeft}日";
        }
        else
        {
            war.Disabled = home || !Allows("declare_war");
            war.Text = "正式宣战";
        }

        if (home)
        {
            strike.Disabled = true;
            strike.Text = "点击地图上的外国领土或国名";
        }
        else if (HasPlayerOpOnRegion && opHere != null)
        {
            strike.Disabled = !Allows("abort_operation") && lesson != null;
            strike.Text = $"中止进攻 · 进度 {opHere.ProgressPct}%（剩{opHere.DaysRemaining}日）";
        }
        else if (Occupied)
        {
            strike.Disabled = !Allows("liberate_return");
            strike.Text = "撤军归还该区  ·  好感 +25";
        }
        else if (!AtWar)
        {
            strike.Disabled = true;
            strike.Text = "先宣战，再进攻临海或接壤地区";
        }
        else if (prepLeft > 0)
        {
            strike.Disabled = true;
            strike.Text = $"战备展开中 · 还需 {prepLeft} 日";
        }
        else if (!reachable)
        {
            strike.Disabled = true;
            strike.Text = "无法进攻，需先控制相邻地区";
        }
        else if (frontFull)
        {
            strike.Disabled = true;
            strike.Text = $"战线已满 ({playerOpsCount}/{WorldMapEngine.MaxConcurrentPlayerOps}) · 请推进时间";
        }
        else
        {
            strike.Disabled = est?.AttackPower <= 0 || !Allows("strike_region");
            int days = est?.TotalDays ?? 6;
            strike.Text = est?.BlockedReason ?? $"进攻  ·  {atlas.Region(region).Name}（预计{days}日）";
        }

        ThemeTokens.StyleButton(trade, primary: lesson == "trade");
        ThemeTokens.StyleButton(war, primary: AtWar || lesson == "declare_war", danger: !AtWar && !war.Disabled);
        ThemeTokens.StyleButton(strike, primary: !strike.Disabled && !Occupied && !HasPlayerOpOnRegion, danger: HasPlayerOpOnRegion);

        int count = atlas.Regions.Count(r => r.OwnerCode == target && state.RegionControllers[r.Id] == "CHN");
        withdraw.Visible = (pending is "peace" or "peace_withdraw") && count > 0;
        strike.Visible = !home && !withdraw.Visible;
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
                "deter" => "确认威慑",
                "strike_region" => "确认进攻",
                "abort_operation" => "确认中止进攻",
                _ => "确认撤军"
            };
            ThemeTokens.StyleButton(confirm, primary: pending != "declare_war" && pending != "abort_operation",
                danger: pending is "declare_war" or "abort_operation");
            note.Text = result.Success ? PreviewText(pending!, result, count, est) : result.Message;
        }
        else
        {
            if (home)
            {
                note.Text = "点击任意外国领土可签约、威慑或宣战。\n下方快捷入口可直达合同、交涉与三军战备。";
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
                    note.Text = $"驻防兵力 {WorldMapEngine.GarrisonPower(atlas, state, region)}  ·  点「调防增援」加强防守。\n归还本区将撤走驻军并取消从这里发起的攻势。";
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
                    note.Text = $"禁运中 · 威胁 {th}，好感 {state.NationOpinions[target]}\n全面停战后每 5 日复核。威胁低于 35 且好感高于 -30 时解除。";
                else if (partner)
                {
                    note.Text = $"协定有效。续局可出口工业品，首季进口燃油需签合同。\n{statusHint}威胁 {th} · {rxNote ?? "双边关系稳定"}。";
                }
                else
                {
                    note.Text = $"宣战冷却 {WorldMapEngine.WarDeclareCooldownDays} 日 · 战前展开 {WorldMapEngine.WarPrepDays} 日。\n{statusHint}威胁 {th} · {rxNote ?? "尚未表态，可商贸或威慑"}。";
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
        return $"{est.GroundId} + {est.SupportId}   {atlas.Region(est.OriginRegionId).Name} · {est.TotalDays}日\n" +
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

        return kind switch
        {
            "trade" => $"{name}  {opinion}\n续局增加工业品出口需求。首季供油需另签燃油合同。",
            "declare_war" => $"{name}  {opinion}  紧张{tDelta:+0;-0;0}\n展开{WorldMapEngine.WarPrepDays}日 · 冷却{WorldMapEngine.WarDeclareCooldownDays}日。{rxPreview}。",
            "deter" => $"{name}  {opinion}  紧张{tDelta:+0;-0;0}\n{(next.NationRelations[target] == WorldDiplomaticStatus.Embargoed ? "对方将维持或实施禁运" : "威慑不占领领土")}。威胁升至 {WorldMapEngine.GetNationThreat(next, target)}。",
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
