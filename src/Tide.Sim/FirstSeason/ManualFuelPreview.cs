namespace Tide.Sim;

/// <summary>First-season port-to-farm order. Compare against the signed plan only.
/// Reading or abandoning a quote consumes no request id and reserves no stock.</summary>
public sealed class ManualFuelPreview
{
    public const int Quantity = 500;
    private readonly CampaignSession source;
    private readonly CommandEnvelope command;
    public string Code { get; }
    public int Free { get; }
    public ForecastComparison Forecast { get; }
    public int Sent { get; }
    public int? FirstDeparture { get; }
    public int? FirstUsable { get; }
    public int Received { get; }
    public int Late { get; }
    public int OriginalGap { get; }
    public int ProposedGap { get; }
    public int? OriginalFirstGap => Forecast.BaselineSchedule!.FirstTrafficGap?.Day;
    public int? ProposedFirstGap => Forecast.DraftSchedule!.FirstTrafficGap?.Day;
    public bool Risk => ProposedGap > OriginalGap || ProposedFirstGap < (OriginalFirstGap ?? int.MaxValue)
        || Forecast.Draft.Planted < Forecast.Baseline.Planted || Late > 0 || Received < Quantity;

    public ManualFuelPreview(CampaignSession s)
    {
        source = s;
        Code = s.NextManualFreightCode();
        var stock = s.World.Stocks.Single(x => x.Id == "S");
        Free = stock.Fuel - stock.Held;
        command = CommandEnvelope.Freight(new(s.BranchId, "preview", 1), Code, "S", "A", Cargo.Fuel, Quantity, priority: 2);
        Forecast = ForecastEngine.Compare(s, new(0, s.Scenario.Duration - s.World.Day, [command], "手动燃油增发"));
        var trains = Forecast.DraftSchedule!.Trains.Where(t => t.Order == Code).ToArray();
        Sent = trains.Where(t => t.From == "S").Sum(t => t.Amount);
        FirstDeparture = trains.Min(t => (int?)t.DepartedDay);
        var final = trains.Where(t => t.To == "A" && !t.IsTransferLeg).ToArray();
        Received = final.Sum(t => t.Amount - t.Pending);
        Late = final.Sum(t => t.LateAmount);
        FirstUsable = final.Where(t => t.Unloads.Length > 0).Min(t => (int?)t.AvailableDay);
        OriginalGap = Forecast.Baseline.TotalFuelGap - s.World.TotalFuelGap;
        ProposedGap = Forecast.Draft.TotalFuelGap - s.World.TotalFuelGap;
    }

    public CommandReceipt? Confirm(CampaignSession current)
    {
        if (!ReferenceEquals(source, current) || !Forecast.MatchesCurrent(current) || !Forecast.AllDraftCommandsAccepted)
            return null;
        return current.Submit(command with { RequestId = current.NextRequestId() }, Forecast.BaseRevision);
    }
}
