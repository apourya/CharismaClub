using Charisma.Common.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Charisma.RewardsService.Infrastructure;

public class RewardsDbContext : DbContext
{
    public RewardsDbContext(DbContextOptions<RewardsDbContext> options) : base(options)
    {
    }

    public DbSet<RewardModel> Rewards => Set<RewardModel>();
    public DbSet<RewardVariantModel> Variants => Set<RewardVariantModel>();
    public DbSet<RewardBundleModel> Bundles => Set<RewardBundleModel>();
    public DbSet<RewardBundleItemModel> BundleItems => Set<RewardBundleItemModel>();
    public DbSet<RewardReservationModel> Reservations => Set<RewardReservationModel>();
    public DbSet<RewardFulfillmentModel> Fulfillments => Set<RewardFulfillmentModel>();
    public DbSet<IdempotencyRecordModel> IdempotencyRecords => Set<IdempotencyRecordModel>();
    public DbSet<OutboxMessageModel> OutboxMessages => Set<OutboxMessageModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RewardModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Name).HasMaxLength(200);
            builder.Property(x => x.Category).HasMaxLength(80);
            builder.Property(x => x.Status).HasMaxLength(32);
        });

        modelBuilder.Entity<RewardVariantModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.RewardId, x.Sku }).IsUnique();
            builder.Property(x => x.Sku).HasMaxLength(64);
        });

        modelBuilder.Entity<RewardBundleModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Name).HasMaxLength(160);
            builder.Property(x => x.Status).HasMaxLength(32);
        });

        modelBuilder.Entity<RewardBundleItemModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.BundleId, x.RewardId }).IsUnique();
        });

        modelBuilder.Entity<RewardReservationModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.MemberId, x.RewardId }).IsUnique(false);
            builder.Property(x => x.Status).HasMaxLength(40);
        });

        modelBuilder.Entity<RewardFulfillmentModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.ReservationId).IsUnique();
            builder.Property(x => x.Provider).HasMaxLength(80);
            builder.Property(x => x.Status).HasMaxLength(40);
        });

        modelBuilder.Entity<IdempotencyRecordModel>(builder =>
        {
            builder.HasKey(x => x.Key);
        });

        modelBuilder.Entity<OutboxMessageModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Topic).HasMaxLength(160);
            builder.Property(x => x.EventType).HasMaxLength(120);
        });
    }
}

public sealed class RewardModel
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Category { get; set; } = "general";
    public int Inventory { get; set; }
    public decimal Cost { get; set; }
    public string Currency { get; set; } = "POINT";
    public string Status { get; set; } = "ACTIVE";
    public string? ImageUrl { get; set; }
    public string EligibilityRules { get; set; } = "{}";
    public string Metadata { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class RewardVariantModel
{
    public Guid Id { get; set; }
    public Guid RewardId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Inventory { get; set; }
    public decimal Cost { get; set; }
    public string Currency { get; set; } = "POINT";
    public string Attributes { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class RewardBundleModel
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "ACTIVE";
    public decimal TotalCost { get; set; }
    public string Currency { get; set; } = "POINT";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string Metadata { get; set; } = "{}";
}

public sealed class RewardBundleItemModel
{
    public Guid Id { get; set; }
    public Guid BundleId { get; set; }
    public Guid RewardId { get; set; }
    public int Quantity { get; set; }
}

public sealed class RewardReservationModel
{
    public Guid Id { get; set; }
    public Guid RewardId { get; set; }
    public Guid MemberId { get; set; }
    public Guid LedgerReservationId { get; set; }
    public int Quantity { get; set; }
    public DateTimeOffset ReservedAt { get; set; }
    public string Status { get; set; } = "ACTIVE";
    public string Currency { get; set; } = "POINT";
    public decimal TotalCost { get; set; }
    public Guid? CaptureJournalId { get; set; }
    public DateTimeOffset? RedeemedAt { get; set; }
    public string Channel { get; set; } = "member-portal";
    public string Metadata { get; set; } = "{}";
}

public sealed class RewardFulfillmentModel
{
    public Guid Id { get; set; }
    public Guid ReservationId { get; set; }
    public string Provider { get; set; } = "manual";
    public string Status { get; set; } = "PENDING";
    public string Payload { get; set; } = "{}";
    public string? TrackingCode { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class IdempotencyRecordModel
{
    public string Key { get; set; } = string.Empty;
    public string Service { get; set; } = "rewards";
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


