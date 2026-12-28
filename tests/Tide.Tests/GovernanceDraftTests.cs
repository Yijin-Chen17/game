using Tide.Sim;

namespace Tide.Tests;

public sealed class GovernanceDraftTests
{
    [Fact]
    public void RebaseKeepsOnlyEditedFieldsAndPreservesNewScenarioInputs()
    {
        var before = new GovernanceDirective();
        var draft = before with { City = before.EffectiveCity with { PurchaseAid = false }, PressCapacity = 12 };
        var live = before with
        {
            SupplyPresetId = "on_demand", BankBridge = 9, BankWriteoff = 11, BankRecap = 6,
            City = before.EffectiveCity with { RailDay = 29, Capacity = 75, Budget = 12000, JobRetraining = false }
        };
        Assert.Equal(live with { City = live.EffectiveCity with { PurchaseAid = false }, PressCapacity = 12 },
            GovernanceDraft.Rebase(before, draft, live, false));
    }

    [Fact]
    public void CrossingSowDayExpiresOnlyFieldAndMachineChanges()
    {
        var before = new GovernanceDirective();
        var draft = before with { BeanPlots = 30, GrainFirst = false, PressCapacity = 12, BankRecap = 0 };
        Assert.Equal(draft, GovernanceDraft.Rebase(before, draft, before, false));
        Assert.Equal(before with { PressCapacity = 12, BankRecap = 0 },
            GovernanceDraft.Rebase(before, draft, before, true));
    }

    [Fact]
    public void ReviewSeparatesAppliedInputsFromOutstandingChanges()
    {
        var before = new GovernanceDirective();
        var requested = before with { BankBridge = 0, BankRecap = 0, BeanPlots = 40 };
        var live = before with
        {
            City = before.EffectiveCity with { RailDay = 29, ShockDay = 9, Capacity = 75 },
            BankWriteoff = 12, BankBridge = 0
        };
        var rebased = GovernanceDraft.Rebase(before, requested, live, true);
        Assert.Equal(new[] { "停工日 8→9", "通车日 22→29", "配送上限 86→75", "核销 18→12", "短借 15→0" },
            GovernanceDraft.DescribeChanges(before, live));
        Assert.Equal(new[] { "出资 8→0" }, GovernanceDraft.DescribeChanges(live, rebased));
        Assert.Empty(GovernanceDraft.DescribeChanges(before, before with { City = before.EffectiveCity }));
    }

    [Fact]
    public void ImplicitDefaultsDoNotProduceSpuriousChanges()
    {
        var live = new GovernanceDirective();
        var explicitDefaults = live with { City = live.EffectiveCity };
        Assert.Equal(live, GovernanceDraft.Rebase(explicitDefaults, explicitDefaults, live, false));
        Assert.Equal(explicitDefaults, GovernanceDraft.Rebase(live, live, explicitDefaults, false));
    }
}
