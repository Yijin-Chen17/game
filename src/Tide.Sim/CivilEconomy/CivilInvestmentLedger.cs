namespace Tide.Sim;

/// <summary>Actual cost paid before the first close, then changes from daily settlements only.</summary>
public sealed record CivilInvestmentLine(int Before, int AfterOrder, GovernanceStock Flow)
{
    public int Cost => Before - AfterOrder;
    public bool Reconciles => Cost >= 0 && Flow.Reconciles(AfterOrder);
}

public sealed record CivilInvestmentLedger(CivilInvestmentLine Fuel, CivilInvestmentLine Goods,
    CivilInvestmentLine Grain, CivilInvestmentLine Control, CivilInvestmentLine Treasury)
{
    public CivilInvestmentLine At(int index) => index switch
    {
        0 => Fuel, 1 => Goods, 2 => Grain, 3 => Control, 4 => Treasury,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    public CivilInvestmentLine[] Lines => [Fuel, Goods, Grain, Control, Treasury];

    // Consume each new day immediately: the 120-day trial exceeds the rolling ledger window.
    internal static CivilInvestmentLedger Append(GrandCampaignState origin, GrandCampaignState ordered,
        GrandCampaignState state, CivilInvestmentLedger? previous)
    {
        var point = state.RecentCivilLedger?.LastOrDefault();
        if (point == null || point.Day != state.Day || point.Date != state.Date)
            throw new InvalidOperationException("投资预演缺少当日实账。");
        var lines = CivilLedgerDay.Read(point).Lines;
        CivilInvestmentLine Read(int i, int before, int opening, int closing, CivilInvestmentLine? prior)
        {
            var flow = GovernanceStock.Add(lines[i], state.Date, prior?.Flow);
            var entry = new CivilInvestmentLine(before, opening, flow);
            if (flow.Closing != closing || !entry.Reconciles)
                throw new InvalidOperationException($"投资预演第 {state.Day} 日{flow.Name}扣款与实账不符。");
            return entry;
        }
        return new(Read(0, origin.Fuel, ordered.Fuel, state.Fuel, previous?.Fuel),
            Read(1, origin.Goods, ordered.Goods, state.Goods, previous?.Goods),
            Read(2, origin.Grain, ordered.Grain, state.Grain, previous?.Grain),
            Read(3, origin.ControlUnits, ordered.ControlUnits, state.ControlUnits, previous?.Control),
            Read(4, origin.Treasury, ordered.Treasury, state.Treasury, previous?.Treasury));
    }
}

public sealed record CivilInvestmentDay(DateOnly Date, CivilInvestmentLedger A, CivilInvestmentLedger B)
{
    public int Difference(int index) => B.At(index).Flow.Closing - A.At(index).Flow.Closing;
}

public readonly record struct InvestmentTurningPoints(int OpeningGap, DateOnly? FirstTie, DateOnly? FirstReversal)
{
    public static InvestmentTurningPoints Read(IReadOnlyList<CivilInvestmentDay> days, int index)
    {
        if (days.Count == 0) return default;
        int gap = days[0].B.At(index).AfterOrder - days[0].A.At(index).AfterOrder;
        int direction = Math.Sign(gap);
        DateOnly? tie = null, reversal = null;
        foreach (var d in days)
        {
            int sign = Math.Sign(d.Difference(index));
            if (direction == 0) direction = sign;
            else if (sign == 0) tie ??= d.Date;
            else if (sign != direction) reversal ??= d.Date;
        }
        return new(gap, tie, reversal);
    }
}
