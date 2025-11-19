using Charisma.Common.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Infrastructure;

public class MemberDbContext : DbContext
{
    public MemberDbContext(DbContextOptions<MemberDbContext> options) : base(options)
    {
    }

    public DbSet<MemberModel> Members => Set<MemberModel>();
    public DbSet<MemberDocumentModel> Documents => Set<MemberDocumentModel>();
    public DbSet<MemberAttributeModel> Attributes => Set<MemberAttributeModel>();
    public DbSet<MemberPreferenceModel> Preferences => Set<MemberPreferenceModel>();
    public DbSet<MemberSuspensionModel> Suspensions => Set<MemberSuspensionModel>();
    public DbSet<MemberExportModel> Exports => Set<MemberExportModel>();
    public DbSet<TierHistoryModel> TierHistory => Set<TierHistoryModel>();
    public DbSet<IdempotencyRecordModel> IdempotencyRecords => Set<IdempotencyRecordModel>();
    public DbSet<OutboxMessageModel> OutboxMessages => Set<OutboxMessageModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MemberModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => x.Email).IsUnique();
            builder.HasIndex(x => x.IdentityUserId);
            builder.Property(x => x.Locale).HasMaxLength(12).HasDefaultValue("en-US");
            builder.Property(x => x.MarketingOptInStatus).HasMaxLength(32).HasDefaultValue("UNKNOWN");
        });
        modelBuilder.Entity<MemberDocumentModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.MemberId, x.DocumentType, x.Status });
            builder.Property(x => x.DocumentType).HasMaxLength(80);
            builder.Property(x => x.Status).HasMaxLength(32);
            builder.Property(x => x.StoragePath).HasMaxLength(256);
        });
        modelBuilder.Entity<MemberAttributeModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.MemberId, x.Key }).IsUnique();
            builder.Property(x => x.Key).HasMaxLength(80);
            builder.Property(x => x.Source).HasMaxLength(40);
        });
        modelBuilder.Entity<MemberPreferenceModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.MemberId, x.Key }).IsUnique();
            builder.Property(x => x.Key).HasMaxLength(80);
            builder.Property(x => x.ValueType).HasMaxLength(32);
        });
        modelBuilder.Entity<MemberSuspensionModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.MemberId, x.SuspendedAt });
            builder.Property(x => x.Reason).HasMaxLength(256);
            builder.Property(x => x.Actor).HasMaxLength(100);
            builder.Property(x => x.Status).HasMaxLength(32);
        });
        modelBuilder.Entity<MemberExportModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.MemberId, x.ExportType, x.ExportedAt });
            builder.Property(x => x.ExportType).HasMaxLength(40);
            builder.Property(x => x.RequestedBy).HasMaxLength(100);
        });
        modelBuilder.Entity<TierHistoryModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.MemberId, x.AssignedAt });
            builder.Property(x => x.Tier).HasMaxLength(32);
            builder.Property(x => x.Actor).HasMaxLength(100);
        });
        modelBuilder.Entity<IdempotencyRecordModel>(builder =>
        {
            builder.HasKey(x => x.Key);
            builder.Property(x => x.Service).HasMaxLength(40);
        });
        modelBuilder.Entity<OutboxMessageModel>(builder =>
        {
            builder.HasKey(x => x.Id);
        });
    }
}

public sealed class MemberModel
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Status { get; set; } = "ACTIVE";
    public string KycStatus { get; set; } = "NOT_STARTED";
    public DateTimeOffset? KycSubmittedAt { get; set; }
    public DateTimeOffset? KycCompletedAt { get; set; }
    public string Tier { get; set; } = "BRONZE";
    public decimal TierPoints { get; set; }
    public DateTimeOffset? TierExpiresAt { get; set; }
    public string ReferralCode { get; set; } = string.Empty;
    public Guid? ReferredByMemberId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? IdentityUserId { get; set; }
    public Guid? WalletAccountId { get; set; }
    public string Locale { get; set; } = "en-US";
    public string MarketingOptInStatus { get; set; } = "UNKNOWN";
    public DateTimeOffset? SuspendedUntil { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

public sealed class MemberDocumentModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string DocumentType { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public string Status { get; set; } = "RECEIVED";
    public DateTimeOffset UploadedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
}

public sealed class TierHistoryModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string Tier { get; set; } = "BRONZE";
    public string Reason { get; set; } = string.Empty;
    public string Actor { get; set; } = "system";
    public DateTimeOffset AssignedAt { get; set; }
}

public sealed class MemberAttributeModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Source { get; set; } = "self";
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class MemberPreferenceModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string ValueType { get; set; } = "string";
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class MemberSuspensionModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset SuspendedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? ReleasedAt { get; set; }
    public string Actor { get; set; } = "system";
    public string Status { get; set; } = "ACTIVE";
}

public sealed class MemberExportModel
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string ExportType { get; set; } = "GDPR";
    public string Payload { get; set; } = string.Empty;
    public string RequestedBy { get; set; } = "system";
    public DateTimeOffset ExportedAt { get; set; }
}

public sealed class IdempotencyRecordModel
{
    public string Key { get; set; } = string.Empty;
    public string Service { get; set; } = "member";
    public string Hash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ResponsePayload { get; set; }
}

public sealed class OutboxMessageModel : IOutboxMessage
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

