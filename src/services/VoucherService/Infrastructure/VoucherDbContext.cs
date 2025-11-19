using Charisma.Common.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Charisma.VoucherService.Infrastructure;

public sealed class VoucherDbContext : DbContext
{
    public VoucherDbContext(DbContextOptions<VoucherDbContext> options) : base(options)
    {
    }

    public DbSet<VoucherBatchModel> Batches => Set<VoucherBatchModel>();
    public DbSet<VoucherModel> Vouchers => Set<VoucherModel>();
    public DbSet<OutboxMessageModel> OutboxMessages => Set<OutboxMessageModel>();
    public DbSet<IdempotencyRecordModel> IdempotencyRecords => Set<IdempotencyRecordModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<VoucherBatchModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.CodePattern).HasMaxLength(64);
            builder.Property(x => x.Status).HasMaxLength(32);
            builder.HasIndex(x => x.CampaignId);
        });

        modelBuilder.Entity<VoucherModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.Code).IsUnique();
            builder.Property(x => x.Code).HasMaxLength(64);
            builder.Property(x => x.Status).HasMaxLength(32);
            builder.HasIndex(x => x.MemberId);
        });

        modelBuilder.Entity<OutboxMessageModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Topic).HasMaxLength(200);
            builder.Property(x => x.EventType).HasMaxLength(200);
            builder.Property(x => x.SchemaVersion).HasMaxLength(32);
            builder.HasIndex(x => x.OccurredAt);
        });

        modelBuilder.Entity<IdempotencyRecordModel>(builder =>
        {
            builder.HasKey(x => x.Key);
            builder.Property(x => x.Service).HasMaxLength(80);
        });
    }
}

public sealed class VoucherBatchModel
{
    public Guid Id { get; set; }
    public Guid? CampaignId { get; set; }
    public string CodePattern { get; set; } = string.Empty;
    public int Size { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public string Status { get; set; } = "ACTIVE";
}

public sealed class VoucherModel
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public Guid? MemberId { get; set; }
    public string Code { get; set; } = string.Empty;
    public int MaxRedemptions { get; set; } = 1;
    public int RedemptionCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public string Status { get; set; } = "ISSUED"; // ISSUED / REDEEMED / REVOKED / EXPIRED
    public DateTimeOffset? RedeemedAt { get; set; }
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

public sealed class IdempotencyRecordModel
{
    public string Key { get; set; } = string.Empty;
    public string Service { get; set; } = string.Empty;
    public string Hash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ResponsePayload { get; set; }
}


