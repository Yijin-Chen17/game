namespace Tide.Sim;

/// <summary>GDD 07 R2. Every column in the trial represents the same payer bank.
/// Unpaid transfers stay in deposits. A later capital injection does not pay them a second time.</summary>
public sealed record BankClearingTrial(BankState Opening, BankState Borrowed, BankState Settled,
    BankState Impaired, BankClearingResult Result)
{
    public const int PaymentRequest = 35;

    // Mirror only this round of R2. No starting balances are assumed at the
    // other institutions. Borrowing and equity are transfers, never public revenue.
    public BankTransferLedger Transfers => new(
        Result.FinalState.Reserve - Opening.Reserve, Result.FinalState.Deposits - Opening.Deposits,
        Result.FinalState.Debt, Paid, Paid,
        Opening.Reserve - Borrowed.Reserve, Borrowed.Debt,
        Impaired.Reserve - Result.FinalState.Reserve, Result.FinalState.Capital - Impaired.Capital);
    public int Paid => PaymentRequest - Result.PendingSettlement;

    public static int DailyFiscalCost(BankClearingResult result) => result.FinalState.Capital < 0 ? 12 : 0;

    public static bool Valid(int bridge, int writeoff, int recap) =>
        bridge >= 0 && writeoff is >= 0 and <= 100 && recap >= 0 && (long)bridge + recap + 20 <= int.MaxValue;

    public static BankClearingTrial Run(int bridge, int writeoff, int recap)
    {
        if (!Valid(bridge, writeoff, recap))
            throw new ArgumentException("借入和注资须为非负数，核销不可超过贷款本金。");
        static BankState State(int reserve, int loans, int deposits, int debt) =>
            new(reserve, loans, deposits, debt, checked((int)((long)reserve + loans - deposits - debt)));
        var opening = State(20, 100, 110, 0);
        var borrowed = State(opening.Reserve + bridge, opening.Loans, opening.Deposits, bridge);
        int paid = Math.Min(PaymentRequest, borrowed.Reserve);
        var settled = State(borrowed.Reserve - paid, borrowed.Loans, borrowed.Deposits - paid, borrowed.Debt);
        var impaired = State(settled.Reserve, settled.Loans - writeoff, settled.Deposits, settled.Debt);
        var final = State(impaired.Reserve + recap, impaired.Loans, impaired.Deposits, impaired.Debt);
        int pending = PaymentRequest - paid;
        string liquidity = pending > 0 ? $"待付 {pending} 仍计存款" : "付款已结清";
        string capital = final.Capital switch
        {
            < 0 => $"资本缺口 {-final.Capital}",
            0 => "资本为零，无缓冲",
            _ => $"资本余量 {final.Capital}"
        };
        return new(opening, borrowed, settled, impaired,
            new(pending, final, $"{liquidity} · {capital} · 借入未偿 {final.Debt}"));
    }
}

public sealed record BankTransferLedger(int PayerReserves, int PayerDeposits, int PayerDebt,
    int RecipientReserves, int RecipientDeposits, int LenderReserves, int LenderClaim,
    int InvestorReserves, int InvestorContribution)
{
    public bool Balanced => (long)PayerReserves + RecipientReserves + LenderReserves + InvestorReserves == 0
        && PayerDeposits + RecipientDeposits == 0 && RecipientReserves == RecipientDeposits
        && PayerDebt == LenderClaim && LenderReserves == -LenderClaim && InvestorReserves == -InvestorContribution;
}
