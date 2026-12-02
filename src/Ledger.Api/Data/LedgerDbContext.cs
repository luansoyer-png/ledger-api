using Ledger.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ledger.Api.Data;

public class LedgerDbContext : DbContext
{
    public LedgerDbContext(DbContextOptions<LedgerDbContext> options)
        : base(options)
    {
    }

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<LedgerTransaction> Transactions => Set<LedgerTransaction>();
    public DbSet<LedgerEntry> Entries => Set<LedgerEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Account>(entity =>
        {
            entity.ToTable("accounts");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.OwnerName).IsRequired().HasMaxLength(120);
            entity.Property(a => a.AccountNumber).IsRequired().HasMaxLength(32);
            entity.Property(a => a.Currency).IsRequired().HasMaxLength(3);
            entity.Property(a => a.Balance).HasPrecision(18, 2).IsRequired();
            entity.Property(a => a.Version).IsConcurrencyToken().IsRequired();
            entity.Property(a => a.CreatedAtUtc).IsRequired();
            entity.Property(a => a.UpdatedAtUtc).IsRequired();

            entity.HasIndex(a => a.AccountNumber).IsUnique();
        });

        modelBuilder.Entity<LedgerTransaction>(entity =>
        {
            entity.ToTable("transactions");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(t => t.Amount).HasPrecision(18, 2).IsRequired();
            entity.Property(t => t.Description).HasMaxLength(250);
            entity.Property(t => t.IdempotencyKey).IsRequired().HasMaxLength(128);
            entity.Property(t => t.IsReversed).IsRequired();
            entity.Property(t => t.CreatedAtUtc).IsRequired();

            entity.HasIndex(t => t.IdempotencyKey).IsUnique();
            entity.HasIndex(t => t.ReversedTransactionId).IsUnique();
            entity.HasIndex(t => t.CreatedAtUtc);
        });

        modelBuilder.Entity<LedgerEntry>(entity =>
        {
            entity.ToTable("ledger_entries");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Direction).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(e => e.Amount).HasPrecision(18, 2).IsRequired();
            entity.Property(e => e.BalanceAfter).HasPrecision(18, 2).IsRequired();
            entity.Property(e => e.CreatedAtUtc).IsRequired();

            entity.HasIndex(e => new { e.AccountId, e.CreatedAtUtc });
            entity.HasIndex(e => e.TransactionId);

            entity.HasOne(e => e.Account)
                .WithMany(a => a.Entries)
                .HasForeignKey(e => e.AccountId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Transaction)
                .WithMany(t => t.Entries)
                .HasForeignKey(e => e.TransactionId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
