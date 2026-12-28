using System.Text.Json.Serialization;

namespace Tide.Sim;

[JsonConverter(typeof(JsonStringEnumConverter<EconomyLawKind>))]
public enum EconomyLawKind
{
    Standard,
    CivilianBoom,
    PartialMobilization,
    WarEconomy
}

[JsonConverter(typeof(JsonStringEnumConverter<TradeLawKind>))]
public enum TradeLawKind
{
    Standard,
    OpenTrade,
    ExportFocus,
    ClosedAutarky
}

[JsonConverter(typeof(JsonStringEnumConverter<ConscriptionLawKind>))]
public enum ConscriptionLawKind
{
    StandingElite,
    ReserveCallup,
    TotalDefense
}

[JsonConverter(typeof(JsonStringEnumConverter<PolicyCardSlot>))]
public enum PolicyCardSlot
{
    Economy,
    Diplomacy,
    Military
}

public sealed record LawSpec(
    string Category,
    string Id,
    string Name,
    string Summary,
    string TradeOff,
    int PpCost);

public sealed record PolicyCardSpec(
    string Id,
    PolicyCardSlot Slot,
    string Name,
    string Summary,
    int PpCost);

public sealed record NationalFocusSpec(
    string Id,
    string Branch,
    int Tier,
    string Name,
    string? PrerequisiteId,
    int DurationDays,
    string EffectSummary,
    int EraScoreReward);

public sealed record ActiveNationalFocus(
    string Id,
    int StartDay,
    int TotalDays,
    int DaysElapsed)
{
    public int DaysRemaining => Math.Max(0, TotalDays - DaysElapsed);
    public int ProgressPct => TotalDays <= 0 ? 100 : Math.Clamp(DaysElapsed * 100 / TotalDays, 0, 100);
}

public sealed record EraMilestone(int MinScore, string Name, string BonusSummary);

public sealed record NationalPolicyState(
    int PoliticalPower = 45,
    EconomyLawKind EconomyLaw = EconomyLawKind.Standard,
    TradeLawKind TradeLaw = TradeLawKind.Standard,
    ConscriptionLawKind ConscriptionLaw = ConscriptionLawKind.StandingElite,
    string? EcoCardId = null,
    string? DipCardId = null,
    string? MilCardId = null,
    ActiveNationalFocus? ActiveFocus = null,
    string[]? CompletedFocusIds = null,
    int EraScore = 0,
    int LastLawChangeDay = -10,
    string[]? PolicyLogs = null)
{
    public bool HasFocus(string id) =>
        CompletedFocusIds != null && CompletedFocusIds.Contains(id, StringComparer.Ordinal);

    public bool IsDefaultInactive =>
        EconomyLaw == EconomyLawKind.Standard
        && TradeLaw == TradeLawKind.Standard
        && ConscriptionLaw == ConscriptionLawKind.StandingElite
        && EcoCardId == null && DipCardId == null && MilCardId == null
        && (CompletedFocusIds == null || CompletedFocusIds.Length == 0)
        && EraScore < 30;
}

