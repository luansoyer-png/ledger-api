using System.Data;
using Ledger.Api.Data;
using Ledger.Api.Domain.Entities;
using Ledger.Api.Domain.Enums;
using Ledger.Api.DTOs;
using Ledger.Api.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Api.Services;

public class LedgerService : ILedgerService
{
    private readonly LedgerDbContext _db;

    public LedgerService(LedgerDbContext db)
    {
        _db = db;
    }

    public async Task<AccountResponse> CreateAccountAsync(CreateAccountRequest request, CancellationToken ct = default)
    {
        var normalizedNumber = request.AccountNumber.Trim().ToUpperInvariant();
        var exists = await _db.Accounts.AsNoTracking().AnyAsync(a => a.AccountNumber == normalizedNumber, ct);
        if (exists)
            throw new ConflictException($"Account number '{normalizedNumber}' already exists.");

        var now = DateTime.UtcNow;
        var account = new Account
        {
            OwnerName = request.OwnerName.Trim(),
            AccountNumber = normalizedNumber,
            Currency = request.Currency.Trim().ToUpperInvariant(),
            Balance = 0m,
            Version = 1,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        await _db.Accounts.AddAsync(account, ct);
        await _db.SaveChangesAsync(ct);

        return MapAccount(account);
    }

    public async Task<AccountResponse> GetAccountAsync(Guid accountId, CancellationToken ct = default)
    {
        var account = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId, ct)
            ?? throw new NotFoundException($"Account '{accountId}' was not found.");

        return MapAccount(account);
    }

    public async Task<BalanceResponse> GetBalanceAsync(Guid accountId, CancellationToken ct = default)
    {
        var account = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId, ct)
            ?? throw new NotFoundException($"Account '{accountId}' was not found.");

