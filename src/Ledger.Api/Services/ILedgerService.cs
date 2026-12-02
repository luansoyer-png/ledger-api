using Ledger.Api.DTOs;

namespace Ledger.Api.Services;

public interface ILedgerService
{
    Task<AccountResponse> CreateAccountAsync(CreateAccountRequest request, CancellationToken ct = default);
    Task<AccountResponse> GetAccountAsync(Guid accountId, CancellationToken ct = default);
    Task<BalanceResponse> GetBalanceAsync(Guid accountId, CancellationToken ct = default);
    Task<TransactionResponse> DepositAsync(DepositOrWithdrawRequest request, CancellationToken ct = default);
    Task<TransactionResponse> WithdrawAsync(DepositOrWithdrawRequest request, CancellationToken ct = default);
    Task<TransactionResponse> TransferAsync(TransferRequest request, CancellationToken ct = default);
    Task<TransactionResponse> ReverseAsync(Guid transactionId, ReverseTransactionRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<LedgerEntryResponse>> GetHistoryAsync(Guid accountId, CancellationToken ct = default);
    Task<PeriodStatementResponse> GetStatementAsync(Guid accountId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
}
