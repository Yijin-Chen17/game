using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tide.Sim;

[JsonConverter(typeof(JsonStringEnumConverter<WorldDiplomaticStatus>))]
public enum WorldDiplomaticStatus
{
    Neutral,
    TradePartner,
    Allied,
    Embargoed,
    AtWar
}

[JsonConverter(typeof(JsonStringEnumConverter<WorldReactionKind>))]
public enum WorldReactionKind
{
    Condemn,
    CancelTrade,
    Embargo,
    Mobilize,
    JoinCoalition,
    MilitaryAid,
    CoalitionWar,
    CounterAttack,
    PeaceOverture,
    ApproveRestraint
}

public sealed record WorldNationDef(
    string Code,
    string Name,
    string CapitalName,
    double CapitalX,
    double CapitalY,
    string ColorHex,
    string EraLabel,
    int MilitaryPower,
    int IndustryPower,
    int PopulationMillions,
    int OilOutput,
    string Summary,
    int InitialRelation);

public sealed record WorldRegionDef(
    string Id,
    string Name,
    string OwnerCode,
    double CenterX,
    double CenterY,
    int StrategicValue,
    int OilYield,
    int IndustryYield,
    string[] Neighbors,
    bool IsCoastal,
    double[][] Polygon)
{
    public string[] LandNeighbors { get; init; } = [];
    public double[][][] Islands { get; init; } = [];
    public IEnumerable<double[][]> Outlines => Islands.Prepend(Polygon);
}

public sealed record WorldAtlas(
    string Id,
    string Name,
    string Version,
    WorldNationDef[] Nations,
    WorldRegionDef[] Regions)
{
    public double[][][] Background { get; init; } = [];
    public const string FileName = "world_1936.json";

    public WorldNationDef Nation(string code) => Nations.Single(n => n.Code == code);
    public WorldNationDef? FindNation(string code) => Nations.FirstOrDefault(n => n.Code == code);
    public WorldRegionDef Region(string id) => Regions.Single(r => r.Id == id);
    public WorldRegionDef? FindRegion(string id) => Regions.FirstOrDefault(r => r.Id == id);

    private static readonly Lazy<WorldAtlas> BuiltIn = new(() =>
    {
        using var reader = new StreamReader(typeof(WorldAtlas).Assembly.GetManifestResourceStream(FileName)!);
        return Load(reader.ReadToEnd());
    });
    public static WorldAtlas Default => BuiltIn.Value;

    public static WorldAtlas Load(string json)
    {
        var atlas = JsonSerializer.Deserialize<WorldAtlas>(json, Scenario.JsonOptions)
            ?? throw new InvalidDataException("1936 全球地图数据为空");
        atlas.Validate();
        return atlas;
    }

    public void Validate()
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }

        Require(Nations.Length >= 14, $"全球国家数量须不少于 14，当前 {Nations.Length}");
        Require(Regions.Length >= 24, $"全球政区数量须不少于 24，当前 {Regions.Length}");

        var nationCodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var n in Nations)
        {
            Require(!string.IsNullOrWhiteSpace(n.Code), "国家代码为空");
            Require(nationCodes.Add(n.Code), $"国家代码重复：{n.Code}");
            Require(n.CapitalX is >= 0.0 and <= 1.0 && n.CapitalY is >= 0.0 and <= 1.0, $"首都坐标越界：{n.Code}");
            Require(n.InitialRelation is >= -100 and <= 100, $"初始关系值越界：{n.Code}");
            Require(n.MilitaryPower >= 0 && n.IndustryPower >= 0 && n.PopulationMillions >= 0 && n.OilOutput >= 0,
                $"国家实力参数不能为负：{n.Code}");
        }

        Require(nationCodes.Contains(WorldMapEngine.PlayerNationCode), "全球地图必须包含现代中国（CHN）");

        var regionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in Regions)
        {
            Require(!string.IsNullOrWhiteSpace(r.Id), "政区 ID 为空");
            Require(regionIds.Add(r.Id), $"政区 ID 重复：{r.Id}");
            Require(nationCodes.Contains(r.OwnerCode), $"政区归属国家无效：{r.Id} -> {r.OwnerCode}");
            Require(r.CenterX is >= 0.0 and <= 1.0 && r.CenterY is >= 0.0 and <= 1.0, $"政区中心坐标越界：{r.Id}");
            Require(r.StrategicValue is >= 1 and <= 10, $"政区战略价值越界：{r.Id}");
            Require(r.OilYield >= 0 && r.IndustryYield >= 0, $"政区产出不能为负：{r.Id}");
            Require(r.LandNeighbors.All(r.Neighbors.Contains), $"陆路连接无效：{r.Id}");
            Require(r.Polygon.Length >= 5, $"政区多边形顶点不足：{r.Id}");
            foreach (var ring in r.Outlines) ValidateRing(ring, r.Id);
        }
        foreach (var ring in Background) ValidateRing(ring, "background");

        static void ValidateRing(double[][] ring, string id)
        {
            Require(ring.Length >= 3, $"轮廓顶点不足：{id}");
            foreach (var pt in ring)
            {
                Require(pt.Length == 2 && pt[0] is >= 0.0 and <= 1.0 && pt[1] is >= 0.0 and <= 1.0,
                    $"政区多边形坐标越界：{id}");
            }
        }

        foreach (var r in Regions)
        {
            foreach (var nb in r.Neighbors)
            {
                Require(nb != r.Id && regionIds.Contains(nb), $"政区邻接关系无效：{r.Id} -> {nb}");
            }
        }
    }
}

public sealed record WorldOperationLog(
    int Day,
    string ActorCode,
    string TargetCode,
    string RegionId,
    string ActionLabel,
    string Summary,
    bool IsWarEvent);

public sealed record WorldReactionEvent(
    int Day,
    string NationCode,
    string NationName,
    WorldReactionKind Kind,
    string Title,
    string Detail,
    int OpinionDelta,
    int ThreatDelta,
    bool IsSevere);

public sealed record ActiveWorldOperation(
    string Id,
    string AttackerCode,
    string DefenderCode,
    string OriginRegionId,
    string TargetRegionId,
    string AssaultMode,
    int StartDay,
    int TotalDays,
    int DaysElapsed,
    int AttackerLossSoFar,
    int DefenderLossSoFar,
    string CurrentPhaseLabel,
    string[] PhaseLog,
    bool IsPlayerAttack,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int SupplyDelayDays = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int PlannedAttackerLoss = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int PlannedDefenderLoss = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int LaunchReadiness = 0)
{
    public int DaysRemaining => Math.Max(0, TotalDays - DaysElapsed);
    public int ProgressPct => TotalDays <= 0 ? 100 : Math.Clamp(DaysElapsed * 100 / TotalDays, 0, 100);
}

public sealed record WorldBattleReport(
    string OperationId,
    int StartDay,
    int EndDay,
    string AttackerCode,
    string DefenderCode,
    string OriginRegionId,
    string TargetRegionId,
    string RegionName,
    string AssaultMode,
    bool AttackerWon,
    bool IsPlayerAttack,
    int AttackerLoss,
    int DefenderLoss,
    int TensionDelta,
    string Headline,
    string Summary,
    string[] PhaseLog,
    WorldReactionEvent[] Reactions);

public sealed record RegionSupplyStatus(
    bool Supplied,
    bool IsEncircled,
    string? SupplyHubId,
    int PathHops,
    int CombatModifierPct,
    string Label);

public sealed record WorldOperationEstimate(
    bool Reachable,
    string OriginRegionId,
    string AssaultMode,
    int TotalDays,
    int EstAttackerLoss,
    int EstDefenderLoss,
    WorldSupplyCost Supply = default,
    int AttackPower = 0,
    int DefensePower = 0,
    string GroundId = "",
    string SupportId = "",
    string? BlockedReason = null,
    int LaunchReadiness = 0,
    bool StagedAtOrigin = false,
    bool TargetEncircled = false);

public readonly record struct WorldSupplyCost(int Fuel, int Goods)
{
    public static WorldSupplyCost For(WorldRegionDef target, string origin) =>
        target.LandNeighbors.Contains(origin) ? new(60, 18) : new(100, 22);
}

[JsonConverter(typeof(JsonStringEnumConverter<TradeDealKind>))]
public enum TradeDealKind
{
    IndustrialTrade,
    OilBarter,
    GrainRawTrade,
    ForcedOilConcession
}

public sealed record ActiveTradeDeal(
    string Id,
    string NationCode,
    TradeDealKind Kind,
    int StartDay,
    int ExpiresDay,
    int DailyFuelIn,
    int DailyGrainIn,
    int DailyGoodsOut,
    int DailyTreasuryIn)
{
    public bool IsTimed => ExpiresDay > 0;
    public int DaysRemaining(int currentDay) => ExpiresDay <= 0 ? 0 : Math.Max(0, ExpiresDay - currentDay);
}

public readonly record struct DailyTradeFlow(
    int FuelIn,
    int GrainIn,
    int GoodsOut,
    int TreasuryIn,
    int ActiveDealCount);

public sealed record UltimatumEvaluation(
    bool CanIssue,
    bool WillYield,
    int PowerRatio,
    string VerdictLabel,
    string Reason);

public readonly record struct WorldBattleTick(string RegionId, int EnemyLoss, int PlayerLoss);

public sealed record WorldDayAdvanceResult(
    WorldMapState State,
    WorldBattleReport[] CompletedBattles,
    WorldReactionEvent[] Reactions,
    WorldOperationLog[] NewLogs)
{
    public WorldBattleTick[] Ticks { get; init; } = [];
    public string[] CompletedBuildRegions { get; init; } = [];
    public bool ShouldPause => CompletedBattles.Length > 0 || Reactions.Any(r => r.IsSevere)
        || NewLogs.Any(l => l.ActionLabel is "等待补给" or "战役中止");
}

public sealed record WorldFormation(
    string Id,
    string Name,
    MilitaryDomain Domain,
    string RegionId,
    int Org = 100,
    int Condition = 100,
    string? AssignedOpId = null,
    string StatusLabel = "战备待命",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ReadyDay = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Xp = 0);

public sealed record WorldMapState(
    Dictionary<string, string> RegionControllers,
    Dictionary<string, WorldDiplomaticStatus> NationRelations,
    Dictionary<string, int> NationOpinions,
    Dictionary<string, int> NationStrength,
    WorldOperationLog[] RecentOps,
    int CurrentDay = 0,
    int WorldTension = 10,
    int NextWarDeclareDay = 0,
    Dictionary<string, int>? WarStartDays = null,
    Dictionary<string, int>? WarReadyDays = null,
    Dictionary<string, int>? TruceUntilDays = null,
    Dictionary<string, int>? NationThreat = null,
    Dictionary<string, string>? NationReactionNotes = null,
    string[]? CoalitionMembers = null,
    ActiveWorldOperation[]? ActiveOperations = null,
    WorldBattleReport[]? BattleReports = null,
    WorldReactionEvent[]? RecentReactions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, int>? InterventionDays = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    WorldFormation[]? Formations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, RegionDevelopmentState>? RegionDevelopments = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ActiveRegionBuild[]? ActiveRegionBuilds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ActiveTradeDeal[]? ActiveTradeDeals = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, int>? DeterredUntilDays = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, int>? CharmCooldownDays = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    NationalPolicyState? PolicyState = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, int>? IntelUntilDays = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, int>? RegionCompliance = null)
{
    // Derived from the campaign ledger on load. Grand-campaign days can outlive that ledger.
    [JsonIgnore] public FleetDuty? Fleet { get; init; }
}

public readonly record struct FleetDuty(string UnitId, int ThroughDay)
{
    public string Mission => UnitId == "S1" ? "远洋护航" : "近海救援";
}

public sealed record WorldActionResult(
    bool Success,
    WorldMapState State,
    string Message,
    WorldOperationLog? LogEntry = null,
    WorldReactionEvent[]? Reactions = null,
    ActiveWorldOperation? StartedOperation = null);

/// <summary>
/// Pure C# 1936 global political map, diplomatic posture, timed multi-phase warfare,
/// and third-party nation reaction AI engine.
/// Deterministic integer math; non-mutating state transitions suitable for SessionSnapshot persistence.
/// </summary>
public static class WorldMapEngine
{
    public const string PlayerNationCode = "CHN";
    public const int MaxRecentOps = 24;
    public const int MaxRecentReactions = 32;
    public const int MaxBattleReports = 16;

    public const int SupplyDelayLimit = 3;
    public const int InterventionNoticeDays = 3;
    public const int WarDeclareCooldownDays = 5;
    public const int WarPrepDays = 2;
    public const int PeaceTruceDays = 15;
    public const int MaxConcurrentPlayerOps = 2;
    public const int MaxConcurrentEnemyCounterOps = 2;
    public const int CounterAttackTotalDays = 5;
    public const int MaxActiveTradeDeals = 4;
    public const int DeterrenceDurationDays = 10;
    public const int DiplomaticCharmCooldownDays = 5;
    public const int ForcedConcessionDays = 20;

    private static readonly string[] CommonwealthCodes = ["GBR", "CAN", "AUS"];
    private static readonly string[] AmericasCodes = ["USA", "CAN", "MEX", "BRA", "ARG"];
    private static readonly string[] OilWatchCodes = ["GBR", "USA", "FRA", "JPN", "HOL"];

    public static WorldMapState CreateInitial(WorldAtlas atlas)
    {
        var controllers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var r in atlas.Regions.OrderBy(r => r.Id, StringComparer.Ordinal))
            controllers[r.Id] = r.OwnerCode;

