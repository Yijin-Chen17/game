namespace Tide.Sim;

public sealed record CheckpointRecord(
    int Day,
    string Label,
    CampaignSnapshot World,
    DayPolicy ActivePolicy,
    long Sequence,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    WorldMapState? WorldMap = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    CivilCheckpoint? Civil = null);

// Captured at the checkpoint boundary, before later same-evening UI acknowledgments.
public sealed record CivilCheckpoint(GovernanceDirective Directive, string[] ResolvedEventIds);

public sealed record SessionSnapshot(
    long BranchId,
    long? ParentBranchId,
    string? ParentSaveId,
    int? ForkDay,
    string BranchLabel,
    Plan InitialPlan,
    long Sequence,
    long NextRequestSequence,
    DayPolicy ActivePolicy,
    CampaignSnapshot World,
    CommittedCommand[] CommandLog,
    CommandReceipt[] Receipts,
    CheckpointRecord[] Checkpoints,
    int[]? ResolvedEventDays = null,
    string[]? ResolvedEventIds = null,
    DisclosurePlan[]? Disclosures = null,
    MilitaryDirective? MilitaryDirective = null,
    GovernanceDirective? GovernanceDirective = null,
    StrategyDirective? StrategyDirective = null,
    TheaterDirective? TheaterDirective = null,
    GrandCampaignState? GrandCampaign = null,
    WorldMapState? WorldMap = null);

/// <summary>
/// Authoritative session managing revisions, idempotent commands, checkpoints, and worldline branching.
/// </summary>
public sealed class CampaignSession
{
    public Scenario Scenario { get; }
    public Plan InitialPlan { get; }
    public Campaign World { get; }
    public long BranchId { get; }
    public long? ParentBranchId { get; }
    public string? ParentSaveId { get; }
    public int? ForkDay { get; }
    public string BranchLabel { get; }
    public long Sequence { get; private set; }
    public long NextRequestSequence { get; private set; }
    public DayPolicy ActivePolicy { get; private set; }
    public MilitaryDirective MilitaryDirective { get; private set; } = new();
    public GovernanceDirective GovernanceDirective { get; private set; } = new();
    public StrategyDirective StrategyDirective { get; private set; } = new();
    public TheaterDirective TheaterDirective { get; private set; } = new();
    public GrandCampaignState? GrandCampaign { get; private set; }
    public WorldMapState? WorldMap { get; private set; }
    public WorldDayAdvanceResult? LastWorldDayResult { get; private set; }
    public Revision CurrentRevision => new(BranchId, World.Day, World.Day == 0 ? Phase.Morning : Phase.Summary, Sequence);
    public IReadOnlyList<CommittedCommand> CommandLog => commandLog;
    // Resolve original unshipped jobs from accepted commands, including inherited orders
    // after a fork. A transfer or scheduled grain train is never a fresh manual request.
    public FreightSnapshot[] PendingManualFreight => World.PendingFreight.Where(job =>
        !Campaign.SystemFreightCode(job.Order) && commandLog.Any(c =>
            c.Day == job.Created && c.Envelope.Kind == CommandKind.ScheduleFreight &&
            c.Envelope.Payload is var p && p.OrderCode == job.Order && p.Origin == job.Origin &&
            p.Target == job.Target && p.Cargo == job.Item && p.Amount >= job.Left))
        .OrderBy(job => job.Id).ToArray();

    public string NextManualFreightCode()
    {
        var used = commandLog.Where(c => c.Envelope.Kind == CommandKind.ScheduleFreight)
            .Select(c => c.Envelope.Payload.OrderCode).ToHashSet();
        foreach (var job in World.PendingFreight) used.Add(job.Order);
        foreach (var train in World.InTransit) used.Add(train.Order);
        int n = 1;
        while (used.Contains($"MAN-{n}")) n++;
        return $"MAN-{n}";
    }

    private bool HasBankPosting(CommittedCommand c) =>
        c.Envelope.Kind == CommandKind.SetGovernanceOrder && c.Receipt.Clearing is { } posting &&
        c.Receipt.RequestId == c.Envelope.RequestId && c.Receipt.Status == ReceiptStatus.Accepted &&
        LookupBankReceipt(c.Envelope.RequestId) == posting;

    public RequestId? LatestBankOrder => commandLog.LastOrDefault(HasBankPosting)?.Envelope.RequestId;

    // Ordered by accepted command, including inherited postings up to the branch checkpoint.
    public RequestId[] BankOrderHistory() => commandLog.Where(HasBankPosting).Select(c => c.Envelope.RequestId).ToArray();
    public BankPosting? LookupBankReceipt(RequestId order) =>
        receipts.TryGetValue(order, out var r) && r.Status == ReceiptStatus.Accepted ? r.Clearing : null;
    public IReadOnlyList<DayReport> History => history;
    public IReadOnlyList<CheckpointRecord> Checkpoints => checkpoints.Values.OrderBy(c => c.Day).ToArray();
    public IReadOnlyList<DisclosurePlan> Disclosures => disclosures;
    public string[] PackOrder { get; }

    private WorldAtlas? attachedAtlas;
    private readonly Dictionary<RequestId, CommandReceipt> receipts = new();
    private readonly List<CommittedCommand> commandLog = [];
    private readonly List<DayReport> history = [];
    private readonly Dictionary<int, CheckpointRecord> checkpoints = new();
    private readonly HashSet<int> resolvedEventDays = [];
    private readonly HashSet<string> resolvedEventIds = new(StringComparer.Ordinal);
    private readonly List<DisclosurePlan> disclosures = [];

    private (Revision Rev, DiplomacySnapshot Snap)? cachedDip;
    private (Revision Rev, MilitarySnapshot Snap)? cachedMil;
    private (Revision Rev, GovernanceSnapshot Snap)? cachedGov;
    private (Revision Rev, StrategySnapshot Snap)? cachedStrat;

    public DiplomacySnapshot EvaluateDiplomacy(int? targetDay = null)
    {
        if (targetDay != null) return DiplomacyEngine.EvaluateSession(this, targetDay);
        var rev = CurrentRevision;
        if (cachedDip is { } c && c.Rev == rev) return c.Snap;
        var snap = DiplomacyEngine.EvaluateSession(this, null);
        cachedDip = (rev, snap);
        return snap;
    }

    public MilitarySnapshot EvaluateMilitary(MilitaryDirective? overrideDirective = null)
    {
        if (overrideDirective != null) return MilitaryEngine.EvaluateSession(this, overrideDirective);
        var rev = CurrentRevision;
        if (cachedMil is { } c && c.Rev == rev) return c.Snap;
        var snap = MilitaryEngine.EvaluateSession(this, null);
        cachedMil = (rev, snap);
        return snap;
    }

    public GovernanceSnapshot EvaluateGovernance(GovernanceDirective? overrideDirective = null)
    {
        if (overrideDirective != null) return IndustrySocietyEngine.EvaluateSession(this, overrideDirective);
        var rev = CurrentRevision;
        if (cachedGov is { } c && c.Rev == rev) return c.Snap;
        var snap = IndustrySocietyEngine.EvaluateSession(this, null);
        cachedGov = (rev, snap);
        return snap;
    }

