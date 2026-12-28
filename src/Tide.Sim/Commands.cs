using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Tide.Sim;

public readonly record struct Revision(long Branch, int Day, Phase Phase, long Sequence);

public readonly record struct RequestId(long Branch, string Issuer, long Sequence);

public enum CommandKind
{
    SetTelegram,
    SetVisit,
    SetContract,
    SetEscort,
    SetRescue,
    SetSowing,
    SetDayPolicy,
    AdjustReserve,
    ScheduleFreight,
    CancelFreight,
    DiplomacyNote,
    ScheduleDisclosure,
    CancelDisclosure,
    SetMilitaryOrder,
    SetGovernanceOrder,
    SetStrategyVision,
    SetTheaterOrder,
    EnterGrandCampaign,
    StepGrandCampaign,
    ResolveGrandDecision,
    LaunchGrandProject,
    WorldMapAction,
    StartNationalProject,
    DeployFormation,
    StartRegionBuild,
    CancelRegionBuild,
    SetNationalLaw,
    EquipPolicyCard,
    StartNationalFocus
}

public enum ReceiptStatus
{
    Accepted,
    DuplicateAccepted,
    Rejected
}

public enum RejectReason
{
    None,
    StaleRevision,
    RequestIdConflict,
    WindowClosed,
    InvalidParameter,
    InsufficientResource,
    NotFound,
    CampaignComplete
}

public sealed record CommandPayload(
    bool? Interview = null,
    Visit? Visit = null,
    string? ContractId = null,
    bool? Escort = null,
    bool? Rescue = null,
    int? Reserve = null,
    bool? ViaFactory = null,
    int? ExtraGrain = null,
    int? Power = null,
    bool? FactoryFirst = null,
    string[]? ClosedRoutes = null,
    string? SiteId = null,
    int? ReserveDelta = null,
    string? OrderCode = null,
    string? Origin = null,
    string? Target = null,
    Cargo? Cargo = null,
    int? Amount = null,
    int? Priority = null,
    bool? Locked = null,
    int? TrustDelta = null,
    int? CrisisDelta = null,
    bool? AllowRelief = null,
    DisclosurePlan? Disclosure = null,
    string? DisclosureId = null,
    MilitaryDirective? MilitaryDirective = null,
    GovernanceDirective? GovernanceDirective = null,
    StrategyDirective? StrategyDirective = null,
    TheaterDirective? TheaterDirective = null,
    int? GrandStepDays = null,
    bool? StopOnEvent = null,
    string? GrandChoiceId = null,
    string? GrandProjectId = null,
    string? WorldActionKind = null,
    string? TargetNationCode = null,
    string? TargetRegionId = null,
    string? ProjectId = null,
    string? FormationId = null,
    RegionBuildingKind? BuildingKind = null,
    string? BuildId = null,
    EconomyLawKind? EconomyLaw = null,
    TradeLawKind? TradeLaw = null,
    ConscriptionLawKind? ConscriptionLaw = null,
    string? PolicyCardId = null,
    string? NationalFocusId = null);

