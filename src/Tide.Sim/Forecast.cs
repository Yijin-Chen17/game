namespace Tide.Sim;

public sealed record ForecastRequest(
    long DraftToken,
    int HorizonDays,
    CommandEnvelope[] DraftCommands,
    string Label = "草案预览", bool IncludePower = false);

public sealed record ForecastEndpoint(
    int EndDay,
    DateOnly EndDate,
    int PortFuel,
    int FarmFuel,
    int StoredGrain,
    int TotalFuelGap,
    int? FirstFuelGap,
    int? FirstSupplyGap,
    int Planted,
    int SowingPercent,
    decimal Satisfaction,
    string? ActiveContract,
    bool Complete,
    bool Won);

public sealed record ForecastDifference(
    int Day,
    DateOnly Date,
    string Category,
    string BaselineValue,
    string DraftValue,
    string Summary);

public readonly record struct TrainUnload(int Evening, int Amount);

public sealed record TrainScheduleEntry(
    int BatchId,
    string Order,
    Cargo Cargo,
    int Amount,
    string From,
    string To,
    string Destination,
    int DepartedDay,
    DateOnly DepartedDate,
    int ArrivalDay,
    DateOnly ArrivalDate,
    int AvailableDay,
    DateOnly AvailableDate,
    bool IsTransferLeg,
    bool LateForSowing,
    int DelayDays,
    TrackDayLoad? DepartureLoad = null,
    int? OppositeGrain = null)
{
    // Arrival is scheduled. Availability follows the first actual unloading in the
    // forecast, or a lower bound for batches still entirely in transit at cutoff.
    public TrainUnload[] Unloads { get; init; } = [];
    public int Pending => Amount - Unloads.Sum(x => x.Amount);
    public int LateAmount { get; init; }
    public int? EarliestPendingMorning { get; init; }
}

public sealed record TrackDayLoad(
    int Day,
    DateOnly Date,
    string RouteId,
    int FuelLoad,
    int GrainLoad,
    int OtherLoad,
    int Capacity,
    bool Closed)
{
    public int TotalLoad => FuelLoad + GrainLoad + OtherLoad;
}

/// <summary>Stock immediately before basic transport consumes fuel and before dispatch
/// removes held stock. Held fuel is already included in Total.</summary>
public readonly record struct TrafficFuelCheck(int Day, int Held, int Available, int Demand)
{
    public int Total => Held + Available;
    public int Gap => Math.Max(0, Demand - Available);
}

public sealed record ForecastSchedule(
    TrainScheduleEntry[] Trains,
    TrackDayLoad[] PeakTrackLoads,
    bool HasReserveConflict,
    int? ReserveConflictDay,
    int ReserveConflictShortage,
    TrafficFuelCheck? OnReserveDay = null,
    TrafficFuelCheck? FirstConflict = null,
    TrafficFuelCheck? FirstTrafficGap = null);

public sealed record ForecastComparison(
    long DraftToken,
    Revision BaseRevision,
    string ContentFingerprint,
    int HorizonDays,
    string Label,
    ForecastEndpoint Baseline,
    ForecastEndpoint Draft,
    CommandReceipt[] DraftReceipts,
    ForecastDifference? FirstDifference,
    string[] Assumptions,
    ForecastSchedule? BaselineSchedule = null,
    ForecastSchedule? DraftSchedule = null,
    PowerPriorityTrial? PowerTrial = null)
{
    public bool AllDraftCommandsAccepted => DraftReceipts.All(r => r.Status != ReceiptStatus.Rejected);

    public decimal? SowingSatisfactionDelta(Rules rules) =>
        Draft.EndDay < rules.SowDay || Baseline.EndDay < rules.SowDay ? null
            : rules.SowingPenalty(Baseline.Planted) - rules.SowingPenalty(Draft.Planted);

    public bool MatchesCurrent(CampaignSession session) =>
        BaseRevision == session.CurrentRevision
        && ContentFingerprint == session.Scenario.Fingerprint();
}

/// <summary>
/// Isolated, side-effect-free forecast simulator reusing the exact authoritative daily settlement rules.
/// </summary>
public sealed record EconomicOutlook(TradeDelivery[] Deliveries, int Fuel, int Goods, int FuelGap, int Planted, bool ContractSigned,
    int ContractGoodsShortfall = 0);