        return new BalanceResponse(account.Id, account.AccountNumber, account.Currency, account.Balance, DateTime.UtcNow);
    }

    public async Task<TransactionResponse> DepositAsync(DepositOrWithdrawRequest request, CancellationToken ct = default)
    {
        var key = request.IdempotencyKey.Trim();
        var existing = await _db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.IdempotencyKey == key, ct);
        if (existing is not null)
            return MapTransaction(existing, isReplay: true);

        await using var dbTx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var account = await _db.Accounts.FirstOrDefaultAsync(a => a.Id == request.AccountId, ct)
                ?? throw new NotFoundException($"Account '{request.AccountId}' was not found.");

            var amount = Math.Round(request.Amount, 2, MidpointRounding.ToEven);
            account.Credit(amount);

            var now = DateTime.UtcNow;
            var tx = new LedgerTransaction
            {
                Type = TransactionType.Deposit,
                Amount = amount,
                Description = string.IsNullOrWhiteSpace(request.Description) ? "Deposit" : request.Description.Trim(),
                DestinationAccountId = account.Id,
                IdempotencyKey = key,
                CreatedAtUtc = now
            };

            var entry = new LedgerEntry
            {
                TransactionId = tx.Id,
                AccountId = account.Id,
                Direction = EntryDirection.Credit,
                Amount = amount,
                BalanceAfter = account.Balance,
                CreatedAtUtc = now
            };

            await _db.Transactions.AddAsync(tx, ct);
            await _db.Entries.AddAsync(entry, ct);
            await _db.SaveChangesAsync(ct);
            await dbTx.CommitAsync(ct);

            return MapTransaction(tx, isReplay: false);
        }
        catch (DbUpdateConcurrencyException)
        {
            await dbTx.RollbackAsync(ct);
            throw new ConflictException("Concurrent balance modification detected. Please retry with the same IdempotencyKey.");
        }
    }

    public async Task<TransactionResponse> WithdrawAsync(DepositOrWithdrawRequest request, CancellationToken ct = default)
    {
        var key = request.IdempotencyKey.Trim();
        var existing = await _db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.IdempotencyKey == key, ct);
        if (existing is not null)
            return MapTransaction(existing, isReplay: true);

        await using var dbTx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var account = await _db.Accounts.FirstOrDefaultAsync(a => a.Id == request.AccountId, ct)
                ?? throw new NotFoundException($"Account '{request.AccountId}' was not found.");

            var amount = Math.Round(request.Amount, 2, MidpointRounding.ToEven);
            if (account.Balance < amount)
                throw new InsufficientBalanceException(
                    $"Insufficient balance on account '{account.AccountNumber}'. Available: {account.Balance:F2}, requested: {amount:F2}.");

            account.Debit(amount);

            var now = DateTime.UtcNow;
            var tx = new LedgerTransaction
            {
                Type = TransactionType.Withdrawal,
                Amount = amount,
                Description = string.IsNullOrWhiteSpace(request.Description) ? "Withdrawal" : request.Description.Trim(),
                SourceAccountId = account.Id,
                IdempotencyKey = key,
                CreatedAtUtc = now
            };

            var entry = new LedgerEntry
            {
                TransactionId = tx.Id,
                AccountId = account.Id,
                Direction = EntryDirection.Debit,
                Amount = amount,
                BalanceAfter = account.Balance,
                CreatedAtUtc = now
            };

            await _db.Transactions.AddAsync(tx, ct);
            await _db.Entries.AddAsync(entry, ct);
            await _db.SaveChangesAsync(ct);
            await dbTx.CommitAsync(ct);

            return MapTransaction(tx, isReplay: false);
        }
        catch (DbUpdateConcurrencyException)
        {
            await dbTx.RollbackAsync(ct);
            throw new ConflictException("Concurrent balance modification detected. Please retry with the same IdempotencyKey.");
        }
    }

    public async Task<TransactionResponse> TransferAsync(TransferRequest request, CancellationToken ct = default)
    {
        if (request.SourceAccountId == request.DestinationAccountId)
            throw new LedgerException("Source and destination accounts must be different.");

        var key = request.IdempotencyKey.Trim();
        var existing = await _db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.IdempotencyKey == key, ct);
        if (existing is not null)
            return MapTransaction(existing, isReplay: true);

        await using var dbTx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            // Deterministic ordering by Account ID reduces deadlock risk under concurrent transfers
            var ids = new[] { request.SourceAccountId, request.DestinationAccountId }.OrderBy(x => x).ToArray();
            var accounts = await _db.Accounts
                .Where(a => ids.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, ct);

            if (!accounts.TryGetValue(request.SourceAccountId, out var source))
                throw new NotFoundException($"Source account '{request.SourceAccountId}' was not found.");

            if (!accounts.TryGetValue(request.DestinationAccountId, out var destination))
                throw new NotFoundException($"Destination account '{request.DestinationAccountId}' was not found.");

            if (!string.Equals(source.Currency, destination.Currency, StringComparison.OrdinalIgnoreCase))
                throw new LedgerException($"Currency mismatch between accounts ({source.Currency} vs {destination.Currency}).");

            var amount = Math.Round(request.Amount, 2, MidpointRounding.ToEven);
            if (source.Balance < amount)
                throw new InsufficientBalanceException(
                    $"Insufficient balance on source account '{source.AccountNumber}'. Available: {source.Balance:F2}, requested: {amount:F2}.");

            source.Debit(amount);
            destination.Credit(amount);

            var now = DateTime.UtcNow;
            var tx = new LedgerTransaction
            {
                Type = TransactionType.Transfer,
                Amount = amount,
                Description = string.IsNullOrWhiteSpace(request.Description) ? "Transfer" : request.Description.Trim(),
                SourceAccountId = source.Id,
                DestinationAccountId = destination.Id,
                IdempotencyKey = key,
                CreatedAtUtc = now
            };

            var debitEntry = new LedgerEntry
            {
                TransactionId = tx.Id,
                AccountId = source.Id,
                Direction = EntryDirection.Debit,
                Amount = amount,
                BalanceAfter = source.Balance,
                CreatedAtUtc = now
            };

            var creditEntry = new LedgerEntry
            {
                TransactionId = tx.Id,
                AccountId = destination.Id,
                Direction = EntryDirection.Credit,
                Amount = amount,
                BalanceAfter = destination.Balance,
                CreatedAtUtc = now
            };

            await _db.Transactions.AddAsync(tx, ct);
            await _db.Entries.AddRangeAsync(debitEntry, creditEntry);
            await _db.SaveChangesAsync(ct);
            await dbTx.CommitAsync(ct);

            return MapTransaction(tx, isReplay: false);
        }
        catch (DbUpdateConcurrencyException)
        {
            await dbTx.RollbackAsync(ct);
            throw new ConflictException("Concurrent balance modification detected during transfer. Please retry.");
        }
    }

    public async Task<TransactionResponse> ReverseAsync(Guid transactionId, ReverseTransactionRequest request, CancellationToken ct = default)
    {
        var key = request.IdempotencyKey.Trim();
        var existing = await _db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.IdempotencyKey == key, ct);
        if (existing is not null)
            return MapTransaction(existing, isReplay: true);

        await using var dbTx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var original = await _db.Transactions
                .Include(t => t.Entries)
                .FirstOrDefaultAsync(t => t.Id == transactionId, ct)
                ?? throw new NotFoundException($"Transaction '{transactionId}' was not found.");

            if (original.Type == TransactionType.Reversal)
                throw new LedgerException("A reversal transaction cannot be reversed.");

            if (original.IsReversed)
                throw new ConflictException($"Transaction '{transactionId}' has already been reversed.");

            var now = DateTime.UtcNow;
            var reversalTx = new LedgerTransaction
            {
                Type = TransactionType.Reversal,
                Amount = original.Amount,
                Description = string.IsNullOrWhiteSpace(request.Reason)
                    ? $"Reversal of transaction {original.Id}"
                    : $"Reversal: {request.Reason.Trim()}",
                SourceAccountId = original.DestinationAccountId,
                DestinationAccountId = original.SourceAccountId,
                IdempotencyKey = key,
                ReversedTransactionId = original.Id,
                CreatedAtUtc = now
            };

            var accountIds = original.Entries.Select(e => e.AccountId).Distinct().OrderBy(id => id).ToList();
            var accounts = await _db.Accounts
                .Where(a => accountIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, ct);

            var inverseEntries = new List<LedgerEntry>();
            foreach (var originalEntry in original.Entries)
            {
                var account = accounts[originalEntry.AccountId];
                if (originalEntry.Direction == EntryDirection.Credit)
                {
                    if (account.Balance < originalEntry.Amount)
                        throw new InsufficientBalanceException(
                            $"Cannot reverse transaction: account '{account.AccountNumber}' has insufficient balance.");

                    account.Debit(originalEntry.Amount);
                    inverseEntries.Add(new LedgerEntry
                    {
                        TransactionId = reversalTx.Id,
                        AccountId = account.Id,
                        Direction = EntryDirection.Debit,
                        Amount = originalEntry.Amount,
                        BalanceAfter = account.Balance,
                        CreatedAtUtc = now
                    });
                }
                else
                {
                    account.Credit(originalEntry.Amount);
                    inverseEntries.Add(new LedgerEntry
                    {
                        TransactionId = reversalTx.Id,
                        AccountId = account.Id,
                        Direction = EntryDirection.Credit,
                        Amount = originalEntry.Amount,
                        BalanceAfter = account.Balance,
                        CreatedAtUtc = now
                    });
                }
            }

            original.IsReversed = true;

            await _db.Transactions.AddAsync(reversalTx, ct);
            await _db.Entries.AddRangeAsync(inverseEntries, ct);
            await _db.SaveChangesAsync(ct);
            await dbTx.CommitAsync(ct);

            return MapTransaction(reversalTx, isReplay: false);
        }
        catch (DbUpdateConcurrencyException)
        {
            await dbTx.RollbackAsync(ct);
            throw new ConflictException("Concurrent modification detected during reversal. Please retry.");
        }
    }

    public async Task<IReadOnlyList<LedgerEntryResponse>> GetHistoryAsync(Guid accountId, CancellationToken ct = default)
    {
        var exists = await _db.Accounts.AsNoTracking().AnyAsync(a => a.Id == accountId, ct);
        if (!exists)
            throw new NotFoundException($"Account '{accountId}' was not found.");

        var rows = await (
            from entry in _db.Entries.AsNoTracking()
            join tx in _db.Transactions.AsNoTracking() on entry.TransactionId equals tx.Id
            where entry.AccountId == accountId
            orderby entry.CreatedAtUtc descending
            select new
            {
                entry.Id,
                entry.TransactionId,
                tx.Type,
                entry.Direction,
                entry.Amount,
                entry.BalanceAfter,
                tx.Description,
                entry.CreatedAtUtc
            }).ToListAsync(ct);

        return rows
            .Select(r => new LedgerEntryResponse(
                r.Id, r.TransactionId, r.Type, r.Direction, r.Amount, r.BalanceAfter, r.Description, r.CreatedAtUtc))
            .ToList();
    }

    public async Task<PeriodStatementResponse> GetStatementAsync(
        Guid accountId,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct = default)
    {
        if (fromUtc > toUtc)
            throw new LedgerException("'fromUtc' must be earlier than or equal to 'toUtc'.");

        var account = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId, ct)
            ?? throw new NotFoundException($"Account '{accountId}' was not found.");

        var rows = await (
            from entry in _db.Entries.AsNoTracking()
            join tx in _db.Transactions.AsNoTracking() on entry.TransactionId equals tx.Id
            where entry.AccountId == accountId
                  && entry.CreatedAtUtc >= fromUtc
                  && entry.CreatedAtUtc <= toUtc
            orderby entry.CreatedAtUtc ascending
            select new
            {
                entry.Id,
                entry.TransactionId,
                tx.Type,
                entry.Direction,
                entry.Amount,
                entry.BalanceAfter,
                tx.Description,
                entry.CreatedAtUtc
            }).ToListAsync(ct);

        var entries = rows
            .Select(r => new LedgerEntryResponse(
                r.Id, r.TransactionId, r.Type, r.Direction, r.Amount, r.BalanceAfter, r.Description, r.CreatedAtUtc))
            .ToList();

        var totalCredits = entries.Where(e => e.Direction == EntryDirection.Credit).Sum(e => e.Amount);
        var totalDebits = entries.Where(e => e.Direction == EntryDirection.Debit).Sum(e => e.Amount);

        return new PeriodStatementResponse(
            account.Id,
            account.AccountNumber,
            account.OwnerName,
            fromUtc,
            toUtc,
            account.Balance,
            totalCredits,
            totalDebits,
            totalCredits - totalDebits,
            entries.Count,
            entries);
    }

    private static AccountResponse MapAccount(Account a) =>
        new(a.Id, a.OwnerName, a.AccountNumber, a.Currency, a.Balance, a.Version, a.CreatedAtUtc);

    private static TransactionResponse MapTransaction(LedgerTransaction t, bool isReplay) =>
        new(
            t.Id,
            t.Type,
            t.Amount,
            t.Description,
            t.SourceAccountId,
            t.DestinationAccountId,
            t.IdempotencyKey,
            t.ReversedTransactionId,
            t.IsReversed,
            isReplay,
            t.CreatedAtUtc);
}
