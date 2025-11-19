using Charisma.Common.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Charisma.NotificationService.Infrastructure;

public sealed class NotificationDbContext : DbContext
{
    public NotificationDbContext(DbContextOptions<NotificationDbContext> options) : base(options)
    {
    }

    public DbSet<TemplateModel> Templates => Set<TemplateModel>();
    public DbSet<NotificationModel> Notifications => Set<NotificationModel>();
    public DbSet<PreferenceModel> Preferences => Set<PreferenceModel>();
    public DbSet<OutboxMessageModel> OutboxMessages => Set<OutboxMessageModel>();
    public DbSet<IdempotencyRecordModel> IdempotencyRecords => Set<IdempotencyRecordModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TemplateModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Name).HasMaxLength(120);
            builder.Property(x => x.Channel).HasMaxLength(40);
            builder.HasIndex(x => new { x.Name, x.Locale }).IsUnique();
        });

        modelBuilder.Entity<NotificationModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.MemberId);
            builder.Property(x => x.Status).HasMaxLength(32);
            builder.Property(x => x.Channel).HasMaxLength(40);
        });

        modelBuilder.Entity<PreferenceModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.MemberId, x.Channel }).IsUnique();
            builder.Property(x => x.Channel).HasMaxLength(40);
        });

        modelBuilder.Entity<OutboxMessageModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Topic).HasMaxLength(200);
            builder.Property(x => x.EventType).HasMaxLength(200);
        });

        modelBuilder.Entity<IdempotencyRecordModel>(builder =>
        {
            builder.HasKey(x => x.Key);
            builder.Property(x => x.Service).HasMaxLength(80);
        });
    }
}

public sealed class TemplateModel
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Locale { get; set; } = "en-US";
    public string Channel { get; set; } = "EMAIL";
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class NotificationModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string Channel { get; set; } = "EMAIL";
    public string TemplateName { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public string Status { get; set; } = "QUEUED";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public sealed class PreferenceModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string Channel { get; set; } = "EMAIL";
    public bool IsEnabled { get; set; } = true;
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


