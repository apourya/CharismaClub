using Charisma.Common.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Charisma.CampaignService.Infrastructure;

public sealed class CampaignDbContext : DbContext
{
    public CampaignDbContext(DbContextOptions<CampaignDbContext> options) : base(options)
    {
    }

    public DbSet<CampaignModel> Campaigns => Set<CampaignModel>();
    public DbSet<CampaignTriggerModel> Triggers => Set<CampaignTriggerModel>();
    public DbSet<OutboxMessageModel> OutboxMessages => Set<OutboxMessageModel>();
    public DbSet<IdempotencyRecordModel> IdempotencyRecords => Set<IdempotencyRecordModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CampaignModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Name).HasMaxLength(160);
            builder.Property(x => x.Status).HasMaxLength(32);
            builder.Property(x => x.Segment).HasMaxLength(512);
            builder.Property(x => x.CostCurrency).HasMaxLength(16);
            builder.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<CampaignTriggerModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.CampaignId, x.MemberId });
        });

        modelBuilder.Entity<OutboxMessageModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.OccurredAt);
        });

        modelBuilder.Entity<IdempotencyRecordModel>(builder =>
        {
            builder.HasKey(x => x.Key);
            builder.Property(x => x.Service).HasMaxLength(80);
        });
    }
}

public sealed class CampaignModel
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "DRAFT";
    public decimal Budget { get; set; }
    public string CostCurrency { get; set; } = "POINT";
    public string Segment { get; set; } = string.Empty;
    public decimal RewardAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
}

public sealed class CampaignTriggerModel
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public Guid MemberId { get; set; }
    public DateTimeOffset TriggeredAt { get; set; } = DateTimeOffset.UtcNow;
    public string ResultStatus { get; set; } = "QUEUED";
    public string? Error { get; set; }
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


