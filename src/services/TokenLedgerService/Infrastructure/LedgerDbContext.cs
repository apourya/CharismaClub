using Charisma.Common.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Infrastructure;

public class LedgerDbContext : DbContext
{
    public LedgerDbContext(DbContextOptions<LedgerDbContext> options) : base(options)
    {
    }

    public DbSet<LedgerAccountModel> Accounts => Set<LedgerAccountModel>();
    public DbSet<JournalEntryModel> Journals => Set<JournalEntryModel>();
    public DbSet<LedgerPostingModel> Postings => Set<LedgerPostingModel>();
    public DbSet<LedgerTransactionModel> Transactions => Set<LedgerTransactionModel>();
    public DbSet<ReservationModel> Reservations => Set<ReservationModel>();
    public DbSet<VestingScheduleModel> VestingSchedules => Set<VestingScheduleModel>();
    public DbSet<VestingReleaseModel> VestingReleases => Set<VestingReleaseModel>();
    public DbSet<SettlementRunModel> SettlementRuns => Set<SettlementRunModel>();
    public DbSet<ReconciliationSnapshotModel> ReconciliationSnapshots => Set<ReconciliationSnapshotModel>();
    public DbSet<IdempotencyRecordModel> IdempotencyRecords => Set<IdempotencyRecordModel>();
    public DbSet<OutboxMessageModel> OutboxMessages => Set<OutboxMessageModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LedgerAccountModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.OwnerId, x.Currency, x.Kind }).IsUnique();
        });

        modelBuilder.Entity<JournalEntryModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Reference).HasMaxLength(120);
            builder.HasIndex(x => x.IdempotencyKey);
            builder.HasMany(x => x.Postings).WithOne().HasForeignKey(x => x.JournalEntryId);
        });

        modelBuilder.Entity<LedgerPostingModel>(builder =>
        {
            builder.HasKey(x => x.Id);
        });

        modelBuilder.Entity<LedgerTransactionModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.IdempotencyKey).IsUnique();
            builder.Property(x => x.Type).HasMaxLength(40);
            builder.Property(x => x.Status).HasMaxLength(32);
        });

        modelBuilder.Entity<ReservationModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.MemberId, x.Currency, x.Status });
            builder.HasIndex(x => x.IdempotencyKey).IsUnique();
            builder.Property(x => x.Reference).HasMaxLength(120);
            builder.Property(x => x.Status).HasMaxLength(32);
        });

        modelBuilder.Entity<VestingScheduleModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.AccountId, x.Status });
            builder.Property(x => x.Status).HasMaxLength(32);
        });

        modelBuilder.Entity<VestingReleaseModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.ScheduleId);
        });

        modelBuilder.Entity<SettlementRunModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.Provider, x.Status });
            builder.Property(x => x.Status).HasMaxLength(32);
            builder.Property(x => x.Provider).HasMaxLength(80);
        });

        modelBuilder.Entity<ReconciliationSnapshotModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.Scope, x.SnapshotAt });
            builder.Property(x => x.Scope).HasMaxLength(80);
        });

        modelBuilder.Entity<IdempotencyRecordModel>(builder =>
        {
            builder.HasKey(x => x.Key);
            builder.Property(x => x.Service).HasMaxLength(40);
        });

        modelBuilder.Entity<OutboxMessageModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Topic).HasMaxLength(120);
        });
    }
}

public sealed class LedgerAccountModel
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public string Currency { get; set; } = "POINT";
    public string Kind { get; set; } = "WALLET";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class JournalEntryModel
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Currency { get; set; } = "POINT";
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? CorrelationId { get; set; }
    public string? CausationId { get; set; }
    public string Metadata { get; set; } = "{}";
    public ICollection<LedgerPostingModel> Postings { get; set; } = new List<LedgerPostingModel>();
}

public sealed class LedgerPostingModel
{
    public Guid Id { get; set; }
    public Guid JournalEntryId { get; set; }
    public Guid AccountId { get; set; }
    public decimal Amount { get; set; }
    public string Direction { get; set; } = "DEBIT";
    public string? Memo { get; set; }
}

public sealed class LedgerTransactionModel
{
    public Guid Id { get; set; }
    public string Type { get; set; } = "TRANSFER";
    public string Status { get; set; } = "POSTED";
    public string Currency { get; set; } = "POINT";
    public decimal Amount { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? CorrelationId { get; set; }
    public string? CausationId { get; set; }
    public Guid JournalEntryId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class ReservationModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "POINT";
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public string Status { get; set; } = "ACTIVE";
    public string Reference { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public string Metadata { get; set; } = "{}";
    public Guid JournalEntryId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RedeemedAt { get; set; }
}

public sealed class VestingScheduleModel
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public Guid HoldingAccountId { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal ReleasedAmount { get; set; }
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset? CliffAt { get; set; }
    public int IntervalDays { get; set; }
    public int TotalPeriods { get; set; }
    public string Status { get; set; } = "ACTIVE";
    public string Metadata { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class VestingReleaseModel
{
    public Guid Id { get; set; }
    public Guid ScheduleId { get; set; }
    public Guid JournalEntryId { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset ReleasedAt { get; set; }
}

public sealed class SettlementRunModel
{
    public Guid Id { get; set; }
    public string Provider { get; set; } = "manual";
    public string Currency { get; set; } = "POINT";
    public string Status { get; set; } = "PENDING";
    public int TransactionCount { get; set; }
    public decimal TotalAmount { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Metadata { get; set; } = "{}";
    public DateTimeOffset ScheduledAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class ReconciliationSnapshotModel
{
    public Guid Id { get; set; }
    public string Scope { get; set; } = "DAILY";
    public string Currency { get; set; } = "POINT";
    public decimal TotalDebits { get; set; }
    public decimal TotalCredits { get; set; }
    public decimal Delta => TotalDebits - TotalCredits;
    public string Notes { get; set; } = string.Empty;
    public DateTimeOffset SnapshotAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class IdempotencyRecordModel
{
    public string Key { get; set; } = string.Empty;
    public string Service { get; set; } = "ledger";
    public string Hash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ResponsePayload { get; set; }
}

public sealed class OutboxMessageModel : IOutboxMessage
{
    public Guid Id { get; set; }
    public string Topic { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; set; }
    public string SchemaVersion { get; set; } = "1.0.0";
    public DateTimeOffset? PublishedAt { get; set; }
    public int RetryCount { get; set; }
}