public readonly record struct PolicyModifiers(
    int DailyPpBonus,
    int DailyFuelBonus,
    int DailyFuelSaving,
    int DailyGoodsDelta,
    int DailyGrainBonus,
    int PowerMwBonus,
    int DailyTreasuryBonus,
    int DailySatisfactionPermille,
    int BuildSpeedBonusPct,
    int BuildCostDiscountPct,
    int ExtraBuildSlots,
    int ExtraTradeSlots,
    int TradeYieldBonusPct,
    int TradeGoodsDiscountPct,
    int RegionalDevYieldBonusPct,
    int MilitaryCapBonus,
    int AttackBonusPct,
    int DefenseBonusPct,
    int ExtraFrontSlots,
    int SupplyCostDiscountPct,
    int RedeployOrgDiscountPct,
    int DeterDurationBonusDays,
    int UltimatumScoreBonus,
    int CharmCooldownReductionDays,
    int CharmOpinionBonus,
    int AllianceOpinionThreshold,
    int EraTierIndex,
    string EraLabel)
{
    public bool HasAnyEffect =>
        DailyPpBonus != 0 || DailyFuelBonus != 0 || DailyFuelSaving != 0 || DailyGoodsDelta != 0 || DailyGrainBonus != 0
        || PowerMwBonus != 0 || DailyTreasuryBonus != 0 || DailySatisfactionPermille != 0 || BuildSpeedBonusPct != 0
        || BuildCostDiscountPct != 0 || ExtraBuildSlots != 0 || ExtraTradeSlots != 0 || TradeYieldBonusPct != 0
        || TradeGoodsDiscountPct != 0 || RegionalDevYieldBonusPct != 0 || MilitaryCapBonus != 0 || AttackBonusPct != 0
        || DefenseBonusPct != 0 || ExtraFrontSlots != 0 || SupplyCostDiscountPct != 0 || RedeployOrgDiscountPct != 0
        || DeterDurationBonusDays != 0 || UltimatumScoreBonus != 0 || CharmCooldownReductionDays != 0
        || CharmOpinionBonus != 0 || EraTierIndex > 0;
}

/// <summary>
/// Unified Hearts of Iron IV (Political Power, Mobilization Laws, National Focus Tree) +
/// Civilization VI (Policy Card Slots, Era Score &amp; Golden Age) national governance engine.
/// Pure deterministic integer math, zero Godot deps.
/// </summary>
public static class NationalPolicyEngine
{
    public const int BaseDailyPp = 3;
    public const int MaxPoliticalPower = 300;
    public const int LawSwitchCooldownDays = 5;
    public const int LawSwitchPpCost = 20;
    public const int CardEquipPpCost = 12;

    public static readonly EraMilestone[] Eras =
    [
        new(0,   "初临时代", "积累 30 时代分进入「工业觉醒」"),
        new(30,  "工业觉醒", "全国产油 +6/日 · 工业品 +5/日 · 建造提速 +5%"),
        new(70,  "黄金时代", "全国产油 +14/日 · 工业品 +10/日 · 主粮 +10/日 · 政务点 +1/日 · 商路 +10%"),
        new(120, "潮汐纪元", "全国产油 +22/日 · 工业品 +16/日 · 主粮 +15/日 · 全军攻防 +10% · 政务点 +2/日")
    ];

    public static readonly LawSpec[] EconomyLaws =
    [
        new("经济体制", nameof(EconomyLawKind.Standard), "常规和平经济", "平衡民生与工业的基准体制（无额外惩罚）", "无修正", 0),
        new("经济体制", nameof(EconomyLawKind.CivilianBoom), "民生繁荣法案", "满意度 +0.04/日 · 政务点 +1/日 · 主粮 +12/日", "建造速度 -5%", LawSwitchPpCost),
        new("经济体制", nameof(EconomyLawKind.PartialMobilization), "准战时动员", "建设 +20% · 工业品 +10/日 · 续局财政 +10/日", "满意度 -0.02/日", LawSwitchPpCost),
        new("经济体制", nameof(EconomyLawKind.WarEconomy), "全面战时经济", "建设 +35% · 工业品 +18/日 · 军力上限 +40", "满意度 -0.04/日", LawSwitchPpCost)
    ];

    public static readonly LawSpec[] TradeLaws =
    [
        new("贸易法令", nameof(TradeLawKind.Standard), "常规双边贸易", "基准 4 条双边商路与标准关税", "无修正", 0),
        new("贸易法令", nameof(TradeLawKind.OpenTrade), "自由开放港", "商路槽位 +1 · 商路产出 +15% · 政务点 +1/日", "海运受封锁影响", LawSwitchPpCost),
        new("贸易法令", nameof(TradeLawKind.ExportFocus), "工业重点出口", "易货成本 -20% · 续局财政 +20/日", "工业品 -4/日", LawSwitchPpCost),
        new("贸易法令", nameof(TradeLawKind.ClosedAutarky), "战略自给自足", "本土开发产出 +25% · 本土产油 +10/日", "商路槽位 -1", LawSwitchPpCost)
    ];

