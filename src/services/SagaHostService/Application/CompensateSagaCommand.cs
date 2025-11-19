using System.Text.Json;
using Charisma.Common;
using Charisma.SagaHostService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.SagaHostService.Application;

public sealed record CompensateSagaCommand(
    Guid SagaId,
    string Reason,
    string IdempotencyKey) : IRequest<Result<SagaInstanceDto>>;

public sealed class CompensateSagaHandler : IRequestHandler<CompensateSagaCommand, Result<SagaInstanceDto>>
{
    private readonly SagaDbContext _dbContext;
    private readonly IRewardsGateway _rewardsGateway;
    private readonly IHasher _hasher;

    public CompensateSagaHandler(SagaDbContext dbContext, IRewardsGateway rewardsGateway, IHasher hasher)
    {
        _dbContext = dbContext;
        _rewardsGateway = rewardsGateway;
        _hasher = hasher;
    }

    public async Task<Result<SagaInstanceDto>> Handle(CompensateSagaCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.SagaId}:{request.Reason}:{request.IdempotencyKey}:compensate");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "saga_compensate",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<SagaInstanceDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<SagaInstanceDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<SagaInstanceDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "saga_compensate",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var saga = await _dbContext.Sagas.FirstOrDefaultAsync(x => x.Id == request.SagaId, cancellationToken);
        if (saga is null)
        {
            return Result<SagaInstanceDto>.Failure(Error.NotFound("Saga not found"));
        }

        if (saga.Status == "SUCCEEDED")
        {
            return Result<SagaInstanceDto>.Failure(Error.Validation("Cannot compensate a succeeded saga"));
        }

        if (saga.Status == "COMPENSATED")
        {
            var dto = RedeemRewardSagaHandler.MapDto(saga);
            return Result<SagaInstanceDto>.Success(dto);
        }

        try
        {
            await AppendLog(saga.Id, "compensation", "STARTED", request.Reason, cancellationToken);

            if (saga.ReservationId.HasValue && saga.CaptureJournalId is null)
            {
                var cancelResult = await _rewardsGateway.CancelAsync(
                    saga.ReservationId.Value,
                    request.Reason,
                    $"{request.IdempotencyKey}-cancel",
                    cancellationToken);

                if (cancelResult.IsSuccess)
                {
                    await AppendLog(saga.Id, "compensation", "COMPLETED", "Reservation released", cancellationToken);
                }
                else
                {
                    await AppendLog(saga.Id, "compensation", "FAILED", cancelResult.Error?.Message ?? "Cancel failed", cancellationToken);
                }
            }

            saga.Status = "COMPENSATED";
            saga.LastError = request.Reason;
            saga.UpdatedAt = DateTimeOffset.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            var resultDto = RedeemRewardSagaHandler.MapDto(saga);
            var record = await _dbContext.IdempotencyRecords
                .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "saga_compensate", cancellationToken);
            record.CompletedAt = DateTimeOffset.UtcNow;
            record.ResponsePayload = JsonSerializer.Serialize(resultDto);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return Result<SagaInstanceDto>.Success(resultDto);
        }
        catch (Exception ex)
        {
            saga.Status = "FAILED";
            saga.LastError = $"Compensation failed: {ex.Message}";
            saga.UpdatedAt = DateTimeOffset.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Result<SagaInstanceDto>.Failure(Error.Validation("Compensation failed: " + ex.Message));
        }
    }

    private async Task AppendLog(Guid sagaId, string step, string status, string message, CancellationToken cancellationToken)
    {
        _dbContext.SagaLogs.Add(new SagaLogModel
        {
            SagaId = sagaId,
            Step = step,
            Status = status,
            Message = message,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}

