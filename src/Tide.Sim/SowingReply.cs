namespace Tide.Sim;

/// <summary>Compare a telegram reply at the decision boundary. Do not answer later
/// events on the player's behalf. Values assume the chosen policy remains in force.</summary>
public sealed record SowingReply(int Reserved, int OpposingGrain, int Planted, int Percent, int Gap,
    int? FirstGap, int SameDayGap, int LateByClose, decimal Penalty)
{
    public static SowingReply Evaluate(CampaignSession s, CommandEnvelope choice)
    {
        var r = s.Scenario.Rules;
        if (choice.Kind != CommandKind.SetSowing || s.World.Day + 1 != r.ReserveDay || s.IsEventResolved(r.ReserveDay))
            throw new InvalidOperationException("春耕发车回复已过期。");
        var trial = s.CloneIsolated();
        var receipt = trial.Submit(choice with { RequestId = trial.NextRequestId("event") }, trial.CurrentRevision);
        if (receipt.Status != ReceiptStatus.Accepted) throw new ArgumentException(receipt.Message, nameof(choice));
        int? first = null;
        int today = 0;
        while (trial.World.Day < r.SowDay)
        {
            var day = trial.Step();
            if (day.Day == r.ReserveDay) today = day.FuelGap;
            if (day.FuelGap > 0) first ??= day.Day;
        }
        var world = trial.World;
        var trace = world.Sowing!;
        return new(trace.Reserved, trace.OpposingGrain, world.Planted, 100 * world.Planted / r.FarmDemand,
            world.TotalFuelGap - s.World.TotalFuelGap, first, today, trace.Late, r.SowingPenalty(world.Planted));
    }

    public string Summary => $"实锁 {Reserved:N0} · 当日反向粮 {OpposingGrain:N0} · 当日交通缺油 {SameDayGap:N0} · 春耕 {Percent}%";
    public string Preview(int sowDay)
    {
        string gap = FirstGap is int first ? $"交通首缺 D{first}，合计 {Gap:N0}" : "交通无缺油";
        return $"至 D{sowDay} · {gap} · 播种 {Planted:N0} 份 · 春耕扣分 {Penalty:F2} · 晚卸 {LateByClose:N0}";
    }
}
