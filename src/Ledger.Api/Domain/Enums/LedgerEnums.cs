namespace Ledger.Api.Domain.Enums;

public enum TransactionType
{
    Deposit = 0,
    Withdrawal = 1,
    Transfer = 2,
    Reversal = 3
}

public enum EntryDirection
{
    Credit = 0,
    Debit = 1
}