    public StrategySnapshot EvaluateStrategy(StrategyDirective? overrideDirective = null)
    {
        if (overrideDirective != null) return HistoryStrategyEngine.EvaluateSession(this, overrideDirective);
        var rev = CurrentRevision;
        if (cachedStrat is { } c && c.Rev == rev) return c.Snap;
        var snap = HistoryStrategyEngine.EvaluateSession(this, null);
        cachedStrat = (rev, snap);
        return snap;
    }

    public TheaterSnapshot EvaluateTheater(TheaterTopology topology, TheaterDirective? overrideDirective = null) =>
        TheaterMapEngine.EvaluateSession(this, topology, overrideDirective);

    public bool IsEventResolved(int targetDay) => resolvedEventDays.Contains(targetDay);
    public void MarkEventResolved(int targetDay) => resolvedEventDays.Add(targetDay);
    public bool IsEventIdResolved(string eventId) => resolvedEventIds.Contains(eventId);
    public void MarkEventIdResolved(string eventId) => resolvedEventIds.Add(eventId);

    public CampaignSession(Scenario scenario, Plan plan, long branchId = 1, string branchLabel = "主时间线",
        long? parentBranchId = null, string? parentSaveId = null, int? forkDay = null, string[]? packOrder = null)
    {
        Scenario = scenario;
        InitialPlan = plan;
        World = new Campaign(scenario, plan);
        BranchId = branchId;
        ParentBranchId = parentBranchId;
        ParentSaveId = parentSaveId;
        ForkDay = forkDay;
        BranchLabel = string.IsNullOrWhiteSpace(branchLabel) ? $"分支 #{branchId}" : branchLabel;
        PackOrder = packOrder is { Length: > 0 } ? [.. packOrder] : [$"{scenario.Id}@{SaveStore.CurrentRulesVersion}"];
        ActivePolicy = new DayPolicy();
        RecordCheckpoint("开局晨间");
    }

    private CampaignSession(Scenario scenario, SessionSnapshot snapshot, string[]? packOrder = null)
    {
        Scenario = scenario;
        InitialPlan = snapshot.InitialPlan;
        World = Campaign.FromSnapshot(scenario, snapshot.World);
        BranchId = snapshot.BranchId;
        ParentBranchId = snapshot.ParentBranchId;
        ParentSaveId = snapshot.ParentSaveId;
        ForkDay = snapshot.ForkDay;
        BranchLabel = snapshot.BranchLabel;
        PackOrder = packOrder is { Length: > 0 } ? [.. packOrder] : [$"{scenario.Id}@{SaveStore.CurrentRulesVersion}"];
        Sequence = snapshot.Sequence;
        NextRequestSequence = snapshot.NextRequestSequence;
        ActivePolicy = snapshot.ActivePolicy ?? new DayPolicy();
        MilitaryDirective = snapshot.MilitaryDirective ?? new MilitaryDirective();
        GovernanceDirective = snapshot.GovernanceDirective ?? new GovernanceDirective();
        StrategyDirective = snapshot.StrategyDirective ?? new StrategyDirective();
        TheaterDirective = snapshot.TheaterDirective ?? new TheaterDirective();
        GrandCampaign = snapshot.GrandCampaign;
        WorldMap = snapshot.WorldMap;
        if (WorldMap != null)
        {
            attachedAtlas = WorldAtlas.Default;
            WorldMap = WorldMapEngine.RefreshTradeTerms(attachedAtlas,
                WorldMap with { CurrentDay = StrategicDay, Fleet = World.FleetAt(StrategicDay) });
        }
        commandLog.AddRange(snapshot.CommandLog);
        foreach (var r in snapshot.Receipts)
            receipts[r.RequestId] = r;
        foreach (var cp in snapshot.Checkpoints)
            checkpoints[cp.Day] = cp;
        if (snapshot.ResolvedEventDays != null)
            foreach (var d in snapshot.ResolvedEventDays) resolvedEventDays.Add(d);
        if (snapshot.ResolvedEventIds != null)
            foreach (var id in snapshot.ResolvedEventIds) resolvedEventIds.Add(id);
        if (snapshot.Disclosures != null)
            disclosures.AddRange(snapshot.Disclosures);
        if (World.Latest is not null)
            history.Add(World.Latest);
    }

    public RequestId NextRequestId(string issuer = "player")
    {
        if (string.IsNullOrWhiteSpace(issuer))
            throw new ArgumentException("签发者不能为空", nameof(issuer));
        return new(BranchId, issuer, ++NextRequestSequence);
    }

    public CommandReceipt Submit(CommandEnvelope envelope, Revision expectedRevision)
    {
        string hash = envelope.PayloadHash();

        // 1. Idempotency check: same RequestId never executes twice.
        if (receipts.TryGetValue(envelope.RequestId, out var existing))
        {
            if (existing.PayloadHash == hash)
                return existing with { Status = ReceiptStatus.DuplicateAccepted };

            return new CommandReceipt(
                envelope.RequestId,
                ReceiptStatus.Rejected,
                RejectReason.RequestIdConflict,
                CurrentRevision,
                "相同请求编号包含不同指令内容，已拒绝重复使用。",
                hash,
                World.Day);
        }

        // 2. Revision guard: reject commands built against stale state.
        if (expectedRevision != CurrentRevision)
        {
            return new CommandReceipt(
                envelope.RequestId,
                ReceiptStatus.Rejected,
                RejectReason.StaleRevision,
                CurrentRevision,
                $"状态版本已变更（期望 {expectedRevision.Day}日#{expectedRevision.Sequence}，当前 {CurrentRevision.Day}日#{CurrentRevision.Sequence}）。",
                hash,
                World.Day);
        }

        // Allow Grand Campaign commands even after Day 90 P0 completion!
        if ((World.Complete || InContinuation) && envelope.Kind is not (CommandKind.EnterGrandCampaign or CommandKind.StepGrandCampaign
            or CommandKind.ResolveGrandDecision or CommandKind.LaunchGrandProject or CommandKind.WorldMapAction
            or CommandKind.SetStrategyVision or CommandKind.SetTheaterOrder or CommandKind.SetMilitaryOrder
            or CommandKind.SetGovernanceOrder or CommandKind.StartNationalProject or CommandKind.DeployFormation
            or CommandKind.ScheduleDisclosure or CommandKind.CancelDisclosure
            or CommandKind.StartRegionBuild or CommandKind.CancelRegionBuild
            or CommandKind.SetNationalLaw or CommandKind.EquipPolicyCard or CommandKind.StartNationalFocus))
        {
            return new CommandReceipt(
                envelope.RequestId,
                ReceiptStatus.Rejected,
                RejectReason.CampaignComplete,
                CurrentRevision,
                "本期已封账，无法继续下达首季命令。",
                hash,
                World.Day);
        }

        if (envelope.Kind is CommandKind.StartNationalProject or CommandKind.LaunchGrandProject &&
            GrandCampaign is { Reached1949End: true } && StrategyDirective.Mode != VictoryMode.Sandbox)
            return new CommandReceipt(envelope.RequestId, ReceiptStatus.Rejected, RejectReason.CampaignComplete,
                CurrentRevision, "已到达 1949 年底，切入沙盒后可继续建设。", hash, StrategicDay);

        // 3. Validate and apply atomically.
        var before = CurrentRevision;
        var priorGovernance = GovernanceDirective;
        var (ok, reason, message) = TryApply(envelope);
        if (!ok)
        {
            return new CommandReceipt(
                envelope.RequestId,
                ReceiptStatus.Rejected,
                reason,
                CurrentRevision,
                message,
                hash,
                World.Day);
        }

        Sequence++;
        var after = CurrentRevision;
        var receipt = new CommandReceipt(
            envelope.RequestId,
            ReceiptStatus.Accepted,
            RejectReason.None,
            after,
            message,
            hash,
            World.Day,
            envelope.Kind == CommandKind.SetGovernanceOrder
                ? BankPosting.FromChange(StrategicDay, priorGovernance, GovernanceDirective) : null);

        receipts[envelope.RequestId] = receipt;
        if (envelope.Kind == CommandKind.StepGrandCampaign && commandLog.Count > 0
            && commandLog[^1].Envelope.Kind == CommandKind.StepGrandCampaign)
        {
            // Coalesce consecutive pure time-advance ticks to keep W3 multi-decade saves compact (< 80 KiB).
            var prev = commandLog[^1];
            receipts.Remove(prev.Envelope.RequestId);
            commandLog[^1] = new CommittedCommand(World.Day, before, after, envelope, receipt);
        }
        else
        {
            commandLog.Add(new CommittedCommand(World.Day, before, after, envelope, receipt));
        }
        return receipt;
    }

