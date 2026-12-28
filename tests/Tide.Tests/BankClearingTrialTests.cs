using Tide.Sim;

namespace Tide.Tests;

public sealed class BankClearingTrialTests
{
    [Theory]
    [InlineData(0, 0, 0, 15, 0, 100, 90, 10)]
    [InlineData(15, 0, 0, 0, 0, 100, 75, 10)]
    [InlineData(15, 18, 0, 0, 0, 82, 75, -8)]
    [InlineData(15, 18, 8, 0, 8, 82, 75, 0)]
    public void GoldenClearingStagesMatchGdd(int bridge, int losses, int injection,
        int pending, int reserves, int loans, int deposits, int equity)
    {
        var steps = BankClearingTrial.Run(bridge, losses, injection);
        Assert.Equal(10, steps.Opening.Capital);
        Assert.Equal(10, steps.Borrowed.Capital);
        Assert.Equal(10, steps.Settled.Capital);
        Assert.Equal(10 - losses, steps.Impaired.Capital);
        Assert.Equal(35, pending + steps.Paid);
        Assert.Equal(pending, steps.Result.PendingSettlement);
        Assert.Equal(new BankState(reserves, loans, deposits, bridge, equity), steps.Result.FinalState);
        Assert.Equal(equity < 0 ? 12 : 0, BankClearingTrial.DailyFiscalCost(steps.Result));
        if (equity == 0) Assert.Contains("无缓冲", steps.Result.Verdict);
    }

    [Theory]
    [InlineData(0, 0, 0, 20)]
    [InlineData(9, 18, 8, 29)]
    [InlineData(15, 18, 0, 35)]
    [InlineData(20, 100, 90, 35)]
    public void CounterpartiesRecordOnlyFundsActuallyMoved(int bridge, int loss, int injection, int paid)
    {
        var trial = BankClearingTrial.Run(bridge, loss, injection);
        var t = trial.Transfers;
        Assert.True(t.Balanced);
        Assert.Equal((paid, paid, -paid), (t.RecipientDeposits, t.RecipientReserves, t.PayerDeposits));
        Assert.Equal((bridge, -bridge, injection, -injection),
            (t.LenderClaim, t.LenderReserves, t.InvestorContribution, t.InvestorReserves));
        Assert.Equal(35, t.RecipientDeposits + trial.Result.PendingSettlement);
        Assert.Equal(110, trial.Result.FinalState.Deposits + t.RecipientDeposits);
        Assert.False((t with { RecipientDeposits = paid + 1 }).Balanced);
    }

    [Fact]
    public void ReviewKeepsOnlyTheRequestedBorrowingAndRespectsUpdatedLosses()
    {
        var baseline = new GovernanceDirective();
        var live = baseline with { BankWriteoff = 24, BankBridge = 9, BankRecap = 10 };
        var reduced = GovernanceDraft.Rebase(baseline, baseline with { BankBridge = 0 }, live, true);
        Assert.Equal(live with { BankBridge = 0 }, reduced);
        Assert.Equal(live, GovernanceDraft.Rebase(baseline, baseline, live, false));
    }

    [Fact]
    public void InjectionAfterSettlementDoesNotRetryUnpaidTransfers()
    {
        var s = BankClearingTrial.Run(0, 18, 8);
        Assert.Equal(15, s.Result.PendingSettlement);
        Assert.Equal(90, s.Result.FinalState.Deposits);
        Assert.Equal(8, s.Result.FinalState.Reserve);
        Assert.Equal(0, s.Result.FinalState.Capital);
        Assert.Equal(0, s.Result.FinalState.Debt);
        Assert.Equal(0, BankClearingTrial.DailyFiscalCost(s.Result));
    }

    [Fact]
    public void InvalidInputsCannotCreateMoneyOrExcessiveWriteoffs()
    {
        Assert.Throws<ArgumentException>(() => BankClearingTrial.Run(-1, 0, 0));
        Assert.Throws<ArgumentException>(() => BankClearingTrial.Run(0, 101, 0));
        Assert.Throws<ArgumentException>(() => BankClearingTrial.Run(0, 0, -1));
        Assert.Throws<ArgumentException>(() => BankClearingTrial.Run(int.MaxValue, 0, 0));
    }
}