public sealed record CommandEnvelope(
    RequestId RequestId,
    CommandKind Kind,
    CommandPayload Payload,
    string? Note = null)
{
    public string PayloadHash()
    {
        var canonical = JsonSerializer.Serialize(new { Kind, Payload }, Scenario.JsonOptions);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static CommandEnvelope Telegram(RequestId id, bool interview, string? note = null) =>
        new(id, CommandKind.SetTelegram, new(Interview: interview), note);

    public static CommandEnvelope DiplomaticVisit(RequestId id, Visit visit, string? note = null) =>
        new(id, CommandKind.SetVisit, new(Visit: visit), note);

    public static CommandEnvelope Contract(RequestId id, string contractId, string? note = null) =>
        new(id, CommandKind.SetContract, new(ContractId: contractId), note);

    public static CommandEnvelope Escort(RequestId id, bool escort, string? note = null) =>
        new(id, CommandKind.SetEscort, new(Escort: escort), note);

    public static CommandEnvelope Rescue(RequestId id, bool rescue, string? note = null) =>
        new(id, CommandKind.SetRescue, new(Rescue: rescue), note);

    public static CommandEnvelope Sowing(RequestId id, int? reserve, bool viaFactory, int extraGrain, string? note = null, bool? allowRelief = null) =>
        new(id, CommandKind.SetSowing, new(Reserve: reserve, ViaFactory: viaFactory, ExtraGrain: extraGrain, AllowRelief: allowRelief), note);

    public static CommandEnvelope Policy(RequestId id, DayPolicy policy, string? note = null) =>
        new(id, CommandKind.SetDayPolicy, new(Power: policy.Power, FactoryFirst: policy.FactoryFirst, ClosedRoutes: policy.Closed), note);

    public static CommandEnvelope Reserve(RequestId id, string siteId, int delta, string? note = null) =>
        new(id, CommandKind.AdjustReserve, new(SiteId: siteId, ReserveDelta: delta), note);

    public static CommandEnvelope Freight(RequestId id, string orderCode, string origin, string target,
        Cargo cargo, int amount, int priority = 1, bool locked = false, string? note = null) =>
        new(id, CommandKind.ScheduleFreight, new(OrderCode: orderCode, Origin: origin, Target: target,
            Cargo: cargo, Amount: amount, Priority: priority, Locked: locked), note);

    public static CommandEnvelope CancelFreight(RequestId id, string orderCode, string? note = null) =>
        new(id, CommandKind.CancelFreight, new(OrderCode: orderCode), note);

    public static CommandEnvelope Diplomacy(RequestId id, int trustDelta, int crisisDelta, string? note = null) =>
        new(id, CommandKind.DiplomacyNote, new(TrustDelta: trustDelta, CrisisDelta: crisisDelta), note);

    public static CommandEnvelope ScheduleDisclosure(RequestId id, DisclosurePlan disclosure, string? note = null) =>
        new(id, CommandKind.ScheduleDisclosure, new(Disclosure: disclosure), note);

    public static CommandEnvelope CancelDisclosure(RequestId id, string disclosureId, string? note = null) =>
        new(id, CommandKind.CancelDisclosure, new(DisclosureId: disclosureId), note);

    public static CommandEnvelope MilitaryOrder(RequestId id, MilitaryDirective directive, string? note = null) =>
        new(id, CommandKind.SetMilitaryOrder, new(MilitaryDirective: directive), note);

    public static CommandEnvelope GovernanceOrder(RequestId id, GovernanceDirective directive, string? note = null) =>
        new(id, CommandKind.SetGovernanceOrder, new(GovernanceDirective: directive), note);

    public static CommandEnvelope StrategyVision(RequestId id, StrategyDirective directive, string? note = null) =>
        new(id, CommandKind.SetStrategyVision, new(StrategyDirective: directive), note);

    public static CommandEnvelope TheaterOrder(RequestId id, TheaterDirective directive, string? note = null) =>
        new(id, CommandKind.SetTheaterOrder, new(TheaterDirective: directive), note);

    public static CommandEnvelope StartGrandCampaign(RequestId id, string? note = null) =>
        new(id, CommandKind.EnterGrandCampaign, new(), note);

    public static CommandEnvelope AdvanceGrandCampaign(RequestId id, int days, bool stopOnEvent = false, string? note = null) =>
        new(id, CommandKind.StepGrandCampaign, new(GrandStepDays: days, StopOnEvent: stopOnEvent), note);

    public static CommandEnvelope ResolveGrandDecision(RequestId id, string choiceId, string? note = null) =>
        new(id, CommandKind.ResolveGrandDecision, new(GrandChoiceId: choiceId), note);

    public static CommandEnvelope GrandProject(RequestId id, string projectId, string? note = null) =>
        new(id, CommandKind.LaunchGrandProject, new(GrandProjectId: projectId), note);

    public static CommandEnvelope WorldAction(RequestId id, string actionKind, string targetNationCode, string? targetRegionId = null, string? note = null) =>
        new(id, CommandKind.WorldMapAction, new(WorldActionKind: actionKind, TargetNationCode: targetNationCode, TargetRegionId: targetRegionId), note);

    public static CommandEnvelope StartProject(RequestId id, string projectId, string? note = null) =>
        new(id, CommandKind.StartNationalProject, new(ProjectId: projectId), note);

    public static CommandEnvelope RedeployFormation(RequestId id, string formationId, string targetRegionId, string? note = null) =>
        new(id, CommandKind.DeployFormation, new(FormationId: formationId, TargetRegionId: targetRegionId), note);

    public static CommandEnvelope StartRegionBuild(RequestId id, string targetRegionId, RegionBuildingKind kind, string? note = null) =>
        new(id, CommandKind.StartRegionBuild, new(TargetRegionId: targetRegionId, BuildingKind: kind), note);

    public static CommandEnvelope CancelRegionBuild(RequestId id, string buildId, string? note = null) =>
        new(id, CommandKind.CancelRegionBuild, new(BuildId: buildId), note);

    public static CommandEnvelope SetLaw(RequestId id, EconomyLawKind? eco = null, TradeLawKind? trade = null, ConscriptionLawKind? con = null, string? note = null) =>
        new(id, CommandKind.SetNationalLaw, new(EconomyLaw: eco, TradeLaw: trade, ConscriptionLaw: con), note);

    public static CommandEnvelope EquipCard(RequestId id, string cardId, string? note = null) =>
        new(id, CommandKind.EquipPolicyCard, new(PolicyCardId: cardId), note);

    public static CommandEnvelope StartFocus(RequestId id, string focusId, string? note = null) =>
        new(id, CommandKind.StartNationalFocus, new(NationalFocusId: focusId), note);
}

public sealed record CommandReceipt(
    RequestId RequestId,
    ReceiptStatus Status,
    RejectReason Reason,
    Revision ResultingRevision,
    string Message,
    string PayloadHash,
    int ExecutedDay,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    BankPosting? Clearing = null);

public sealed record CommittedCommand(
    int Day,
    Revision BeforeRevision,
    Revision AfterRevision,
    CommandEnvelope Envelope,
    CommandReceipt Receipt);
