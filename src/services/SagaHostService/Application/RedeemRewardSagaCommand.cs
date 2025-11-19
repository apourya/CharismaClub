using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.SagaHostService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.SagaHostService.Application;

public sealed record RedeemRewardSagaCommand(
    Guid MemberId,
    Guid RewardId,
    int Quantity,
    string Reason,
    string IdempotencyKey,
    string? CorrelationId) : IRequest<Result<SagaInstanceDto>>;

public sealed record SagaInstanceDto(
    Guid SagaId,
    string Status,
    Guid MemberId,
    Guid RewardId,
    int Quantity,
    Guid? ReservationId,
    Guid? CaptureJournalId,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed class RedeemRewardSagaHandler : IRequestHandler<RedeemRewardSagaCommand, Result<SagaInstanceDto>>
{
    private readonly SagaDbContext _dbContext;
    private readonly IRewardsGateway _rewardsGateway;

    public RedeemRewardSagaHandler(SagaDbContext dbContext, IRewardsGateway rewardsGateway)
    {
        _dbContext = dbContext;
        _rewardsGateway = rewardsGateway;
    }

    public async Task<Result<SagaInstanceDto>> Handle(RedeemRewardSagaCommand request, CancellationToken cancellationToken)
    {
        if (request.Quantity <= 0)
        {
            return Result<SagaInstanceDto>.Failure(Error.Validation("Quantity must be positive"));
        }

        var hash = $"{request.MemberId}:{request.RewardId}:{request.Quantity}:{request.IdempotencyKey}";
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey, cancellationToken);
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
                Service = "redeem_reward_saga",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var sagaId = Guid.TryParse(request.CorrelationId, out var parsed)
            ? parsed
            : Guid.NewGuid();

        var saga = new SagaInstanceModel
        {
            Id = sagaId,
            SagaType = "RedeemRewardSaga",
            Status = "RUNNING",
            MemberId = request.MemberId,
            RewardId = request.RewardId,
            Quantity = request.Quantity,
            IdempotencyKey = request.IdempotencyKey,
            CorrelationId = request.CorrelationId,
            CreatedAt = DateTimeOffset.UtcNow
        };
        _dbContext.Sagas.Add(saga);
        await _dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            await AppendLog(saga.Id, "reserve_reward", "STARTED", "Reserving reward", cancellationToken);
            var reserve = await _rewardsGateway.ReserveAsync(new ReserveRewardPayload(
                request.RewardId,
                request.MemberId,
                request.Quantity,
                request.Reason,
                DateTimeOffset.UtcNow.AddMinutes(30)), $"{request.IdempotencyKey}-reserve", cancellationToken);

            if (!reserve.IsSuccess || reserve.Value is null)
            {
                await FailSaga(saga, "FAILED", reserve.Error?.Message ?? "Reservation failed", cancellationToken);
                return Result<SagaInstanceDto>.Failure(reserve.Error ?? Error.Validation("Reservation failed"));
            }

            saga.ReservationId = reserve.Value.ReservationId;
            await AppendLog(saga.Id, "reserve_reward", "COMPLETED", $"Reservation {reserve.Value.ReservationId}", cancellationToken);

            await AppendLog(saga.Id, "redeem_reward", "STARTED", "Capturing reservation", cancellationToken);
            var redeem = await _rewardsGateway.RedeemAsync(reserve.Value.ReservationId, $"{request.IdempotencyKey}-redeem", cancellationToken);
            if (!redeem.IsSuccess || redeem.Value is null)
            {
                await AppendLog(saga.Id, "redeem_reward", "FAILED", redeem.Error?.Message ?? "Redeem failed", cancellationToken);
                await AppendLog(saga.Id, "compensation", "STARTED", "Cancelling reservation", cancellationToken);
                if (reserve.Value is not null)
                {
                    var compensate = await _rewardsGateway.CancelAsync(reserve.Value.ReservationId, "saga-compensation", $"{request.IdempotencyKey}-cancel", cancellationToken);
                    if (compensate.IsSuccess)
                    {
                        await AppendLog(saga.Id, "compensation", "COMPLETED", "Reservation released", cancellationToken);
                        await FailSaga(saga, "COMPENSATED", redeem.Error?.Message ?? "Redeem failed", cancellationToken);
                    }
                    else
                    {
                        await AppendLog(saga.Id, "compensation", "FAILED", compensate.Error?.Message ?? "Release failed", cancellationToken);
                        await FailSaga(saga, "FAILED", redeem.Error?.Message ?? "Redeem failed", cancellationToken);
                    }
                }
                return Result<SagaInstanceDto>.Failure(redeem.Error ?? Error.Validation("Redeem failed"));
            }

            saga.CaptureJournalId = redeem.Value.CaptureJournalId;
            saga.Status = "SUCCEEDED";
            saga.UpdatedAt = DateTimeOffset.UtcNow;
            await AppendLog(saga.Id, "redeem_reward", "COMPLETED", $"Capture {redeem.Value.CaptureJournalId}", cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            var dto = MapDto(saga);
            await CompleteIdempotency(request.IdempotencyKey, dto, cancellationToken);
            return Result<SagaInstanceDto>.Success(dto);
        }
        catch (Exception ex)
        {
            await FailSaga(saga, "FAILED", ex.Message, cancellationToken);
            return Result<SagaInstanceDto>.Failure(Error.Validation("Saga failed: " + ex.Message));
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

    private async Task FailSaga(SagaInstanceModel saga, string status, string? error, CancellationToken cancellationToken)
    {
        saga.Status = status;
        saga.LastError = error;
        saga.UpdatedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task CompleteIdempotency(string idempotencyKey, SagaInstanceDto dto, CancellationToken cancellationToken)
    {
        var record = await _dbContext.IdempotencyRecords.FirstAsync(x => x.Key == idempotencyKey, cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dto);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public static SagaInstanceDto MapDto(SagaInstanceModel saga) =>
        new(saga.Id, saga.Status, saga.MemberId, saga.RewardId, saga.Quantity, saga.ReservationId,
            saga.CaptureJournalId, saga.LastError, saga.CreatedAt, saga.UpdatedAt);
}

public interface IRewardsGateway
{
    Task<Result<RewardReservationDto>> ReserveAsync(ReserveRewardPayload payload, string idempotencyKey, CancellationToken cancellationToken);
    Task<Result<RewardRedemptionDto>> RedeemAsync(Guid reservationId, string idempotencyKey, CancellationToken cancellationToken);
    Task<Result<RewardReservationCancelledEvent>> CancelAsync(Guid reservationId, string reason, string idempotencyKey, CancellationToken cancellationToken);
}

public sealed record ReserveRewardPayload(Guid RewardId, Guid MemberId, int Quantity, string Reason, DateTimeOffset ExpiresAt);

public sealed record RewardReservationDto(Guid ReservationId, Guid RewardId, Guid MemberId, int Quantity, decimal TotalCost, string Currency);

public sealed record RewardRedemptionDto(Guid ReservationId, Guid RewardId, Guid MemberId, Guid CaptureJournalId, DateTimeOffset RedeemedAt);


