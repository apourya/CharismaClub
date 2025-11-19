using Charisma.Common.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Charisma.AdminService.Infrastructure;

public sealed class AdminDbContext : DbContext
{
    public AdminDbContext(DbContextOptions<AdminDbContext> options) : base(options)
    {
    }

    public DbSet<AdjustmentRequestModel> Adjustments => Set<AdjustmentRequestModel>();
    public DbSet<DisputeModel> Disputes => Set<DisputeModel>();
    public DbSet<DlqMessageModel> DlqMessages => Set<DlqMessageModel>();
    public DbSet<AuditLogModel> AuditLogs => Set<AuditLogModel>();
    public DbSet<LedgerFreezeStateModel> LedgerFreezeStates => Set<LedgerFreezeStateModel>();
    public DbSet<OutboxMessageModel> OutboxMessages => Set<OutboxMessageModel>();
    public DbSet<IdempotencyRecordModel> IdempotencyRecords => Set<IdempotencyRecordModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AdjustmentRequestModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.Status);
            builder.Property(x => x.Currency).HasMaxLength(16);
            builder.Property(x => x.Status).HasMaxLength(32);
        });

        modelBuilder.Entity<DisputeModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<DlqMessageModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.Topic);
        });

        modelBuilder.Entity<AuditLogModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.Actor);
            builder.HasIndex(x => new { x.UserId, x.Action, x.OccurredAt });
        });

        modelBuilder.Entity<LedgerFreezeStateModel>(builder =>
        {
            builder.HasKey(x => x.Id);
        });

        modelBuilder.Entity<OutboxMessageModel>(builder =>
        {
            builder.HasKey(x => x.Id);
        });

        modelBuilder.Entity<IdempotencyRecordModel>(builder =>
        {
            builder.HasKey(x => x.Key);
        });
    }
}

public sealed class AdjustmentRequestModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "POINT";
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = "PENDING";
    public Guid RequestedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset RequestedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ApprovedAt { get; set; }
}

public sealed class DisputeModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public Guid JournalId { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "OPEN";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? Resolution { get; set; }
}

public sealed class DlqMessageModel
{
    public Guid Id { get; set; }
    public string Topic { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
    public DateTimeOffset EnqueuedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReplayedAt { get; set; }
}

public sealed class AuditLogModel
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public string Actor { get; set; } = "system";
    public string Action { get; set; } = string.Empty;
    public string Resource { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class LedgerFreezeStateModel
{
    public Guid Id { get; set; }
    public bool IsFrozen { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid ActorId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class OutboxMessageModel : IOutboxMessage
{
    public Guid Id { get; set; }
    public string Topic { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public string SchemaVersion { get; set; } = "1.0.0";
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public int RetryCount { get; set; }
}

public sealed class IdempotencyRecordModel
{
    public string Key { get; set; } = string.Empty;
    public string Service { get; set; } = string.Empty;
    public string Hash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ResponsePayload { get; set; }
}