        var relations = new Dictionary<string, WorldDiplomaticStatus>(StringComparer.Ordinal);
        var opinions = new Dictionary<string, int>(StringComparer.Ordinal);
        var strength = new Dictionary<string, int>(StringComparer.Ordinal);
        var threat = new Dictionary<string, int>(StringComparer.Ordinal);
        var notes = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var n in atlas.Nations.OrderBy(n => n.Code, StringComparer.Ordinal))
        {
            int rel = Math.Clamp(n.InitialRelation, -100, 100);
            opinions[n.Code] = rel;
            strength[n.Code] = Math.Max(0, n.MilitaryPower);
            threat[n.Code] = n.Code == PlayerNationCode ? 0 : n.Code == "JPN" ? 18 : 5;
            relations[n.Code] = n.Code == PlayerNationCode
                ? WorldDiplomaticStatus.Allied
                : rel >= 45
                    ? WorldDiplomaticStatus.TradePartner
                    : rel <= -60
                        ? WorldDiplomaticStatus.Embargoed
                        : WorldDiplomaticStatus.Neutral;
        }

        return new WorldMapState(
            controllers,
            relations,
            opinions,
            strength,
            [],
            CurrentDay: 0,
            WorldTension: 10,
            NextWarDeclareDay: 0,
            WarStartDays: new(StringComparer.Ordinal),
            WarReadyDays: new(StringComparer.Ordinal),
            TruceUntilDays: new(StringComparer.Ordinal),
            NationThreat: threat,
            NationReactionNotes: notes,
            CoalitionMembers: [],
            ActiveOperations: [],
            BattleReports: [],
            RecentReactions: [],
            Formations: DefaultFormations(),
            PolicyState: new NationalPolicyState());
    }

    public static WorldFormation[] DefaultFormations() =>
    [
        new("G1", "东海合成旅", MilitaryDomain.Ground, "CHN_EAST", 100, 100, null, "一线战备"),
        new("G2", "辽沈重装旅", MilitaryDomain.Ground, "CHN_NORTH", 100, 100, null, "北疆机动"),
        new("G3", "中原预备旅", MilitaryDomain.Ground, "CHN_WEST", 100, 100, null, "战略预备"),
        new("A1", "华东制空联队", MilitaryDomain.Air, "CHN_EAST", 100, 100, null, "防空识别"),
        new("A2", "南部预警联队", MilitaryDomain.Air, "CHN_SOUTH", 100, 100, null, "全域感知"),
        new("S1", "东海航母打击群", MilitaryDomain.Sea, "CHN_EAST", 100, 100, null, "东海待命"),
        new("S2", "远洋驱逐支队", MilitaryDomain.Sea, "CHN_SOUTH", 100, 100, null, "南海巡航")
    ];

    public static WorldFormation[] GetFormations(WorldMapState state) =>
        state.Formations is { Length: > 0 } f ? f : DefaultFormations();

    public const int RedeployDays = 2;
    public const int RedeployOrgCost = 20;
    public const int MinAttackReadiness = 45;

    public static int Readiness(WorldFormation f) => (2 * f.Org + f.Condition) / 3;

    public static int VeterancyRank(WorldFormation f) => f.Xp >= 90 ? 3 : f.Xp >= 60 ? 2 : f.Xp >= 25 ? 1 : 0;

    public static string VeterancyLabel(int rank) => rank switch
    {
        3 => "王牌★★★",
        2 => "老兵★★",
        1 => "精锐★",
        _ => "新锐"
    };

    public static int VeterancyBonusPct(WorldFormation f) => VeterancyRank(f) * 8;

    public static int EffectiveRedeployOrgCost(WorldMapState? state)
    {
        int disc = NationalPolicyEngine.EvaluateModifiers(state).RedeployOrgDiscountPct;
        return Math.Max(8, RedeployOrgCost * (100 - disc) / 100);
    }

    public static WorldSupplyCost EffectiveSupplyCost(WorldMapState? state, WorldRegionDef target, string origin)
    {
        var raw = WorldSupplyCost.For(target, origin);
        int disc = NationalPolicyEngine.EvaluateModifiers(state).SupplyCostDiscountPct;
        if (disc <= 0) return raw;
        return new(Math.Max(20, raw.Fuel * (100 - disc) / 100), Math.Max(6, raw.Goods * (100 - disc) / 100));
    }

    public static int GetMaxActiveTradeDeals(WorldMapState? state) =>
        Math.Max(2, MaxActiveTradeDeals + NationalPolicyEngine.EvaluateModifiers(state).ExtraTradeSlots);

    public static int GetMaxConcurrentPlayerOps(WorldMapState? state) =>
        MaxConcurrentPlayerOps + NationalPolicyEngine.EvaluateModifiers(state).ExtraFrontSlots;

    public static int GetIntelUntilDay(WorldMapState? state, string nationCode) =>
        state?.IntelUntilDays != null && state.IntelUntilDays.TryGetValue(nationCode, out var d) ? d : 0;

    public static bool IsIntelActive(WorldMapState? state, string nationCode, int? day = null)
    {
        if (state == null) return false;
        return GetIntelUntilDay(state, nationCode) > (day ?? state.CurrentDay);
    }

    public static int GetRegionCompliance(WorldAtlas atlas, WorldMapState? state, string regionId)
    {
        var reg = atlas.FindRegion(regionId);
        if (reg == null || reg.OwnerCode == PlayerNationCode) return 100;
        if (state?.RegionCompliance != null && state.RegionCompliance.TryGetValue(regionId, out var c))
            return Math.Clamp(c, 0, 100);
        return 35;
    }

    public static bool CanDispatchFleet(WorldMapState? map, string id, int day)
    {
        if (map == null) return true;
        var f = GetFormations(map).FirstOrDefault(u => u.Id == id);
        return f != null && f.AssignedOpId == null && !IsDefending(map, f) && f.ReadyDay <= day &&
            Readiness(f) >= MinAttackReadiness && !(map.Fleet is { } duty && duty.UnitId == id && duty.ThroughDay >= day);
    }

    public static bool IsDefending(WorldMapState state, WorldFormation f) =>
        state.Fleet?.UnitId != f.Id &&
        FindActiveOperationForRegion(state, f.RegionId) is { IsPlayerAttack: false } op &&
        (f.AssignedOpId == null || f.AssignedOpId == op.Id);

    public static bool IsStationed(WorldMapState state, WorldFormation f, string regionId) =>
        state.Fleet?.UnitId != f.Id && f.RegionId == regionId && (f.AssignedOpId == null || IsDefending(state, f));

    public static string? TransferBlock(WorldMapState state, WorldFormation f, WorldRegionDef destination)
    {
        if (state.Fleet is { } duty && duty.UnitId == f.Id) return $"{duty.Mission}至第{duty.ThroughDay}日";
        if (IsDefending(state, f)) return "正在防守";
        if (f.AssignedOpId != null) return "进攻任务中";
        if (f.RegionId == destination.Id) return "已驻本区";
        if (f.ReadyDay > state.CurrentDay) return $"整备剩 {f.ReadyDay - state.CurrentDay} 日";
        if (f.Domain == MilitaryDomain.Sea && !destination.IsCoastal) return "海军需沿海基地";
        if (f.Org < EffectiveRedeployOrgCost(state)) return "组织度不足";
        return null;
    }

    // The national reserve is spread across fronts. Only idle local units reinforce it.
    // Encircled inland garrisons lose 35% combat effectiveness until land/sea supply is restored.
    public static int GarrisonPower(WorldAtlas atlas, WorldMapState state, string regionId)
    {
        if (GetRegionController(atlas, state, regionId) != PlayerNationCode) return 0;
        int reserve = FrontPower(atlas, state, state.NationStrength[PlayerNationCode],
            GetPlayerActiveOperations(state).Length, true);
        int percent = 60;
        int vetSum = 0, vetCnt = 0;
        foreach (var f in GetFormations(state))
        {
            if (!IsStationed(state, f, regionId)) continue;
            int weight = f.Domain switch { MilitaryDomain.Ground => 36, MilitaryDomain.Air => 21, _ => 16 };
            percent += weight * Readiness(f) / 100;
            vetSum += VeterancyBonusPct(f);
            vetCnt++;
        }
        int baseGarrison = reserve * Math.Min(140, percent) / 100;
        int polDefPct = NationalPolicyEngine.EvaluateModifiers(state).DefenseBonusPct;
        int vetPct = vetCnt > 0 ? vetSum / vetCnt : 0;
        int fortPct = 100 + RegionDevelopmentEngine.GetRegionFortBonusPct(state, regionId) + polDefPct + vetPct;
        var supply = ComputeSupplyStatus(atlas, state, regionId);
        return baseGarrison * fortPct / 100 * supply.CombatModifierPct / 100;
    }

    /// <summary>
    /// Deterministic BFS supply-line and encirclement evaluator across land neighbors and home coastal sea links.
    /// Encircled player pockets suffer -35% garrison power; encircled enemy regions suffer -25% defense power.
    /// </summary>
    public static RegionSupplyStatus ComputeSupplyStatus(WorldAtlas atlas, WorldMapState state, string regionId)
    {
        var region = atlas.FindRegion(regionId);
        if (region == null) return new(true, false, null, 0, 100, "未知");

        string controller = GetRegionController(atlas, state, regionId);
        var controlled = atlas.Regions
            .Where(r => GetRegionController(atlas, state, r.Id) == controller)
            .ToDictionary(r => r.Id, StringComparer.Ordinal);
        if (!controlled.ContainsKey(regionId))
            return new(false, true, null, -1, 75, "无控制");

        var sources = new List<string>();
        if (controller == PlayerNationCode)
        {
            foreach (var r in controlled.Values.Where(r => r.OwnerCode == PlayerNationCode).OrderBy(r => r.Id, StringComparer.Ordinal))
                sources.Add(r.Id);
        }
        else
        {
            var nation = atlas.FindNation(controller);
            var owned = atlas.Regions.Where(r => r.OwnerCode == controller).ToArray();
            var capital = nation == null
                ? owned.FirstOrDefault()
                : owned.OrderBy(r => WrapDistance(r.CenterX, r.CenterY, nation.CapitalX, nation.CapitalY))
                    .ThenBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault();

            if (capital != null && controlled.ContainsKey(capital.Id))
            {
                sources.Add(capital.Id);
            }
            else
            {
                // Capital lost: a controlled coastal port can still sustain maritime supply; isolated inland remnants are encircled.
                var fallbackPort = controlled.Values
                    .Where(r => r.IsCoastal)
                    .OrderByDescending(r => r.StrategicValue)
                    .ThenBy(r => r.Id, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (fallbackPort != null) sources.Add(fallbackPort.Id);
            }
        }

        if (sources.Count == 0)
        {
            int penalty = controller == PlayerNationCode ? 65 : 75;
            return new(false, true, null, -1, penalty, controller == PlayerNationCode ? "孤立断供 (-35%)" : "孤立被围 (-25%)");
        }

        var dist = new Dictionary<string, (int Hops, string Hub)>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        foreach (string src in sources)
        {
            dist[src] = (0, src);
            queue.Enqueue(src);
        }

        bool seaExpanded = false;
        while (queue.Count > 0)
        {
            string u = queue.Dequeue();
            var (hops, hub) = dist[u];
            if (u == regionId)
                return new(true, false, hub, hops, 100, hops == 0 ? "本土核心补给" : $"补给线畅通 ({hops}跳)");

            var uReg = controlled[u];
            foreach (string nb in uReg.LandNeighbors.OrderBy(x => x, StringComparer.Ordinal))
            {
                if (!controlled.ContainsKey(nb) || dist.ContainsKey(nb)) continue;
                dist[nb] = (hops + 1, hub);
                queue.Enqueue(nb);
            }

            if (uReg.IsCoastal && !seaExpanded)
            {
                seaExpanded = true;
                foreach (var port in controlled.Values.Where(r => r.IsCoastal).OrderBy(r => r.Id, StringComparer.Ordinal))
                {
                    if (dist.ContainsKey(port.Id)) continue;
                    dist[port.Id] = (hops + 1, hub);
                    queue.Enqueue(port.Id);
                }
            }
        }

        int mod = controller == PlayerNationCode ? 65 : 75;
        return new(false, true, null, -1, mod, controller == PlayerNationCode ? "孤立断供 (-35%)" : "孤立被围 (-25%)");
    }

    private static WorldFormation? SelectAssaultUnit(WorldMapState state, string origin, MilitaryDomain domain) =>
        GetFormations(state).Where(f => f.Domain == domain && state.Fleet?.UnitId != f.Id && f.AssignedOpId == null &&
                f.ReadyDay <= state.CurrentDay && !IsDefending(state, f) && Readiness(f) >= MinAttackReadiness)
            .OrderByDescending(f => Readiness(f) + (f.RegionId == origin ? 15 : 0))
            .ThenBy(f => f.Id, StringComparer.Ordinal).FirstOrDefault();

    public static WorldActionResult RedeployFormation(WorldAtlas atlas, WorldMapState state, string formationId, string targetRegionId)
    {
        var region = atlas.FindRegion(targetRegionId);
        if (region == null) return Fail(state, $"未知目标政区：{targetRegionId}");
        if (GetRegionController(atlas, state, targetRegionId) != PlayerNationCode)
            return Fail(state, $"{region.Name} 非我方实控政区，无法直接驻防调遣。");

        var list = GetFormations(state).ToArray();
        int idx = Array.FindIndex(list, f => f.Id == formationId);
        if (idx < 0) return Fail(state, $"未知编队编号：{formationId}");
        var f = list[idx];
        if (TransferBlock(state, f, region) is { } block)
            return Fail(state, $"{f.Name}无法调动，{block}。");
        var defense = FindActiveOperationForRegion(state, targetRegionId);
        int orgCost = EffectiveRedeployOrgCost(state);
        list[idx] = f with
        {
            RegionId = targetRegionId, AssignedOpId = defense?.Id,
            StatusLabel = defense != null ? $"防守 · {region.Name}" : $"调防整备 · {region.Name}",
            Org = f.Org - orgCost, ReadyDay = state.CurrentDay + RedeployDays
        };
        string msg = $"{f.Name}已进驻{region.Name}，组织度 −{orgCost}，第 {list[idx].ReadyDay} 日可再调动。";
        var log = new WorldOperationLog(state.CurrentDay, PlayerNationCode, PlayerNationCode, targetRegionId, "编队调防", msg, false);
        var next = state with { Formations = list, RecentOps = AppendLog(state.RecentOps, log) };
        return new WorldActionResult(true, next, msg, log);
    }

    public static WorldMapState ApplyDisclosureSync(WorldAtlas atlas, WorldMapState state, DisclosurePlan disclosure) =>
        ApplyDisclosureSyncWithDelta(atlas, state, disclosure).State;

    public static (WorldMapState State, DisclosureWorldDelta Delta) ApplyDisclosureSyncWithDelta(
        WorldAtlas atlas, WorldMapState state, DisclosurePlan disclosure)
    {
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var relations = Clone(state.NationRelations);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var coalition = new HashSet<string>(state.CoalitionMembers ?? [], StringComparer.Ordinal);
        int tensionBefore = state.WorldTension;
        var opDeltas = new Dictionary<string, int>(StringComparer.Ordinal);
        var thDeltas = new Dictionary<string, int>(StringComparer.Ordinal);

        var targets = disclosure.IsWorld
            ? atlas.Nations.Where(n => n.Code != PlayerNationCode).Select(n => n.Code).ToArray()
            : disclosure.Audience.Where(c => atlas.FindNation(c) != null).ToArray();

        int opShift = disclosure.Stance switch
        {
            DiplomaticStance.Pledge => 8,
            DiplomaticStance.Neutral => 2,
            DiplomaticStance.Exclusion => -8,
            DiplomaticStance.Rupture => -16,
            _ => 0
        };
        int thShift = disclosure.Stance switch
        {
            DiplomaticStance.Pledge => -6,
            DiplomaticStance.Neutral => 0,
            DiplomaticStance.Exclusion => 8,
            DiplomaticStance.Rupture => 16,
            _ => 0
        };
        if (disclosure.Content == DisclosureContent.Fleet) thShift += 6;

        foreach (var code in targets)
        {
            if (relations.GetValueOrDefault(code) == WorldDiplomaticStatus.AtWar) continue;
            int oldOp = opinions.GetValueOrDefault(code);
            int newOp = Math.Clamp(oldOp + opShift, -100, 100);
            opinions[code] = newOp;
            if (newOp != oldOp) opDeltas[code] = newOp - oldOp;

            int oldTh = threat.GetValueOrDefault(code);
            int newTh = Math.Clamp(oldTh + thShift, 0, 100);
            threat[code] = newTh;
            if (newTh != oldTh) thDeltas[code] = newTh - oldTh;

            if (disclosure.Stance == DiplomaticStance.Pledge && threat[code] < 35 && opinions[code] > -30)
            {
                coalition.Remove(code);
                if (relations.GetValueOrDefault(code) == WorldDiplomaticStatus.Embargoed)
                {
                    relations[code] = WorldDiplomaticStatus.Neutral;
                    notes[code] = "互惠公开缓和局势，禁运解除";
                }
            }
        }
        int tension = Math.Clamp(tensionBefore + (disclosure.Stance == DiplomaticStance.Rupture ? 6 : disclosure.Stance == DiplomaticStance.Pledge ? -3 : 0), 10, 100);
        var next = state with
        {
            NationOpinions = opinions,
            NationThreat = threat,
            NationRelations = relations,
            NationReactionNotes = notes,
            CoalitionMembers = coalition.OrderBy(c => c, StringComparer.Ordinal).ToArray(),
            WorldTension = tension
        };
        return (next, new DisclosureWorldDelta(tension - tensionBefore, opDeltas, thDeltas));
    }

    /// <summary>
    /// Reverts the exact WorldMap diplomatic shift recorded when scheduling a disclosure that is withdrawn
    /// before execution, preventing clamping drift and closing the schedule-then-cancel farming exploit.
    /// </summary>
    public static WorldMapState RevertDisclosureSync(WorldAtlas atlas, WorldMapState state, DisclosurePlan disclosure)
    {
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var relations = Clone(state.NationRelations);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        int tension = state.WorldTension;

        if (disclosure.AppliedWorldDelta is { } delta)
        {
            foreach (var (code, dOp) in delta.OpinionDeltas)
            {
                if (relations.GetValueOrDefault(code) == WorldDiplomaticStatus.AtWar) continue;
                opinions[code] = Math.Clamp(opinions.GetValueOrDefault(code) - dOp, -100, 100);
                notes[code] = "已撤回预告公开照会";
            }
            foreach (var (code, dTh) in delta.ThreatDeltas)
            {
                if (relations.GetValueOrDefault(code) == WorldDiplomaticStatus.AtWar) continue;
                threat[code] = Math.Clamp(threat.GetValueOrDefault(code) - dTh, 0, 100);
            }
            tension = Math.Clamp(tension - delta.TensionDelta, 10, 100);
            return state with
            {
                NationOpinions = opinions,
                NationThreat = threat,
                NationReactionNotes = notes,
                WorldTension = tension
            };
        }

        // Fallback for older saves lacking AppliedWorldDelta
        var targets = disclosure.IsWorld
            ? atlas.Nations.Where(n => n.Code != PlayerNationCode).Select(n => n.Code).ToArray()
            : disclosure.Audience.Where(c => atlas.FindNation(c) != null).ToArray();
        int opShift = disclosure.Stance switch
        {
            DiplomaticStance.Pledge => 8,
            DiplomaticStance.Neutral => 2,
            DiplomaticStance.Exclusion => -8,
            DiplomaticStance.Rupture => -16,
            _ => 0
        };
        foreach (var code in targets)
        {
            if (relations.GetValueOrDefault(code) == WorldDiplomaticStatus.AtWar) continue;
            opinions[code] = Math.Clamp(opinions.GetValueOrDefault(code) - opShift, -100, 100);
            notes[code] = "已撤回预告公开照会";
        }
        return state with
        {
            NationOpinions = opinions,
            NationReactionNotes = notes
        };
    }

    /// <summary>
    /// Propagates resolved 1936–1949 Grand Campaign crisis decisions into live WorldMap tension,
    /// opinions, threat levels, and coalition membership so global diplomacy stays unified.
    /// </summary>
    public static WorldMapState ApplyGrandDecisionSync(WorldAtlas atlas, WorldMapState state, GrandChoice choice)
    {
        if (choice.CrisisDelta == 0 && choice.TrustDelta == 0 && choice.CoalitionDelta == 0)
            return state;

        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var relations = Clone(state.NationRelations);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var coalition = new HashSet<string>(state.CoalitionMembers ?? [], StringComparer.Ordinal);

        int tension = Math.Clamp(state.WorldTension + choice.CrisisDelta / 2, 10, 100);
        int opDelta = choice.TrustDelta / 2;
        int thDelta = choice.CrisisDelta / 2;

        foreach (var n in atlas.Nations.OrderBy(n => n.Code, StringComparer.Ordinal))
        {
            if (n.Code == PlayerNationCode || relations.GetValueOrDefault(n.Code) == WorldDiplomaticStatus.AtWar)
                continue;
            opinions[n.Code] = Math.Clamp(opinions.GetValueOrDefault(n.Code, n.InitialRelation) + opDelta, -100, 100);
            threat[n.Code] = Math.Clamp(threat.GetValueOrDefault(n.Code, 0) + thDelta, 0, 100);
        }

        if (choice.CoalitionDelta < 0 && coalition.Count > 0)
        {
            int removeCount = Math.Min(coalition.Count, -choice.CoalitionDelta);
            var candidates = coalition
                .Where(c => relations.GetValueOrDefault(c) != WorldDiplomaticStatus.AtWar)
                .OrderBy(c => threat.GetValueOrDefault(c, 0))
                .ThenByDescending(c => opinions.GetValueOrDefault(c, 0))
                .ThenBy(c => c, StringComparer.Ordinal)
                .Take(removeCount)
                .ToArray();
            foreach (var code in candidates)
            {
                coalition.Remove(code);
                if (relations.GetValueOrDefault(code) == WorldDiplomaticStatus.Embargoed && threat.GetValueOrDefault(code, 0) < 55)
                    relations[code] = WorldDiplomaticStatus.Neutral;
                notes[code] = "大战略外交降温，退出对华联防";
            }
        }

        return state with
        {
            NationOpinions = opinions,
            NationThreat = threat,
            NationRelations = relations,
            NationReactionNotes = notes,
            CoalitionMembers = coalition.OrderBy(c => c, StringComparer.Ordinal).ToArray(),
            WorldTension = tension
        };
    }

    public static string ReactionKindLabel(WorldReactionKind kind) => kind switch
    {
        WorldReactionKind.Condemn => "外交谴责",
        WorldReactionKind.CancelTrade => "中止商贸",
        WorldReactionKind.Embargo => "贸易禁运",
        WorldReactionKind.Mobilize => "武装戒备",
        WorldReactionKind.JoinCoalition => "加入联防",
        WorldReactionKind.MilitaryAid => "军援敌方",
        WorldReactionKind.CoalitionWar => "联军宣战",
        WorldReactionKind.CounterAttack => "敌军反扑",
        WorldReactionKind.PeaceOverture => "请求停战",
        WorldReactionKind.ApproveRestraint => "赞许克制",
        _ => "外交照会"
    };

    public static string GetRegionController(WorldAtlas atlas, WorldMapState state, string regionId)
    {
        if (state.RegionControllers.TryGetValue(regionId, out var controller) && !string.IsNullOrWhiteSpace(controller))
            return controller;
        return atlas.Region(regionId).OwnerCode;
    }

    public static WorldRegionDef[] GetControlledRegions(WorldAtlas atlas, WorldMapState state, string nationCode)
    {
        return atlas.Regions
            .Where(r => GetRegionController(atlas, state, r.Id) == nationCode)
            .ToArray();
    }

    public static int CountControlledRegions(WorldAtlas atlas, WorldMapState state, string nationCode)
    {
        int count = 0;
        foreach (var r in atlas.Regions)
        {
            if (GetRegionController(atlas, state, r.Id) == nationCode)
                count++;
        }
        return count;
    }

    public static int GetWarStartDay(WorldMapState state, string nationCode) =>
        state.WarStartDays != null && state.WarStartDays.TryGetValue(nationCode, out var d) ? d : -1;

    public static int GetWarReadyDay(WorldMapState state, string nationCode) =>
        state.WarReadyDays != null && state.WarReadyDays.TryGetValue(nationCode, out var d) ? d : 0;

    public static int GetTruceUntilDay(WorldMapState state, string nationCode) =>
        state.TruceUntilDays != null && state.TruceUntilDays.TryGetValue(nationCode, out var d) ? d : 0;

    public static int GetNationThreat(WorldMapState state, string nationCode) =>
        state.NationThreat != null && state.NationThreat.TryGetValue(nationCode, out var t) ? t : 0;

    public static string? GetNationReactionNote(WorldMapState state, string nationCode) =>
        state.NationReactionNotes != null && state.NationReactionNotes.TryGetValue(nationCode, out var note) ? note : null;

    public static string[] GetCoalitionMembers(WorldMapState state) =>
        state.CoalitionMembers ?? [];

    public static bool IsInCoalition(WorldMapState state, string nationCode) =>
        state.CoalitionMembers != null && state.CoalitionMembers.Contains(nationCode, StringComparer.Ordinal);

    public static ActiveWorldOperation[] GetActiveOperations(WorldMapState state) =>
        state.ActiveOperations ?? [];

    public static ActiveWorldOperation[] GetPlayerActiveOperations(WorldMapState state) =>
        GetActiveOperations(state).Where(o => o.IsPlayerAttack).ToArray();

    public static ActiveWorldOperation? FindActiveOperationForRegion(WorldMapState state, string regionId) =>
        GetActiveOperations(state).FirstOrDefault(o => o.TargetRegionId == regionId);

    public static WorldBattleReport[] GetBattleReports(WorldMapState state) =>
        state.BattleReports ?? [];

    public static WorldReactionEvent[] GetRecentReactions(WorldMapState state) =>
        state.RecentReactions ?? [];

    public static ActiveTradeDeal[] GetActiveTradeDeals(WorldMapState? state) =>
        state?.ActiveTradeDeals ?? [];

    public static ActiveTradeDeal? FindTradeDeal(WorldMapState? state, string nationCode) =>
        GetActiveTradeDeals(state).FirstOrDefault(d => d.NationCode == nationCode);

    public static int GetDeterredUntilDay(WorldMapState? state, string nationCode) =>
        state?.DeterredUntilDays != null && state.DeterredUntilDays.TryGetValue(nationCode, out var d) ? d : 0;

    public static bool IsNationDeterred(WorldMapState? state, string nationCode, int? day = null)
    {
        if (state == null) return false;
        int cur = day ?? state.CurrentDay;
        return GetDeterredUntilDay(state, nationCode) > cur;
    }

    public static int GetCharmCooldownUntil(WorldMapState? state, string nationCode) =>
        state?.CharmCooldownDays != null && state.CharmCooldownDays.TryGetValue(nationCode, out var d) ? d : 0;

    public static string TradeDealKindLabel(TradeDealKind kind) => kind switch
    {
        TradeDealKind.OilBarter => "石油易货",
        TradeDealKind.IndustrialTrade => "工业互惠",
        TradeDealKind.GrainRawTrade => "粮贸互换",
        TradeDealKind.ForcedOilConcession => "能源特许",
        _ => "商贸协定"
    };

    public static ActiveTradeDeal BuildTradeDealOffer(WorldAtlas atlas, WorldMapState state, int day, string targetCode, TradeDealKind kind)
    {
        var nation = atlas.Nation(targetCode);
        var mods = NationalPolicyEngine.EvaluateModifiers(state);
        bool allied = state.NationRelations.GetValueOrDefault(targetCode) == WorldDiplomaticStatus.Allied;
        int multPct = (allied ? 125 : 100) + mods.TradeYieldBonusPct;
        int goodsDiscPct = 100 - mods.TradeGoodsDiscountPct;
        int oilCap = Math.Max(nation.OilOutput,
            atlas.Regions.Where(r => GetRegionController(atlas, state, r.Id) == targetCode).Sum(r => r.OilYield));

        return kind switch
        {
            TradeDealKind.OilBarter => new ActiveTradeDeal(
                $"tr_{day}_{targetCode}_oil", targetCode, kind, day, 0,
                DailyFuelIn: Math.Clamp((16 + oilCap / 3) * multPct / 100, 18, allied ? 75 : 62),
                DailyGrainIn: 0,
                DailyGoodsOut: Math.Max(5, Math.Clamp(10 + oilCap / 16, 10, 18) * goodsDiscPct / 100),
                DailyTreasuryIn: 6 * multPct / 100),
            TradeDealKind.GrainRawTrade => new ActiveTradeDeal(
                $"tr_{day}_{targetCode}_grain", targetCode, kind, day, 0,
                DailyFuelIn: 0,
                DailyGrainIn: Math.Clamp((20 + nation.PopulationMillions / 10) * multPct / 100, 20, allied ? 60 : 50),
                DailyGoodsOut: Math.Max(4, 8 * goodsDiscPct / 100),
                DailyTreasuryIn: 8 * multPct / 100),
            TradeDealKind.ForcedOilConcession => new ActiveTradeDeal(
                $"tr_{day}_{targetCode}_force", targetCode, kind, day, day + ForcedConcessionDays,
                DailyFuelIn: Math.Clamp(26 + oilCap / 4, 28, 48),
                DailyGrainIn: 0,
                DailyGoodsOut: 0,
                DailyTreasuryIn: 0),
            _ => new ActiveTradeDeal(
                $"tr_{day}_{targetCode}_ind", targetCode, TradeDealKind.IndustrialTrade, day, 0,
                DailyFuelIn: 0,
                DailyGrainIn: Math.Clamp((6 + nation.PopulationMillions / 25) * multPct / 100, 6, allied ? 24 : 20),
                DailyGoodsOut: 0,
                DailyTreasuryIn: 0) // Grand Campaign export revenue (+20/day per partner) is already settled via goodsExport * 4
        };
    }

    public static DailyTradeFlow EvaluateDailyTradeFlow(WorldAtlas atlas, WorldMapState? state, bool seaBlockaded = false)
    {
        var deals = GetActiveTradeDeals(state);
        if (state == null || deals.Length == 0) return default;

        int fuel = 0, grain = 0, goods = 0, treasury = 0, active = 0;
        foreach (var d in deals)
        {
            var rel = state.NationRelations.GetValueOrDefault(d.NationCode, WorldDiplomaticStatus.Neutral);
            if (rel == WorldDiplomaticStatus.AtWar) continue;
            if (rel == WorldDiplomaticStatus.Embargoed && d.Kind != TradeDealKind.ForcedOilConcession) continue;
            if (CountControlledRegions(atlas, state, d.NationCode) == 0) continue;

            // Sea blockade halves maritime non-border trade deals (SOV/JPN_KOR/SEA_IND have overland links)
            bool overland = d.NationCode is "SOV" or "FRA" ||
                atlas.Regions.Any(r => GetRegionController(atlas, state, r.Id) == d.NationCode &&
                    r.LandNeighbors.Any(nb => GetRegionController(atlas, state, nb) == PlayerNationCode));
            int factor = seaBlockaded && !overland ? 40 : 100;

            fuel += d.DailyFuelIn * factor / 100;
            grain += d.DailyGrainIn * factor / 100;
            goods += d.DailyGoodsOut * factor / 100;
            treasury += d.DailyTreasuryIn * factor / 100;
            active++;
        }
        return new DailyTradeFlow(fuel, grain, goods, treasury, active);
    }

    public static UltimatumEvaluation EvaluateUltimatum(WorldAtlas atlas, WorldMapState state, string targetCode, string ultimatumKind)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null || targetCode == PlayerNationCode)
            return new(false, false, 0, "不可下达", "目标无效。");

        var rel = state.NationRelations.GetValueOrDefault(targetCode, WorldDiplomaticStatus.Neutral);
        if (rel == WorldDiplomaticStatus.AtWar)
            return new(false, false, 0, "交战中", "交战状态请直接推进战线或停战谈判。");
        if (CountControlledRegions(atlas, state, targetCode) == 0)
            return new(false, false, 0, "无实控区", "对方已无实控政区。");

        int chnPow = state.NationStrength.GetValueOrDefault(PlayerNationCode, atlas.Nation(PlayerNationCode).MilitaryPower);
        int tgtPow = Math.Max(1, state.NationStrength.GetValueOrDefault(targetCode, nation.MilitaryPower));
        int ratio = chnPow / tgtPow;
        bool deterred = IsNationDeterred(state, targetCode);
        bool inCoal = IsInCoalition(state, targetCode);
        int coalSize = GetCoalitionMembers(state).Length;
        bool isOilRich = nation.OilOutput >= 15 ||
            atlas.Regions.Any(r => GetRegionController(atlas, state, r.Id) == targetCode && r.OilYield >= 20);

        int polUltBonus = NationalPolicyEngine.EvaluateModifiers(state).UltimatumScoreBonus;
        if (ultimatumKind == "ultimatum_embargo")
        {
            if (rel != WorldDiplomaticStatus.Embargoed && !inCoal)
                return new(false, false, ratio, "无需破封", "对方当前并未实施禁运或加入对华联防。");
            int score = ratio * 15 + (deterred ? 28 : 0) + polUltBonus - coalSize * 12 + (state.NationOpinions.GetValueOrDefault(targetCode) > -45 ? 10 : 0);
            bool yield = score >= 55;
            return new(true, yield, ratio,
                yield ? "对方预计屈服解禁" : "对方大概率强硬拒绝",
                $"军力比 {ratio}:1{(deterred ? " · 已受威慑加成" : " · 建议先海空威慑")} · 联防 {coalSize} 国（压制分 {score}/55）");
        }
        else // ultimatum_oil
        {
            if (!isOilRich)
                return new(false, false, ratio, "非产油国", "对方缺少规模油田，无法施压能源特许。");
            if (rel == WorldDiplomaticStatus.Allied)
                return new(false, false, ratio, "同盟国", "对战略同盟无需强压，直接签署石油易货即可享 +25% 加成。");
            if (FindTradeDeal(state, targetCode)?.Kind == TradeDealKind.ForcedOilConcession)
                return new(false, false, ratio, "特许生效中", "当前已在执行能源特许供油。");
            int score = ratio * 14 + (deterred ? 32 : 0) + polUltBonus - (inCoal ? 25 : 0) - coalSize * 8;
            bool yield = score >= 75;
            return new(true, yield, ratio,
                yield ? "对方预计妥协让油" : "对方将抗议并禁运",
                $"军力比 {ratio}:1{(deterred ? " · 威慑压制生效" : " · 需先实施海空威慑")}（压制分 {score}/75）");
        }
    }

    public static bool CanStrikeRegion(WorldAtlas atlas, WorldMapState state, string regionId) =>
        EstimateOperationPlan(atlas, state, regionId).Reachable;

    // Only the deployable share of national power can decide a battle.
    private static int FrontPower(WorldAtlas atlas, WorldMapState state, int strength, int offensives, bool garrison)
    {
        int occupied = atlas.Regions.Count(r => r.OwnerCode != PlayerNationCode &&
            state.RegionControllers.GetValueOrDefault(r.Id) == PlayerNationCode);
        int extraWars = Math.Max(0, GetAtWarNations(state).Length - 1);
        int divisor = garrison
            ? 8 + 4 * offensives + 2 * extraWars + occupied * 2
            : 4 + 2 * Math.Max(0, offensives - 1) + extraWars + occupied / 2;
        return strength / divisor;
    }

    private static int DefensePower(WorldAtlas atlas, WorldMapState state, WorldRegionDef target, int strength)
    {
        int raw = strength * (90 + target.StrategicValue * 3) / 100;
        var supply = ComputeSupplyStatus(atlas, state, target.Id);
        int intelFactor = IsIntelActive(state, GetRegionController(atlas, state, target.Id)) ? 90 : 100;
        return raw * supply.CombatModifierPct / 100 * intelFactor / 100;
    }

    public static (int Ours, int Enemy) FrontlineBalance(WorldAtlas atlas, WorldMapState state, ActiveWorldOperation op)
    {
        if (!op.IsPlayerAttack)
            return (GarrisonPower(atlas, state, op.TargetRegionId), state.NationStrength[op.AttackerCode]);
        return AssaultBalance(atlas, state, op, state.NationStrength[PlayerNationCode], state.NationStrength[op.DefenderCode]);
    }

    private static (int Attack, int Defense) AssaultBalance(WorldAtlas atlas, WorldMapState state,
        ActiveWorldOperation op, int ownStrength, int enemyStrength)
    {
        // Use launch readiness (including staging, veterancy, policy, and intel advantage bonuses).
        int readiness = op.LaunchReadiness > 0 ? op.LaunchReadiness : 100;
        int attack = FrontPower(atlas, state, ownStrength, GetPlayerActiveOperations(state).Length, false) * readiness / 100;
        return (attack, DefensePower(atlas, state, atlas.Region(op.TargetRegionId), enemyStrength));
    }

    public static WorldOperationEstimate EstimateOperationPlan(WorldAtlas atlas, WorldMapState state, string regionId)
    {
        var region = atlas.FindRegion(regionId);
        if (region == null)
            return new(false, "", "", 0, 0, 0);

        string controllerCode = GetRegionController(atlas, state, region.Id);
        if (controllerCode == PlayerNationCode)
            return new(false, "", "", 0, 0, 0);

        var adjacentOrigins = region.LandNeighbors
            .Where(nb => GetRegionController(atlas, state, nb) == PlayerNationCode)
            .Select(atlas.Region)
            .OrderByDescending(r => r.StrategicValue)
            .ThenBy(r => r.Id, StringComparer.Ordinal)
            .ToArray();

        string originId;
        string assaultMode;
        int totalDays;

        if (adjacentOrigins.Length > 0)
        {
            originId = adjacentOrigins[0].Id;
            assaultMode = "陆空联合突击";
            totalDays = 3 + region.StrategicValue / 3;
        }
        else if (region.IsCoastal)
        {
            var coastalOrigins = atlas.Regions
                .Where(r => r.IsCoastal && GetRegionController(atlas, state, r.Id) == PlayerNationCode)
                .OrderBy(r => WrapDistance(r.CenterX, r.CenterY, region.CenterX, region.CenterY))
                .ThenByDescending(r => r.StrategicValue)
                .ThenBy(r => r.Id, StringComparer.Ordinal)
                .ToArray();

            if (coastalOrigins.Length == 0)
                return new(false, "", "", 0, 0, 0);

            var best = coastalOrigins[0];
            originId = best.Id;
            assaultMode = "跨海两栖远征";
            double dist = WrapDistance(best.CenterX, best.CenterY, region.CenterX, region.CenterY);
            int distDays = Math.Clamp((int)Math.Round(dist * 10.0), 1, 5);
            totalDays = 4 + region.StrategicValue / 3 + distDays;
        }
        else
        {
            return new(false, "", "", 0, 0, 0);
        }

        var defender = atlas.Nation(controllerCode);
        int chnPower = Math.Max(0, state.NationStrength.GetValueOrDefault(PlayerNationCode, atlas.Nation(PlayerNationCode).MilitaryPower));
        int defPower = Math.Max(0, state.NationStrength.GetValueOrDefault(controllerCode, defender.MilitaryPower));
        int defenderRegions = Math.Max(1, CountControlledRegions(atlas, state, controllerCode));

        if (defPower >= 70) totalDays += 1;
        if (IsInCoalition(state, controllerCode)) totalDays += 1;
        totalDays = Math.Clamp(totalDays, 5, 14);

        bool byLand = region.LandNeighbors.Contains(originId);
        var ground = SelectAssaultUnit(state, originId, MilitaryDomain.Ground);
        var support = SelectAssaultUnit(state, originId, byLand ? MilitaryDomain.Air : MilitaryDomain.Sea);
        string? blocked = ground == null ? "缺少可出击的陆军" :
            support == null ? (byLand ? "缺少可出击的空军" : "缺少可出击的海军") : null;
        int share = FrontPower(atlas, state, chnPower, GetPlayerActiveOperations(state).Length + 1, false);
        bool stagedAtOrigin = ground != null && ground.RegionId == originId;
        int baseReadiness = ground != null && support != null ? (Readiness(ground) + Readiness(support)) / 2 : 0;
        int vetBonus = ground != null && support != null ? (VeterancyBonusPct(ground) + VeterancyBonusPct(support)) / 2 : 0;
        int polAtkBonus = NationalPolicyEngine.EvaluateModifiers(state).AttackBonusPct;
        int intelBonus = IsIntelActive(state, controllerCode) ? 15 : 0;
        int totalMultPct = (stagedAtOrigin ? 110 : 100) + vetBonus + polAtkBonus + intelBonus;
        int readiness = baseReadiness * totalMultPct / 100;
        int attack = share * readiness / 100;
        var targetSupply = ComputeSupplyStatus(atlas, state, region.Id);
        int defense = DefensePower(atlas, state, region, defPower);
        int chnLoss = Math.Min(chnPower, defense * totalDays / Math.Max(24, attack / 2));
        int defLoss = Math.Min(defPower, attack * totalDays / (24 + 4 * defenderRegions));
        return new(true, originId, assaultMode, totalDays, chnLoss, defLoss,
            EffectiveSupplyCost(state, region, originId), attack, defense, ground?.Id ?? "", support?.Id ?? "",
            blocked, readiness, stagedAtOrigin, targetSupply.IsEncircled);
    }

    public static string[] GetStrikeableRegionIds(WorldAtlas atlas, WorldMapState state, string? targetNationCode = null)
    {
        return atlas.Regions
            .Where(r =>
            {
                string ctrl = GetRegionController(atlas, state, r.Id);
                if (ctrl == PlayerNationCode) return false;
                if (targetNationCode != null && ctrl != targetNationCode) return false;
                if (state.NationRelations.GetValueOrDefault(ctrl, WorldDiplomaticStatus.Neutral) != WorldDiplomaticStatus.AtWar)
                    return false;
                return CanStrikeRegion(atlas, state, r.Id);
            })
            .Select(r => r.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
    }

    public static int CountTradePartners(WorldMapState? state, DiplomacySnapshot diplomacy)
    {
        if (state == null) return diplomacy.TradePartnersCount;
        var partners = diplomacy.Powers.Where(p => p.ActionLabel == "商谈合作").Select(p => p.Code)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var (code, status) in state.NationRelations)
        {
            if (code == PlayerNationCode) continue;
            if (status is WorldDiplomaticStatus.Embargoed or WorldDiplomaticStatus.AtWar ||
                !state.RegionControllers.ContainsValue(code)) partners.Remove(code);
            else if (status is WorldDiplomaticStatus.TradePartner or WorldDiplomaticStatus.Allied) partners.Add(code);
        }
        return partners.Count;
    }

    public static string[] GetAtWarNations(WorldMapState state)
    {
        return state.NationRelations
            .Where(kv => kv.Key != PlayerNationCode && kv.Value == WorldDiplomaticStatus.AtWar)
            .Select(kv => kv.Key)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray();
    }

    public static WorldReactionEvent[] PreviewDeclareWarReactions(WorldAtlas atlas, WorldMapState state, string targetNationCode, int day)
    {
        var result = ApplyAction(atlas, state, day, "declare_war", targetNationCode);
        return result.Success ? (result.Reactions ?? []) : [];
    }

    public static WorldActionResult ApplyAction(
        WorldAtlas atlas,
        WorldMapState state,
        int day,
        string actionKind,
        string targetNationCode,
        string? targetRegionId = null)
    {
        if (day < 0 || day < state.CurrentDay)
            return Fail(state, "行动日期无效。");

        string kind = (actionKind ?? string.Empty).Trim().ToLowerInvariant();
        string targetCode = (targetNationCode ?? string.Empty).Trim();
        string regionId = (targetRegionId ?? string.Empty).Trim();

        // If the caller advances the calendar with an order, resolve all intervening days.
        // A rejected order still returns the original snapshot.
        var previous = state;
        if (day > state.CurrentDay) state = AdvanceDay(atlas, state, day).State;
        if (regionId.Length > 0 && kind is "declare_war" or "trade" or "trade_oil" or "trade_grain" or "cancel_trade"
            or "diplomatic_charm" or "form_alliance" or "deter" or "ultimatum_embargo" or "ultimatum_oil"
            or "covert_intel" or "pacify_region" or "abort_operation" or "peace" or "peace_withdraw")
        {
            var selected = atlas.FindRegion(regionId);
            if (selected == null) return Fail(previous, "所选政区不存在。");
            var controller = GetRegionController(atlas, state, regionId);
            string counterpart = controller == PlayerNationCode ? selected.OwnerCode : controller;
            if (counterpart != targetCode) return Fail(previous, "所选政区与目标国家不一致。");
        }
        var result = kind switch
        {
            "trade" => ApplyTrade(atlas, state, day, targetCode, regionId),
            "trade_oil" => ApplyTradeDeal(atlas, state, day, targetCode, regionId, TradeDealKind.OilBarter),
            "trade_grain" => ApplyTradeDeal(atlas, state, day, targetCode, regionId, TradeDealKind.GrainRawTrade),
            "cancel_trade" => ApplyCancelTrade(atlas, state, day, targetCode, regionId),
            "diplomatic_charm" => ApplyDiplomaticCharm(atlas, state, day, targetCode, regionId),
            "form_alliance" => ApplyFormAlliance(atlas, state, day, targetCode, regionId),
            "deter" => ApplyDeter(atlas, state, day, targetCode, regionId),
            "ultimatum_embargo" => ApplyUltimatum(atlas, state, day, targetCode, regionId, "ultimatum_embargo"),
            "ultimatum_oil" => ApplyUltimatum(atlas, state, day, targetCode, regionId, "ultimatum_oil"),
            "covert_intel" => ApplyCovertIntel(atlas, state, day, targetCode, regionId),
            "pacify_region" => ApplyPacifyRegion(atlas, state, day, targetCode, regionId),
            "declare_war" => ApplyDeclareWar(atlas, state, day, targetCode, regionId),
            "strike_region" => ApplyStrikeRegion(atlas, state, day, targetCode, regionId),
            "abort_operation" => ApplyAbortOperation(atlas, state, day, targetCode, regionId),
            "peace" or "peace_withdraw" => ApplyPeace(atlas, state, day, targetCode, regionId, kind == "peace_withdraw"),
            "liberate_return" => ApplyLiberateReturn(atlas, state, day, targetCode, regionId),
            _ => Fail(state, $"未知全球行动指令：{actionKind}")
        };
        return result.Success ? result : result with { State = previous };
    }

    public static WorldDayAdvanceResult AdvanceDay(WorldAtlas atlas, WorldMapState state, int newDay)
    {
        if (newDay <= state.CurrentDay) return new(state, [], [], []);
        if (newDay == state.CurrentDay + 1) return AdvanceOneDay(atlas, state);
        var battles = new List<WorldBattleReport>();
        var reactions = new List<WorldReactionEvent>();
        var logs = new List<WorldOperationLog>();
        while (state.CurrentDay < newDay)
        {
            var step = AdvanceOneDay(atlas, state);
            state = step.State;
            battles.AddRange(step.CompletedBattles);
            reactions.AddRange(step.Reactions);
            logs.AddRange(step.NewLogs);
        }
        return new(state, battles.ToArray(), reactions.ToArray(), logs.ToArray());
    }

    internal static WorldDayAdvanceResult AdvanceOneDay(WorldAtlas atlas, WorldMapState state,
        Func<ActiveWorldOperation, WorldSupplyCost, bool>? supply = null, bool hasDock = false)
    {
        int day = state.CurrentDay + 1;
        if (state.Fleet is { } duty && day > duty.ThroughDay) state = state with { Fleet = null };
        var controllers = Clone(state.RegionControllers);
        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var strength = Clone(state.NationStrength);
        var warStart = CloneDictOrEmpty(state.WarStartDays);
        var warReady = CloneDictOrEmpty(state.WarReadyDays);
        var truceUntil = CloneDictOrEmpty(state.TruceUntilDays);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var coalition = new HashSet<string>(state.CoalitionMembers ?? [], StringComparer.Ordinal);
        var recentOps = state.RecentOps;
        var recentReactions = state.RecentReactions ?? [];
        var battleReports = state.BattleReports ?? [];
        var formations = GetFormations(state).ToArray();
        int tension = state.WorldTension;

        var ops = new List<ActiveWorldOperation>(state.ActiveOperations ?? []);
        var nextOps = new List<ActiveWorldOperation>();
        var completedBattles = new List<WorldBattleReport>();
        var newReactions = new List<WorldReactionEvent>();
        var newLogs = new List<WorldOperationLog>();
        var ticks = new List<WorldBattleTick>();

        // 1. Progress active operations (both player offensives and AI counter-attacks)
        foreach (var active in ops)
        {
            var op = active;
            // Verify the operation's actors are still at war and ownership still matches intent
            string enemyCode = op.IsPlayerAttack ? op.DefenderCode : op.AttackerCode;
            if (relations.GetValueOrDefault(enemyCode) != WorldDiplomaticStatus.AtWar) continue;
            if (controllers.GetValueOrDefault(op.TargetRegionId) != op.DefenderCode ||
                controllers.GetValueOrDefault(op.OriginRegionId) != op.AttackerCode)
            {
                LogCancellation(op);
                continue;
            }

            int elapsed = op.DaysElapsed + 1;

            var region = atlas.Region(op.TargetRegionId);
            var defender = atlas.Nation(op.DefenderCode);
            var attacker = atlas.Nation(op.AttackerCode);

            string phaseLabel = PhaseLabelFor(elapsed, op.TotalDays, op.IsPlayerAttack);

            if (op.IsPlayerAttack)
            {
                var cost = EffectiveSupplyCost(state, region, op.OriginRegionId);
                if (supply != null && !supply(op, cost))
                {
                    int delay = op.SupplyDelayDays + 1;
                    bool retreat = delay >= SupplyDelayLimit;
                    string reason = $"{region.Name}需燃油 {cost.Fuel}、工业品 {cost.Goods}。连续断供 {delay} 日，" +
                        (retreat ? "部队已撤回。" : "暂停进攻，今日未扣军需。");
                    var entry = new WorldOperationLog(day, op.AttackerCode, op.DefenderCode, region.Id,
                        retreat ? "断供撤退" : "等待补给", reason, true);
                    newLogs.Add(entry);
                    recentOps = AppendLog(recentOps, entry);
                    var history = op.PhaseLog.Append($"第{day}日 · {reason}").ToArray();
                    if (retreat)
                    {
                        var failure = new WorldBattleReport(op.Id, op.StartDay, day, op.AttackerCode, op.DefenderCode,
                            op.OriginRegionId, region.Id, region.Name, op.AssaultMode, false, true,
                            op.AttackerLossSoFar, op.DefenderLossSoFar, 0, $"{region.Name}攻势因断供终止", reason, history, []);
                        completedBattles.Add(failure);
                        battleReports = AppendBounded(battleReports, failure, MaxBattleReports);
                    }
                    else nextOps.Add(op with { SupplyDelayDays = delay, CurrentPhaseLabel = $"断供 {delay}/{SupplyDelayLimit} 日", PhaseLog = history });
                    continue;
                }

                if (op.PlannedAttackerLoss == 0 && op.PlannedDefenderLoss == 0)
                {
                    // Existing saves from before loss budgets retain casualties already incurred.
                    var plan = EstimateOperationPlan(atlas, state, region.Id);
                    op = op with
                    {
                        PlannedAttackerLoss = Math.Max(op.AttackerLossSoFar, plan.EstAttackerLoss),
                        PlannedDefenderLoss = Math.Max(op.DefenderLossSoFar, plan.EstDefenderLoss)
                    };
                }
                int chnPow = strength[PlayerNationCode];
                int defPow = strength[op.DefenderCode];
                int dayDefLoss = Math.Clamp(op.PlannedDefenderLoss * elapsed / op.TotalDays - op.DefenderLossSoFar, 0, defPow);
                int dayAtkLoss = Math.Clamp(op.PlannedAttackerLoss * elapsed / op.TotalDays - op.AttackerLossSoFar, 0, chnPow);
                int newDefPow = defPow - dayDefLoss;
                int newChnPow = chnPow - dayAtkLoss;
                strength[op.DefenderCode] = newDefPow;
                strength[PlayerNationCode] = newChnPow;

                ticks.Add(new(region.Id, dayDefLoss, dayAtkLoss));
                for (int fi = 0; fi < formations.Length; fi++)
                {
                    if (formations[fi].AssignedOpId != op.Id) continue;
                    formations[fi] = formations[fi] with
                    {
                        Org = Math.Max(0, formations[fi].Org - 3),
                        Condition = Math.Max(0, formations[fi].Condition - 1),
                        Xp = Math.Min(100, formations[fi].Xp + 5)
                    };
                }
                int totalAtkLoss = op.AttackerLossSoFar + dayAtkLoss;
                int totalDefLoss = op.DefenderLossSoFar + dayDefLoss;
                string dayNote = $"第{day}日 · {phaseLabel}（敌军 -{dayDefLoss}，我军 -{dayAtkLoss}）";
                var logList = op.PhaseLog.Append(dayNote).ToArray();

                if (elapsed >= op.TotalDays)
                {
                    var (attack, defense) = AssaultBalance(atlas, state, op, newChnPow, newDefPow);
                    bool playerWon = attack > defense;
                    logList = [.. logList, $"决战兵力 · 我方 {attack} / 守军 {defense}"];
                    var battleReactions = new List<WorldReactionEvent>();
                    int tensionDelta = 0;
                    string headline;
                    string summary;

                    if (playerWon)
                    {
                        controllers[region.Id] = PlayerNationCode;
                        int oldOp = opinions.GetValueOrDefault(op.DefenderCode, defender.InitialRelation);
                        opinions[op.DefenderCode] = Math.Clamp(oldOp - 15, -100, 100);
                        tensionDelta = Math.Min(100 - tension, 6 + region.StrategicValue);
                        tension = Math.Clamp(tension + tensionDelta, 0, 100);

                        var captureReactions = EvaluateThirdPartyReactions(
                            atlas, day, "capture_region", op.DefenderCode, region,
                            tension, relations, opinions, strength, threat, notes, coalition, state.TruceUntilDays);
                        battleReactions.AddRange(captureReactions);

                        // Peace overture if defender has lost all regions or almost all strength
                        int defLeft = controllers.Count(kv => kv.Value == op.DefenderCode);
                        if (defLeft == 0 || newDefPow <= 10)
                        {
                            var po = new WorldReactionEvent(
                                day, op.DefenderCode, defender.Name, WorldReactionKind.PeaceOverture,
                                $"{defender.Name}发出停战试探",
                                defLeft == 0
                                    ? $"{defender.Name}已失去全部实控政区，无力继续抵抗。"
                                    : $"{defender.Name}主力军力仅余 {newDefPow}，愿就停战条款进行谈判。",
                                0, 0, false);
                            battleReactions.Add(po);
                            notes[op.DefenderCode] = "主力崩溃，愿谈判停战";
                        }

                        headline = $"捷报：攻占{region.Name}";
                        summary = $"历经 {op.TotalDays} 日「{op.AssaultMode}」，我军成功夺取 {region.Name}（原控方：{defender.Name}）。累计击溃守军 -{totalDefLoss}（余 {newDefPow}），我军损耗 -{totalAtkLoss}（余 {newChnPow}）。";
                    }
                    else
                    {
                        headline = $"战报：{region.Name}强攻受挫";
                        summary = $"{region.Name}决战兵力 {attack} 未超过守军 {defense}。可先结束其他战线，集中兵力再战。";
                    }

                    var report = new WorldBattleReport(
                        op.Id, op.StartDay, day, op.AttackerCode, op.DefenderCode,
                        op.OriginRegionId, op.TargetRegionId, region.Name, op.AssaultMode,
                        playerWon, true, totalAtkLoss, totalDefLoss, tensionDelta,
                        headline, summary, logList, battleReactions.ToArray());
                    completedBattles.Add(report);
                    battleReports = AppendBounded(battleReports, report, MaxBattleReports);
                    foreach (var rx in battleReactions)
                    {
                        newReactions.Add(rx);
                        recentReactions = AppendBounded(recentReactions, rx, MaxRecentReactions);
                    }
                    var logEntry = new WorldOperationLog(day, PlayerNationCode, op.DefenderCode, region.Id,
                        playerWon ? "攻占政区" : "强攻受挫", summary, true);
                    newLogs.Add(logEntry);
                    recentOps = AppendLog(recentOps, logEntry);
                    for (int fi = 0; fi < formations.Length; fi++)
                    {
                        if (formations[fi].AssignedOpId != op.Id) continue;
                        string nextReg = playerWon && (formations[fi].Domain != MilitaryDomain.Sea || region.IsCoastal)
                            ? region.Id : op.OriginRegionId;
                        string nextRegName = atlas.FindRegion(nextReg)?.Name ?? nextReg;
                        formations[fi] = formations[fi] with
                        {
                            RegionId = nextReg,
                            AssignedOpId = null,
                            Xp = Math.Min(100, formations[fi].Xp + (playerWon ? 12 : 4)),
                            StatusLabel = playerWon ? $"进驻 · {nextRegName}" : "休整待命"
                        };
                    }
                }
                else
                {
                    nextOps.Add(op with
                    {
                        SupplyDelayDays = 0,
                        DaysElapsed = elapsed,
                        AttackerLossSoFar = totalAtkLoss,
                        DefenderLossSoFar = totalDefLoss,
                        CurrentPhaseLabel = phaseLabel,
                        PhaseLog = logList
                    });
                }
            }
            else
            {
                // Enemy counter-attack against a CHN-occupied region
                int chnPow = strength[PlayerNationCode];
                int atkPow = strength[op.AttackerCode];
                int garrison = GarrisonPower(atlas, state, region.Id);
                for (int i = 0; i < formations.Length; i++)
                {
                    var unit = formations[i];
                    if (!IsStationed(state, unit, region.Id)) continue;
                    formations[i] = unit with
                    {
                        Org = Math.Max(0, unit.Org - 2), Condition = Math.Max(0, unit.Condition - 1)
                    };
                }
                int dayEnemyLoss = Math.Min(atkPow, garrison / 24);
                int dayChnLoss = Math.Min(chnPow, atkPow / 28);
                int newAtkPow = atkPow - dayEnemyLoss;
                int newChnPow = chnPow - dayChnLoss;
                strength[op.AttackerCode] = newAtkPow;
                strength[PlayerNationCode] = newChnPow;

                ticks.Add(new(region.Id, dayEnemyLoss, dayChnLoss));
                int totalAtkLoss = op.AttackerLossSoFar + dayEnemyLoss;
                int totalDefLoss = op.DefenderLossSoFar + dayChnLoss;
                string dayNote = $"第{day}日 · {phaseLabel}（反扑敌军 -{dayEnemyLoss}，我军驻防 -{dayChnLoss}）";
                var logList = op.PhaseLog.Append(dayNote).ToArray();

                if (elapsed >= op.TotalDays)
                {
                    bool enemyWon = newAtkPow > garrison;
                    logList = [.. logList, $"决战兵力 · 反攻 {newAtkPow} / 驻军 {garrison}"];
                    string headline;
                    string summary;
                    int tensionDelta = 0;

                    if (enemyWon)
                    {
                        controllers[region.Id] = op.AttackerCode;
                        tensionDelta = Math.Min(100 - tension, 3);
                        tension = Math.Clamp(tension + tensionDelta, 0, 100);
                        headline = $"警报：{region.Name}失守";
                        summary = $"驻防兵力 {garrison}，{attacker.Name}反扑突破驻防夺回 {region.Name}！敌军损失 -{totalAtkLoss}，我军损失 -{totalDefLoss}。";
                    }
                    else
                    {
                        headline = $"守备捷报：击退{attacker.Name}反扑";
                        summary = $"历经 {op.TotalDays} 日防御战，我军在 {region.Name} 彻底击退 {attacker.Name} 反攻！敌军损失 -{totalAtkLoss}（余 {newAtkPow}），我军轻损 -{totalDefLoss}（余 {newChnPow}）。";
                    }

                    var report = new WorldBattleReport(
                        op.Id, op.StartDay, day, op.AttackerCode, op.DefenderCode,
                        op.OriginRegionId, op.TargetRegionId, region.Name, op.AssaultMode,
                        enemyWon, false, totalAtkLoss, totalDefLoss, tensionDelta,
                        headline, summary, logList, []);
                    completedBattles.Add(report);
                    battleReports = AppendBounded(battleReports, report, MaxBattleReports);
                    var logEntry = new WorldOperationLog(day, op.AttackerCode, PlayerNationCode, region.Id,
                        enemyWon ? "失守政区" : "击退反扑", summary, true);
                    newLogs.Add(logEntry);
                    recentOps = AppendLog(recentOps, logEntry);
                }
                else
                {
                    nextOps.Add(op with
                    {
                        SupplyDelayDays = 0,
                        DaysElapsed = elapsed,
                        AttackerLossSoFar = totalAtkLoss,
                        DefenderLossSoFar = totalDefLoss,
                        CurrentPhaseLabel = phaseLabel,
                        PhaseLog = logList
                    });
                }
            }
        }

        // 2. Daily strength recovery, regional construction progression, policy/focus progression, compliance & mobilization
        var (nextRegionDevs, nextRegionBuilds, buildLogs, completedBuildRegions) =
            RegionDevelopmentEngine.AdvanceBuildsOneDay(atlas, state, controllers, day);
        foreach (var bLog in buildLogs)
        {
            newLogs.Add(bLog);
            recentOps = AppendLog(recentOps, bLog);
        }

        var (nextPolicy, focusLogs, polTensionDelta, polOpDelta, polThDelta, polRefreshForms) =
            NationalPolicyEngine.AdvanceOneDay(state, day);
        foreach (var fLog in focusLogs)
        {
            newLogs.Add(fLog);
            recentOps = AppendLog(recentOps, fLog);
        }
        if (nextPolicy != null && (completedBuildRegions.Count > 0 || completedBattles.Any(b => b.IsPlayerAttack && b.AttackerWon)))
        {
            int addEra = completedBuildRegions.Count * 4 + completedBattles.Count(b => b.IsPlayerAttack && b.AttackerWon) * 8;
            nextPolicy = nextPolicy with { EraScore = nextPolicy.EraScore + addEra };
        }
        if (polTensionDelta != 0) tension = Math.Clamp(tension + polTensionDelta, 10, 100);
        if (polOpDelta != 0 || polThDelta != 0)
        {
            foreach (var n in atlas.Nations)
            {
                if (n.Code == PlayerNationCode || relations.GetValueOrDefault(n.Code) == WorldDiplomaticStatus.AtWar) continue;
                if (polOpDelta != 0) opinions[n.Code] = Math.Clamp(opinions.GetValueOrDefault(n.Code) + polOpDelta, -100, 100);
                if (polThDelta != 0) threat[n.Code] = Math.Clamp(threat.GetValueOrDefault(n.Code) + polThDelta, 0, 100);
            }
        }
        if (polRefreshForms)
        {
            for (int fi = 0; fi < formations.Length; fi++)
                formations[fi] = formations[fi] with { Org = 100, Condition = 100 };
        }

        // Occupation compliance grows +2/day in garrisoned occupied regions (+10 on local build completion)
        Dictionary<string, int>? nextCompliance = state.RegionCompliance == null
            ? null : new Dictionary<string, int>(state.RegionCompliance, StringComparer.Ordinal);
        foreach (var reg in atlas.Regions)
        {
            if (reg.OwnerCode == PlayerNationCode) continue;
            if (controllers.GetValueOrDefault(reg.Id) != PlayerNationCode) continue;
            bool hasUnit = formations.Any(f => f.RegionId == reg.Id && f.AssignedOpId == null);
            bool builtHere = completedBuildRegions.Contains(reg.Id);
            if (!hasUnit && !builtHere) continue;
            nextCompliance ??= new Dictionary<string, int>(StringComparer.Ordinal);
            int curC = nextCompliance.TryGetValue(reg.Id, out var cv) ? cv : 35;
            nextCompliance[reg.Id] = Math.Min(100, curC + (hasUnit ? 2 : 0) + (builtHere ? 10 : 0));
        }

        var nextTradeDeals = MaintainTradeDealsOneDay(atlas, state, relations, opinions, controllers, day, newLogs, ref recentOps);
        var stateForBonus = state with { RegionControllers = controllers, RegionDevelopments = nextRegionDevs, PolicyState = nextPolicy ?? state.PolicyState };
        var devBonusNow = RegionDevelopmentEngine.EvaluateNationalBonus(atlas, stateForBonus);
        var polModsNow = NationalPolicyEngine.EvaluateModifiers(stateForBonus);

        var atWarCodes = relations
            .Where(kv => kv.Key != PlayerNationCode && kv.Value == WorldDiplomaticStatus.AtWar)
            .Select(kv => kv.Key)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();
        bool inCombat = ops.Count != 0;

        int chnBase = atlas.Nation(PlayerNationCode).MilitaryPower + devBonusNow.MilitaryCapBonus + polModsNow.MilitaryCapBonus;
        int chnCur = strength.GetValueOrDefault(PlayerNationCode, atlas.Nation(PlayerNationCode).MilitaryPower);
        if (!inCombat && chnCur < chnBase)
            strength[PlayerNationCode] = Math.Min(chnBase, chnCur + (atWarCodes.Length == 0 ? 2 : 1) + (devBonusNow.MilitaryCapBonus + polModsNow.MilitaryCapBonus > 0 ? 1 : 0));

        foreach (var code in atWarCodes)
        {
            int maxMob = atlas.Nation(code).MilitaryPower * 110 / 100;
            int cur = strength.GetValueOrDefault(code, 0);
            if (cur > 0 && cur < maxMob && controllers.ContainsValue(code) && !ops.Any(o => o.DefenderCode == code || o.AttackerCode == code))
                strength[code] = Math.Min(maxMob, cur + 1);
        }

        bool americasAtWar = atWarCodes.Any(AmericasCodes.Contains);
        bool CanIntervene(string code) =>
            relations.GetValueOrDefault(code) != WorldDiplomaticStatus.AtWar &&
            truceUntil.GetValueOrDefault(code) <= day &&
            GetDeterredUntilDay(state, code) <= day &&
            controllers.ContainsValue(code) &&
            (code != "USA" || americasAtWar);

        if (atWarCodes.Length == 0 && day % 5 == 0)
        {
            tension = Math.Max(10, tension - 1);
            foreach (var n in atlas.Nations.Where(n => n.Code != PlayerNationCode))
            {
                string code = n.Code;
                threat[code] = Math.Max(0, threat.GetValueOrDefault(code) - 5);
                if (opinions[code] < 0 && (relations[code] == WorldDiplomaticStatus.Embargoed || coalition.Contains(code)))
                    opinions[code] = Math.Min(0, opinions[code] + 4);
                if (threat[code] >= 35 || opinions[code] <= -30) continue;
                coalition.Remove(code);
                if (relations[code] != WorldDiplomaticStatus.Embargoed) continue;
                relations[code] = WorldDiplomaticStatus.Neutral;
                notes[code] = "禁运解除，可重新商谈贸易";
                var relief = new WorldReactionEvent(day, code, n.Name, WorldReactionKind.ApproveRestraint,
                    $"{n.Name}解除禁运", notes[code], 0, 0, false);
                newReactions.Add(relief);
                recentReactions = AppendBounded(recentReactions, relief, MaxRecentReactions);
            }
        }

        // Aid prioritizes an active front, then the weakest remaining force relative to its base.
        if (atWarCodes.Length > 0 && coalition.Count > 0 && day % 3 == 0)
        {
            var donors = coalition.Where(CanIntervene).Order(StringComparer.Ordinal).ToArray();
            var recipient = atWarCodes.Where(c => controllers.ContainsValue(c) &&
                    strength[c] < atlas.Nation(c).MilitaryPower * 120 / 100)
                .OrderByDescending(c => nextOps.Any(o => o.DefenderCode == c))
                .ThenBy(c => strength[c] * 100 / Math.Max(1, atlas.Nation(c).MilitaryPower)).FirstOrDefault();
            if (recipient != null && donors.Length > 0)
            {
                var target = atlas.Nation(recipient);
                var donor = atlas.Nation(donors[0]);
                int aid = Math.Min(donors.Length * 3, target.MilitaryPower * 120 / 100 - strength[recipient]);
                strength[recipient] += aid;
                var aidRx = new WorldReactionEvent(day, donor.Code, donor.Name, WorldReactionKind.MilitaryAid,
                    $"联防军援 → {target.Name}", $"{donor.Name}等联防成员向{target.Name}提供军援，军力 +{aid}。", 0, 0, false);
                newReactions.Add(aidRx);
                recentReactions = AppendBounded(recentReactions, aidRx, MaxRecentReactions);
                notes[donor.Code] = $"正向{target.Name}输送军援";
            }
        }

        // 4. Periodic AI counter-attack generation every 4 days
        int currentEnemyCounterOps = nextOps.Count(o => !o.IsPlayerAttack);
        if (day % 4 == 0 && currentEnemyCounterOps < MaxConcurrentEnemyCounterOps && atWarCodes.Length > 0)
        {
            foreach (var enemyCode in atWarCodes)
            {
                if (currentEnemyCounterOps >= MaxConcurrentEnemyCounterOps) break;
                if (strength.GetValueOrDefault(enemyCode, 0) < 25) continue;
                if (nextOps.Any(o => !o.IsPlayerAttack && o.AttackerCode == enemyCode)) continue;

                // Tactical AI counter-attack target selection: prefer vulnerable, encircled, high-value provinces,
                // prioritizing land-border launches over amphibious counter-landings.
                int enemyPowNow = strength.GetValueOrDefault(enemyCode, 0);
                var target = atlas.Regions
                    .Where(r => r.OwnerCode == enemyCode && controllers.GetValueOrDefault(r.Id) == PlayerNationCode)
                    .Where(r => !nextOps.Any(o => o.TargetRegionId == r.Id))
                    .Where(r => !completedBattles.Any(b => b.TargetRegionId == r.Id))
                    .Select(r =>
                    {
                        var origin = r.LandNeighbors
                            .Where(nb => controllers.GetValueOrDefault(nb) == enemyCode)
                            .Select(atlas.Region)
                            .OrderByDescending(nb => nb.StrategicValue)
                            .ThenBy(nb => nb.Id, StringComparer.Ordinal)
                            .FirstOrDefault()
                            ?? r.Neighbors
                                .Where(nb => controllers.GetValueOrDefault(nb) == enemyCode)
                                .Select(atlas.Region)
                                .OrderByDescending(nb => nb.StrategicValue)
                                .ThenBy(nb => nb.Id, StringComparer.Ordinal)
                                .FirstOrDefault();
                        int gar = GarrisonPower(atlas, state, r.Id);
                        var sup = ComputeSupplyStatus(atlas, state, r.Id);
                        int score = (enemyPowNow - gar) * 2 + r.StrategicValue * 10 + (sup.IsEncircled ? 40 : 0);
                        return new { Region = r, Origin = origin, Score = score };
                    })
                    .Where(x => x.Origin != null)
                    .OrderByDescending(x => x.Score)
                    .ThenByDescending(x => x.Region.StrategicValue)
                    .ThenBy(x => x.Region.Id, StringComparer.Ordinal)
                    .FirstOrDefault();

                if (target?.Origin != null)
                {
                    var enemyNat = atlas.Nation(enemyCode);
                    string opId = $"op_ca_{day}_{enemyCode}_{target.Region.Id}";
                    var caOp = new ActiveWorldOperation(
                        opId, enemyCode, PlayerNationCode,
                        target.Origin.Id, target.Region.Id,
                        "敌军前沿反扑",
                        day, CounterAttackTotalDays, 0, 0, 0,
                        PhaseLabelFor(0, CounterAttackTotalDays, false),
                        [$"第{day}日 · {enemyNat.Name}自{target.Origin.Name}发起反扑"],
                        IsPlayerAttack: false);
                    nextOps.Add(caOp);
                    currentEnemyCounterOps++;

                    var caRx = new WorldReactionEvent(
                        day, enemyCode, enemyNat.Name, WorldReactionKind.CounterAttack,
                        $"{enemyNat.Name}反扑{target.Region.Name}",
                        $"{enemyNat.Name}集结主力自{target.Origin.Name}向我占领区{target.Region.Name}发动反攻，预计激战 {CounterAttackTotalDays} 日！",
                        0, 0, true);
                    newReactions.Add(caRx);
                    recentReactions = AppendBounded(recentReactions, caRx, MaxRecentReactions);
                    notes[enemyCode] = $"正在反扑{target.Region.Name}";

                    var logEntry = new WorldOperationLog(day, enemyCode, PlayerNationCode, target.Region.Id,
                        "敌军反扑", caRx.Detail, true);
                    newLogs.Add(logEntry);
                    recentOps = AppendLog(recentOps, logEntry);
                }
            }
        }

        // A warning must survive three consecutive days. Truces bind both sides.
        var notices = new Dictionary<string, int>(StringComparer.Ordinal);
        if (tension >= 70 && atWarCodes.Length is > 0 and < 6)
        {
            foreach (var code in coalition.Order(StringComparer.Ordinal))
            {
                if (atWarCodes.Length >= 6) break;
                if (!CanIntervene(code) || threat.GetValueOrDefault(code) < 75 || opinions[code] > -55) continue;
                var nat = atlas.Nation(code);
                int deadline = state.InterventionDays?.GetValueOrDefault(code) ?? 0;
                if (deadline == 0)
                {
                    notices[code] = day + InterventionNoticeDays;
                    notes[code] = $"最早第 {notices[code]} 日参战。结束战争或将紧张度降至 70 以下可解除危机。";
                    var warning = new WorldReactionEvent(day, code, nat.Name, WorldReactionKind.Mobilize,
                        $"{nat.Name}发出参战警告", notes[code], 0, 0, true);
                    newReactions.Add(warning);
                    recentReactions = AppendBounded(recentReactions, warning, MaxRecentReactions);
                }
                else if (day < deadline) notices[code] = deadline;
                else
                {
                    relations[code] = WorldDiplomaticStatus.AtWar;
                    warStart[code] = day;
                    warReady[code] = day + WarPrepDays;
                    int delta = Math.Max(-15, -100 - opinions[code]);
                    opinions[code] += delta;
                    var warRx = new WorldReactionEvent(day, code, nat.Name, WorldReactionKind.CoalitionWar,
                        $"{nat.Name}联军正式宣战！", $"紧张度 {tension}，警告期届满，{nat.Name}介入战争。", delta, 0, true);
                    newReactions.Add(warRx);
                    recentReactions = AppendBounded(recentReactions, warRx, MaxRecentReactions);
                    notes[code] = "已作为联防成员介入对华战争";
                    var logEntry = new WorldOperationLog(day, code, PlayerNationCode, "", "联军宣战", warRx.Detail, true);
                    newLogs.Add(logEntry);
                    recentOps = AppendLog(recentOps, logEntry);
                    atWarCodes = [.. atWarCodes, code];
                }
            }
        }
        foreach (var code in state.InterventionDays?.Keys.AsEnumerable() ?? [])
            if (!notices.ContainsKey(code) && relations[code] != WorldDiplomaticStatus.AtWar)
                notes[code] = "已撤回参战警告";

        // Losing a staging area on the last engagement of the day also cancels outgoing orders.
        foreach (var cancelled in nextOps.Where(o => controllers[o.OriginRegionId] != o.AttackerCode ||
                     controllers[o.TargetRegionId] != o.DefenderCode).ToArray())
        {
            nextOps.Remove(cancelled);
            LogCancellation(cancelled);
        }

        void LogCancellation(ActiveWorldOperation cancelled)
        {
            var entry = new WorldOperationLog(day, cancelled.AttackerCode, cancelled.DefenderCode,
                cancelled.TargetRegionId, "战役中止", $"{atlas.Region(cancelled.OriginRegionId).Name}至{atlas.Region(cancelled.TargetRegionId).Name}控制权变化，原战役中止。", true);
            newLogs.Add(entry);
            recentOps = AppendLog(recentOps, entry);
        }

        var nextState = state with
        {
            InterventionDays = notices,
            RegionControllers = controllers,
            NationRelations = relations,
            NationOpinions = opinions,
            NationStrength = strength,
            RecentOps = recentOps,
            CurrentDay = day,
            WorldTension = tension,
            WarStartDays = warStart,
            WarReadyDays = warReady,
            TruceUntilDays = truceUntil,
            NationThreat = threat,
            NationReactionNotes = notes,
            CoalitionMembers = coalition.OrderBy(c => c, StringComparer.Ordinal).ToArray(),
            ActiveOperations = nextOps.ToArray(),
            BattleReports = battleReports,
            RecentReactions = recentReactions,
            RegionDevelopments = nextRegionDevs,
            ActiveRegionBuilds = nextRegionBuilds,
            ActiveTradeDeals = nextTradeDeals,
            PolicyState = nextPolicy ?? state.PolicyState,
            RegionCompliance = nextCompliance,
            Formations = UpdateIdleFormations(atlas, state with { RegionDevelopments = nextRegionDevs }, formations, controllers, nextOps, hasDock ? 2 : 1)
        };

        return new WorldDayAdvanceResult(nextState, completedBattles.ToArray(), newReactions.ToArray(), newLogs.ToArray())
        {
            Ticks = ticks.ToArray(),
            CompletedBuildRegions = completedBuildRegions.ToArray()
        };
    }

    public static bool IsPointInPolygon(double x, double y, double[][] polygon)
    {
        if (polygon.Length < 3) return false;
        bool inside = false;
        int j = polygon.Length - 1;
        for (int i = 0; i < polygon.Length; i++)
        {
            double xi = polygon[i][0];
            double yi = polygon[i][1];
            double xj = polygon[j][0];
            double yj = polygon[j][1];
            bool intersects = ((yi > y) != (yj > y))
                && (x < (xj - xi) * (y - yi) / (yj - yi) + xi);
            if (intersects)
                inside = !inside;
            j = i;
        }
        return inside;
    }

    public static WorldRegionDef? HitTestRegion(WorldAtlas atlas, double normX, double normY)
    {
        if (normX is < 0.0 or > 1.0 || normY is < 0.0 or > 1.0)
            return null;
        foreach (var r in atlas.Regions)
        {
            if (r.Outlines.Any(ring => IsPointInPolygon(normX, normY, ring)))
                return r;
        }
        return null;
    }

    private static WorldActionResult ApplyTrade(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null)
            return Fail(state, $"未知目标国家：{targetCode}");
        if (nation.Code == PlayerNationCode)
            return Fail(state, "无法对现代中国自身发起对外商贸互惠指令。");

        var currentStatus = state.NationRelations.GetValueOrDefault(nation.Code, WorldDiplomaticStatus.Neutral);
        if (currentStatus == WorldDiplomaticStatus.AtWar)
            return Fail(state, $"当前与 {nation.Name} 处于交战状态，须先停战议和方可签署商贸互惠。");

        if (CountControlledRegions(atlas, state, nation.Code) == 0)
            return Fail(state, "对方已无实控政区。归还领土后再商谈贸易。");
        if (currentStatus == WorldDiplomaticStatus.Embargoed)
            return Fail(state, "禁运期间不能签约。结束全部战争，待威胁低于 35、好感高于 -30 后恢复贸易。");
        if (currentStatus is WorldDiplomaticStatus.TradePartner or WorldDiplomaticStatus.Allied)
            return Fail(state, $"与 {nation.Name} 的协定仍有效，无需重复签约。");

        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);

        int oldOp = opinions.GetValueOrDefault(nation.Code, nation.InitialRelation);
        int newOp = Math.Clamp(oldOp + 18, -100, 100);
        opinions[nation.Code] = newOp;
        threat[nation.Code] = Math.Max(0, threat.GetValueOrDefault(nation.Code, 0) - 8);
        if (currentStatus != WorldDiplomaticStatus.Allied)
            relations[nation.Code] = WorldDiplomaticStatus.TradePartner;
        notes[nation.Code] = "双边商贸互惠生效";

        var deals = GetActiveTradeDeals(state).ToList();
        string dealNote = "";
        if (!deals.Any(d => d.NationCode == nation.Code) && deals.Count < MaxActiveTradeDeals)
        {
            var offer = BuildTradeDealOffer(atlas, state, day, nation.Code, TradeDealKind.IndustrialTrade);
            deals.Add(offer);
            dealNote = $"（已开辟工业互惠商路：每日粮 +{offer.DailyGrainIn}、续局财政 +{offer.DailyTreasuryIn}）";
        }

        string summary = $"与 {nation.Name} 签署商贸互惠协定：双边关系升至 {newOp:+#;-#;0}，确立贸易伙伴地位。{dealNote}";
        var log = new WorldOperationLog(day, PlayerNationCode, nation.Code, regionId, "商贸互惠", summary, false);
        var next = state with
        {
            NationRelations = relations,
            NationOpinions = opinions,
            NationThreat = threat,
            NationReactionNotes = notes,
            ActiveTradeDeals = deals.Count > 0 ? deals.ToArray() : null,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log);
    }

    private static WorldActionResult ApplyTradeDeal(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId, TradeDealKind kind)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null) return Fail(state, $"未知目标国家：{targetCode}");
        if (nation.Code == PlayerNationCode) return Fail(state, "无法对现代中国自身发起对外商贸。");

        var currentStatus = state.NationRelations.GetValueOrDefault(nation.Code, WorldDiplomaticStatus.Neutral);
        if (currentStatus == WorldDiplomaticStatus.AtWar)
            return Fail(state, $"与 {nation.Name} 正处于交战状态，无法签约。");
        if (currentStatus == WorldDiplomaticStatus.Embargoed)
            return Fail(state, $"{nation.Name} 正在实施禁运：可先派「外交斡旋」缓和，或下达「破封通牒」。");
        if (CountControlledRegions(atlas, state, nation.Code) == 0)
            return Fail(state, "对方已无实控政区，无法开展商贸。");

        if (kind == TradeDealKind.OilBarter)
        {
            int oilCap = Math.Max(nation.OilOutput,
                atlas.Regions.Where(r => GetRegionController(atlas, state, r.Id) == nation.Code).Sum(r => r.OilYield));
            if (oilCap < 15)
                return Fail(state, $"{nation.Name} 缺乏规模石油产能（产油 {oilCap}），请选择工业互惠或粮贸互换。");
        }

        var deals = GetActiveTradeDeals(state).ToList();
        var existing = deals.FirstOrDefault(d => d.NationCode == nation.Code);
        if (existing != null && existing.Kind == kind)
            return Fail(state, $"与 {nation.Name} 的「{TradeDealKindLabel(kind)}」商路已在运行中。");
        if (existing == null && deals.Count >= GetMaxActiveTradeDeals(state))
            return Fail(state, $"活跃双边商路已达上限（{GetMaxActiveTradeDeals(state)}/{GetMaxActiveTradeDeals(state)}），请先中止一条现有商路或颁布自由开放港法令。");

        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);

        int oldOp = opinions.GetValueOrDefault(nation.Code, nation.InitialRelation);
        bool firstDeal = currentStatus == WorldDiplomaticStatus.Neutral;
        int opGain = firstDeal ? 14 : 4;
        int newOp = Math.Clamp(oldOp + opGain, -100, 100);
        opinions[nation.Code] = newOp;
        threat[nation.Code] = Math.Max(0, threat.GetValueOrDefault(nation.Code, 0) - (firstDeal ? 6 : 2));
        if (currentStatus != WorldDiplomaticStatus.Allied)
            relations[nation.Code] = WorldDiplomaticStatus.TradePartner;

        if (existing != null) deals.Remove(existing);
        var offer = BuildTradeDealOffer(atlas, state with { NationRelations = relations }, day, nation.Code, kind);
        deals.Add(offer);

        string flowDesc = kind == TradeDealKind.OilBarter
            ? $"每日以 {offer.DailyGoodsOut} 件工业品换取 +{offer.DailyFuelIn} 份燃油"
            : $"每日以 {offer.DailyGoodsOut} 件工业品换取 +{offer.DailyGrainIn} 份主粮";
        notes[nation.Code] = $"{TradeDealKindLabel(kind)}运行中（{flowDesc}）";

        string summary = $"与 {nation.Name} 签署「{TradeDealKindLabel(kind)}」：{flowDesc}，好感升至 {newOp:+#;-#;0}。";
        var log = new WorldOperationLog(day, PlayerNationCode, nation.Code, regionId, TradeDealKindLabel(kind), summary, false);
        var next = state with
        {
            NationRelations = relations,
            NationOpinions = opinions,
            NationThreat = threat,
            NationReactionNotes = notes,
            ActiveTradeDeals = deals.ToArray(),
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log);
    }

    private static WorldActionResult ApplyCancelTrade(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null) return Fail(state, $"未知目标国家：{targetCode}");
        var deals = GetActiveTradeDeals(state).ToList();
        var existing = deals.FirstOrDefault(d => d.NationCode == targetCode);
        if (existing == null) return Fail(state, $"当前未与 {nation.Name} 运行中的定向商路。");

        deals.Remove(existing);
        var opinions = Clone(state.NationOpinions);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        int newOp = Math.Clamp(opinions.GetValueOrDefault(targetCode, nation.InitialRelation) - 4, -100, 100);
        opinions[targetCode] = newOp;
        notes[targetCode] = "已主动中止双边定向商路";

        string summary = $"已中止与 {nation.Name} 的「{TradeDealKindLabel(existing.Kind)}」商路（释放 1 个商路槽位），好感微调至 {newOp:+#;-#;0}。";
        var log = new WorldOperationLog(day, PlayerNationCode, targetCode, regionId, "中止商路", summary, false);
        var next = state with
        {
            NationOpinions = opinions,
            NationReactionNotes = notes,
            ActiveTradeDeals = deals.Count > 0 ? deals.ToArray() : null,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log);
    }

    private static WorldActionResult ApplyDiplomaticCharm(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null || targetCode == PlayerNationCode) return Fail(state, $"未知目标国家：{targetCode}");
        var status = state.NationRelations.GetValueOrDefault(targetCode, WorldDiplomaticStatus.Neutral);
        if (status == WorldDiplomaticStatus.AtWar) return Fail(state, $"与 {nation.Name} 正在交战，请使用「停战谈判」。");
        if (CountControlledRegions(atlas, state, targetCode) == 0) return Fail(state, "对方已无实控政区。");

        int cdUntil = GetCharmCooldownUntil(state, targetCode);
        if (day < cdUntil)
            return Fail(state, $"对 {nation.Name} 的外事使团冷却中，还需 {cdUntil - day} 日（第 {cdUntil} 日可再派）。");

        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var coalition = new HashSet<string>(state.CoalitionMembers ?? [], StringComparer.Ordinal);
        var charmCd = CloneDictOrEmpty(state.CharmCooldownDays);

        var mods = NationalPolicyEngine.EvaluateModifiers(state);
        int opAdd = 14 + mods.CharmOpinionBonus;
        int cdDays = Math.Max(2, DiplomaticCharmCooldownDays - mods.CharmCooldownReductionDays);
        int newOp = Math.Clamp(opinions.GetValueOrDefault(targetCode, nation.InitialRelation) + opAdd, -100, 100);
        int newTh = Math.Max(0, threat.GetValueOrDefault(targetCode, 0) - 10);
        opinions[targetCode] = newOp;
        threat[targetCode] = newTh;
        charmCd[targetCode] = day + cdDays;
        int tension = Math.Clamp(state.WorldTension - 2, 10, 100);

        string thawNote = "";
        if (newTh < 35 && newOp > -30)
        {
            bool leftCoal = coalition.Remove(targetCode);
            if (status == WorldDiplomaticStatus.Embargoed)
            {
                relations[targetCode] = WorldDiplomaticStatus.Neutral;
                thawNote = leftCoal ? "，对方已退出联防并解除禁运！" : "，对方已解除贸易禁运！";
            }
            else if (leftCoal)
            {
                thawNote = "，对方已退出对华联防阵线！";
            }
        }
        notes[targetCode] = thawNote.Length > 0 ? "外交斡旋见效，关系回暖" : "接待中方工业外事使团，好感回升";

        string summary = $"向 {nation.Name} 派出工业外事使团：好感升至 {newOp:+#;-#;0}，威胁降至 {newTh}，全球紧张度 {tension}{thawNote}";
        var log = new WorldOperationLog(day, PlayerNationCode, targetCode, regionId, "外交斡旋", summary, false);
        var next = state with
        {
            NationRelations = relations,
            NationOpinions = opinions,
            NationThreat = threat,
            NationReactionNotes = notes,
            CoalitionMembers = coalition.OrderBy(c => c, StringComparer.Ordinal).ToArray(),
            CharmCooldownDays = charmCd,
            WorldTension = tension,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log);
    }

    private static WorldActionResult ApplyFormAlliance(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null || targetCode == PlayerNationCode) return Fail(state, $"未知目标国家：{targetCode}");
        var status = state.NationRelations.GetValueOrDefault(targetCode, WorldDiplomaticStatus.Neutral);
        if (status == WorldDiplomaticStatus.Allied) return Fail(state, $"已与 {nation.Name} 缔结战略同盟。");
        if (status != WorldDiplomaticStatus.TradePartner)
            return Fail(state, $"须先与 {nation.Name} 建立商贸伙伴关系，方可进一步缔结战略同盟。");

        int op = state.NationOpinions.GetValueOrDefault(targetCode, nation.InitialRelation);
        int th = GetNationThreat(state, targetCode);
        int allyMin = NationalPolicyEngine.EvaluateModifiers(state).AllianceOpinionThreshold;
        if (op < allyMin) return Fail(state, $"缔结同盟需双边好感 ≥ {allyMin}（当前 {op}），可先派「外交斡旋」提升好感。");
        if (th >= 25) return Fail(state, $"对方戒备威胁过高（当前 {th}，须 < 25），请先降温再议同盟。");

        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var coalition = new HashSet<string>(state.CoalitionMembers ?? [], StringComparer.Ordinal);
        coalition.Remove(targetCode);

        relations[targetCode] = WorldDiplomaticStatus.Allied;
        opinions[targetCode] = Math.Clamp(op + 12, -100, 100);
        threat[targetCode] = 0;
        notes[targetCode] = "战略同盟生效（商路产出 +25%，永不加入反华联防）";

        // Upgrade any active trade deal with this nation by +25%
        var deals = GetActiveTradeDeals(state).Select(d =>
            d.NationCode == targetCode && d.Kind != TradeDealKind.ForcedOilConcession
                ? BuildTradeDealOffer(atlas, state with { NationRelations = relations }, d.StartDay, targetCode, d.Kind)
                : d).ToArray();

        string summary = $"与 {nation.Name} 正式缔结「战略互助同盟」：双边商路产出提升 +25%，对方承诺永不加入对华联防！";
        var log = new WorldOperationLog(day, PlayerNationCode, targetCode, regionId, "缔结同盟", summary, false);
        var next = state with
        {
            NationRelations = relations,
            NationOpinions = opinions,
            NationThreat = threat,
            NationReactionNotes = notes,
            CoalitionMembers = coalition.OrderBy(c => c, StringComparer.Ordinal).ToArray(),
            ActiveTradeDeals = deals.Length > 0 ? deals : null,
            PolicyState = state.PolicyState != null ? state.PolicyState with { EraScore = state.PolicyState.EraScore + 10 } : null,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log);
    }

    private static WorldActionResult ApplyCovertIntel(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null || targetCode == PlayerNationCode) return Fail(state, $"未知目标国家：{targetCode}");
        if (CountControlledRegions(atlas, state, targetCode) == 0) return Fail(state, "对方已无实控政区。");

        int curUntil = GetIntelUntilDay(state, targetCode);
        if (curUntil - day > 5)
            return Fail(state, $"对 {nation.Name} 的情报网仍在高效运作（剩余 {curUntil - day} 日），无需重复部署。");

        var intel = CloneDictOrEmpty(state.IntelUntilDays);
        int nextUntil = day + 12;
        intel[targetCode] = nextUntil;

        var strength = Clone(state.NationStrength);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var rel = state.NationRelations.GetValueOrDefault(targetCode, WorldDiplomaticStatus.Neutral);
        string effectNote;
        if (rel == WorldDiplomaticStatus.AtWar)
        {
            int curStr = strength.GetValueOrDefault(targetCode, nation.MilitaryPower);
            int drop = Math.Min(6, Math.Max(0, curStr - 5));
            strength[targetCode] = curStr - drop;
            effectNote = $"同时破袭敌后勤节点（敌军力 -{drop}）";
        }
        else
        {
            threat[targetCode] = Math.Max(0, threat.GetValueOrDefault(targetCode, 0) - 6);
            effectNote = $"同时分化对方鹰派游说（威胁 -6）";
        }

        int tension = Math.Clamp(state.WorldTension + 1, 0, 100);
        notes[targetCode] = $"情报破译生效至第 {nextUntil} 日（我攻+15% / 敌防-10%）";
        string summary = $"【情报渗透】已建立对 {nation.Name} 的 12 日情报优势（攻+15%、敌防-10%），{effectNote}。";
        var log = new WorldOperationLog(day, PlayerNationCode, targetCode, regionId, "情报渗透", summary, false);
        var next = state with
        {
            IntelUntilDays = intel,
            NationStrength = strength,
            NationThreat = threat,
            NationReactionNotes = notes,
            WorldTension = tension,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log);
    }

    private static WorldActionResult ApplyPacifyRegion(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        if (string.IsNullOrWhiteSpace(regionId)) return Fail(state, "请指定要安抚治理的占领区。");
        var reg = atlas.FindRegion(regionId);
        if (reg == null) return Fail(state, $"未知政区：{regionId}");
        if (reg.OwnerCode == PlayerNationCode) return Fail(state, $"{reg.Name} 为本土核心区，顺从度已满 100%。");
        if (GetRegionController(atlas, state, regionId) != PlayerNationCode)
            return Fail(state, $"{reg.Name} 并非我方占领区。");

        int curComp = GetRegionCompliance(atlas, state, regionId);
        if (curComp >= 100) return Fail(state, $"{reg.Name} 顺从度已达 100%，资源产率满额释放。");

        var compDict = CloneDictOrEmpty(state.RegionCompliance);
        int nextComp = Math.Min(100, curComp + 25);
        compDict[regionId] = nextComp;

        var opinions = Clone(state.NationOpinions);
        opinions[reg.OwnerCode] = Math.Clamp(opinions.GetValueOrDefault(reg.OwnerCode) + 4, -100, 100);
        int tension = Math.Clamp(state.WorldTension - 1, 10, 100);

        string bonusTag = nextComp >= 80 ? "（已达高度顺从：本区海外资源提取 +25%！）" : "（达 80% 可解锁 +25% 海外资源产率）";
        string summary = $"【安抚治理】{reg.Name} 军政民生整合推进，顺从度升至 {nextComp}%{bonusTag}。";
        var log = new WorldOperationLog(day, PlayerNationCode, reg.OwnerCode, regionId, "安抚治理", summary, false);
        var next = state with
        {
            RegionCompliance = compDict,
            NationOpinions = opinions,
            WorldTension = tension,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log);
    }

    private static WorldActionResult ApplyDeter(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null)
            return Fail(state, $"未知目标国家：{targetCode}");
        if (nation.Code == PlayerNationCode)
            return Fail(state, "无法对现代中国自身执行海空战略威慑。");

        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);

        int oldOp = opinions.GetValueOrDefault(nation.Code, nation.InitialRelation);
        int newOp = Math.Clamp(oldOp - 10, -100, 100);
        opinions[nation.Code] = newOp;
        threat[nation.Code] = Math.Clamp(threat.GetValueOrDefault(nation.Code, 0) + 12, 0, 100);
        notes[nation.Code] = "受我方海空战略威慑警觉";

        var currentStatus = relations.GetValueOrDefault(nation.Code, WorldDiplomaticStatus.Neutral);
        if (currentStatus == WorldDiplomaticStatus.AtWar)
            return Fail(state, "交战期间不能威慑。");
        if (state.RecentOps.Any(o => o.Day == day && o.TargetCode == targetCode && o.ActionLabel == "战略威慑"))
            return Fail(state, "今日已对该国实施威慑。");
        if (currentStatus == WorldDiplomaticStatus.TradePartner && newOp < -15)
            relations[nation.Code] = WorldDiplomaticStatus.Embargoed;

        int chnPower = state.NationStrength.GetValueOrDefault(PlayerNationCode, atlas.Nation(PlayerNationCode).MilitaryPower);
        int tgtPower = Math.Max(1, state.NationStrength.GetValueOrDefault(nation.Code, nation.MilitaryPower));
        int ratio = Math.Max(1, chnPower / tgtPower);
        int tension = Math.Clamp(state.WorldTension + 3, 0, 100);

        var deterred = CloneDictOrEmpty(state.DeterredUntilDays);
        int detDur = DeterrenceDurationDays + NationalPolicyEngine.EvaluateModifiers(state).DeterDurationBonusDays;
        int suppressUntil = day + detDur;
        deterred[nation.Code] = Math.Max(deterred.GetValueOrDefault(nation.Code), suppressUntil);
        var notices = CloneDictOrEmpty(state.InterventionDays);
        bool cancelledNotice = notices.Remove(nation.Code);
        notes[nation.Code] = cancelledNotice
            ? $"海空威慑迫使撤回参战警告（联防受抑至第 {suppressUntil} 日）"
            : $"受我方海空代差威慑（联防与参战受抑至第 {suppressUntil} 日）";

        string extra = cancelledNotice ? "并迫使对方撤回参战警告！" : $"压制其联防与参战意愿至第 {suppressUntil} 日（同时提升后续通牒成功率）。";
        string summary = $"对 {nation.Name} 实施远洋海空联合战略威慑（代差 {ratio}:1）：关系 {newOp:+#;-#;0}，紧张度 {tension}，{extra}";
        var log = new WorldOperationLog(day, PlayerNationCode, nation.Code, regionId, "战略威慑", summary, false);
        var next = state with
        {
            NationRelations = relations,
            NationOpinions = opinions,
            NationThreat = threat,
            NationReactionNotes = notes,
            DeterredUntilDays = deterred,
            InterventionDays = notices,
            WorldTension = tension,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log);
    }

    private static WorldActionResult ApplyUltimatum(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId, string ultimatumKind)
    {
        var eval = EvaluateUltimatum(atlas, state, targetCode, ultimatumKind);
        if (!eval.CanIssue) return Fail(state, eval.Reason);

        var nation = atlas.Nation(targetCode);
        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var coalition = new HashSet<string>(state.CoalitionMembers ?? [], StringComparer.Ordinal);
        var deterred = CloneDictOrEmpty(state.DeterredUntilDays);
        var notices = CloneDictOrEmpty(state.InterventionDays);
        var deals = GetActiveTradeDeals(state).ToList();
        var recentReactions = state.RecentReactions ?? [];
        var reactions = new List<WorldReactionEvent>();
        int tension = state.WorldTension;

        if (ultimatumKind == "ultimatum_embargo")
        {
            if (eval.WillYield)
            {
                coalition.Remove(targetCode);
                notices.Remove(targetCode);
                if (relations.GetValueOrDefault(targetCode) == WorldDiplomaticStatus.Embargoed)
                    relations[targetCode] = WorldDiplomaticStatus.Neutral;
                opinions[targetCode] = Math.Clamp(opinions.GetValueOrDefault(targetCode) - 12, -100, 100);
                threat[targetCode] = Math.Clamp(threat.GetValueOrDefault(targetCode) + 8, 0, 100);
                deterred[targetCode] = day + 15;
                tension = Math.Clamp(tension + 4, 0, 100);
                notes[targetCode] = $"迫于海空通牒解除禁运并退出联防（受抑至第 {day + 15} 日）";

                string summary = $"【破封通牒成功】{nation.Name} 忌惮我方 {eval.PowerRatio}:1 现代军力代差，宣布解除对华禁运并退出联防！";
                var log = new WorldOperationLog(day, PlayerNationCode, targetCode, regionId, "破封通牒", summary, false);
                var next = state with
                {
                    NationRelations = relations,
                    NationOpinions = opinions,
                    NationThreat = threat,
                    NationReactionNotes = notes,
                    CoalitionMembers = coalition.OrderBy(c => c, StringComparer.Ordinal).ToArray(),
                    DeterredUntilDays = deterred,
                    InterventionDays = notices,
                    WorldTension = tension,
                    RecentOps = AppendLog(state.RecentOps, log),
                    CurrentDay = Math.Max(state.CurrentDay, day)
                };
                return new WorldActionResult(true, next, summary, log);
            }
            else
            {
                opinions[targetCode] = Math.Clamp(opinions.GetValueOrDefault(targetCode) - 18, -100, 100);
                threat[targetCode] = Math.Clamp(threat.GetValueOrDefault(targetCode) + 15, 0, 100);
                tension = Math.Clamp(tension + 8, 0, 100);
                notes[targetCode] = "强硬拒绝中方破封通牒，维持戒备";
                var rx = new WorldReactionEvent(day, targetCode, nation.Name, WorldReactionKind.Condemn,
                    $"{nation.Name}拒绝破封通牒", $"{nation.Name}依托多国联防拒绝解禁，全球紧张度升至 {tension}。", -18, 15, false);
                reactions.Add(rx);
                recentReactions = AppendBounded(recentReactions, rx, MaxRecentReactions);
                string summary = $"【通牒遭拒】{nation.Name} 拒绝解除禁运（建议先实施海空威慑或通过外交斡旋分化联防）。";
                var log = new WorldOperationLog(day, PlayerNationCode, targetCode, regionId, "通牒遭拒", summary, false);
                var next = state with
                {
                    NationOpinions = opinions,
                    NationThreat = threat,
                    NationReactionNotes = notes,
                    WorldTension = tension,
                    RecentReactions = recentReactions,
                    RecentOps = AppendLog(state.RecentOps, log),
                    CurrentDay = Math.Max(state.CurrentDay, day)
                };
                return new WorldActionResult(true, next, summary, log, reactions.ToArray());
            }
        }
        else // ultimatum_oil
        {
            if (eval.WillYield)
            {
                deals.RemoveAll(d => d.NationCode == targetCode);
                var offer = BuildTradeDealOffer(atlas, state, day, targetCode, TradeDealKind.ForcedOilConcession);
                deals.Add(offer);
                opinions[targetCode] = Math.Clamp(opinions.GetValueOrDefault(targetCode) - 22, -100, 100);
                threat[targetCode] = Math.Clamp(threat.GetValueOrDefault(targetCode) + 20, 0, 100);
                deterred[targetCode] = day + ForcedConcessionDays;
                tension = Math.Clamp(tension + 6, 0, 100);
                notes[targetCode] = $"迫于海空施压提供应急石油特许（+{offer.DailyFuelIn}油/日，至第 {offer.ExpiresDay} 日）";

                string summary = $"【能源特许达成】{nation.Name} 在海空强压下同意提供 {ForcedConcessionDays} 日应急石油配额（+{offer.DailyFuelIn} 燃油/日，免付工业品），全球紧张度升至 {tension}。";
                var log = new WorldOperationLog(day, PlayerNationCode, targetCode, regionId, "能源特许", summary, false);
                var next = state with
                {
                    NationOpinions = opinions,
                    NationThreat = threat,
                    NationReactionNotes = notes,
                    DeterredUntilDays = deterred,
                    ActiveTradeDeals = deals.ToArray(),
                    WorldTension = tension,
                    RecentOps = AppendLog(state.RecentOps, log),
                    CurrentDay = Math.Max(state.CurrentDay, day)
                };
                return new WorldActionResult(true, next, summary, log);
            }
            else
            {
                relations[targetCode] = WorldDiplomaticStatus.Embargoed;
                deals.RemoveAll(d => d.NationCode == targetCode);
                opinions[targetCode] = Math.Clamp(opinions.GetValueOrDefault(targetCode) - 25, -100, 100);
                threat[targetCode] = Math.Clamp(threat.GetValueOrDefault(targetCode) + 22, 0, 100);
                tension = Math.Clamp(tension + 9, 0, 100);
                notes[targetCode] = "拒绝能源施压并宣布对华禁运";
                var rx = new WorldReactionEvent(day, targetCode, nation.Name, WorldReactionKind.Embargo,
                    $"{nation.Name}反制能源施压并禁运", $"{nation.Name}拒绝单方面供油要求并宣布贸易禁运！", -25, 22, true);
                reactions.Add(rx);
                recentReactions = AppendBounded(recentReactions, rx, MaxRecentReactions);
                string summary = $"【施压反噬】{nation.Name} 拒绝能源特许并宣布对华禁运，全球紧张度升至 {tension}！";
                var log = new WorldOperationLog(day, PlayerNationCode, targetCode, regionId, "能源施压遭拒", summary, false);
                var next = state with
                {
                    NationRelations = relations,
                    NationOpinions = opinions,
                    NationThreat = threat,
                    NationReactionNotes = notes,
                    ActiveTradeDeals = deals.Count > 0 ? deals.ToArray() : null,
                    WorldTension = tension,
                    RecentReactions = recentReactions,
                    RecentOps = AppendLog(state.RecentOps, log),
                    CurrentDay = Math.Max(state.CurrentDay, day)
                };
                return new WorldActionResult(true, next, summary, log, reactions.ToArray());
            }
        }
    }

    private static ActiveTradeDeal[]? MaintainTradeDealsOneDay(
        WorldAtlas atlas,
        WorldMapState state,
        Dictionary<string, WorldDiplomaticStatus> relations,
        Dictionary<string, int> opinions,
        Dictionary<string, string> controllers,
        int day,
        List<WorldOperationLog> newLogs,
        ref WorldOperationLog[] recentOps)
    {
        var deals = state.ActiveTradeDeals;
        if (deals == null || deals.Length == 0) return null;

        var kept = new List<ActiveTradeDeal>();
        foreach (var d in deals)
        {
            var rel = relations.GetValueOrDefault(d.NationCode, WorldDiplomaticStatus.Neutral);
            bool lostAll = !controllers.ContainsValue(d.NationCode);
            bool terminated = rel == WorldDiplomaticStatus.AtWar || lostAll
                || (rel == WorldDiplomaticStatus.Embargoed && d.Kind != TradeDealKind.ForcedOilConcession);
            if (terminated)
            {
                var natName = atlas.FindNation(d.NationCode)?.Name ?? d.NationCode;
                var entry = new WorldOperationLog(day, PlayerNationCode, d.NationCode, "", "商路中断",
                    $"与 {natName} 的「{TradeDealKindLabel(d.Kind)}」因战事或禁运自动中断。", false);
                newLogs.Add(entry);
                recentOps = AppendLog(recentOps, entry);
                continue;
            }
            if (d.ExpiresDay > 0 && day >= d.ExpiresDay)
            {
                var natName = atlas.FindNation(d.NationCode)?.Name ?? d.NationCode;
                var entry = new WorldOperationLog(day, PlayerNationCode, d.NationCode, "", "协定期满",
                    $"与 {natName} 的「{TradeDealKindLabel(d.Kind)}」已执行期满结束。", false);
                newLogs.Add(entry);
                recentOps = AppendLog(recentOps, entry);
                continue;
            }

            // Peaceful ongoing trade gradually builds mutual trust (+1 opinion every 10 days)
            if (d.Kind != TradeDealKind.ForcedOilConcession && day % 10 == 0)
                opinions[d.NationCode] = Math.Clamp(opinions.GetValueOrDefault(d.NationCode) + 1, -100, 100);

            kept.Add(d);
        }
        return kept.Count > 0 ? kept.ToArray() : null;
    }

    private static WorldActionResult ApplyDeclareWar(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null)
            return Fail(state, $"未知目标国家：{targetCode}");
        if (nation.Code == PlayerNationCode)
            return Fail(state, "不能对现代中国（CHN）自身宣战。");

        var currentStatus = state.NationRelations.GetValueOrDefault(nation.Code, WorldDiplomaticStatus.Neutral);
        if (currentStatus == WorldDiplomaticStatus.AtWar)
            return Fail(state, $"已与 {nation.Name} 处于正式交战状态。");

        if (CountControlledRegions(atlas, state, nation.Code) == 0)
            return Fail(state, "对方已无实控政区，无法再次宣战。");
        if (day < state.NextWarDeclareDay && state.NextWarDeclareDay > GetTruceUntilDay(state, nation.Code))
        {
            int left = state.NextWarDeclareDay - day;
            return Fail(state, $"全国外交与作战参谋部尚在宣战冷却期内，还需 {left} 天（第 {state.NextWarDeclareDay} 日后方可再次宣战）。");
        }

        int truceUntil = GetTruceUntilDay(state, nation.Code);
        if (day < truceUntil)
        {
            int left = truceUntil - day;
            return Fail(state, $"与 {nation.Name} 仍处停战休战期内，还需 {left} 天（第 {truceUntil} 日届满）。");
        }

        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var strength = Clone(state.NationStrength);
        var warStart = CloneDictOrEmpty(state.WarStartDays);
        var warReady = CloneDictOrEmpty(state.WarReadyDays);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var coalition = new HashSet<string>(state.CoalitionMembers ?? [], StringComparer.Ordinal);

        bool wasTradePartner = currentStatus is WorldDiplomaticStatus.TradePartner or WorldDiplomaticStatus.Allied;
        relations[nation.Code] = WorldDiplomaticStatus.AtWar;
        int oldOp = opinions.GetValueOrDefault(nation.Code, nation.InitialRelation);
        int newOp = Math.Clamp(oldOp - 55, -100, 100);
        opinions[nation.Code] = newOp;
        threat[nation.Code] = Math.Clamp(threat.GetValueOrDefault(nation.Code, 0) + 45, 0, 100);
        warStart[nation.Code] = day;
        warReady[nation.Code] = day + WarPrepDays;
        notes[nation.Code] = $"交战中（战前展开至第 {day + WarPrepDays} 日）";

        int tensionAdd = wasTradePartner ? 18 : 12;
        int tension = Math.Clamp(state.WorldTension + tensionAdd, 0, 100);


        var reactions = EvaluateThirdPartyReactions(
            atlas, day, "declare_war", nation.Code, null,
            tension, relations, opinions, strength, threat, notes, coalition, state.TruceUntilDays,
            wasTradePartner);

        var recentReactions = state.RecentReactions ?? [];
        foreach (var rx in reactions)
            recentReactions = AppendBounded(recentReactions, rx, MaxRecentReactions);

        string reactSummary = reactions.Count > 0
            ? $"引发 {reactions.Count} 国即时反应（{string.Join("、", reactions.Take(3).Select(r => $"{r.NationName}{ReactionKindLabel(r.Kind)}"))}）。"
            : "各国正密切观望局势。";
        string summary = $"正式向 {nation.Name} 宣战！需 {WarPrepDays} 日完成战前动员展开（第 {day + WarPrepDays} 日可发起进攻），全球紧张度升至 {tension}。{reactSummary}";
        var log = new WorldOperationLog(day, PlayerNationCode, nation.Code, regionId, "正式宣战", summary, true);

        var next = state with
        {
            NationRelations = relations,
            NationOpinions = opinions,
            NationStrength = strength,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day),
            WorldTension = tension,
            NextWarDeclareDay = day + WarDeclareCooldownDays,
            WarStartDays = warStart,
            WarReadyDays = warReady,
            NationThreat = threat,
            NationReactionNotes = notes,
            CoalitionMembers = coalition.OrderBy(c => c, StringComparer.Ordinal).ToArray(),
            RecentReactions = recentReactions
        };
        return new WorldActionResult(true, next, summary, log, reactions.ToArray());
    }

    private static WorldActionResult ApplyStrikeRegion(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        if (string.IsNullOrWhiteSpace(regionId))
            return Fail(state, "必须指定夺取作战的目标政区 ID。");

        var region = atlas.FindRegion(regionId);
        if (region == null)
            return Fail(state, $"未知目标政区：{regionId}");

        string controllerCode = GetRegionController(atlas, state, region.Id);
        if (controllerCode == PlayerNationCode)
            return Fail(state, $"{region.Name} 已在现代中国实际控制之下，无需重复进攻。");

        if (!string.IsNullOrWhiteSpace(targetCode) && targetCode != controllerCode)
            return Fail(state, $"{region.Name} 当前实际控制方为 {controllerCode}，而非 {targetCode}。");

        var defender = atlas.Nation(controllerCode);
        var relation = state.NationRelations.GetValueOrDefault(controllerCode, WorldDiplomaticStatus.Neutral);
        if (relation != WorldDiplomaticStatus.AtWar)
            return Fail(state, $"尚未与 {defender.Name} 处于交战状态，无法对 {region.Name} 发起夺控作战。");

        int readyDay = GetWarReadyDay(state, controllerCode);
        if (day < readyDay)
        {
            int left = readyDay - day;
            return Fail(state, $"部队尚在战前动员展开期，还需 {left} 天（第 {readyDay} 日后方可对 {defender.Name} 发起进攻）。");
        }

        var existingOps = GetActiveOperations(state);
        if (existingOps.Any(o => o.IsPlayerAttack && o.TargetRegionId == region.Id))
            return Fail(state, $"{region.Name} 已有正在进行的我方进攻战役，请推进时间等待战果。");

        int playerOpsCount = existingOps.Count(o => o.IsPlayerAttack);
        int maxFronts = GetMaxConcurrentPlayerOps(state);
        if (playerOpsCount >= maxFronts)
            return Fail(state, $"同时进攻战线已达上限（{maxFronts}/{maxFronts}），请先完成或中止一条现有战役，或启用全民国防/蓝水威慑扩容。");

        var est = EstimateOperationPlan(atlas, state, region.Id);
        if (est.BlockedReason != null)
            return Fail(state, $"{est.BlockedReason}。需空闲、完成调防且战备达到 {MinAttackReadiness}%。");
        if (est.Reachable && est.AttackPower <= 0)
            return Fail(state, "可投入兵力不足，请先休整。");
        if (!est.Reachable)
            return Fail(state, $"{region.Name} 为内陆非接壤政区，须先控制相邻政区建立陆空前沿阵地。");

        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var strength = Clone(state.NationStrength);
        var warStart = CloneDictOrEmpty(state.WarStartDays);
        var warReady = CloneDictOrEmpty(state.WarReadyDays);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var coalition = new HashSet<string>(state.CoalitionMembers ?? [], StringComparer.Ordinal);

        int tension = Math.Clamp(state.WorldTension + 4, 0, 100);
        string opId = $"op_{day}_{region.Id}";
        string originName = atlas.Region(est.OriginRegionId).Name;
        string phase0 = PhaseLabelFor(0, est.TotalDays, true);
        var op = new ActiveWorldOperation(
            opId, PlayerNationCode, controllerCode,
            est.OriginRegionId, region.Id, est.AssaultMode,
            day, est.TotalDays, 0, 0, 0,
            phase0,
            [$"第{day}日 · 自{originName}发起「{est.AssaultMode}」（预计历时 {est.TotalDays} 日）"],
            IsPlayerAttack: true, PlannedAttackerLoss: est.EstAttackerLoss, PlannedDefenderLoss: est.EstDefenderLoss, LaunchReadiness: est.LaunchReadiness);

        var nextOps = existingOps.Append(op).ToArray();
        var reactions = EvaluateThirdPartyReactions(
            atlas, day, "strike_launch", controllerCode, region,
            tension, relations, opinions, strength, threat, notes, coalition, state.TruceUntilDays);

        var recentReactions = state.RecentReactions ?? [];
        foreach (var rx in reactions)
            recentReactions = AppendBounded(recentReactions, rx, MaxRecentReactions);

        var formations = GetFormations(state).ToArray();
        for (int i = 0; i < formations.Length; i++)
        {
            var unit = formations[i];
            if (unit.Id != est.GroundId && unit.Id != est.SupportId) continue;
            string duty = unit.Domain switch
            {
                MilitaryDomain.Ground => "突击", MilitaryDomain.Sea => "两栖护航", _ => "制空掩护"
            };
            formations[i] = unit with { AssignedOpId = opId, RegionId = est.OriginRegionId, StatusLabel = $"{duty} · {region.Name}" };
        }
        string formTag = $"（投入编队：{est.GroundId}+{est.SupportId}）";
        string summary = $"【发起进攻】已自 {originName} 对 {region.Name}（{defender.Name}）展开「{est.AssaultMode}」{formTag}，预计激战 {est.TotalDays} 日（补给充足时第 {day + est.TotalDays} 日决战，每日燃油 {est.Supply.Fuel}、工业品 {est.Supply.Goods}）。请推进时间查看战况。";
        var log = new WorldOperationLog(day, PlayerNationCode, controllerCode, region.Id, "发起进攻", summary, true);

        var next = state with
        {
            NationRelations = relations,
            NationOpinions = opinions,
            NationStrength = strength,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day),
            WorldTension = tension,
            WarStartDays = warStart,
            WarReadyDays = warReady,
            NationThreat = threat,
            NationReactionNotes = notes,
            CoalitionMembers = coalition.OrderBy(c => c, StringComparer.Ordinal).ToArray(),
            ActiveOperations = nextOps,
            RecentReactions = recentReactions,
            Formations = formations
        };
        return new WorldActionResult(true, next, summary, log, reactions.ToArray(), op);
    }

    private static WorldActionResult ApplyAbortOperation(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        if (string.IsNullOrWhiteSpace(regionId))
            return Fail(state, "必须指定要中止进攻的目标政区 ID。");

        var existingOps = GetActiveOperations(state);
        var targetOp = existingOps.FirstOrDefault(o => o.IsPlayerAttack && o.TargetRegionId == regionId);
        if (targetOp == null)
            return Fail(state, "该政区当前没有正在进行的我方进攻战役。");

        var region = atlas.Region(regionId);
        var nextOps = existingOps.Where(o => o.Id != targetOp.Id).ToArray();
        string summary = $"已中止对 {region.Name} 的进攻战役，部队有序撤回出发阵地（战线槽位已释放）。";
        var log = new WorldOperationLog(day, PlayerNationCode, targetOp.DefenderCode, regionId, "中止进攻", summary, false);
        var formations = GetFormations(state)
            .Select(f => f.AssignedOpId == targetOp.Id ? f with { AssignedOpId = null, StatusLabel = "撤回休整" } : f)
            .ToArray();
        var next = state with
        {
            ActiveOperations = nextOps,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day),
            Formations = formations
        };
        return new WorldActionResult(true, next, summary, log);
    }

    private static WorldActionResult ApplyPeace(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId, bool withdraw)
    {
        var nation = atlas.FindNation(targetCode);
        if (nation == null)
            return Fail(state, $"未知目标国家：{targetCode}");
        if (nation.Code == PlayerNationCode)
            return Fail(state, "无法对现代中国自身签署停战协议。");

        var currentStatus = state.NationRelations.GetValueOrDefault(nation.Code, WorldDiplomaticStatus.Neutral);
        if (currentStatus != WorldDiplomaticStatus.AtWar)
            return Fail(state, $"当前并未与 {nation.Name} 处于交战状态，无需停战议和。");

        var relations = Clone(state.NationRelations);
        var opinions = Clone(state.NationOpinions);
        var controllers = Clone(state.RegionControllers);
        var warStart = CloneDictOrEmpty(state.WarStartDays);
        var warReady = CloneDictOrEmpty(state.WarReadyDays);
        var truceUntil = CloneDictOrEmpty(state.TruceUntilDays);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);

        var occupied = atlas.Regions.Where(r => r.OwnerCode == nation.Code &&
            GetRegionController(atlas, state, r.Id) == PlayerNationCode).ToArray();
        if (withdraw && occupied.Length == 0)
            return Fail(state, "没有可归还的占领区。");
        if (withdraw)
            foreach (var r in occupied) controllers[r.Id] = nation.Code;

        relations[nation.Code] = WorldDiplomaticStatus.Neutral;
        warStart.Remove(nation.Code);
        warReady.Remove(nation.Code);
        truceUntil[nation.Code] = day + PeaceTruceDays;
        var notices = CloneDictOrEmpty(state.InterventionDays);
        notices.Remove(nation.Code);
        if (!relations.ContainsValue(WorldDiplomaticStatus.AtWar)) notices.Clear();

        // Abort any ongoing operations involving this nation
        var nextOps = GetActiveOperations(state)
            .Where(o => o.AttackerCode != nation.Code && o.DefenderCode != nation.Code)
            .Where(o => controllers[o.OriginRegionId] == o.AttackerCode && controllers[o.TargetRegionId] == o.DefenderCode)
            .ToArray();

        int oldOp = opinions.GetValueOrDefault(nation.Code, nation.InitialRelation);
        int newOp = Math.Clamp(oldOp + 10 + (withdraw ? 25 * occupied.Length : 0), -100, 100);
        opinions[nation.Code] = newOp;
        threat[nation.Code] = Math.Max(0, threat.GetValueOrDefault(nation.Code, 0) - (withdraw ? 25 : 8));
        notes[nation.Code] = $"停战休战至第 {day + PeaceTruceDays} 日";

        int tension = state.WorldTension;
        var reactions = new List<WorldReactionEvent>();
        var recentReactions = state.RecentReactions ?? [];
        if (withdraw)
        {
            tension = Math.Clamp(tension - 8 * occupied.Length, 10, 100);
            var rx = ApplyRestraintRelaxation(atlas, day, nation.Code, nation.Name, $"主动撤军归还 {occupied.Length} 处占领区",
                opinions, threat, notes, relations);
            if (rx != null)
            {
                reactions.Add(rx);
                recentReactions = AppendBounded(recentReactions, rx, MaxRecentReactions);
            }
        }

        string lineNote = withdraw ? $"撤军并归还 {occupied.Length} 处占领区"
            : occupied.Length > 0 ? $"保留 {occupied.Length} 处占领区驻防" : "双方恢复和平接触";

        string summary = $"与 {nation.Name} 签署停战议和协定：{lineNote}，休战期 {PeaceTruceDays} 日（至第 {day + PeaceTruceDays} 日），关系 {newOp:+#;-#;0}。";
        var log = new WorldOperationLog(day, PlayerNationCode, nation.Code, regionId, "停战议和", summary, false);
        var next = state with
        {
            RegionControllers = controllers,
            NationRelations = relations,
            NationOpinions = opinions,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day),
            WorldTension = tension,
            WarStartDays = warStart,
            WarReadyDays = warReady,
            TruceUntilDays = truceUntil,
            NationThreat = threat,
            NationReactionNotes = notes,
            InterventionDays = notices,
            CoalitionMembers = GetCoalitionMembers(state).Where(c => c != nation.Code).ToArray(),
            ActiveOperations = nextOps,
            Formations = UpdateIdleFormations(atlas, state, GetFormations(state).ToArray(), controllers, nextOps, 0),
            RecentReactions = recentReactions
        };
        return new WorldActionResult(true, next, summary, log, reactions.ToArray());
    }

    private static WorldActionResult ApplyLiberateReturn(
        WorldAtlas atlas, WorldMapState state, int day, string targetCode, string regionId)
    {
        if (string.IsNullOrWhiteSpace(regionId))
            return Fail(state, "必须指定撤军归还的目标政区 ID。");

        var region = atlas.FindRegion(regionId);
        if (region == null)
            return Fail(state, $"未知目标政区：{regionId}");

        if (region.OwnerCode == PlayerNationCode)
            return Fail(state, $"{region.Name} 为中国固有主权政区，不可执行撤军归还。");

        string controller = GetRegionController(atlas, state, region.Id);
        if (controller != PlayerNationCode)
            return Fail(state, $"{region.Name} 当前并非中国占领区，无法执行撤军归还。");

        if (!string.IsNullOrWhiteSpace(targetCode) && targetCode != region.OwnerCode)
            return Fail(state, $"{region.Name} 原属国家为 {region.OwnerCode}，与指定目标 {targetCode} 不符。");

        var owner = atlas.Nation(region.OwnerCode);
        var controllers = Clone(state.RegionControllers);
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var relations = Clone(state.NationRelations);

        controllers[region.Id] = owner.Code;
        int oldOp = opinions.GetValueOrDefault(owner.Code, owner.InitialRelation);
        int newOp = Math.Clamp(oldOp + 25, -100, 100);
        opinions[owner.Code] = newOp;
        threat[owner.Code] = Math.Max(0, threat.GetValueOrDefault(owner.Code, 0) - 12);
        notes[owner.Code] = $"感念归还{region.Name}";

        int tension = Math.Clamp(state.WorldTension - 8, 10, 100);
        var reactions = new List<WorldReactionEvent>();
        var recentReactions = state.RecentReactions ?? [];
        var rx = ApplyRestraintRelaxation(atlas, day, owner.Code, owner.Name, $"归还{region.Name}行政控制权",
            opinions, threat, notes, relations);
        if (rx != null)
        {
            reactions.Add(rx);
            recentReactions = AppendBounded(recentReactions, rx, MaxRecentReactions);
        }

        string summary = $"自 {region.Name} 主动撤军并将行政控制权归还 {owner.Name}：双边关系大幅改善至 {newOp:+#;-#;0}，全球紧张度降至 {tension}。";
        var log = new WorldOperationLog(day, PlayerNationCode, owner.Code, region.Id, "撤军归还", summary, false);
        var remaining = GetActiveOperations(state).Where(o => o.OriginRegionId != region.Id && o.TargetRegionId != region.Id).ToArray();
        var next = state with
        {
            RegionControllers = controllers,
            ActiveOperations = remaining,
            Formations = UpdateIdleFormations(atlas, state, GetFormations(state).ToArray(), controllers, remaining, 0),
            NationOpinions = opinions,
            NationThreat = threat,
            NationReactionNotes = notes,
            WorldTension = tension,
            RecentOps = AppendLog(state.RecentOps, log),
            RecentReactions = recentReactions,
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log, reactions.ToArray());
    }

    private static WorldReactionEvent? ApplyRestraintRelaxation(
        WorldAtlas atlas, int day, string targetCode, string targetName, string reason,
        Dictionary<string, int> opinions, Dictionary<string, int> threat,
        Dictionary<string, string> notes, Dictionary<string, WorldDiplomaticStatus> relations)
    {
        WorldNationDef? spokesman = null;
        foreach (var n in atlas.Nations.OrderByDescending(n => n.MilitaryPower).ThenBy(n => n.Code, StringComparer.Ordinal))
        {
            if (n.Code == PlayerNationCode || n.Code == targetCode || relations.GetValueOrDefault(n.Code) == WorldDiplomaticStatus.AtWar)
                continue;
            opinions[n.Code] = Math.Clamp(opinions.GetValueOrDefault(n.Code, n.InitialRelation) + 4, -100, 100);
            threat[n.Code] = Math.Max(0, threat.GetValueOrDefault(n.Code, 0) - 5);
            spokesman ??= n;
        }
        if (spokesman == null) return null;
        notes[spokesman.Code] = "认可中方克制态度，国际压力缓和";
        return new WorldReactionEvent(
            day, spokesman.Code, spokesman.Name, WorldReactionKind.ApproveRestraint,
            $"{spokesman.Name}赞许中方克制",
            $"中方{reason}，{spokesman.Name}等多国认为东亚局势出现缓和信号。",
            4, -5, false);
    }

    private static List<WorldReactionEvent> EvaluateThirdPartyReactions(
        WorldAtlas atlas,
        int day,
        string triggerKind,
        string targetCode,
        WorldRegionDef? region,
        int tension,
        Dictionary<string, WorldDiplomaticStatus> relations,
        Dictionary<string, int> opinions,
        Dictionary<string, int> strength,
        Dictionary<string, int> threat,
        Dictionary<string, string> notes,
        HashSet<string> coalition,
        Dictionary<string, int>? truceUntil,
        bool wasTradePartner = false)
    {
        var events = new List<WorldReactionEvent>();
        var targetNeighbors = GetNeighborNationCodes(atlas, targetCode, region);

        int atWarCount = relations.Count(kv => kv.Key != PlayerNationCode && kv.Value == WorldDiplomaticStatus.AtWar);
        bool eastAsiaLowTensionJpn = triggerKind == "declare_war" && targetCode == "JPN" && tension < 35 && atWarCount <= 1;

        foreach (var n in atlas.Nations.OrderBy(n => n.Code, StringComparer.Ordinal))
        {
            if (n.Code == PlayerNationCode || n.Code == targetCode) continue;
            var curStatus = relations.GetValueOrDefault(n.Code, WorldDiplomaticStatus.Neutral);
            if (curStatus == WorldDiplomaticStatus.AtWar) continue;

            int opDelta = 0;
            int thDelta = 0;
            var reasons = new List<string>();

            if (CommonwealthCodes.Contains(targetCode) && CommonwealthCodes.Contains(n.Code))
            {
                bool involvesBritain = targetCode == "GBR" || n.Code == "GBR";
                opDelta -= involvesBritain ? 40 : 18;
                thDelta += involvesBritain ? 35 : 18;
                reasons.Add("英联邦成员遇袭");
            }
            else if (AmericasCodes.Contains(targetCode) && n.Code == "USA")
            {
                opDelta -= 35; thDelta += 35;
                reasons.Add("门罗主义美洲防卫圈");
            }
            else if (AmericasCodes.Contains(targetCode) && AmericasCodes.Contains(n.Code))
            {
                opDelta -= 14; thDelta += 14;
                reasons.Add("泛美邻邦警觉");
            }
            else if (SharesMaritimeInterests(targetCode, n.Code))
            {
                opDelta -= 25; thDelta += 25;
                reasons.Add("海外航线利益受威胁");
            }

            if (region != null && region.Id is "DEI_OIL" or "PER_GULF" && OilWatchCodes.Contains(n.Code))
            {
                opDelta -= 14; thDelta += 18;
                reasons.Add("全球石油生命线震荡");
            }

            if (targetNeighbors.Contains(n.Code))
            {
                opDelta -= 18; thDelta += 22;
                reasons.Add($"与{atlas.Nation(targetCode).Name}邻近，担忧冲突扩散");
            }

            if (wasTradePartner && triggerKind == "declare_war" && n.Code is "GBR" or "USA" or "FRA" or "GER")
            {
                opDelta -= 10; thDelta += 10;
                reasons.Add("背信撕毁商贸协定");
            }

            // General global shock on capture or high-tension declarations
            if (opDelta == 0 && thDelta == 0)
            {
                if (triggerKind == "declare_war") { opDelta = -4; thDelta = 6; }
                else if (triggerKind == "capture_region") { opDelta = -5; thDelta = 8; }
                else continue;
            }

            if (triggerKind == "strike_launch")
            {
                opDelta /= 2;
                thDelta = Math.Max(2, thDelta / 2);
            }
            else if (triggerKind == "capture_region")
            {
                opDelta = opDelta * 2 / 3;
                thDelta = Math.Max(6, thDelta * 2 / 3);
            }

            if (eastAsiaLowTensionJpn && n.Code is "USA" or "SOV" or "GBR")
            {
                opDelta /= 2;
                reasons.Add("忌惮日本扩张暂持观望");
            }

            if (opDelta == 0 && thDelta == 0) continue;

            int newOp = Math.Clamp(opinions.GetValueOrDefault(n.Code, n.InitialRelation) + opDelta, -100, 100);
            int newTh = Math.Clamp(threat.GetValueOrDefault(n.Code, 0) + thDelta, 0, 100);
            opinions[n.Code] = newOp;
            threat[n.Code] = newTh;

            string reasonText = reasons.Count > 0 ? string.Join("，", reasons) : "国际局势剧变";
            WorldReactionKind kind;
            string title;
            string detail;
            bool severe = false;

            bool mayJoin = day >= (truceUntil?.GetValueOrDefault(n.Code) ?? 0)
                && (n.Code != "USA" || AmericasCodes.Contains(targetCode));
            if (mayJoin && tension >= 45 && newTh >= 55 && !coalition.Contains(n.Code))
            {
                coalition.Add(n.Code);
                if (curStatus == WorldDiplomaticStatus.TradePartner)
                    relations[n.Code] = WorldDiplomaticStatus.Embargoed;
                else if (curStatus == WorldDiplomaticStatus.Neutral)
                    relations[n.Code] = WorldDiplomaticStatus.Embargoed;
                strength[n.Code] = Math.Min(n.MilitaryPower * 120 / 100,
                    strength.GetValueOrDefault(n.Code, n.MilitaryPower) * 108 / 100);
                kind = WorldReactionKind.JoinCoalition;
                title = $"{n.Name}加入联防阵线";
                detail = $"因{reasonText}（威胁 {newTh}、紧张度 {tension}），{n.Name}加入多国联防并实施禁运扩军。";
                notes[n.Code] = "联防阵线成员 · 对华戒备";
                severe = true;
            }
            else if (curStatus != WorldDiplomaticStatus.Embargoed && (newTh >= 45 || newOp <= -40))
            {
                relations[n.Code] = WorldDiplomaticStatus.Embargoed;
                strength[n.Code] = Math.Min(n.MilitaryPower * 120 / 100,
                    strength.GetValueOrDefault(n.Code, n.MilitaryPower) * 108 / 100);
                kind = WorldReactionKind.Embargo;
                title = $"{n.Name}实施贸易禁运";
                detail = $"因{reasonText}（威胁 {newTh}、好感 {newOp}），{n.Name}宣布对华禁运并扩编战备。";
                notes[n.Code] = "对华实施贸易禁运";
                severe = true;
            }
            else if (curStatus == WorldDiplomaticStatus.TradePartner && (newOp <= -5 || newTh >= 35))
            {
                relations[n.Code] = WorldDiplomaticStatus.Neutral;
                kind = WorldReactionKind.CancelTrade;
                title = $"{n.Name}中止商贸协定";
                detail = $"因{reasonText}（好感降至 {newOp}），{n.Name}宣布暂停与我方的贸易伙伴关系。";
                notes[n.Code] = "已中止商贸互惠";
                severe = true;
            }
            else if (newTh >= 25 || newOp <= -20)
            {
                kind = WorldReactionKind.Condemn;
                title = $"{n.Name}发表外交谴责";
                detail = $"因{reasonText}（好感 {opDelta:+0;-0;0}、威胁 {thDelta:+0;-0;0}），{n.Name}要求立即克制停火。";
                notes[n.Code] = "已发表谴责，密切监视";
            }
            else
            {
                // Minor watchfulness — keep log concise, only emit note without spamming reaction feed
                if (Math.Abs(thDelta) >= 8)
                {
                    kind = WorldReactionKind.Mobilize;
                    title = $"{n.Name}提高战备警戒";
                    detail = $"因{reasonText}，{n.Name}宣布边境与海军进入戒备观察状态。";
                    notes[n.Code] = "密切监视战局动向";
                }
                else
                {
                    notes[n.Code] = "观望评估东亚战局";
                    continue;
                }
            }

            events.Add(new WorldReactionEvent(day, n.Code, n.Name, kind, title, detail, opDelta, thDelta, severe));
        }

        // Prioritize severe events first so headlines and modals show the most critical reactions
        return events
            .OrderByDescending(e => e.IsSevere)
            .ThenByDescending(e => Math.Abs(e.ThreatDelta))
            .ThenBy(e => e.NationCode, StringComparer.Ordinal)
            .ToList();
    }

    private static HashSet<string> GetNeighborNationCodes(WorldAtlas atlas, string targetCode, WorldRegionDef? focusRegion)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        var regions = focusRegion != null ? new[] { focusRegion } : atlas.Regions.Where(r => r.OwnerCode == targetCode).ToArray();
        foreach (var r in regions)
        {
            foreach (var nbId in r.Neighbors)
            {
                var nb = atlas.FindRegion(nbId);
                if (nb != null && nb.OwnerCode != PlayerNationCode && nb.OwnerCode != targetCode)
                    set.Add(nb.OwnerCode);
            }
        }
        return set;
    }

    private static bool SharesMaritimeInterests(string a, string b)
    {
        return (a == "GBR" && b is "FRA" or "USA" or "HOL")
            || (b == "GBR" && a is "FRA" or "USA" or "HOL")
            || (a == "AUS" && b == "HOL") || (b == "AUS" && a == "HOL");
    }

    private static double WrapDistance(double x1, double y1, double x2, double y2)
    {
        double dx = Math.Abs(x1 - x2);
        dx = Math.Min(dx, 1.0 - dx);
        double dy = y1 - y2;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static string PhaseLabelFor(int elapsed, int total, bool isPlayerAttack)
    {
        int pct = total <= 0 ? 100 : elapsed * 100 / total;
        if (!isPlayerAttack)
        {
            return pct < 40 ? "阶段一 · 敌军集结试探"
                : pct < 75 ? "阶段二 · 阵地激战拉锯"
                : "阶段三 · 反击围剿决战";
        }
        return pct < 35 ? "阶段一 · 隐身突防与制空压制"
            : pct < 70 ? "阶段二 · 联合火力突击与防线突破"
            : "阶段三 · 纵深清剿与枢纽接管";
    }

    private static WorldFormation[] UpdateIdleFormations(
        WorldAtlas atlas, WorldMapState start, WorldFormation[] formations, Dictionary<string, string> controllers,
        IReadOnlyCollection<ActiveWorldOperation> activeOps, int recovery)
    {
        var activeIds = activeOps.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        var initial = GetFormations(start);
        for (int i = 0; i < formations.Length; i++)
        {
            var f = formations[i];
            if (f.AssignedOpId != null && activeIds.Contains(f.AssignedOpId)) continue;
            string reg = controllers.GetValueOrDefault(f.RegionId) == PlayerNationCode ? f.RegionId : "CHN_EAST";
            bool atSea = start.Fleet?.UnitId == f.Id;
            var defense = atSea ? null : activeOps.FirstOrDefault(op => !op.IsPlayerAttack && op.TargetRegionId == reg);
            int rest = !atSea && initial[i].AssignedOpId == null && !IsDefending(start, initial[i]) ? recovery : 0;
            int arsenalBoost = rest > 0 ? RegionDevelopmentEngine.GetRegionArsenalLevel(start, reg) : 0;
            int org = Math.Min(100, f.Org + 6 * rest + 3 * arsenalBoost);
            int condition = Math.Min(100, f.Condition + 3 * rest + 2 * arsenalBoost);
            string status = defense != null ? "防守" : org < 100 || condition < 100 ? "整备恢复" : "战备待命";
            formations[i] = f with
            {
                RegionId = reg, AssignedOpId = defense?.Id, Org = org, Condition = condition,
                StatusLabel = $"{status} · {atlas.Region(reg).Name}"
            };
        }
        return formations;
    }

    private static WorldActionResult Fail(WorldMapState state, string message) =>
        new(false, state, message, null);

    private static Dictionary<string, T> Clone<T>(Dictionary<string, T> source) =>
        new(source, StringComparer.Ordinal);

    private static Dictionary<string, T> CloneDictOrEmpty<T>(Dictionary<string, T>? source) =>
        source == null ? new(StringComparer.Ordinal) : new(source, StringComparer.Ordinal);

    private static WorldOperationLog[] AppendLog(WorldOperationLog[] existing, WorldOperationLog entry) =>
        AppendBounded(existing, entry, MaxRecentOps);

    private static T[] AppendBounded<T>(T[] existing, T entry, int maxCount)
    {
        int total = existing.Length + 1;
        if (total <= maxCount)
        {
            var next = new T[total];
            Array.Copy(existing, next, existing.Length);
            next[existing.Length] = entry;
            return next;
        }

        var trimmed = new T[maxCount];
        int skip = total - maxCount;
        Array.Copy(existing, skip, trimmed, 0, existing.Length - skip);
        trimmed[maxCount - 1] = entry;
        return trimmed;
    }
}