public static class ForecastEngine
{
    // Replay the real settlement order on a private branch. No forecast commands, ticks or
    // checkpoints are written to the player's session. Continuation has a different ledger.
    public static EconomicOutlook ProjectEconomy(CampaignSession session, WorldAtlas atlas,
        WorldMapState proposed, RegionBuildCost? payment = null)
    {
        var stock = session.AvailableWorldSupply;
        if (session.InContinuation || session.World.Complete)
        {
            var rows = new List<TradeDelivery>();
            WorldMapEngine.EvaluateDailyTradeFlow(atlas, proposed, session.TradeSeaBlockaded,
                stock.Goods - (payment?.Goods ?? 0), Math.Max(0, 80000 - stock.Fuel + (payment?.Fuel ?? 0)),
                Math.Max(0, 30000 - (session.GrandCampaign?.Grain ?? 0)), rows);
            return new(rows.ToArray(), stock.Fuel, stock.Goods, 0, session.World.Planted, session.World.ActiveContract != null);
        }
        var snapshot = session.CaptureSessionSnapshot() with { WorldMap = proposed };
        var trial = CampaignSession.FromSessionSnapshot(session.Scenario, snapshot);
        trial.AttachWorldAtlas(atlas);
        if (payment is { } cost && !trial.World.SpendDevelopmentResources(cost.Goods, cost.Fuel))
            throw new InvalidOperationException("库存不足以模拟建设。");
        // Contracts are paid before production or imports on the signing day.
        int lastFundingDay = session.Scenario.Rules.ContractDay - 1;
        int shortfall = 0;
        int MissingGoods() => Math.Max(0, session.Scenario.Deal(trial.World.Plan.Contract).Price
            - trial.World.Stocks.Single(n => n.Id == "F").Goods);
        if (trial.World.Day == lastFundingDay) shortfall = MissingGoods();
        trial.Step();
        var shipments = trial.World.LastTradeDeliveries;
        if (session.World.Day < lastFundingDay)
        {
            trial.StepTo(lastFundingDay);
            shortfall = MissingGoods();
        }
        trial.StepTo(session.Scenario.Duration);
        return new(shipments, trial.World.Stocks.Single(s => s.Id == "S").Fuel,
            trial.World.AvailableWorldSupply.Goods, trial.World.TotalFuelGap,
            trial.World.Planted, trial.World.ActiveContract != null, shortfall);
    }

    public static ForecastComparison Compare(
        CampaignSession session,
        ForecastRequest request,
        CancellationToken cancellationToken = default)
    {
        var snapshot = session.CaptureSessionSnapshot();
        var baseRevision = session.CurrentRevision;
        var fingerprint = session.Scenario.Fingerprint();
        return CompareFromSnapshot(session.Scenario, snapshot, baseRevision, fingerprint, request, cancellationToken);
    }

    public static Task<ForecastComparison> CompareAsync(
        CampaignSession session,
        ForecastRequest request,
        CancellationToken cancellationToken = default)
    {
        // Freeze immutable inputs on the caller thread before dispatching to worker pool.
        var scenario = session.Scenario;
        var snapshot = session.CaptureSessionSnapshot();
        var baseRevision = session.CurrentRevision;
        var fingerprint = scenario.Fingerprint();

        return Task.Run(
            () => CompareFromSnapshot(scenario, snapshot, baseRevision, fingerprint, request, cancellationToken),
            cancellationToken);
    }

    private static ForecastComparison CompareFromSnapshot(
        Scenario scenario,
        SessionSnapshot snapshot,
        Revision baseRevision,
        string fingerprint,
        ForecastRequest request,
        CancellationToken cancellationToken)
    {
        if (request.HorizonDays < 0)
            throw new ArgumentOutOfRangeException(nameof(request.HorizonDays), "预测天数不能为负");

        cancellationToken.ThrowIfCancellationRequested();

        var baseline = CampaignSession.FromSessionSnapshot(scenario, snapshot);
        var draft = CampaignSession.FromSessionSnapshot(scenario, snapshot);

        var receipts = new List<CommandReceipt>(request.DraftCommands.Length);
        foreach (var cmd in request.DraftCommands)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Apply sequentially against the draft clone's advancing revision without touching authoritative state.
            var draftId = new RequestId(draft.BranchId, $"draft-{request.DraftToken}", receipts.Count + 1);
            var draftEnv = cmd with { RequestId = draftId };
            receipts.Add(draft.Submit(draftEnv, draft.CurrentRevision));
        }

