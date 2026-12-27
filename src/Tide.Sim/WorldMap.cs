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
    int LaunchReadiness = 0);

public readonly record struct WorldSupplyCost(int Fuel, int Goods)
{
    public static WorldSupplyCost For(WorldRegionDef target, string origin) =>
        target.LandNeighbors.Contains(origin) ? new(60, 18) : new(100, 22);
}

public readonly record struct WorldBattleTick(string RegionId, int EnemyLoss, int PlayerLoss);

public sealed record WorldDayAdvanceResult(
    WorldMapState State,
    WorldBattleReport[] CompletedBattles,
    WorldReactionEvent[] Reactions,
    WorldOperationLog[] NewLogs)
{
    public WorldBattleTick[] Ticks { get; init; } = [];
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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ReadyDay = 0);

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
    WorldFormation[]? Formations = null)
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
            Formations: DefaultFormations());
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
        if (f.Org < RedeployOrgCost) return "组织度不足";
        return null;
    }

    // The national reserve is spread across fronts. Only idle local units reinforce it.
    public static int GarrisonPower(WorldAtlas atlas, WorldMapState state, string regionId)
    {
        if (GetRegionController(atlas, state, regionId) != PlayerNationCode) return 0;
        int reserve = FrontPower(atlas, state, state.NationStrength[PlayerNationCode],
            GetPlayerActiveOperations(state).Length, true);
        int percent = 60;
        foreach (var f in GetFormations(state))
        {
            if (!IsStationed(state, f, regionId)) continue;
            int weight = f.Domain switch { MilitaryDomain.Ground => 36, MilitaryDomain.Air => 21, _ => 16 };
            percent += weight * Readiness(f) / 100;
        }
        return reserve * Math.Min(140, percent) / 100;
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
        list[idx] = f with
        {
            RegionId = targetRegionId, AssignedOpId = defense?.Id,
            StatusLabel = defense != null ? $"防守 · {region.Name}" : $"调防整备 · {region.Name}",
            Org = f.Org - RedeployOrgCost, ReadyDay = state.CurrentDay + RedeployDays
        };
        string msg = $"{f.Name}已进驻{region.Name}，组织度 −{RedeployOrgCost}，第 {list[idx].ReadyDay} 日可再调动。";
        var log = new WorldOperationLog(state.CurrentDay, PlayerNationCode, PlayerNationCode, targetRegionId, "编队调防", msg, false);
        var next = state with { Formations = list, RecentOps = AppendLog(state.RecentOps, log) };
        return new WorldActionResult(true, next, msg, log);
    }

    public static WorldMapState ApplyDisclosureSync(WorldAtlas atlas, WorldMapState state, DisclosurePlan disclosure)
    {
        var opinions = Clone(state.NationOpinions);
        var threat = CloneDictOrEmpty(state.NationThreat);
        var relations = Clone(state.NationRelations);
        var notes = CloneDictOrEmpty(state.NationReactionNotes);
        var coalition = new HashSet<string>(state.CoalitionMembers ?? [], StringComparer.Ordinal);
        int tension = state.WorldTension;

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
            opinions[code] = Math.Clamp(opinions.GetValueOrDefault(code) + opShift, -100, 100);
            threat[code] = Math.Clamp(threat.GetValueOrDefault(code) + thShift, 0, 100);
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
        tension = Math.Clamp(tension + (disclosure.Stance == DiplomaticStance.Rupture ? 6 : disclosure.Stance == DiplomaticStance.Pledge ? -3 : 0), 10, 100);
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

    private static int DefensePower(WorldRegionDef target, int strength) =>
        strength * (90 + target.StrategicValue * 3) / 100;

    public static (int Ours, int Enemy) FrontlineBalance(WorldAtlas atlas, WorldMapState state, ActiveWorldOperation op)
    {
        if (!op.IsPlayerAttack)
            return (GarrisonPower(atlas, state, op.TargetRegionId), state.NationStrength[op.AttackerCode]);
        return AssaultBalance(atlas, state, op, state.NationStrength[PlayerNationCode], state.NationStrength[op.DefenderCode]);
    }

    private static (int Attack, int Defense) AssaultBalance(WorldAtlas atlas, WorldMapState state,
        ActiveWorldOperation op, int ownStrength, int enemyStrength)
    {
        // Use launch readiness for this battle. Accumulated wear affects the next deployment.
        int readiness = op.LaunchReadiness > 0 ? op.LaunchReadiness : 100;
        int attack = FrontPower(atlas, state, ownStrength, GetPlayerActiveOperations(state).Length, false) * readiness / 100;
        return (attack, DefensePower(atlas.Region(op.TargetRegionId), enemyStrength));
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
        int readiness = ground != null && support != null ? (Readiness(ground) + Readiness(support)) / 2 : 0;
        int attack = share * readiness / 100;
        int defense = DefensePower(region, defPower);
        int chnLoss = Math.Min(chnPower, defense * totalDays / Math.Max(24, attack / 2));
        int defLoss = Math.Min(defPower, attack * totalDays / (24 + 4 * defenderRegions));
        return new(true, originId, assaultMode, totalDays, chnLoss, defLoss,
            WorldSupplyCost.For(region, originId), attack, defense, ground?.Id ?? "", support?.Id ?? "", blocked, readiness);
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
        if (regionId.Length > 0 && kind is "declare_war" or "trade" or "deter" or "abort_operation" or "peace" or "peace_withdraw")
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
            "deter" => ApplyDeter(atlas, state, day, targetCode, regionId),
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
                var cost = WorldSupplyCost.For(region, op.OriginRegionId);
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
                        Condition = Math.Max(0, formations[fi].Condition - 1)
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

        // 2. Daily strength recovery & mobilization
        var atWarCodes = relations
            .Where(kv => kv.Key != PlayerNationCode && kv.Value == WorldDiplomaticStatus.AtWar)
            .Select(kv => kv.Key)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();
        bool inCombat = ops.Count != 0;

        int chnBase = atlas.Nation(PlayerNationCode).MilitaryPower;
        int chnCur = strength.GetValueOrDefault(PlayerNationCode, chnBase);
        if (!inCombat && chnCur < chnBase)
            strength[PlayerNationCode] = Math.Min(chnBase, chnCur + (atWarCodes.Length == 0 ? 2 : 1));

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
            truceUntil.GetValueOrDefault(code) <= day && controllers.ContainsValue(code) &&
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

                // Look for a CHN-occupied region belonging to this enemy adjacent to an enemy-controlled region
                var target = atlas.Regions
                    .Where(r => r.OwnerCode == enemyCode && controllers.GetValueOrDefault(r.Id) == PlayerNationCode)
                    .Where(r => !nextOps.Any(o => o.TargetRegionId == r.Id))
                    .Where(r => !completedBattles.Any(b => b.TargetRegionId == r.Id))
                    .Select(r => new
                    {
                        Region = r,
                        Origin = r.Neighbors
                            .Where(nb => controllers.GetValueOrDefault(nb) == enemyCode)
                            .Select(atlas.Region)
                            .OrderByDescending(nb => nb.StrategicValue)
                            .ThenBy(nb => nb.Id, StringComparer.Ordinal)
                            .FirstOrDefault()
                    })
                    .FirstOrDefault(x => x.Origin != null);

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
            Formations = UpdateIdleFormations(atlas, state, formations, controllers, nextOps, hasDock ? 2 : 1)
        };

        return new WorldDayAdvanceResult(nextState, completedBattles.ToArray(), newReactions.ToArray(), newLogs.ToArray()) { Ticks = ticks.ToArray() };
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

        string summary = $"与 {nation.Name} 签署商贸互惠协定：双边关系升至 {newOp:+#;-#;0}，确立贸易伙伴地位。";
        var log = new WorldOperationLog(day, PlayerNationCode, nation.Code, regionId, "商贸互惠", summary, false);
        var next = state with
        {
            NationRelations = relations,
            NationOpinions = opinions,
            NationThreat = threat,
            NationReactionNotes = notes,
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

        string summary = $"对 {nation.Name} 实施远洋海空联合战略威慑（现代军力代差约 {ratio}:1）：对方关系降至 {newOp:+#;-#;0}，全球紧张度升至 {tension}。";
        var log = new WorldOperationLog(day, PlayerNationCode, nation.Code, regionId, "战略威慑", summary, false);
        var next = state with
        {
            NationRelations = relations,
            NationOpinions = opinions,
            NationThreat = threat,
            NationReactionNotes = notes,
            WorldTension = tension,
            RecentOps = AppendLog(state.RecentOps, log),
            CurrentDay = Math.Max(state.CurrentDay, day)
        };
        return new WorldActionResult(true, next, summary, log);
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
        if (playerOpsCount >= MaxConcurrentPlayerOps)
            return Fail(state, $"同时进攻战线已达上限（{MaxConcurrentPlayerOps}/{MaxConcurrentPlayerOps}），请先完成或中止一条现有战役。");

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
            int org = Math.Min(100, f.Org + 6 * rest);
            int condition = Math.Min(100, f.Condition + 3 * rest);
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
