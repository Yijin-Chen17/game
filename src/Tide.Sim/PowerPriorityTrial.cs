namespace Tide.Sim;

/// <summary>One actual step of each policy from the same draft. The stress input is
/// confined to the private clone and never becomes part of a submitted order.</summary>
public sealed record PowerOutcome(int Supply, int Civil, int Refining, int Rail, int Goods,
    int FactoryPercent, int FuelDemand, int FuelGap, int Margin)
{
    public int Unused => Supply - Civil - Refining - Rail - Goods;
}

public sealed record PowerPriorityTrial(int Day, bool FactoryFirst, PowerOutcome Rail, PowerOutcome Factory,
    PowerOutcome LimitedRail, PowerOutcome LimitedFactory)
{
    internal static PowerPriorityTrial Run(CampaignSession draft, CancellationToken token)
    {
        var snapshot = draft.CaptureSessionSnapshot();
        var rules = draft.Scenario.Rules;
        PowerOutcome RunOne(bool factory, int? power)
        {
            token.ThrowIfCancellationRequested();
            var run = CampaignSession.FromSessionSnapshot(draft.Scenario, snapshot);
            var policy = run.ActivePolicy with { FactoryFirst = factory, Power = power };
            var command = CommandEnvelope.Policy(run.NextRequestId("grid-preview"), policy);
            var receipt = run.Submit(command, run.CurrentRevision);
            if (receipt.Status == ReceiptStatus.Rejected) throw new InvalidOperationException(receipt.Message);
            var r = run.Step();
            return new(run.World.LastPowerSupply, rules.CivilPower - r.CivilGap, r.FuelOutput,
                r.Electric ? rules.RailPower : 0, r.GoodsOutput, 100 * r.GoodsOutput / rules.Manufacturing,
                r.FuelDemand, r.FuelGap, r.PowerMargin);
        }

        int? actual = draft.ActivePolicy.Power;
        var rail = RunOne(false, actual);
        var factory = RunOne(true, actual);
        return new(draft.World.Day + 1, draft.ActivePolicy.FactoryFirst, rail, factory,
            actual == 160 ? rail : RunOne(false, 160), actual == 160 ? factory : RunOne(true, 160));
    }
}