    public DayReport Step()
    {
        if (InContinuation) throw new InvalidOperationException("已转入大战略，请从续局推进时间。");
        // Opening the grand desk previews today's position. A first-season step invalidates that preview.
        if (GrandCampaign is { Active: true } preview && preview.Day == World.Day) GrandCampaign = null;
        LastWorldDayResult = null;
        var report = World.Step(ActivePolicy, () =>
        {
            if (WorldMap == null || GrandCampaign is { Active: true }) return;
            var fleet = World.FleetAt(World.Day);
            var map = WorldMap.Fleet == fleet ? WorldMap : WorldMap with { Fleet = fleet };
            LastWorldDayResult = WorldMapEngine.AdvanceOneDay(attachedAtlas ?? WorldAtlas.Default, map, World.SupplyOperation,
                deliveries: World.LastTradeDeliveries);
            WorldMap = LastWorldDayResult.State;
        }, WorldMap, attachedAtlas, TradeSeaBlockaded);
        history.Add(report);
        MaybeRecordMilestoneCheckpoint();
        return report;
    }

    public DayReport? StepTo(int targetDay)
    {
        if (targetDay < World.Day || targetDay > Scenario.Duration)
            throw new ArgumentOutOfRangeException(nameof(targetDay), $"目标日期越界 {targetDay}");
        DayReport? last = World.Latest;
        while (World.Day < targetDay && !World.Complete)
            last = Step();
        return last;
    }

    public SessionSnapshot CaptureSessionSnapshot() => new(
        BranchId,
        ParentBranchId,
        ParentSaveId,
        ForkDay,
        BranchLabel,
        InitialPlan,
        Sequence,
        NextRequestSequence,
        ActivePolicy,
        World.CaptureSnapshot(),
        commandLog.ToArray(),
        receipts.Values.OrderBy(r => r.RequestId.Branch).ThenBy(r => r.RequestId.Issuer, StringComparer.Ordinal).ThenBy(r => r.RequestId.Sequence).ToArray(),
        Checkpoints.ToArray(),
        resolvedEventDays.Order().ToArray(),
        resolvedEventIds.Order(StringComparer.Ordinal).ToArray(),
        disclosures.ToArray(),
        MilitaryDirective,
        GovernanceDirective,
        StrategyDirective,
        TheaterDirective,
        GrandCampaign,
        WorldMap);

    public static CampaignSession FromSessionSnapshot(Scenario scenario, SessionSnapshot snapshot, string[]? packOrder = null) =>
        new(scenario, snapshot, packOrder);

    public CampaignSession CloneIsolated() =>
        new(Scenario, CaptureSessionSnapshot(), PackOrder);

    public CampaignSession ForkBranch(long newBranchId, string label, int? fromCheckpointDay = null, string? parentSaveId = null)
    {
        if (newBranchId == BranchId)
            throw new ArgumentException("新分支编号必须与当前分支不同", nameof(newBranchId));

        if (fromCheckpointDay is int cpDay)
        {
            if (!checkpoints.TryGetValue(cpDay, out var cp))
                throw new ArgumentException($"不存在第 {cpDay} 日的节点快照", nameof(fromCheckpointDay));

            var trimmedLog = commandLog.Where(c => c.Day < cpDay || (c.Day == cpDay && c.AfterRevision.Sequence <= cp.Sequence)).ToArray();
            var trimmedReceipts = trimmedLog.Select(c => c.Receipt).ToArray();
            var trimmedCheckpoints = checkpoints.Values.Where(c => c.Day <= cpDay).OrderBy(c => c.Day).ToArray();
            var trimmedResolved = resolvedEventDays.Where(d => d <= cpDay).Order().ToArray();
            var trimmedIds = cp.Civil?.ResolvedEventIds ?? LegacyAcknowledgments(cp);
            var checkpointPolicy = cp.Civil?.Directive ?? trimmedLog
                .LastOrDefault(c => c.Envelope.Kind == CommandKind.SetGovernanceOrder)?.Envelope.Payload.GovernanceDirective
                ?? new GovernanceDirective();
            var trimmedDisclosures = disclosures.Where(d => d.Day <= cpDay).ToArray();

            var forkSnap = new SessionSnapshot(
                newBranchId,
                BranchId,
                parentSaveId,
                cpDay,
                string.IsNullOrWhiteSpace(label) ? $"分支 #{newBranchId}（自第 {cpDay} 日）" : label,
                InitialPlan,
                cp.Sequence,
                0,
                cp.ActivePolicy,
                cp.World,
                trimmedLog,
                trimmedReceipts,
                trimmedCheckpoints,
                trimmedResolved,
                trimmedIds,
                trimmedDisclosures,
                MilitaryDirective,
                checkpointPolicy,
                StrategyDirective,
                TheaterDirective,
                null,
                cp.WorldMap);
            var forked = new CampaignSession(Scenario, forkSnap, PackOrder);
            if (attachedAtlas != null) forked.AttachWorldAtlas(attachedAtlas);
            return forked;
        }

        var current = CaptureSessionSnapshot() with
        {
            BranchId = newBranchId,
            ParentBranchId = BranchId,
            ParentSaveId = parentSaveId,
            ForkDay = StrategicDay,
            BranchLabel = string.IsNullOrWhiteSpace(label) ? $"分支 #{newBranchId}（自第 {StrategicDay} 日）" : label,
            NextRequestSequence = 0
        };
        var currentFork = new CampaignSession(Scenario, current, PackOrder);
        if (attachedAtlas != null) currentFork.AttachWorldAtlas(attachedAtlas);
        return currentFork;
    }

    public bool CanModify(CommandKind kind)
    {
        if (World.Complete || InContinuation) return false;
        var r = Scenario.Rules;
        return kind switch
        {
            CommandKind.SetTelegram => World.Day < 1,
            CommandKind.SetVisit => World.Day < 7,
            CommandKind.SetContract => World.Day < r.ContractDay,
            CommandKind.SetEscort => World.Day < r.SailDay,
            CommandKind.SetRescue => World.Day < r.RescueDay,
            CommandKind.SetSowing => World.Day < r.ReserveDay,
            _ => true
        };
    }

