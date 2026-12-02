using System.ComponentModel.DataAnnotations;
using Ledger.Api.Domain.Enums;

namespace Ledger.Api.DTOs;

public sealed class CreateAccountRequest
{
    [Required]
    [StringLength(120, MinimumLength = 2)]
    public string OwnerName { get; set; } = string.Empty;

    [Required]
    [StringLength(32, MinimumLength = 4)]
    public string AccountNumber { get; set; } = string.Empty;

    [StringLength(3, MinimumLength = 3)]
    public string Currency { get; set; } = "BRL";
}

public sealed record AccountResponse(
    Guid Id,
    string OwnerName,
    string AccountNumber,
    string Currency,
    decimal Balance,
    int Version,
    DateTime CreatedAtUtc);

public sealed record BalanceResponse(
    Guid AccountId,
    string AccountNumber,
    string Currency,
    decimal Balance,
    DateTime CheckedAtUtc);

public sealed class DepositOrWithdrawRequest
{
    [Required]
    public Guid AccountId { get; set; }

    [Range(0.01, 1000000000, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [StringLength(250)]
    public string? Description { get; set; }

    [Required]
    [StringLength(128, MinimumLength = 4)]
    public string IdempotencyKey { get; set; } = string.Empty;
}

public sealed class TransferRequest
{
    [Required]
    public Guid SourceAccountId { get; set; }

    [Required]
    public Guid DestinationAccountId { get; set; }

    [Range(0.01, 1000000000, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [StringLength(250)]
    public string? Description { get; set; }

    [Required]
    [StringLength(128, MinimumLength = 4)]
    public string IdempotencyKey { get; set; } = string.Empty;
}

public sealed class ReverseTransactionRequest
{
    [StringLength(250)]
    public string? Reason { get; set; }

    [Required]
    [StringLength(128, MinimumLength = 4)]
    public string IdempotencyKey { get; set; } = string.Empty;
}

public sealed record TransactionResponse(
    Guid Id,
    TransactionType Type,
    decimal Amount,
    string? Description,
    Guid? SourceAccountId,
    Guid? DestinationAccountId,
    string IdempotencyKey,
    Guid? ReversedTransactionId,
    bool IsReversed,
    bool IsIdempotentReplay,
    DateTime CreatedAtUtc);

public sealed record LedgerEntryResponse(
    Guid EntryId,
    Guid TransactionId,
    TransactionType TransactionType,
    EntryDirection Direction,
    decimal Amount,
    decimal BalanceAfter,
    string? Description,
    DateTime CreatedAtUtc);

public sealed record PeriodStatementResponse(
    Guid AccountId,
    string AccountNumber,
    string OwnerName,
    DateTime FromUtc,
    DateTime ToUtc,
    decimal CurrentBalance,
    decimal TotalCredits,
    decimal TotalDebits,
    decimal NetChange,
    int EntryCount,
    IReadOnlyList<LedgerEntryResponse> Entries);
