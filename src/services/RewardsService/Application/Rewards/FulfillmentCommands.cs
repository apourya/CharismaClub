using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.RewardsService.Application.Ledger;
using Charisma.RewardsService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.RewardsService.Application.Rewards;

public sealed record FulfillRewardCommand(
    Guid ReservationId,
    string Provider,
    string? TrackingCode,
    IDictionary<string, string>? Payload,
    string IdempotencyKey) : IRequest<Result<RewardFulfillmentDto>>;

public sealed record CancelFulfillmentCommand(
    Guid ReservationId,
    string Reason,
    string IdempotencyKey) : IRequest<Result<RewardFulfillmentDto>>;

public sealed record RewardFulfillmentDto(
    Guid ReservationId,
    Guid RewardId,
    Guid MemberId,
    string Provider,
    string Status,
    DateTimeOffset FulfilledAt,
    string? TrackingCode);

public sealed class RewardFulfillmentHandler :
    IRequestHandler<FulfillRewardCommand, Result<RewardFulfillmentDto>>,
    IRequestHandler<CancelFulfillmentCommand, Result<RewardFulfillmentDto>>
{
    private readonly RewardsDbContext _dbContext;
    private readonly IHasher _hasher;
    private readonly ILedgerClient _ledgerClient;

    public RewardFulfillmentHandler(RewardsDbContext dbContext, IHasher hasher, ILedgerClient ledgerClient)
    {
        _dbContext = dbContext;
        _hasher = hasher;
        _ledgerClient = ledgerClient;
    }

    public async Task<Result<RewardFulfillmentDto>> Handle(FulfillRewardCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.ReservationId}:{request.Provider}:{request.IdempotencyKey}:fulfill");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_fulfill",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<RewardFulfillmentDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardFulfillmentDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<RewardFulfillmentDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "rewards_fulfill",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var reservation = await _dbContext.Reservations.FirstOrDefaultAsync(x => x.Id == request.ReservationId, cancellationToken);
        if (reservation is null)
        {
            return Result<RewardFulfillmentDto>.Failure(Error.NotFound("Reservation not found"));
        }

        if (reservation.Status != "CAPTURED")
        {
            var capture = await _ledgerClient.CaptureReservationAsync(reservation.LedgerReservationId, request.IdempotencyKey, cancellationToken);
            if (!capture.IsSuccess || capture.Value is null)
            {
                return Result<RewardFulfillmentDto>.Failure(capture.Error ?? Error.Validation("Failed to capture ledger reservation"));
            }

            reservation.Status = "CAPTURED";
            reservation.CaptureJournalId = capture.Value.JournalId;
            reservation.RedeemedAt = DateTimeOffset.UtcNow;
        }

        var metadata = request.Payload is null ? "{}" : JsonSerializer.Serialize(request.Payload);
        var fulfillment = await _dbContext.Fulfillments.FirstOrDefaultAsync(x => x.ReservationId == reservation.Id, cancellationToken);
        if (fulfillment is null)
        {
            fulfillment = new RewardFulfillmentModel
            {
                Id = Guid.NewGuid(),
                ReservationId = reservation.Id,
                Provider = request.Provider,
                TrackingCode = request.TrackingCode,
                Payload = metadata,
                Status = "COMPLETED",
                CompletedAt = DateTimeOffset.UtcNow
            };

            await _dbContext.Fulfillments.AddAsync(fulfillment, cancellationToken);
        }
        else
        {
            fulfillment.Provider = request.Provider;
            fulfillment.TrackingCode = request.TrackingCode;
            fulfillment.Payload = metadata;
            fulfillment.Status = "COMPLETED";
            fulfillment.CompletedAt = DateTimeOffset.UtcNow;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new RewardFulfillmentDto(
            reservation.Id,
            reservation.RewardId,
            reservation.MemberId,
            fulfillment.Provider,
            fulfillment.Status,
            fulfillment.CompletedAt ?? DateTimeOffset.UtcNow,
            fulfillment.TrackingCode);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_fulfill",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "rewards.fulfilled",
            EventType = nameof(RewardFulfilledEvent),
            OccurredAt = dtoResult.FulfilledAt,
            Payload = JsonSerializer.Serialize(new RewardFulfilledEvent(
                reservation.Id,
                reservation.RewardId,
                reservation.MemberId,
                dtoResult.FulfilledAt,
                fulfillment.Provider)),
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<RewardFulfillmentDto>.Success(dtoResult);
    }

    public async Task<Result<RewardFulfillmentDto>> Handle(CancelFulfillmentCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.ReservationId}:{request.Reason}:{request.IdempotencyKey}:fulfill:cancel");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_fulfill_cancel",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<RewardFulfillmentDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardFulfillmentDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<RewardFulfillmentDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "rewards_fulfill_cancel",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var reservation = await _dbContext.Reservations.FirstOrDefaultAsync(x => x.Id == request.ReservationId, cancellationToken);
        if (reservation is null)
        {
            return Result<RewardFulfillmentDto>.Failure(Error.NotFound("Reservation not found"));
        }

        var fulfillment = await _dbContext.Fulfillments.FirstOrDefaultAsync(x => x.ReservationId == reservation.Id, cancellationToken);
        if (fulfillment is null)
        {
            return Result<RewardFulfillmentDto>.Failure(Error.NotFound("Fulfillment not found"));
        }

        fulfillment.Status = "CANCELLED";
        fulfillment.CompletedAt = DateTimeOffset.UtcNow;
        fulfillment.Payload = JsonSerializer.Serialize(new { reason = request.Reason });
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new RewardFulfillmentDto(
            reservation.Id,
            reservation.RewardId,
            reservation.MemberId,
            fulfillment.Provider,
            fulfillment.Status,
            fulfillment.CompletedAt ?? DateTimeOffset.UtcNow,
            fulfillment.TrackingCode);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_fulfill_cancel",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<RewardFulfillmentDto>.Success(dtoResult);
    }
}

public sealed record RewardFulfilledEvent(
    Guid ReservationId,
    Guid RewardId,
    Guid MemberId,
    DateTimeOffset FulfilledAt,
    string Provider)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}


