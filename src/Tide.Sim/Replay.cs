using System.Text.Json;

namespace Tide.Sim;

public sealed record ScheduledCommand(int Day, CommandEnvelope Envelope);

public sealed record ReplayDiff(
    int Day,
    Phase Phase,
    string System,
    string Target,
    string Expected,
    string Actual,
    string? UpstreamCommand);

public sealed record ReplayResult(
    bool Identical,
    int DaysVerified,
    DayReport[] Reports,
    ReplayDiff? FirstDifference);

/// <summary>
/// Deterministic command replay and first-difference pinpointing for A01/regression checks.
/// </summary>
public static class ReplayVerifier
{
    public static DayReport[] Replay(
        Scenario scenario,
        Plan initialPlan,
        IReadOnlyList<ScheduledCommand> commands,
        int? targetDay = null)
    {
        var session = new CampaignSession(scenario, initialPlan);
        return RunSession(session, commands, targetDay ?? scenario.Duration);
    }

    public static DayReport[] ReplayFromSnapshot(
        Scenario scenario,
        SessionSnapshot snapshot,
        IReadOnlyList<ScheduledCommand> commands,
        int? targetDay = null)
    {
        var session = CampaignSession.FromSessionSnapshot(scenario, snapshot);
        return RunSession(session, commands, targetDay ?? scenario.Duration);
    }

    public static ReplayResult VerifyAgainstBaseline(
        Scenario scenario,
        Plan initialPlan,
        IReadOnlyList<ScheduledCommand> commands,
        IReadOnlyList<DayReport> baseline)
    {
        int endDay = baseline.Count == 0 ? 0 : baseline[^1].Day;
        var replayed = Replay(scenario, initialPlan, commands, endDay);
        return CompareReports(baseline, replayed, commands);
    }

    public static ReplayResult VerifyFromSnapshot(
        Scenario scenario,
        SessionSnapshot snapshot,
        IReadOnlyList<ScheduledCommand> commands,
        IReadOnlyList<DayReport> baseline)
    {
        int endDay = baseline.Count == 0 ? snapshot.World.Day : baseline[^1].Day;
        var replayed = ReplayFromSnapshot(scenario, snapshot, commands, endDay);
        return CompareReports(baseline, replayed, commands);
    }

    public static ReplayResult CompareReports(
        IReadOnlyList<DayReport> expected,
        IReadOnlyList<DayReport> actual,
        IReadOnlyList<ScheduledCommand>? commands = null)
    {
        int count = Math.Min(expected.Count, actual.Count);
        for (int i = 0; i < count; i++)
        {
            var e = expected[i];
            var a = actual[i];
            var diff = CompareSingleDay(e, a, commands);
            if (diff != null)
                return new ReplayResult(false, i, actual.ToArray(), diff);
        }

        if (expected.Count != actual.Count)
        {
            return new ReplayResult(
                false,
                count,
                actual.ToArray(),
                new ReplayDiff(
                    count + 1,
                    Phase.Summary,
                    "日历",
                    "天数长度",
                    $"{expected.Count} 天",
                    $"{actual.Count} 天",
                    null));
        }

        return new ReplayResult(true, count, actual.ToArray(), null);
    }

    private static DayReport[] RunSession(
        CampaignSession session,
        IReadOnlyList<ScheduledCommand> commands,
        int targetDay)
    {
        var byDay = commands
            .GroupBy(c => c.Day)
            .ToDictionary(g => g.Key, g => g.ToList());

        var reports = new List<DayReport>();
        while (session.World.Day < targetDay && !session.World.Complete)
        {
            if (byDay.TryGetValue(session.World.Day, out var dayCmds))
            {
                foreach (var item in dayCmds)
                {
                    var receipt = session.Submit(item.Envelope, session.CurrentRevision);
                    if (receipt.Status == ReceiptStatus.Rejected)
                        throw new InvalidOperationException(
                            $"回放指令在第 {item.Day} 日被拒绝：{receipt.Reason} - {receipt.Message}");
                }
            }
            reports.Add(session.Step());
        }
        return reports.ToArray();
    }

    private static ReplayDiff? CompareSingleDay(
        DayReport e,
        DayReport a,
        IReadOnlyList<ScheduledCommand>? commands)
    {
        string? upstream = commands?
            .LastOrDefault(c => c.Day <= e.Day)
            ?.Envelope is { } env
            ? $"{env.Kind} ({env.RequestId.Issuer}#{env.RequestId.Sequence})"
            : null;

        if (e.Day != a.Day || e.Date != a.Date)
            return new(e.Day, Phase.Morning, "日历", "日期", $"{e.Day} ({e.Date})", $"{a.Day} ({a.Date})", upstream);

        foreach (var es in e.Stocks)
        {
            var asStock = a.Stocks.SingleOrDefault(s => s.Id == es.Id);
            if (asStock != es)
                return new(e.Day, Phase.Summary, "仓储", es.Id,
                    $"粮{es.Grain}/油{es.Fuel}/留{es.Held}/工{es.Goods}",
                    asStock == null ? "缺失" : $"粮{asStock.Grain}/油{asStock.Fuel}/留{asStock.Held}/工{asStock.Goods}",
                    upstream);
        }

        if (e.FuelGap != a.FuelGap || e.GrainGap != a.GrainGap || e.CivilGap != a.CivilGap)
            return new(e.Day, Phase.Consumption, "供需", "CN",
                $"油缺{e.FuelGap}/粮缺{e.GrainGap}/电缺{e.CivilGap}",
                $"油缺{a.FuelGap}/粮缺{a.GrainGap}/电缺{a.CivilGap}",
                upstream);

        if (e.Planted != a.Planted)
            return new(e.Day, Phase.Consumption, "农业", "AG-01", $"{e.Planted}", $"{a.Planted}", upstream);

        if (e.Trust != a.Trust || e.Crisis != a.Crisis)
            return new(e.Day, Phase.Orders, "外交", "CN",
                $"信任{e.Trust}/危机{e.Crisis}", $"信任{a.Trust}/危机{a.Crisis}", upstream);

        if (e.Satisfaction != a.Satisfaction)
            return new(e.Day, Phase.Summary, "民生", "CN", $"{e.Satisfaction:F2}", $"{a.Satisfaction:F2}", upstream);

        string ej = JsonSerializer.Serialize(e, Scenario.JsonOptions);
        string aj = JsonSerializer.Serialize(a, Scenario.JsonOptions);
        if (ej != aj)
        {
            int entryCount = Math.Min(e.Entries.Length, a.Entries.Length);
            for (int i = 0; i < entryCount; i++)
            {
                if (e.Entries[i] != a.Entries[i])
                    return new(e.Day, e.Entries[i].Phase, "流水", e.Entries[i].Site,
                        e.Entries[i].ToString(), a.Entries[i].ToString(), upstream);
            }
            return new(e.Day, Phase.Summary, "流水", "明细", $"{e.Entries.Length} 条", $"{a.Entries.Length} 条", upstream);
        }

        return null;
    }
}