    public static readonly LawSpec[] ConscriptionLaws =
    [
        new("战备体制", nameof(ConscriptionLawKind.StandingElite), "精锐常备军", "保持现代精兵建制与低维护消耗", "无修正", 0),
        new("战备体制", nameof(ConscriptionLawKind.ReserveCallup), "预备役动员", "国家军力上限 +80 · 全境驻防 +10%", "每日燃油 -6", LawSwitchPpCost),
        new("战备体制", nameof(ConscriptionLawKind.TotalDefense), "全民国防体系", "军力上限 +160 · 驻防 +20% · 进攻战线 +1", "工业品 -8/日 · 满意度 -0.02/日", LawSwitchPpCost)
    ];

    public static readonly PolicyCardSpec[] PolicyCards =
    [
        // Economy Slot
        new("card_eco_builders", PolicyCardSlot.Economy, "基建狂魔", "所有区域建设造价 -20% · 工期提速 +15%", CardEquipPpCost),
        new("card_eco_energy",   PolicyCardSlot.Economy, "全民节油电化", "每日基础交通耗油 -14 份（首季与续局均生效）", CardEquipPpCost),
        new("card_eco_welfare",  PolicyCardSlot.Economy, "稳价保供", "每日主粮 +20 份 · 民生满意度 +0.04/日", CardEquipPpCost),

        // Diplomacy Slot
        new("card_dip_envoy",    PolicyCardSlot.Diplomacy, "丝路使团", "外交斡旋冷却 -2 日（3日一次）· 单次好感额外 +6", CardEquipPpCost),
        new("card_dip_gunboat",  PolicyCardSlot.Diplomacy, "铁腕威慑", "海空威慑压制延长 +5 日（15日）· 所有通牒压制分 +18", CardEquipPpCost),
        new("card_dip_barter",   PolicyCardSlot.Diplomacy, "精算易货", "双边商路产油/产粮 +20% · 易货工业品支出 -20%", CardEquipPpCost),

        // Military Slot
        new("card_mil_blitz",    PolicyCardSlot.Military, "联合闪击", "我军前线进攻战力 +15% · 进攻战役压制更强", CardEquipPpCost),
        new("card_mil_fortress", PolicyCardSlot.Military, "固若金汤", "全境驻防防御战力 +18% · 守备更稳健", CardEquipPpCost),
        new("card_mil_logistics",PolicyCardSlot.Military, "现代后勤连", "战役每日油/工补给消耗 -25% · 编队调防组织度损耗减半", CardEquipPpCost)
    ];

    public static readonly NationalFocusSpec[] FocusTree =
    [
        // Branch 1: Industry & Energy
        new("foc_ind_survey", "工业能源线", 1, "全国地质大普查", null, 10,
            "永久激活全国地质油脉：每日产油 +12 · 本土区域开发产出 +15%", 10),
        new("foc_ind_grid", "工业能源线", 2, "跨区工业大动脉", "foc_ind_survey", 14,
            "全国并发施工槽位永久 +1 · 供电余量 +15 MW · 建造提速 +15%", 14),
        new("foc_ind_self", "工业能源线", 3, "全产业链自主化", "foc_ind_grid", 18,
            "每日工业品 +18 · 每日燃油 +18 · 续局控制件与财政大幅跃升", 20),

        // Branch 2: Diplomacy & Trade
        new("foc_dip_hub", "外事商贸线", 1, "远东商贸枢纽", null, 10,
            "活跃双边商路槽位永久 +1 · 全体非交战国好感立即 +8", 10),
        new("foc_dip_charter", "外事商贸线", 2, "亚太和平宪章", "foc_dip_hub", 14,
            "全球紧张度立即 -12 · 非交战国威胁 -10 · 外交斡旋冷却 -1 日", 14),
        new("foc_dip_community", "外事商贸线", 3, "现代工业共同体", "foc_dip_charter", 18,
            "战略同盟门槛降至好感 40 · 商路产出永久 +25% · 续局财政 +28/日", 20),

        // Branch 3: Defense & Deterrence
        new("foc_mil_doctrine", "国防军工线", 1, "联合作战条令", null, 10,
            "全军进攻与驻防战力永久 +10% · 现役编队立即整备至满状态", 10),
        new("foc_mil_arsenal", "国防军工线", 2, "现代军工联合体", "foc_mil_doctrine", 14,
            "国家军力上限永久 +120 · 战役补给消耗永久 -15%", 14),
        new("foc_mil_bluewater", "国防军工线", 3, "蓝水全域威慑", "foc_mil_arsenal", 18,
            "同时进攻战线永久 +1 · 威慑压制 +5 日 · 所有通牒压制分 +20", 20)
    ];