    // Older saves have no acknowledgment timestamps. Retain only events whose
    // opportunity to reply had ended before the saved evening.
    private string[] LegacyAcknowledgments(CheckpointRecord cp)
    {
        var w = cp.World;
        var rules = Scenario.Rules;
        bool Earlier(string id) => id switch
        {
            "evt_shortage_alert" => w.FirstFuelGap < cp.Day,
            "evt_rail_brief" => w.ActiveContract == "rail" && rules.SailDay + 3 < cp.Day,
            "evt_arrival" => w.ActiveContract is "small" or "port" &&
                Scenario.Deal(w.ActiveContract).Arrival.DayNumber - Scenario.Start.DayNumber + 1 < cp.Day,
            "evt_sowing_result" => rules.SowDay < cp.Day,
            "evt_crisis_note" => cp.Day >= rules.SailDay,
            _ => w.Council is { } c && id == c.Id() && c.Day < cp.Day
        };
        return resolvedEventIds.Where(Earlier).Order(StringComparer.Ordinal).ToArray();
    }

    private void MaybeRecordMilestoneCheckpoint()
    {
        var r = Scenario.Rules;
        int nextDay = World.Day + 1;
        string? label = nextDay switch
        {
            1 => "开局客轮前",
            7 => "观察团决定前",
            _ when nextDay == r.ContractDay => "合同签约前",
            _ when nextDay == r.SailDay => "护航决定前",
            _ when nextDay == r.RescueDay => "近海救援前",
            _ when nextDay == r.ReserveDay => "春耕发车前",
            _ => null
        };
        if (label != null)
            RecordCheckpoint(label);
    }

    private void RecordCheckpoint(string label)
    {
        checkpoints[World.Day] = new CheckpointRecord(
            World.Day,
            label,
            World.CaptureSnapshot(),
            ActivePolicy,
            Sequence,
            WorldMap,
            new CivilCheckpoint(GovernanceDirective, resolvedEventIds.Order(StringComparer.Ordinal).ToArray()));
    }

    public CommandReceipt EnterGrandCampaignMode(TheaterTopology map, string issuer = "player")
    {
        var prev = GrandCampaign;
        if (prev is not { Active: true })
            GrandCampaign = GrandCampaignEngine.InitializeFromSession(this, map);
        var rc = Submit(CommandEnvelope.StartGrandCampaign(NextRequestId(issuer)), CurrentRevision);
        if (rc.Status == ReceiptStatus.Rejected)
            GrandCampaign = prev;
        return rc;
    }

    public CommandReceipt AdvanceGrandCampaignDays(TheaterTopology map, int days, bool stopOnEvent = false,
        string issuer = "player", bool pauseForDecision = false)
    {
        var prev = GrandCampaign;
        var order = CommandEnvelope.AdvanceGrandCampaign(NextRequestId(issuer), days, stopOnEvent);
        if (days <= 0 || pauseForDecision && prev?.PendingDecision != null)
            return new CommandReceipt(order.RequestId, ReceiptStatus.Rejected,
                days <= 0 ? RejectReason.InvalidParameter : RejectReason.WindowClosed, CurrentRevision,
                days <= 0 ? "推进天数必须大于零。" : "请先批复当前提案。", order.PayloadHash(), StrategicDay);
        var prevWorldMap = WorldMap;
        var prevLastWorld = LastWorldDayResult;
        if (prev is not { Active: true })
            GrandCampaign = GrandCampaignEngine.InitializeFromSession(this, map);

        var battles = new List<WorldBattleReport>();
        var reactions = new List<WorldReactionEvent>();
        var logs = new List<WorldOperationLog>();
        var current = WorldMap;
        var ticks = new List<WorldBattleTick>();
        (int Fuel, int Goods, bool MajorEvent, WorldMapState Map) SettleOperations(
            int fuel, int goods, bool hasDock, IReadOnlyList<TradeDelivery> deliveries)
        {
            int fuelUsed = 0, goodsUsed = 0;
            var step = WorldMapEngine.AdvanceOneDay(attachedAtlas ?? WorldAtlas.Default, current!, (_, cost) =>
            {
                if (fuel - fuelUsed < cost.Fuel || goods - goodsUsed < cost.Goods) return false;
                fuelUsed += cost.Fuel;
                goodsUsed += cost.Goods;
                return true;
            }, hasDock, deliveries);
            current = step.State;
            ticks.AddRange(step.Ticks);
            battles.AddRange(step.CompletedBattles);
            reactions.AddRange(step.Reactions);
            logs.AddRange(step.NewLogs);
            return (fuelUsed, goodsUsed, step.ShouldPause, current);
        }
        GrandCampaign = GrandCampaignEngine.AdvanceDays(GrandCampaign!, this, map, days, stopOnEvent,
            current == null ? null : SettleOperations, pauseForDecision);
        WorldMap = current;
        LastWorldDayResult = current == null ? null : new(current, battles.ToArray(), reactions.ToArray(), logs.ToArray())
        {
            Ticks = ticks.GroupBy(t => t.RegionId).Select(g =>
                new WorldBattleTick(g.Key, g.Sum(t => t.EnemyLoss), g.Sum(t => t.PlayerLoss))).ToArray()
        };

        var rc = Submit(order, CurrentRevision);
        if (rc.Status == ReceiptStatus.Rejected)
        {
            GrandCampaign = prev;
            WorldMap = prevWorldMap;
            LastWorldDayResult = prevLastWorld;
        }
        return rc;
    }

    public CommandReceipt ResolveGrandDecision(string choiceId, string issuer = "player") =>
        Submit(CommandEnvelope.ResolveGrandDecision(NextRequestId(issuer), choiceId), CurrentRevision);

    public CommandReceipt LaunchGrandProject(string projectId, string issuer = "player") =>
        Submit(CommandEnvelope.GrandProject(NextRequestId(issuer), projectId), CurrentRevision);

    public CommandReceipt StartNationalProject(string projectId, string issuer = "player") =>
        Submit(CommandEnvelope.StartProject(NextRequestId(issuer), projectId), CurrentRevision);

    public CommandReceipt RedeployFormation(WorldAtlas atlas, string formationId, string targetRegionId, string issuer = "player")
    {
        attachedAtlas = atlas;
        return Submit(CommandEnvelope.RedeployFormation(NextRequestId(issuer), formationId, targetRegionId), CurrentRevision);
    }

    public CommandReceipt StartRegionBuild(WorldAtlas atlas, string targetRegionId, RegionBuildingKind kind, string issuer = "player")
    {
        attachedAtlas = atlas;
        return Submit(CommandEnvelope.StartRegionBuild(NextRequestId(issuer), targetRegionId, kind), CurrentRevision);
    }

    public CommandReceipt CancelRegionBuild(WorldAtlas atlas, string buildId, string issuer = "player")
    {
        attachedAtlas = atlas;
        return Submit(CommandEnvelope.CancelRegionBuild(NextRequestId(issuer), buildId), CurrentRevision);
    }

    public CommandReceipt SetNationalLaw(WorldAtlas atlas, EconomyLawKind? eco = null, TradeLawKind? trade = null, ConscriptionLawKind? con = null, string issuer = "player")
    {
        attachedAtlas = atlas;
        return Submit(CommandEnvelope.SetLaw(NextRequestId(issuer), eco, trade, con), CurrentRevision);
    }

