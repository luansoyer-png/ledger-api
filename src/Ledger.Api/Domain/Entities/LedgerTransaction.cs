using Ledger.Api.Domain.Enums;

namespace Ledger.Api.Domain.Entities;

public class LedgerTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TransactionType Type { get; set; }
    public decimal Amount { get; set; }
    public string? Description { get; set; }
    public Guid? SourceAccountId { get; set; }
    public Guid? DestinationAccountId { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public Guid? ReversedTransactionId { get; set; }
    public bool IsReversed { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<LedgerEntry> Entries { get; set; } = new List<LedgerEntry>();
}

public class LedgerEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TransactionId { get; set; }
    public LedgerTransaction? Transaction { get; set; }

    public Guid AccountId { get; set; }
    public Account? Account { get; set; }

    public EntryDirection Direction { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
