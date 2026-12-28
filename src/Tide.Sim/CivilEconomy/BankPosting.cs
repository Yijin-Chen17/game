namespace Tide.Sim;

/// <summary>Immutable R2 result of one signed bank-policy trial, keyed by its
/// existing command receipt. A desk inquiry reads the posting, never resubmits.</summary>
public sealed record BankPosting(int Day, int Requested, int Paid, int Pending,
    int DepositBefore, int DepositAfter, int RecipientCredit, int Debt, int Capital)
{
    public static BankPosting? FromChange(int day, GovernanceDirective prior, GovernanceDirective next)
    {
        if (prior.BankBridge == next.BankBridge && prior.BankWriteoff == next.BankWriteoff &&
            prior.BankRecap == next.BankRecap) return null;
        var trial = BankClearingTrial.Run(next.BankBridge, next.BankWriteoff, next.BankRecap);
        var final = trial.Result.FinalState;
        return new(day, BankClearingTrial.PaymentRequest, trial.Paid, trial.Result.PendingSettlement,
            trial.Opening.Deposits, final.Deposits, trial.Transfers.RecipientDeposits, final.Debt, final.Capital);
    }
}
