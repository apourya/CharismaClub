using System.Text.Json;
using Charisma.AdminService.Infrastructure;
using Charisma.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.AdminService.Application.Admin;

public sealed record CreateAdjustmentRequestCommand(
    Guid MemberId,
    decimal Amount,
    string Currency,
    string Reason,
    Guid RequestedBy,
    string IdempotencyKey) : IRequest<Result<AdjustmentDto>>;

public sealed record ApproveAdjustmentCommand(
    Guid AdjustmentId,
    Guid ApproverId,
    string IdempotencyKey) : IRequest<Result<AdjustmentDto>>;

public sealed record ReplayDlqMessageCommand(
    Guid MessageId,
    Guid ActorId,
    string IdempotencyKey) : IRequest<Result<DlqReplayDto>>;

public sealed record AdjustmentDto(
    Guid AdjustmentId,
    Guid MemberId,
    decimal Amount,
    string Currency,
    string Reason,
    string Status,
    Guid RequestedBy,
    Guid? ApprovedBy,
    DateTimeOffset RequestedAt,
    DateTimeOffset? ApprovedAt);

public sealed record DlqReplayDto(
    Guid MessageId,
    string Topic,
    string Status,
    DateTimeOffset? ReplayedAt);

public sealed record AdjustmentRequestedEvent(
    Guid AdjustmentId,
    Guid MemberId,
    decimal Amount,
    string Currency,
    string Reason,
    Guid RequestedBy,
    DateTimeOffset RequestedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record AdjustmentApprovedEvent(
    Guid AdjustmentId,
    Guid MemberId,
    decimal Amount,
    string Currency,
    Guid ApprovedBy,
    DateTimeOffset ApprovedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record DlqReplayedEvent(
    Guid MessageId,
    string Topic,
    Guid ActorId,
    DateTimeOffset ReplayedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed class CreateAdjustmentRequestHandler : IRequestHandler<CreateAdjustmentRequestCommand, Result<AdjustmentDto>>
{
    private readonly AdminDbContext _dbContext;
    private readonly IHasher _hasher;

    public CreateAdjustmentRequestHandler(AdminDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<AdjustmentDto>> Handle(CreateAdjustmentRequestCommand request, CancellationToken cancellationToken)
    {
        if (request.Amount == 0)
        {
            return Result<AdjustmentDto>.Failure(Error.Validation("Amount must be non-zero."));
        }

        var hash = _hasher.ComputeHash($"{request.MemberId}:{request.Amount}:{request.Currency}:{request.IdempotencyKey}:adjustment");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_adjustment_create",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<AdjustmentDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<AdjustmentDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<AdjustmentDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "admin_adjustment_create",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var threshold = 1000m;
        var status = Math.Abs(request.Amount) >= threshold ? "REQUIRES_APPROVAL" : "APPROVED";
        var now = DateTimeOffset.UtcNow;

        var adjustment = new AdjustmentRequestModel
        {
            Id = Guid.NewGuid(),
            MemberId = request.MemberId,
            Amount = request.Amount,
            Currency = request.Currency,
            Reason = request.Reason,
            Status = status,
            RequestedBy = request.RequestedBy,
            RequestedAt = now,
            ApprovedBy = status == "APPROVED" ? request.RequestedBy : null,
            ApprovedAt = status == "APPROVED" ? now : null
        };

        await _dbContext.Adjustments.AddAsync(adjustment, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = MapDto(adjustment);
        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_adjustment_create",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "admin.adjustments.requested",
            EventType = nameof(AdjustmentRequestedEvent),
            Payload = JsonSerializer.Serialize(new AdjustmentRequestedEvent(
                adjustment.Id,
                adjustment.MemberId,
                adjustment.Amount,
                adjustment.Currency,
                adjustment.Reason,
                adjustment.RequestedBy,
                adjustment.RequestedAt)),
            OccurredAt = adjustment.RequestedAt,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        _dbContext.AuditLogs.Add(new AuditLogModel
        {
            Id = Guid.NewGuid(),
            Actor = request.RequestedBy.ToString(),
            Action = "CreateAdjustmentRequest",
            Resource = $"member:{request.MemberId}",
            Payload = JsonSerializer.Serialize(request),
            OccurredAt = now
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<AdjustmentDto>.Success(dtoResult);
    }

    internal static AdjustmentDto MapDto(AdjustmentRequestModel model) =>
        new(model.Id, model.MemberId, model.Amount, model.Currency, model.Reason, model.Status, model.RequestedBy,
            model.ApprovedBy, model.RequestedAt, model.ApprovedAt);
}

public sealed class ApproveAdjustmentHandler : IRequestHandler<ApproveAdjustmentCommand, Result<AdjustmentDto>>
{
    private readonly AdminDbContext _dbContext;
    private readonly IHasher _hasher;

    public ApproveAdjustmentHandler(AdminDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<AdjustmentDto>> Handle(ApproveAdjustmentCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.AdjustmentId}:{request.ApproverId}:{request.IdempotencyKey}:approve");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_adjustment_approve",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<AdjustmentDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<AdjustmentDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<AdjustmentDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "admin_adjustment_approve",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var adjustment = await _dbContext.Adjustments.FirstOrDefaultAsync(x => x.Id == request.AdjustmentId, cancellationToken);
        if (adjustment is null)
        {
            return Result<AdjustmentDto>.Failure(Error.NotFound("Adjustment not found"));
        }

        if (adjustment.Status == "APPROVED")
        {
            return Result<AdjustmentDto>.Success(CreateAdjustmentRequestHandler.MapDto(adjustment));
        }

        adjustment.Status = "APPROVED";
        adjustment.ApprovedBy = request.ApproverId;
        adjustment.ApprovedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = CreateAdjustmentRequestHandler.MapDto(adjustment);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_adjustment_approve",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "admin.adjustments.approved",
            EventType = nameof(AdjustmentApprovedEvent),
            Payload = JsonSerializer.Serialize(new AdjustmentApprovedEvent(
                adjustment.Id,
                adjustment.MemberId,
                adjustment.Amount,
                adjustment.Currency,
                request.ApproverId,
                adjustment.ApprovedAt!.Value)),
            OccurredAt = adjustment.ApprovedAt!.Value,
            SchemaVersion = "1.0.0"
        });

        _dbContext.AuditLogs.Add(new AuditLogModel
        {
            Id = Guid.NewGuid(),
            Actor = request.ApproverId.ToString(),
            Action = "ApproveAdjustment",
            Resource = $"adjustment:{adjustment.Id}",
            Payload = JsonSerializer.Serialize(new { request.ApproverId }),
            OccurredAt = adjustment.ApprovedAt!.Value
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<AdjustmentDto>.Success(dtoResult);
    }
}

public sealed class ReplayDlqMessageHandler : IRequestHandler<ReplayDlqMessageCommand, Result<DlqReplayDto>>
{
    private readonly AdminDbContext _dbContext;
    private readonly IHasher _hasher;

    public ReplayDlqMessageHandler(AdminDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<DlqReplayDto>> Handle(ReplayDlqMessageCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.MessageId}:{request.ActorId}:{request.IdempotencyKey}:dlq");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_dlq_replay",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<DlqReplayDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<DlqReplayDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<DlqReplayDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "admin_dlq_replay",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var message = await _dbContext.DlqMessages.FirstOrDefaultAsync(x => x.Id == request.MessageId, cancellationToken);
        if (message is null)
        {
            return Result<DlqReplayDto>.Failure(Error.NotFound("DLQ message not found"));
        }

        message.ReplayedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new DlqReplayDto(message.Id, message.Topic, "REPLAYED", message.ReplayedAt);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_dlq_replay",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "admin.dlq.replayed",
            EventType = nameof(DlqReplayedEvent),
            Payload = JsonSerializer.Serialize(new DlqReplayedEvent(
                message.Id,
                message.Topic,
                request.ActorId,
                message.ReplayedAt!.Value)),
            OccurredAt = message.ReplayedAt!.Value,
            SchemaVersion = "1.0.0"
        });

        _dbContext.AuditLogs.Add(new AuditLogModel
        {
            Id = Guid.NewGuid(),
            Actor = request.ActorId.ToString(),
            Action = "ReplayDlq",
            Resource = $"dlq:{message.Topic}",
            Payload = message.Payload,
            OccurredAt = message.ReplayedAt!.Value
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<DlqReplayDto>.Success(dtoResult);
    }
}


