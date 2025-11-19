using System.Text.Json;
using Charisma.AdminService.Infrastructure;
using Charisma.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.AdminService.Application.Admin;

public sealed record CreateDisputeCommand(
    Guid MemberId,
    Guid JournalId,
    string Description,
    string IdempotencyKey) : IRequest<Result<DisputeDto>>;

public sealed record ResolveDisputeCommand(
    Guid DisputeId,
    string Resolution,
    string IdempotencyKey) : IRequest<Result<DisputeDto>>;

public sealed record DisputeDto(
    Guid DisputeId,
    Guid MemberId,
    Guid JournalId,
    string Description,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt,
    string? Resolution);

public sealed record DisputeCreatedEvent(Guid DisputeId, Guid MemberId, Guid JournalId, string Description, DateTimeOffset CreatedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record DisputeResolvedEvent(Guid DisputeId, Guid MemberId, string Resolution, DateTimeOffset ResolvedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed class CreateDisputeHandler : IRequestHandler<CreateDisputeCommand, Result<DisputeDto>>
{
    private readonly AdminDbContext _dbContext;
    private readonly IHasher _hasher;

    public CreateDisputeHandler(AdminDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<DisputeDto>> Handle(CreateDisputeCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.MemberId}:{request.JournalId}:{request.Description}:{request.IdempotencyKey}:dispute");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_dispute_create",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<DisputeDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<DisputeDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<DisputeDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "admin_dispute_create",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var dispute = new DisputeModel
        {
            Id = Guid.NewGuid(),
            MemberId = request.MemberId,
            JournalId = request.JournalId,
            Description = request.Description,
            Status = "OPEN",
            CreatedAt = DateTimeOffset.UtcNow
        };

        await _dbContext.Disputes.AddAsync(dispute, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = MapDto(dispute);
        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_dispute_create",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "admin.disputes.created",
            EventType = nameof(DisputeCreatedEvent),
            Payload = JsonSerializer.Serialize(new DisputeCreatedEvent(dispute.Id, dispute.MemberId, dispute.JournalId, dispute.Description, dispute.CreatedAt)),
            OccurredAt = dispute.CreatedAt,
            SchemaVersion = "1.0.0"
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<DisputeDto>.Success(dtoResult);
    }

    internal static DisputeDto MapDto(DisputeModel model) =>
        new(model.Id, model.MemberId, model.JournalId, model.Description, model.Status, model.CreatedAt, model.ResolvedAt, model.Resolution);
}

public sealed class ResolveDisputeHandler : IRequestHandler<ResolveDisputeCommand, Result<DisputeDto>>
{
    private readonly AdminDbContext _dbContext;
    private readonly IHasher _hasher;

    public ResolveDisputeHandler(AdminDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<DisputeDto>> Handle(ResolveDisputeCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.DisputeId}:{request.Resolution}:{request.IdempotencyKey}:dispute:resolve");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_dispute_resolve",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<DisputeDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<DisputeDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<DisputeDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "admin_dispute_resolve",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var dispute = await _dbContext.Disputes.FirstOrDefaultAsync(x => x.Id == request.DisputeId, cancellationToken);
        if (dispute is null)
        {
            return Result<DisputeDto>.Failure(Error.NotFound("Dispute not found"));
        }

        dispute.Status = "RESOLVED";
        dispute.Resolution = request.Resolution;
        dispute.ResolvedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = CreateDisputeHandler.MapDto(dispute);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_dispute_resolve",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "admin.disputes.resolved",
            EventType = nameof(DisputeResolvedEvent),
            Payload = JsonSerializer.Serialize(new DisputeResolvedEvent(dispute.Id, dispute.MemberId, request.Resolution, dispute.ResolvedAt!.Value)),
            OccurredAt = dispute.ResolvedAt!.Value,
            SchemaVersion = "1.0.0"
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<DisputeDto>.Success(dtoResult);
    }
}


