namespace Tide.Sim;

public sealed record ForecastRequest(
    long DraftToken,
    int HorizonDays,
    CommandEnvelope[] DraftCommands,
    string Label = "草案预览");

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
    int DelayDays);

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

public sealed record ForecastSchedule(
    TrainScheduleEntry[] Trains,
    TrackDayLoad[] PeakTrackLoads,
    bool HasReserveConflict,
    int? ReserveConflictDay,
    int ReserveConflictShortage);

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
    ForecastSchedule? DraftSchedule = null)
{
    public bool AllDraftCommandsAccepted => DraftReceipts.All(r => r.Status != ReceiptStatus.Rejected);

    public bool MatchesCurrent(CampaignSession session) =>
        BaseRevision == session.CurrentRevision
        && ContentFingerprint == session.Scenario.Fingerprint();
}

/// <summary>
/// Isolated, side-effect-free forecast simulator reusing the exact authoritative daily settlement rules.
/// </summary>
public static class ForecastEngine
{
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
        ForecastDifference? firstDiff = null;

        var baseTracker = new ScheduleTracker(scenario, baseline.World.InTransit);
        var draftTracker = new ScheduleTracker(scenario, draft.World.InTransit);

        for (int i = 0; i < steps; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bRep = baseline.Step();
            var dRep = draft.Step();
            baseTracker.Observe(bRep, baseline.ActivePolicy);
            draftTracker.Observe(dRep, draft.ActivePolicy);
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
            baseTracker.Build(),
            draftTracker.Build());
    }

    private sealed class ScheduleTracker
    {
        private readonly Scenario scenario;
        private readonly List<TrainScheduleEntry> trains = [];
        private readonly HashSet<int> seenBatches = [];
        private readonly List<TrackDayLoad> trackLoads = [];
        private bool hasReserveConflict;
        private int? conflictDay;
        private int conflictShortage;

        public ScheduleTracker(Scenario scenario, IEnumerable<Shipment> initialTransit)
        {
            this.scenario = scenario;
            foreach (var b in initialTransit)
                RecordIfRelevant(b);
        }

        public void Observe(DayReport rep, DayPolicy policy)
        {
            if (!hasReserveConflict && rep.FuelGap > 0 && rep.At("S").Held > 0)
            {
                hasReserveConflict = true;
                conflictDay = rep.Day;
                conflictShortage = rep.FuelGap;
            }

            var departedToday = rep.Transit.Where(b => b.Departed == rep.Day).ToArray();
            foreach (var b in departedToday)
                RecordIfRelevant(b);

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
                if (relevantDay)
                    trackLoads.Add(new(rep.Day, rep.Date, edge.Id, fuel, grain, other, edge.Capacity, closed));
            }
        }

        private void RecordIfRelevant(Shipment b)
        {
            if (b.Imported) return;
            // Record fuel trains, extra grain, and custom manual orders (exclude routine daily 60/20 grain rations to keep timetable clean).
            bool isRelevant = b.Cargo == Cargo.Fuel || b.Order == "EXTRA" || !b.Order.StartsWith("G-", StringComparison.Ordinal);
            if (!isRelevant || !seenBatches.Add(b.Id)) return;

            int availDay = b.Due + 1;
            bool isTransfer = b.To != b.Destination;
            int sowDay = scenario.Rules.SowDay;
            bool lateForSowing = b.Cargo == Cargo.Fuel && b.To == "A" && b.Order == "AG-01" && availDay > sowDay;
            int delayDays = lateForSowing ? availDay - sowDay : 0;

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
                lateForSowing,
                delayDays));
        }

        public ForecastSchedule Build() => new(
            trains.OrderBy(t => t.DepartedDay).ThenBy(t => t.BatchId).ToArray(),
            trackLoads.ToArray(),
            hasReserveConflict,
            conflictDay,
            conflictShortage);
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
