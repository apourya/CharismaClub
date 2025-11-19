using Microsoft.EntityFrameworkCore;

namespace Charisma.SagaHostService.Infrastructure;

public sealed class SagaDbContext : DbContext
{
    public SagaDbContext(DbContextOptions<SagaDbContext> options) : base(options)
    {
    }

    public DbSet<SagaInstanceModel> Sagas => Set<SagaInstanceModel>();
    public DbSet<SagaLogModel> SagaLogs => Set<SagaLogModel>();
    public DbSet<IdempotencyRecordModel> IdempotencyRecords => Set<IdempotencyRecordModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SagaInstanceModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.Property(x => x.SagaType).HasMaxLength(120);
            builder.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<SagaLogModel>(builder =>
        {
            builder.HasKey(x => x.Id);
            builder.HasIndex(x => new { x.SagaId, x.CreatedAt });
            builder.Property(x => x.Step).HasMaxLength(120);
            builder.Property(x => x.Status).HasMaxLength(40);
        });

        modelBuilder.Entity<IdempotencyRecordModel>(builder =>
        {
            builder.HasKey(x => x.Key);
            builder.Property(x => x.Service).HasMaxLength(80);
        });
    }
}

public sealed class SagaInstanceModel
{
    public Guid Id { get; set; }
    public string SagaType { get; set; } = "RedeemRewardSaga";
    public string Status { get; set; } = "PENDING";
    public Guid MemberId { get; set; }
    public Guid RewardId { get; set; }
    public int Quantity { get; set; }
    public Guid? ReservationId { get; set; }
    public Guid? CaptureJournalId { get; set; }
    public string? LastError { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? CorrelationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class SagaLogModel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SagaId { get; set; }
    public string Step { get; set; } = string.Empty;
    public string Status { get; set; } = "PENDING";
    public string Message { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class IdempotencyRecordModel
{
    public string Key { get; set; } = string.Empty;
    public string Service { get; set; } = "saga_redeem";
    public string Hash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ResponsePayload { get; set; }
}