    public CommandReceipt EquipPolicyCard(WorldAtlas atlas, string cardId, string issuer = "player")
    {
        attachedAtlas = atlas;
        return Submit(CommandEnvelope.EquipCard(NextRequestId(issuer), cardId), CurrentRevision);
    }

    public CommandReceipt StartNationalFocus(WorldAtlas atlas, string focusId, string issuer = "player")
    {
        attachedAtlas = atlas;
        return Submit(CommandEnvelope.StartFocus(NextRequestId(issuer), focusId), CurrentRevision);
    }

    public void AttachWorldAtlas(WorldAtlas atlas) => attachedAtlas = atlas;

    private WorldMapState CurrentOrNewMap(WorldAtlas atlas) =>
        WorldMap ?? WorldMapEngine.CreateInitial(atlas) with { CurrentDay = StrategicDay, Fleet = World.FleetAt(StrategicDay) };

    public WorldMapState EnsureWorldMap(WorldAtlas atlas)
    {
        attachedAtlas = atlas;
        return WorldMap = CurrentOrNewMap(atlas);
    }

    public (CommandReceipt Receipt, WorldActionResult Result) ApplyWorldMapAction(
        WorldAtlas atlas, string actionKind, string targetNationCode, string? targetRegionId = null, string issuer = "player")
    {
        attachedAtlas = atlas;
        var rc = Submit(CommandEnvelope.WorldAction(NextRequestId(issuer), actionKind, targetNationCode, targetRegionId), CurrentRevision);
        return (rc, rc.Status == ReceiptStatus.Accepted ? lastAction! :
            new WorldActionResult(false, CurrentOrNewMap(atlas), rc.Message));
    }

    private WorldActionResult? lastAction;
    public bool InContinuation => GrandCampaign is { Active: true } gc &&
        (World.Complete || gc.Day > World.Day || gc.ActiveProjects is { Length: > 0 } ||
         gc.CompletedProjects is { Length: > 0 } || gc.CompletedProjectIds is { Length: > 0 });

    public int StrategicDay => GrandCampaign is { Active: true } gc ? gc.Day : World.Day;
    public bool TradeSeaBlockaded => TheaterDirective.BlockedZones is { } zones &&
        zones.Contains("ES") && zones.Contains("SS");
    public WorldSupplyCost AvailableWorldSupply => InContinuation && GrandCampaign is { Active: true } gc
        ? new(gc.Fuel, gc.Goods) : World.AvailableWorldSupply;