        int remaining = baseline.InContinuation ? 0 : scenario.Duration - baseRevision.Day;
        int steps = Math.Min(request.HorizonDays, remaining);
        var power = request.IncludePower && steps > 0 && receipts.All(r => r.Status != ReceiptStatus.Rejected)
            ? PowerPriorityTrial.Run(draft, cancellationToken) : null;
        ForecastDifference? firstDiff = null;

        var baseTracker = new ScheduleTracker(scenario, baseline.World.InTransit);
        var draftTracker = new ScheduleTracker(scenario, draft.World.InTransit);

        for (int i = 0; i < steps; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bRep = baseline.Step();
            var dRep = draft.Step();
            baseTracker.Observe(bRep, baseline.ActivePolicy, baseline.World.LastTrafficCheck);
            draftTracker.Observe(dRep, draft.ActivePolicy, draft.World.LastTrafficCheck);
            firstDiff ??= DetectFirstDifference(bRep, dRep);
        }

        var assumptions = BuildAssumptions(scenario, baseRevision.Day, baseRevision.Day + steps, draft.ActivePolicy);

        return new ForecastComparison(
            request.DraftToken,
            baseRevision,
            fingerprint,
            steps,
            request.Label,
            ToEndpoint(baseline),
            ToEndpoint(draft),
            receipts.ToArray(),
            firstDiff,
            assumptions,
            baseTracker.Build(baseline.World.Day),
            draftTracker.Build(draft.World.Day),
            power);
    }

    private sealed class ScheduleTracker
    {
        private readonly Scenario scenario;
        private readonly List<TrainScheduleEntry> trains = [];
        private readonly HashSet<int> seenBatches = [];
        private readonly Dictionary<string, List<TrainUnload>> arrivals = [];
        private readonly List<TrackDayLoad> trackLoads = [];
        private TrafficFuelCheck? onReserveDay, firstConflict, firstGap;

        public ScheduleTracker(Scenario scenario, IEnumerable<Shipment> initialTransit)
        {
            this.scenario = scenario;
            foreach (var b in initialTransit)
                RecordIfRelevant(b);
        }

        public void Observe(DayReport rep, DayPolicy policy, TrafficFuelCheck traffic)
        {
            if (traffic.Day != rep.Day || traffic.Gap != rep.FuelGap)
                throw new InvalidOperationException("交通用油记录与日结不一致。");
            if (rep.Day == scenario.Rules.ReserveDay) onReserveDay = traffic;
            if (traffic.Gap > 0) firstGap ??= traffic;
            if (traffic.Gap > 0 && traffic.Held > 0) firstConflict ??= traffic;

            foreach (var entry in rep.Entries)
                if (entry is { Phase: Phase.Arrival, Change: > 0, Ref: { } key } && arrivals.TryGetValue(key, out var list))
                    list.Add(new(rep.Day, entry.Change));

            var departedToday = rep.Transit.Where(b => b.Departed == rep.Day).ToArray();
            // Track daily shared-capacity loads on domestic tracks during key dispatch days or when fuel/extra cargo runs.
            var r = scenario.Rules;
            foreach (var edge in scenario.Routes.Where(e => !e.Sea))
            {
                var onEdge = departedToday.Where(b => !b.Imported && (b.RouteId ?? scenario.Edge(b.From, b.To).Id) == edge.Id).ToArray();
                int fuel = onEdge.Where(b => b.Cargo == Cargo.Fuel).Sum(b => b.Amount);
                int grain = onEdge.Where(b => b.Cargo == Cargo.Grain).Sum(b => b.Amount);
                int other = onEdge.Where(b => b.Cargo == Cargo.Goods).Sum(b => b.Amount);
                bool closed = policy.Closed?.Contains(edge.Id) ?? false;
                bool relevantDay = (rep.Day >= r.ReserveDay && rep.Day <= r.SowDay) || fuel > 0 || grain > 100 || closed;
                if (!relevantDay && !onEdge.Any(IsRelevant)) continue;
                var load = new TrackDayLoad(rep.Day, rep.Date, edge.Id, fuel, grain, other, edge.Capacity, closed);
                trackLoads.Add(load);
                foreach (var b in onEdge.Where(IsRelevant))
                {
                    int opposite = onEdge.Where(otherBatch => otherBatch.Cargo == Cargo.Grain &&
                        otherBatch.From == b.To && otherBatch.To == b.From).Sum(otherBatch => otherBatch.Amount);
                    RecordIfRelevant(b, load, opposite);
                }
            }
        }

        private static bool IsRelevant(Shipment b) =>
            !b.Imported && (b.Cargo == Cargo.Fuel || !b.Order.StartsWith("G-", StringComparison.Ordinal));

        // For pre-existing transit the departure was outside the forecast. Never substitute
        // another day's peak load for missing departure records.
        private void RecordIfRelevant(Shipment b, TrackDayLoad? load = null, int? opposite = null)
        {
            if (!IsRelevant(b) || !seenBatches.Add(b.Id)) return;

            int availDay = b.Due + 1;
            bool isTransfer = b.To != b.Destination;
            arrivals.Add($"{b.Order}/{b.Id}", []);

            trains.Add(new(
                b.Id,
                b.Order,
                b.Cargo,
                b.Amount,
                b.From,
                b.To,
                b.Destination,
                b.Departed,
                scenario.Start.AddDays(b.Departed - 1),
                b.Due,
                scenario.Start.AddDays(b.Due - 1),
                availDay,
                scenario.Start.AddDays(availDay - 1),
                isTransfer,
                false,
                0,
                load,
                opposite));
        }

        private TrainScheduleEntry Reconcile(TrainScheduleEntry t, int endDay)
        {
            var drops = arrivals[$"{t.Order}/{t.BatchId}"].ToArray();
            int pending = t.Amount - drops.Sum(x => x.Amount);
            if (pending < 0) throw new InvalidOperationException("车次入库量超过发运量。");
            int next = Math.Max(t.ArrivalDay, endDay + 1) + 1;
            int first = drops.Length == 0 ? next : drops[0].Evening + 1;
            int sow = scenario.Rules.SowDay;
            int late = 0;
            if (t.Cargo == Cargo.Fuel && t.To == "A" && !t.IsTransferLeg && t.DepartedDay < sow)
                late = drops.Where(x => x.Evening >= sow).Sum(x => x.Amount) + (next > sow ? pending : 0);
            return t with
            {
                Unloads = drops, AvailableDay = first, AvailableDate = scenario.Start.AddDays(first - 1),
                EarliestPendingMorning = pending > 0 ? next : null,
                LateAmount = late, LateForSowing = late > 0,
                DelayDays = late > 0 ? (pending > 0 ? next : drops[^1].Evening + 1) - sow : 0
            };
        }

        public ForecastSchedule Build(int endDay) => new(
            trains.OrderBy(t => t.DepartedDay).ThenBy(t => t.BatchId).Select(t => Reconcile(t, endDay)).ToArray(),
            trackLoads.ToArray(),
            firstConflict != null,
            firstConflict?.Day,
            firstConflict?.Gap ?? 0,
            onReserveDay,
            firstConflict,
            firstGap);
    }

    private static ForecastEndpoint ToEndpoint(CampaignSession session)
    {
        var w = session.World;
        var stocks = w.Stocks;
        int portFuel = stocks.Single(s => s.Id == "S").Fuel;
        int farmFuel = stocks.Single(s => s.Id == "A").Fuel;
        int grain = stocks.Sum(s => s.Grain);
        int sowingPct = w.Scenario.Rules.FarmDemand > 0
            ? 100 * w.Planted / w.Scenario.Rules.FarmDemand
            : 100;

        return new ForecastEndpoint(
            w.Day,
            w.CurrentDate,
            portFuel,
            farmFuel,
            grain,
            w.TotalFuelGap,
            w.FirstFuelGap,
            w.FirstSupplyGap,
            w.Planted,
            sowingPct,
            w.Satisfaction,
            w.ActiveContract,
            w.Complete,
            w.Won);
    }

    private static ForecastDifference? DetectFirstDifference(DayReport b, DayReport d)
    {
        if (b.FuelGap != d.FuelGap)
            return new(b.Day, b.Date, "基础交通供油", $"{b.FuelGap}", $"{d.FuelGap}",
                $"第 {b.Day} 日基础交通缺油变化：{b.FuelGap} → {d.FuelGap}");

        if (b.Planted != d.Planted)
            return new(b.Day, b.Date, "春耕播种", $"{b.Planted} 份", $"{d.Planted} 份",
                $"第 {b.Day} 日春耕实际用油变化：{b.Planted} → {d.Planted}");

        if (b.At("S").Fuel != d.At("S").Fuel)
            return new(b.Day, b.Date, "上海港燃油", $"{b.At("S").Fuel}", $"{d.At("S").Fuel}",
                $"第 {b.Day} 日上海港余油变化：{b.At("S").Fuel} → {d.At("S").Fuel}");

        if (b.At("S").Held != d.At("S").Held)
            return new(b.Day, b.Date, "上海港预留", $"{b.At("S").Held}", $"{d.At("S").Held}",
                $"第 {b.Day} 日上海港预留油变化：{b.At("S").Held} → {d.At("S").Held}");

        if (b.At("A").Fuel != d.At("A").Fuel)
            return new(b.Day, b.Date, "内陆农区燃油", $"{b.At("A").Fuel}", $"{d.At("A").Fuel}",
                $"第 {b.Day} 日农区存油变化：{b.At("A").Fuel} → {d.At("A").Fuel}");

        if (b.At("F").Goods != d.At("F").Goods)
            return new(b.Day, b.Date, "工厂工业品", $"{b.At("F").Goods}", $"{d.At("F").Goods}",
                $"第 {b.Day} 日工业品库存变化：{b.At("F").Goods} → {d.At("F").Goods}");

        if (b.DomesticTransit(Cargo.Fuel) != d.DomesticTransit(Cargo.Fuel))
            return new(b.Day, b.Date, "国内在途燃油", $"{b.DomesticTransit(Cargo.Fuel)}", $"{d.DomesticTransit(Cargo.Fuel)}",
                $"第 {b.Day} 日在途春耕油变化：{b.DomesticTransit(Cargo.Fuel)} → {d.DomesticTransit(Cargo.Fuel)}");

        if (b.Trust != d.Trust || b.Crisis != d.Crisis)
            return new(b.Day, b.Date, "外交态势", $"信任 {b.Trust} / 危机 {b.Crisis}", $"信任 {d.Trust} / 危机 {d.Crisis}",
                $"第 {b.Day} 日外交态势变化：信任 {b.Trust}→{d.Trust}，危机 {b.Crisis}→{d.Crisis}");

        if (b.Satisfaction != d.Satisfaction)
            return new(b.Day, b.Date, "民生满意度", $"{b.Satisfaction:F2}", $"{d.Satisfaction:F2}",
                $"第 {b.Day} 日民生满意度变化：{b.Satisfaction:F2} → {d.Satisfaction:F2}");

        if (b.GrainGap != d.GrainGap || b.CivilGap != d.CivilGap)
            return new(b.Day, b.Date, "民生缺口", $"粮缺 {b.GrainGap} 电缺 {b.CivilGap}", $"粮缺 {d.GrainGap} 电缺 {d.CivilGap}",
                $"第 {b.Day} 日基础民生缺口变化");

        return null;
    }

    private static string[] BuildAssumptions(Scenario scenario, int fromDay, int toDay, DayPolicy policy)
    {
        var list = new List<string>
        {
            $"沿用当前每日策略（{(policy.FactoryFirst ? "工厂优先供电" : "电气化铁路优先")}）"
        };
        if (policy.Closed is { Length: > 0 })
            list.Add($"假设线路 {string.Join("、", policy.Closed)} 维持封闭");
        var r = scenario.Rules;
        if (fromDay < r.ContractDay && toDay >= r.ContractDay)
            list.Add($"预测涵盖第 {r.ContractDay} 日合同签约");
        if (fromDay < r.SailDay && toDay >= r.SailDay)
            list.Add($"预测涵盖第 {r.SailDay} 日油船启航与护航决策");
        if (fromDay < r.ReserveDay && toDay >= r.SowDay)
            list.Add($"预测涵盖第 {r.ReserveDay}–{r.SowDay} 日春耕调运与播种验收");
        return list.ToArray();
    }
}
