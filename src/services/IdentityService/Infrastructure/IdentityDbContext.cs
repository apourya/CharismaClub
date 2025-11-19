using Charisma.IdentityService.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Charisma.IdentityService.Infrastructure;

public sealed class IdentityServiceDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public IdentityServiceDbContext(DbContextOptions<IdentityServiceDbContext> options) : base(options)
    {
    }

    public DbSet<OAuthClientModel> OAuthClients => Set<OAuthClientModel>();
    public DbSet<UserSessionModel> Sessions => Set<UserSessionModel>();
    public DbSet<AuditLogModel> AuditLogs => Set<AuditLogModel>();
    public DbSet<IdempotencyRecordModel> IdempotencyRecords => Set<IdempotencyRecordModel>();
    public DbSet<OutboxMessageModel> OutboxMessages => Set<OutboxMessageModel>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(user =>
        {
            user.HasIndex(x => x.Email).IsUnique();
            user.HasIndex(x => x.ExternalSubjectId).IsUnique();
            user.Property(x => x.DisplayName).HasMaxLength(120);
            user.Property(x => x.Locale).HasMaxLength(12).HasDefaultValue("en-US");
            user.Property(x => x.PhotoUrl).HasMaxLength(512);
            user.Property(x => x.ExternalSubjectId).HasMaxLength(200);
            user.Property(x => x.ExternalIdentityProvider).HasMaxLength(80);
        });

        builder.Entity<OAuthClientModel>(client =>
        {
            client.HasKey(x => x.Id);
            client.Property(x => x.ClientId).HasMaxLength(100);
            client.HasIndex(x => x.ClientId).IsUnique();
        });

        builder.Entity<UserSessionModel>(session =>
        {
            session.HasKey(x => x.Id);
            session.HasIndex(x => new { x.UserId, x.Status });
        });

        builder.Entity<AuditLogModel>(audit =>
        {
            audit.HasKey(x => x.Id);
            audit.HasIndex(x => new { x.UserId, x.Action, x.CreatedAt });
            audit.Property(x => x.Action).HasMaxLength(160);
        });

        builder.Entity<IdempotencyRecordModel>(idempotency =>
        {
            idempotency.HasKey(x => x.Key);
            idempotency.Property(x => x.Service).HasMaxLength(60);
        });

        builder.Entity<OutboxMessageModel>(outbox =>
        {
            outbox.HasKey(x => x.Id);
            outbox.Property(x => x.Topic).HasMaxLength(160);
            outbox.Property(x => x.EventType).HasMaxLength(120);
        });
    }
}

public sealed class OAuthClientModel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ClientId { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public string HashedSecret { get; set; } = string.Empty;
    public string Scopes { get; set; } = "openid profile";
    public string RedirectUris { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class UserSessionModel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RevokedAt { get; set; }
    public string Status { get; set; } = "ACTIVE";
}

public sealed class AuditLogModel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Actor { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string CorrelationId { get; set; } = string.Empty;
}

public sealed class IdempotencyRecordModel
{
    public string Key { get; set; } = string.Empty;
    public string Service { get; set; } = "identity";
    public string Hash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ResponsePayload { get; set; }
}

public sealed class OutboxMessageModel : Charisma.Common.Messaging.IOutboxMessage
{
    public Guid Id { get; set; }
    public string Topic { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; set; }
    public string SchemaVersion { get; set; } = "1.0.0";
    public DateTimeOffset? PublishedAt { get; set; }
    public int RetryCount { get; set; }
}