    private (bool Ok, RejectReason Reason, string Message) TryApply(CommandEnvelope envelope)
    {
        var r = Scenario.Rules;
        var p = envelope.Payload;
        switch (envelope.Kind)
        {
            case CommandKind.SetTelegram:
                if (World.Day >= 1)
                    return (false, RejectReason.WindowClosed, "第 1 日客轮已处置，无法改判。");
                if (p.Interview is not bool interview)
                    return (false, RejectReason.InvalidParameter, "缺少采访选项。");
                World.ApplyPlan(World.Plan with { Interview = interview });
                return (true, RejectReason.None, interview ? "设定：允许客轮进港并接受采访" : "设定：外港接驳旅客");

            case CommandKind.SetVisit:
                if (World.Day >= 7)
                    return (false, RejectReason.WindowClosed, "第 7 日外交窗口已过，无法改判。");
                if (p.Visit is not Visit visit)
                    return (false, RejectReason.InvalidParameter, "缺少外交方式。");
                World.ApplyPlan(World.Plan with { Visit = visit });
                return (true, RejectReason.None, visit switch
                {
                    Visit.Observers => "设定：开放观察团",
                    Visit.Talks => "设定：互不侵犯谈判",
                    _ => "设定：公开展示实力"
                });

            case CommandKind.SetContract:
                if (World.Day >= r.ContractDay)
                    return (false, RejectReason.WindowClosed, $"第 {r.ContractDay} 日合同已到期，无法改签。");
                if (string.IsNullOrEmpty(p.ContractId) || !Scenario.Contracts.Any(c => c.Id == p.ContractId))
                    return (false, RejectReason.InvalidParameter, $"未知合同类型 {p.ContractId}");
                bool adjustedEscort = World.Plan.Escort && p.ContractId == "small";
                World.ApplyPlan(World.Plan with { Contract = p.ContractId, Escort = adjustedEscort ? false : World.Plan.Escort });
                string cname = p.ContractId switch { "port" => "海外油港扩建", "rail" => "国内铁路电气化", _ => "快速小单" };
                return (true, RejectReason.None, adjustedEscort
                    ? $"设定合同：{cname}（已自动切换为舰队留港）"
                    : $"设定合同：{cname}");

            case CommandKind.SetEscort:
                if (World.Day >= r.SailDay)
                    return (false, RejectReason.WindowClosed, $"第 {r.SailDay} 日油船已启航，无法改判护航。");
                if (p.Escort is not bool escort)
                    return (false, RejectReason.InvalidParameter, "缺少护航选项。");
                if (escort && World.Plan.Contract == "small")
                    return (false, RejectReason.InvalidParameter, "快速小单不配备舰队护航。");
                if (escort && World.Day + 1 == r.SailDay && !WorldMapEngine.CanDispatchFleet(WorldMap, "S1", r.SailDay))
                    return (false, RejectReason.WindowClosed, "S1 正在执行任务或整备，无法参加明日护航。");
                World.ApplyPlan(World.Plan with { Escort = escort });
                return (true, RejectReason.None, escort ? "设定：派舰队护航油船" : "设定：舰队留港待命");

            case CommandKind.SetRescue:
                if (World.Day >= r.RescueDay)
                    return (false, RejectReason.WindowClosed, $"第 {r.RescueDay} 日救援窗口已过。");
                if (p.Rescue is not bool rescue)
                    return (false, RejectReason.InvalidParameter, "缺少救援选项。");
                if (rescue && World.Day + 1 == r.RescueDay && (World.FleetBusyThrough >= r.RescueDay ||
                    !WorldMapEngine.CanDispatchFleet(WorldMap, "S2", r.RescueDay)))
                    return (false, RejectReason.WindowClosed, "舰队已有任务或尚未整备，请改派民船救援。");
                World.ApplyPlan(World.Plan with { Rescue = rescue });
                return (true, RejectReason.None, rescue ? "设定：优先派舰队救援" : "设定：改由民船接力");

            case CommandKind.SetSowing:
                if (World.Day >= r.ReserveDay)
                    return (false, RejectReason.WindowClosed, $"第 {r.ReserveDay} 日春耕预留已执行，无法修改预案。");
                int? reserve = p.Reserve;
                bool viaFactory = p.ViaFactory ?? World.Plan.ViaFactory;
                int extraGrain = p.ExtraGrain ?? World.Plan.ExtraGrain;
                bool allowRelief = p.AllowRelief ?? World.Plan.AllowRelief;
                if (reserve is < 0 || reserve > r.FarmDemand)
                    return (false, RejectReason.InvalidParameter, $"春耕预留须在 0 至 {r.FarmDemand} 之间。");
                if (extraGrain < 0 || extraGrain > Scenario.Capacity)
                    return (false, RejectReason.InvalidParameter, "加运粮食数量越界。");
                World.ApplyPlan(World.Plan with { Reserve = reserve, ViaFactory = viaFactory, ExtraGrain = extraGrain, AllowRelief = allowRelief });
                return (true, RejectReason.None, $"设定春耕：预留 {reserve ?? r.FarmDemand} 份，{(viaFactory ? "经工厂转运" : "直达主干线")}，加运粮 {extraGrain} 份{(allowRelief ? "，启用备用线分流" : "")}");

            case CommandKind.SetDayPolicy:
                if (p.Power is < 0 or > 1000000)
                    return (false, RejectReason.InvalidParameter, "供电量超出有效范围。");
                var closed = p.ClosedRoutes?.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                if (closed != null && closed.Any(id => !Scenario.Routes.Any(e => e.Id == id)))
                    return (false, RejectReason.InvalidParameter, "包含不存在的封闭线路。");
                ActivePolicy = new DayPolicy(p.Power, p.FactoryFirst ?? ActivePolicy.FactoryFirst, closed is { Length: > 0 } ? closed : null);
                string pText = ActivePolicy.FactoryFirst ? "工厂优先供电" : "电气化铁路优先供电";
                string cText = ActivePolicy.Closed is { Length: > 0 } ? $"，封闭 {string.Join(",", ActivePolicy.Closed)}" : "";
                return (true, RejectReason.None, $"更新每日调度策略：{pText}{cText}");

            case CommandKind.AdjustReserve:
                if (string.IsNullOrEmpty(p.SiteId) || p.ReserveDelta is not int delta || delta == 0)
                    return (false, RejectReason.InvalidParameter, "需指定有效仓库及非零预留调整量。");
                try
                {
                    var (nowHeld, affected) = World.AdjustFuelReserve(p.SiteId, delta);
                    return (true, RejectReason.None, $"{p.SiteId} 燃油预留 {(delta > 0 ? $"+{delta}" : delta.ToString())}（当前预留 {nowHeld}）{affected}");
                }
                catch (ArgumentException ex)
                {
                    return (false, RejectReason.InvalidParameter, ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    return (false, RejectReason.InsufficientResource, ex.Message);
                }

            case CommandKind.ScheduleFreight:
                if (string.IsNullOrWhiteSpace(p.OrderCode) || string.IsNullOrEmpty(p.Origin)
                    || string.IsNullOrEmpty(p.Target) || p.Cargo is not Cargo item || p.Amount is not int amt)
                    return (false, RejectReason.InvalidParameter, "运输单参数不完整。");
                try
                {
                    World.ScheduleManualFreight(p.OrderCode, p.Origin, p.Target, item, amt, p.Priority ?? 1, p.Locked ?? false);
                    return (true, RejectReason.None, $"登记运单 {p.OrderCode}：{p.Origin} → {p.Target} {item} {amt} 份");
                }
                catch (ArgumentException ex)
                {
                    return (false, RejectReason.InvalidParameter, ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    return (false, RejectReason.InsufficientResource, ex.Message);
                }

            case CommandKind.CancelFreight:
                if (string.IsNullOrWhiteSpace(p.OrderCode))
                    return (false, RejectReason.InvalidParameter, "缺少待撤回运单编号。");
                var manual = PendingManualFreight.LastOrDefault(j => j.Order == p.OrderCode);
                if (manual == null)
                    return (false, RejectReason.NotFound, $"未找到可撤回的手动单 {p.OrderCode}。计划车、已发车和换乘批次不可撤回。");
                var (canceled, released) = World.CancelManualFreight(manual.Id);
                if (canceled == 0)
                    return (false, RejectReason.NotFound, $"未找到待发运单 {p.OrderCode}（已发车批次不可撤回）。");
                return (true, RejectReason.None, released > 0
                    ? $"已撤回未发运单 {p.OrderCode}（取消 {canceled} 份，释放预留油 {released} 份）"
                    : $"已撤回未发运单 {p.OrderCode}（取消 {canceled} 份）");

            case CommandKind.DiplomacyNote:
                int td = p.TrustDelta ?? 0;
                int cd = p.CrisisDelta ?? 0;
                if (td is < -25 or > 25 || cd is < -25 or > 25)
                    return (false, RejectReason.InvalidParameter, "外交修正幅度越界。");
                var (newTrust, newCrisis) = World.AdjustDiplomacy(td, cd);
                return (true, RejectReason.None, $"外交通报已发：供应方信任 {newTrust}，东亚危机 {newCrisis}");

            case CommandKind.ScheduleDisclosure:
                if (p.Disclosure is not { } disc || string.IsNullOrWhiteSpace(disc.Id) || disc.Content == DisclosureContent.None)
                    return (false, RejectReason.InvalidParameter, "公开计划参数不完整。");
                int curDiscDay = InContinuation ? StrategicDay : World.Day;
                int maxDiscDay = InContinuation ? StrategicDay + 365 : Scenario.Duration;
                if (disc.Day < Math.Max(1, curDiscDay) || disc.Day > maxDiscDay)
                    return (false, RejectReason.WindowClosed, $"公开日期第 {disc.Day} 日已过或超出当前排程范围。");
                if (!disc.IsWorld && (disc.Audience == null || disc.Audience.Length == 0))
                    return (false, RejectReason.InvalidParameter, "定向公开至少需指定一个目标国家。");
                var validCodes = DiplomacyEngine.Powers.Select(x => x.Code).ToHashSet(StringComparer.Ordinal);
                if (!disc.IsWorld && disc.Audience!.Any(c => !validCodes.Contains(c)))
                    return (false, RejectReason.InvalidParameter, "公开受众包含未知国家代码。");
                if (disclosures.Any(x => x.Id == disc.Id))
                    return (false, RejectReason.InvalidParameter, $"已存在同编号公开计划 {disc.Id}。");
                var storedDisc = disc;
                if (WorldMap != null)
                {
                    var (syncedWm, discDelta) = WorldMapEngine.ApplyDisclosureSyncWithDelta(attachedAtlas ?? WorldAtlas.Default, WorldMap, disc);
                    WorldMap = syncedWm;
                    storedDisc = disc with { AppliedWorldDelta = discDelta };
                }
                disclosures.Add(storedDisc);
                if (GrandCampaign is { Active: true } gcDisc && InContinuation)
                    GrandCampaign = GrandCampaignEngine.ApplyDisclosureEffect(gcDisc, disc);
                string audText = disc.IsWorld ? "全球 7 国" : string.Join("、", disc.Audience!.Select(c => DiplomacyEngine.Profile(c).Name));
                return (true, RejectReason.None, $"已排入公开计划（第 {disc.Day} 日）：{DiplomacyEngine.ContentLabel(disc.Content)} / {DiplomacyEngine.StanceLabel(disc.Stance)} → {audText}");

            case CommandKind.CancelDisclosure:
                if (string.IsNullOrWhiteSpace(p.DisclosureId))
                    return (false, RejectReason.InvalidParameter, "缺少待撤销的公开计划编号。");
                var existingDisc = disclosures.FirstOrDefault(x => x.Id == p.DisclosureId);
                if (existingDisc == null)
                    return (false, RejectReason.NotFound, $"未找到公开计划 {p.DisclosureId}。");
                int nowCancelDay = InContinuation ? StrategicDay : World.Day;
                if (nowCancelDay >= existingDisc.Day)
                    return (false, RejectReason.WindowClosed, $"公开计划《{existingDisc.Title}》已于第 {existingDisc.Day} 日执行，无法撤回。");
                disclosures.Remove(existingDisc);
                if (WorldMap != null)
                    WorldMap = WorldMapEngine.RevertDisclosureSync(attachedAtlas ?? WorldAtlas.Default, WorldMap, existingDisc);
                return (true, RejectReason.None, $"已撤回尚未执行的公开计划《{existingDisc.Title}》（并回退预告外事影响）。");

            case CommandKind.SetMilitaryOrder:
                if (p.MilitaryDirective is not { } mDir)
                    return (false, RejectReason.InvalidParameter, "缺少军务战备预案参数。");
                MilitaryDirective = mDir;
                string rotTxt = mDir.RotateLandDay7 ? "第7日陆军换防" : "一线持续驻守";
                string stagTxt = mDir.StaggerSchedule ? "外交错峰排班" : "同步七线硬接";
                return (true, RejectReason.None, $"军务战备预案已签发：{rotTxt} · {stagTxt}");

            case CommandKind.SetGovernanceOrder:
                if (p.GovernanceDirective is not { } gDir)
                    return (false, RejectReason.InvalidParameter, "缺少工业与民生治理预案参数。");
                if (!BankClearingTrial.Valid(gDir.BankBridge, gDir.BankWriteoff, gDir.BankRecap))
                    return (false, RejectReason.InvalidParameter, "银行拆借、核销或出资额无效。");
                if (gDir.BeanPlots is < 0 or > 100 || gDir.PressCapacity < 0)
                    return (false, RejectReason.InvalidParameter, "豆田须在 0–100 块之间，压榨上限不能为负。");
                var effCity = gDir.EffectiveCity;
                int setupCost = CityPolicyComparison.SetupCost(effCity);
                if (setupCost > effCity.Budget)
                    return (false, RejectReason.InsufficientResource, $"民生工程启动费 {setupCost:N0} 超过预算上限 {effCity.Budget:N0}。");
                GovernanceDirective = gDir;
                var sp = IndustrySocietyEngine.ResolveSupplyPreset(gDir.SupplyPresetId);
                return (true, RejectReason.None, $"工业与民生预案已签发：供应链「{sp.Name}」· 城区预算 {effCity.Budget:N0}");

            case CommandKind.SetStrategyVision:
                if (p.StrategyDirective is not { } sDir)
                    return (false, RejectReason.InvalidParameter, "缺少国家战略愿景参数。");
                if (sDir.Mode == VictoryMode.Fixed && StrategyDirective.Mode == VictoryMode.Fixed
                    && sDir.VisionTitle != StrategyDirective.VisionTitle)
                    return (false, RejectReason.WindowClosed, "固定愿景模式下不可中途变更国家目标（请切回动态战役或自由沙盒）。");
                var preserved = sDir with
                {
                    OriginalVisionTitle = string.IsNullOrWhiteSpace(StrategyDirective.OriginalVisionTitle)
                        ? sDir.VisionTitle : StrategyDirective.OriginalVisionTitle,
                    RevisionCount = StrategyDirective.RevisionCount + 1
                };
                StrategyDirective = preserved;
                return (true, RejectReason.None, $"国家战略愿景已更新：{HistoryStrategyEngine.ModeLabel(preserved.Mode)} · 「{preserved.VisionTitle}」（原愿景：{preserved.OriginalVisionTitle}）");

            case CommandKind.SetTheaterOrder:
                if (p.TheaterDirective is not { } tDir || string.IsNullOrWhiteSpace(tDir.QueryFrom) || string.IsNullOrWhiteSpace(tDir.QueryTo))
                    return (false, RejectReason.InvalidParameter, "缺少东亚战区指令参数。");
                TheaterDirective = tDir;
                int blk = (tDir.BlockedZones?.Length ?? 0) + (tDir.ClosedCorridors?.Length ?? 0);
                return (true, RejectReason.None, $"东亚战区部署已更新：主通道 {tDir.QueryFrom} → {tDir.QueryTo}（封锁/断路 {blk} 处）");

            case CommandKind.EnterGrandCampaign:
                if (GrandCampaign is not { Active: true })
                    return (false, RejectReason.InvalidParameter, "请通过 EnterGrandCampaignMode 传入东亚拓扑初始化大战略续局。");
                return (true, RejectReason.None, $"已转入 1936–1949 大战略连续推演（起点：{GrandCampaign.Date:yyyy-MM-dd}）");

            case CommandKind.StepGrandCampaign:
                if (GrandCampaign is not { Active: true })
                    return (false, RejectReason.InvalidParameter, "尚未进入 1936–1949 大战略续局。");
                return (true, RejectReason.None, $"大战略已推进至 {GrandCampaign.Date:yyyy-MM-dd}（第 {GrandCampaign.Day:N0} 日 · {GrandCampaign.WorldOrderTitle}）");

            case CommandKind.ResolveGrandDecision:
                if (GrandCampaign is not { Active: true, PendingDecision: not null })
                    return (false, RejectReason.NotFound, "当前没有待批复的多年度历史危机或列强提案。");
                if (string.IsNullOrWhiteSpace(p.GrandChoiceId))
                    return (false, RejectReason.InvalidParameter, "缺少决策选项编号。");
                try
                {
                    var (nextState, applied) = GrandCampaignEngine.ResolveDecision(GrandCampaign, p.GrandChoiceId);
                    GrandCampaign = nextState;
                    // Propagate diplomatic & coalition de-escalation / escalation to WorldMap!
                    if (WorldMap != null)
                        WorldMap = WorldMapEngine.ApplyGrandDecisionSync(attachedAtlas ?? WorldAtlas.Default, WorldMap, applied);
                    // Propagate blockade toggle directly into East Asia 15-zone TheaterDirective!
                    if (applied.EnableEastSeaBlockade)
                    {
                        var curBlk = new HashSet<string>(TheaterDirective.BlockedZones ?? [], StringComparer.Ordinal) { "ES" };
                        TheaterDirective = TheaterDirective with { BlockedZones = curBlk.Order(StringComparer.Ordinal).ToArray() };
                    }
                    else if (applied.ClearSeaBlockades)
                    {
                        TheaterDirective = TheaterDirective with { BlockedZones = [] };
                    }
                    return (true, RejectReason.None, $"已拍板：{applied.Title}（{applied.Consequence}）");
                }
                catch (ArgumentException ex)
                {
                    return (false, RejectReason.InvalidParameter, ex.Message);
                }

            case CommandKind.LaunchGrandProject:
                if (GrandCampaign is not { Active: true })
                    return (false, RejectReason.NotFound, "尚未进入 1936–1949 大战略续局，无法开工国家工程。");
                if (string.IsNullOrWhiteSpace(p.GrandProjectId))
                    return (false, RejectReason.InvalidParameter, "缺少国家工程编号。");
                try
                {
                    var (projState, proj) = GrandCampaignEngine.ApplyProject(GrandCampaign, p.GrandProjectId);
                    GrandCampaign = projState;
                    if (proj.ClearsSeaBlockade)
                        TheaterDirective = TheaterDirective with { BlockedZones = [] };
                    return (true, RejectReason.None, $"国家工程《{proj.Title}》竣工：{proj.EffectSummary}");
                }
                catch (InvalidOperationException ex)
                {
                    return (false, RejectReason.InsufficientResource, ex.Message);
                }
                catch (ArgumentException ex)
                {
                    return (false, RejectReason.InvalidParameter, ex.Message);
                }

            case CommandKind.WorldMapAction:
                if (string.IsNullOrWhiteSpace(p.WorldActionKind) || string.IsNullOrWhiteSpace(p.TargetNationCode))
                    return (false, RejectReason.InvalidParameter, "缺少全球战略指令参数。");
                var atlas = attachedAtlas ?? WorldAtlas.Default;
                var state = CurrentOrNewMap(atlas);
                var action = WorldMapEngine.ApplyAction(atlas, state, StrategicDay,
                    p.WorldActionKind, p.TargetNationCode, p.TargetRegionId);
                if (!action.Success) return (false, RejectReason.InvalidParameter, action.Message);
                WorldMap = action.State;
                lastAction = action;
                return (true, RejectReason.None, action.Message);

            case CommandKind.StartNationalProject:
                if (string.IsNullOrWhiteSpace(p.ProjectId))
                    return (false, RejectReason.InvalidParameter, "缺少国家工程编号。");
                if (GrandCampaign is not { Active: true })
                    return (false, RejectReason.WindowClosed, "需进入 1936–1949 大战略阶段后方可立项国家工程。");
                var (projOk, nextGc, projMsg) = GrandCampaignEngine.StartNationalProject(GrandCampaign, p.ProjectId,
                    allowAfter1949: StrategyDirective.Mode == VictoryMode.Sandbox);
                if (!projOk) return (false, RejectReason.InsufficientResource, projMsg);
                GrandCampaign = nextGc;
                return (true, RejectReason.None, projMsg);

            case CommandKind.DeployFormation:
                if (string.IsNullOrWhiteSpace(p.FormationId) || string.IsNullOrWhiteSpace(p.TargetRegionId))
                    return (false, RejectReason.InvalidParameter, "缺少编队调防参数。");
                var fAtlas = attachedAtlas ?? WorldAtlas.Default;
                var fState = CurrentOrNewMap(fAtlas);
                var fAct = WorldMapEngine.RedeployFormation(fAtlas, fState, p.FormationId, p.TargetRegionId);
                if (!fAct.Success) return (false, RejectReason.InvalidParameter, fAct.Message);
                WorldMap = fAct.State;
                lastAction = fAct;
                return (true, RejectReason.None, fAct.Message);

            case CommandKind.StartRegionBuild:
                if (string.IsNullOrWhiteSpace(p.TargetRegionId) || p.BuildingKind is not RegionBuildingKind bKind || !Enum.IsDefined(bKind))
                    return (false, RejectReason.InvalidParameter, "缺少政区建设参数。");
                var bAtlas = attachedAtlas ?? WorldAtlas.Default;
                var bState = CurrentOrNewMap(bAtlas);
                var bAvail = AvailableWorldSupply;
                var (bOk, bNext, bCost, bMsg) = RegionDevelopmentEngine.TryStartBuild(
                    bAtlas, bState, StrategicDay, p.TargetRegionId, bKind, bAvail);
                if (!bOk) return (false, RejectReason.InsufficientResource, bMsg);
                if (InContinuation && GrandCampaign is { Active: true } gcBld)
                {
                    if (gcBld.Goods < bCost.Goods || gcBld.Fuel < bCost.Fuel)
                        return (false, RejectReason.InsufficientResource, "大战略库存不足以支付建设费用。");
                    GrandCampaign = gcBld with { Goods = gcBld.Goods - bCost.Goods, Fuel = gcBld.Fuel - bCost.Fuel };
                }
                else
                {
                    if (!World.SpendDevelopmentResources(bCost.Goods, bCost.Fuel))
                        return (false, RejectReason.InsufficientResource, "国内库存不足以支付建设费用。");
                }
                WorldMap = bNext;
                return (true, RejectReason.None, bMsg);

            case CommandKind.CancelRegionBuild:
                if (string.IsNullOrWhiteSpace(p.BuildId))
                    return (false, RejectReason.InvalidParameter, "缺少待中止的工程编号。");
                var cbAtlas = attachedAtlas ?? WorldAtlas.Default;
                var cbState = CurrentOrNewMap(cbAtlas);
                var (cbOk, cbNext, cbRefund, cbMsg) = RegionDevelopmentEngine.TryCancelBuild(
                    cbAtlas, cbState, StrategicDay, p.BuildId);
                if (!cbOk) return (false, RejectReason.NotFound, cbMsg);
                int returned;
                if (InContinuation && GrandCampaign is { Active: true } gcCb)
                {
                    returned = Math.Min(GrandStockLimits.Goods - gcCb.Goods, cbRefund);
                    GrandCampaign = gcCb with { Goods = gcCb.Goods + returned };
                }
                else returned = World.RefundDevelopmentGoods(cbRefund);
                if (returned < cbRefund) cbMsg = $"建设已中止。仓库空间不足，实际退回 {returned} / {cbRefund} 件工业品。";
                WorldMap = cbNext;
                return (true, RejectReason.None, cbMsg);

            case CommandKind.SetNationalLaw:
                var lawAtlas = attachedAtlas ?? WorldAtlas.Default;
                var lawState = CurrentOrNewMap(lawAtlas);
                var (lawOk, lawNext, lawMsg) = NationalPolicyEngine.TrySetLaw(
                    lawState, StrategicDay, p.EconomyLaw, p.TradeLaw, p.ConscriptionLaw);
                if (!lawOk) return (false, RejectReason.InsufficientResource, lawMsg);
                WorldMap = WorldMapEngine.RefreshTradeTerms(lawAtlas, lawNext);
                return (true, RejectReason.None, lawMsg);

            case CommandKind.EquipPolicyCard:
                if (string.IsNullOrWhiteSpace(p.PolicyCardId))
                    return (false, RejectReason.InvalidParameter, "缺少政策卡编号。");
                var cardAtlas = attachedAtlas ?? WorldAtlas.Default;
                var cardState = CurrentOrNewMap(cardAtlas);
                var (cardOk, cardNext, cardMsg) = NationalPolicyEngine.TryEquipCard(
                    cardState, StrategicDay, p.PolicyCardId);
                if (!cardOk) return (false, RejectReason.InsufficientResource, cardMsg);
                WorldMap = WorldMapEngine.RefreshTradeTerms(cardAtlas, cardNext);
                return (true, RejectReason.None, cardMsg);

            case CommandKind.StartNationalFocus:
                if (string.IsNullOrWhiteSpace(p.NationalFocusId))
                    return (false, RejectReason.InvalidParameter, "缺少国策编号。");
                var focAtlas = attachedAtlas ?? WorldAtlas.Default;
                var focState = CurrentOrNewMap(focAtlas);
                var (focOk, focNext, focMsg) = NationalPolicyEngine.TryStartFocus(
                    focState, StrategicDay, p.NationalFocusId);
                if (!focOk) return (false, RejectReason.InvalidParameter, focMsg);
                WorldMap = focNext;
                return (true, RejectReason.None, focMsg);

            default:
                return (false, RejectReason.InvalidParameter, $"不支持的指令类型 {envelope.Kind}");
        }
    }
}