    public static NationalPolicyState GetState(WorldMapState? wm) =>
        wm?.PolicyState ?? new NationalPolicyState();

    public static NationalFocusSpec? FindFocus(string id) =>
        FocusTree.FirstOrDefault(f => f.Id == id);

    public static PolicyCardSpec? FindCard(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : PolicyCards.FirstOrDefault(c => c.Id == id);

    public static (int TierIndex, EraMilestone Milestone, EraMilestone? Next) EvaluateEra(int eraScore)
    {
        int idx = 0;
        for (int i = Eras.Length - 1; i >= 0; i--)
        {
            if (eraScore >= Eras[i].MinScore) { idx = i; break; }
        }
        return (idx, Eras[idx], idx + 1 < Eras.Length ? Eras[idx + 1] : null);
    }

    public static PolicyModifiers EvaluateModifiers(WorldMapState? wm)
    {
        var p = GetState(wm);
        if (p.IsDefaultInactive)
            return new PolicyModifiers(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 55, 0, Eras[0].Name);

        int pp = 0, fuel = 0, fuelSave = 0, goods = 0, grain = 0, mw = 0, treas = 0, sat = 0;
        int buildSpd = 0, buildDisc = 0, extraSlots = 0;
        int extraTrade = 0, tradeYield = 0, tradeGoodsDisc = 0, devYield = 0;
        int milCap = 0, atk = 0, def = 0, extraFronts = 0, supDisc = 0, redDisc = 0;
        int detDays = 0, ultScore = 0, charmCd = 0, charmOp = 0, allyThresh = 55;

        // 1. Laws
        switch (p.EconomyLaw)
        {
            case EconomyLawKind.CivilianBoom:
                sat += 4; pp += 1; grain += 12; buildSpd -= 5; break;
            case EconomyLawKind.PartialMobilization:
                buildSpd += 20; goods += 10; treas += 10; sat -= 2; break;
            case EconomyLawKind.WarEconomy:
                buildSpd += 35; goods += 18; milCap += 40; sat -= 4; break;
        }
        switch (p.TradeLaw)
        {
            case TradeLawKind.OpenTrade:
                extraTrade += 1; tradeYield += 15; pp += 1; break;
            case TradeLawKind.ExportFocus:
                tradeGoodsDisc += 20; treas += 20; goods -= 4; break;
            case TradeLawKind.ClosedAutarky:
                devYield += 25; fuel += 10; extraTrade -= 1; break;
        }
        switch (p.ConscriptionLaw)
        {
            case ConscriptionLawKind.ReserveCallup:
                milCap += 80; def += 10; fuel -= 6; break;
            case ConscriptionLawKind.TotalDefense:
                milCap += 160; def += 20; extraFronts += 1; goods -= 8; sat -= 2; break;
        }

        // 2. Policy Cards
        if (p.EcoCardId == "card_eco_builders") { buildDisc += 20; buildSpd += 15; }
        else if (p.EcoCardId == "card_eco_energy") { fuelSave += 14; }
        else if (p.EcoCardId == "card_eco_welfare") { grain += 20; sat += 4; }

        if (p.DipCardId == "card_dip_envoy") { charmCd += 2; charmOp += 6; }
        else if (p.DipCardId == "card_dip_gunboat") { detDays += 5; ultScore += 18; }
        else if (p.DipCardId == "card_dip_barter") { tradeYield += 20; tradeGoodsDisc += 20; }

        if (p.MilCardId == "card_mil_blitz") { atk += 15; }
        else if (p.MilCardId == "card_mil_fortress") { def += 18; }
        else if (p.MilCardId == "card_mil_logistics") { supDisc += 25; redDisc += 50; }

        // 3. Completed National Focuses
        if (p.HasFocus("foc_ind_survey")) { fuel += 12; devYield += 15; }
        if (p.HasFocus("foc_ind_grid")) { extraSlots += 1; mw += 15; buildSpd += 15; }
        if (p.HasFocus("foc_ind_self")) { goods += 18; fuel += 18; treas += 16; }

        if (p.HasFocus("foc_dip_hub")) { extraTrade += 1; }
        if (p.HasFocus("foc_dip_charter")) { charmCd += 1; }
        if (p.HasFocus("foc_dip_community")) { allyThresh = 40; tradeYield += 25; treas += 28; }

        if (p.HasFocus("foc_mil_doctrine")) { atk += 10; def += 10; }
        if (p.HasFocus("foc_mil_arsenal")) { milCap += 120; supDisc += 15; }
        if (p.HasFocus("foc_mil_bluewater")) { extraFronts += 1; detDays += 5; ultScore += 20; }

        // 4. Era Score Tiers
        var (eraIdx, era, _) = EvaluateEra(p.EraScore);
        if (eraIdx == 1) { fuel += 6; goods += 5; buildSpd += 5; }
        else if (eraIdx == 2) { fuel += 14; goods += 10; grain += 10; pp += 1; tradeYield += 10; }
        else if (eraIdx >= 3) { fuel += 22; goods += 16; grain += 15; atk += 10; def += 10; pp += 2; tradeYield += 15; }

        return new PolicyModifiers(
            DailyPpBonus: pp,
            DailyFuelBonus: fuel,
            DailyFuelSaving: fuelSave,
            DailyGoodsDelta: goods,
            DailyGrainBonus: grain,
            PowerMwBonus: mw,
            DailyTreasuryBonus: treas,
            DailySatisfactionPermille: sat,
            BuildSpeedBonusPct: buildSpd,
            BuildCostDiscountPct: Math.Min(45, buildDisc),
            ExtraBuildSlots: extraSlots,
            ExtraTradeSlots: extraTrade,
            TradeYieldBonusPct: tradeYield,
            TradeGoodsDiscountPct: Math.Min(45, tradeGoodsDisc),
            RegionalDevYieldBonusPct: devYield,
            MilitaryCapBonus: milCap,
            AttackBonusPct: atk,
            DefenseBonusPct: def,
            ExtraFrontSlots: extraFronts,
            SupplyCostDiscountPct: Math.Min(45, supDisc),
            RedeployOrgDiscountPct: Math.Min(50, redDisc),
            DeterDurationBonusDays: detDays,
            UltimatumScoreBonus: ultScore,
            CharmCooldownReductionDays: charmCd,
            CharmOpinionBonus: charmOp,
            AllianceOpinionThreshold: allyThresh,
            EraTierIndex: eraIdx,
            EraLabel: era.Name);
    }

    public static (bool Ok, WorldMapState NextState, string Message) TrySetLaw(
        WorldMapState state, int day, EconomyLawKind? eco = null, TradeLawKind? trade = null, ConscriptionLawKind? con = null)
    {
        var cur = GetState(state);
        bool changingEco = eco != null && eco.Value != cur.EconomyLaw;
        bool changingTrade = trade != null && trade.Value != cur.TradeLaw;
        bool changingCon = con != null && con.Value != cur.ConscriptionLaw;
        if (!changingEco && !changingTrade && !changingCon)
            return (false, state, "所选国家法令与当前生效体制一致。");

        if ((eco.HasValue ? 1 : 0) + (trade.HasValue ? 1 : 0) + (con.HasValue ? 1 : 0) != 1 ||
            (eco.HasValue && !Enum.IsDefined(eco.Value)) || (trade.HasValue && !Enum.IsDefined(trade.Value)) ||
            (con.HasValue && !Enum.IsDefined(con.Value)))
            return (false, state, "每次只能调整一项有效法令。");

        int cdLeft = cur.LastLawChangeDay + LawSwitchCooldownDays - day;
        if (cdLeft > 0)
            return (false, state, $"法令切换冷却中，还需 {cdLeft} 日（第 {cur.LastLawChangeDay + LawSwitchCooldownDays} 日可再调整）。");

        int cost = LawSwitchPpCost;
        if (cur.PoliticalPower < cost)
            return (false, state, $"政务点不足：切换法令需 {cost} 点（当前 {cur.PoliticalPower} 点，每日自然恢复 +{BaseDailyPp}）。");

        string label = changingEco ? EconomyLaws.Single(l => l.Id == eco!.Value.ToString()).Name
            : changingTrade ? TradeLaws.Single(l => l.Id == trade!.Value.ToString()).Name
            : ConscriptionLaws.Single(l => l.Id == con!.Value.ToString()).Name;

        var nextPol = cur with
        {
            PoliticalPower = cur.PoliticalPower - cost,
            EconomyLaw = eco ?? cur.EconomyLaw,
            TradeLaw = trade ?? cur.TradeLaw,
            ConscriptionLaw = con ?? cur.ConscriptionLaw,
            LastLawChangeDay = day,
            PolicyLogs = AppendPolicyLog(cur.PolicyLogs, $"第{day}日 · 颁布法令「{label}」")
        };
        int capacity = WorldMapEngine.GetMaxActiveTradeDeals(state with { PolicyState = nextPol });
        if (changingTrade && WorldMapEngine.GetActiveTradeDeals(state).Length > capacity)
            return (false, state, $"新法令最多允许 {capacity} 条商路，请先到商贸外事中止多余商路。");
        return (true, state with { PolicyState = nextPol }, $"已颁布国家法令「{label}」（消耗 {cost} 政务点，即刻生效）。");
    }

    public static (bool Ok, WorldMapState NextState, string Message) TryEquipCard(
        WorldMapState state, int day, string cardId)
    {
        var spec = FindCard(cardId);
        if (spec == null) return (false, state, $"未知政策卡：{cardId}");
        var cur = GetState(state);
        string? existing = spec.Slot switch
        {
            PolicyCardSlot.Economy => cur.EcoCardId,
            PolicyCardSlot.Diplomacy => cur.DipCardId,
            _ => cur.MilCardId
        };
        if (existing == spec.Id) return (false, state, $"政策卡「{spec.Name}」已在当前槽位生效中。");
        if (cur.PoliticalPower < spec.PpCost)
            return (false, state, $"政务点不足：装配政策卡需 {spec.PpCost} 点（当前 {cur.PoliticalPower} 点）。");

        var nextPol = spec.Slot switch
        {
            PolicyCardSlot.Economy => cur with { PoliticalPower = cur.PoliticalPower - spec.PpCost, EcoCardId = spec.Id },
            PolicyCardSlot.Diplomacy => cur with { PoliticalPower = cur.PoliticalPower - spec.PpCost, DipCardId = spec.Id },
            _ => cur with { PoliticalPower = cur.PoliticalPower - spec.PpCost, MilCardId = spec.Id }
        };
        nextPol = nextPol with { PolicyLogs = AppendPolicyLog(cur.PolicyLogs, $"第{day}日 · 启用政策卡「{spec.Name}」") };
        return (true, state with { PolicyState = nextPol }, $"已装配政策卡「{spec.Name}」：{spec.Summary}。");
    }

    public static (bool Ok, WorldMapState NextState, string Message) TryStartFocus(
        WorldMapState state, int day, string focusId)
    {
        var spec = FindFocus(focusId);
        if (spec == null) return (false, state, $"未知国家战略国策：{focusId}");
        var cur = GetState(state);
        if (cur.HasFocus(spec.Id)) return (false, state, $"国策「{spec.Name}」已完成，永久增益已生效。");
        if (cur.ActiveFocus != null)
            return (false, state, $"当前正在推进国策「{FindFocus(cur.ActiveFocus.Id)?.Name ?? cur.ActiveFocus.Id}」（剩 {cur.ActiveFocus.DaysRemaining} 日）。");
        if (spec.PrerequisiteId != null && !cur.HasFocus(spec.PrerequisiteId))
            return (false, state, $"须先完成前置国策「{FindFocus(spec.PrerequisiteId)?.Name ?? spec.PrerequisiteId}」。");

        var nextPol = cur with
        {
            ActiveFocus = new ActiveNationalFocus(spec.Id, day, spec.DurationDays, 0),
            PolicyLogs = AppendPolicyLog(cur.PolicyLogs, $"第{day}日 · 启动国策「{spec.Name}」（{spec.DurationDays}日）")
        };
        return (true, state with { PolicyState = nextPol }, $"已确立国家国策「{spec.Name}」（工期 {spec.DurationDays} 日）：{spec.EffectSummary}");
    }

    public static WorldMapState AwardEraScore(WorldMapState state, int delta)
    {
        if (delta <= 0) return state;
        var cur = GetState(state);
        return state with { PolicyState = cur with { EraScore = cur.EraScore + delta } };
    }

    internal static (NationalPolicyState? NextPolicy, List<WorldOperationLog> FocusLogs, int TensionDelta, int GlobalOpinionDelta, int GlobalThreatDelta, bool RefreshFormations)
        AdvanceOneDay(WorldMapState state, int day)
    {
        var cur = state.PolicyState;
        if (cur == null) return (null, [], 0, 0, 0, false);

        var mods = EvaluateModifiers(state);
        int nextPp = Math.Min(MaxPoliticalPower, cur.PoliticalPower + Math.Max(1, BaseDailyPp + mods.DailyPpBonus));
        var active = cur.ActiveFocus;
        var completed = cur.CompletedFocusIds ?? [];
        int eraScore = cur.EraScore;
        var logs = cur.PolicyLogs;
        var opLogs = new List<WorldOperationLog>();
        int tensionDelta = 0, opDelta = 0, thDelta = 0;
        bool refreshForms = false;

        if (active != null)
        {
            int elapsed = active.DaysElapsed + 1;
            if (elapsed >= active.TotalDays)
            {
                var spec = FindFocus(active.Id);
                completed = completed.Append(active.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                eraScore += spec?.EraScoreReward ?? 10;
                string title = spec?.Name ?? active.Id;
                string eff = spec?.EffectSummary ?? "永久国家精神已解锁";
                logs = AppendPolicyLog(logs, $"第{day}日 · 国策完成「{title}」（时代分 +{spec?.EraScoreReward ?? 10}）");
                opLogs.Add(new WorldOperationLog(day, WorldMapEngine.PlayerNationCode, WorldMapEngine.PlayerNationCode,
                    "CHN_EAST", "国策完成", $"【国家国策完成】「{title}」已全面落地！{eff}", false));

                if (active.Id == "foc_dip_hub") opDelta += 8;
                else if (active.Id == "foc_dip_charter") { tensionDelta -= 12; thDelta -= 10; }
                else if (active.Id == "foc_mil_doctrine") refreshForms = true;

                active = null;
            }
            else
            {
                active = active with { DaysElapsed = elapsed };
            }
        }

        var next = cur with
        {
            PoliticalPower = nextPp,
            ActiveFocus = active,
            CompletedFocusIds = completed.Length > 0 ? completed : null,
            EraScore = eraScore,
            PolicyLogs = logs
        };
        return (next, opLogs, tensionDelta, opDelta, thDelta, refreshForms);
    }

    private static string[] AppendPolicyLog(string[]? existing, string line)
    {
        var arr = existing ?? [];
        if (arr.Length < 12) return [.. arr, line];
        var next = new string[12];
        Array.Copy(arr, arr.Length - 11, next, 0, 11);
        next[11] = line;
        return next;
    }
}
