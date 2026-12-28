namespace Tide.Sim;

public sealed record HarvestFuelBasis(int SowDay, int Demand, int? Fuel, bool Settled)
{
    // Governance does not dispatch trains. Project the existing logistics orders to the
    // exact sow-day debit, including any congestion. Never substitute a full delivery.
    public static HarvestFuelBasis Read(CampaignSession session, WorldAtlas atlas)
    {
        var rules = session.Scenario.Rules;
        if (session.World.Day >= rules.SowDay)
            return new(rules.SowDay, rules.FarmDemand, session.World.Planted, true);
        if (session.InContinuation || rules.SowDay > session.Scenario.Duration)
            return new(rules.SowDay, rules.FarmDemand, null, false);
        var fork = session.CloneIsolated();
        fork.AttachWorldAtlas(atlas);
        fork.StepTo(rules.SowDay);
        return new(rules.SowDay, rules.FarmDemand, fork.World.Planted, false);
    }

    public HarvestResult Evaluate(GovernanceDirective directive) =>
        IndustrySocietyEngine.SimulateHarvestProcessing(directive.BeanPlots,
            Fuel ?? throw new InvalidOperationException("无可用的播种日记录。"),
            directive.PressCapacity, directive.GrainFirst);
}
