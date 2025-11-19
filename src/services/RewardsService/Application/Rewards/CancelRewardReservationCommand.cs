using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.RewardsService.Application.Ledger;
using Charisma.RewardsService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.RewardsService.Application.Rewards;

public sealed record CancelRewardReservationCommand(
    Guid ReservationId,
    string Reason,
    string IdempotencyKey) : IRequest<Result<RewardReservationCancelledEvent>>;

public sealed class CancelRewardReservationHandler : IRequestHandler<CancelRewardReservationCommand, Result<RewardReservationCancelledEvent>>
{
    private readonly RewardsDbContext _dbContext;
    private readonly ILedgerClient _ledgerClient;
    private readonly IHasher _hasher;

    public CancelRewardReservationHandler(RewardsDbContext dbContext, ILedgerClient ledgerClient, IHasher hasher)
    {
        _dbContext = dbContext;
        _ledgerClient = ledgerClient;
        _hasher = hasher;
    }

    public async Task<Result<RewardReservationCancelledEvent>> Handle(CancelRewardReservationCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.ReservationId}:{request.Reason}:{request.IdempotencyKey}:cancel");
        var existing = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "rewards_cancel_reservation", cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<RewardReservationCancelledEvent>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardReservationCancelledEvent>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<RewardReservationCancelledEvent>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "rewards_cancel_reservation",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var reservation = await _dbContext.Reservations.FirstOrDefaultAsync(x => x.Id == request.ReservationId, cancellationToken);
        if (reservation is null)
        {
            return Result<RewardReservationCancelledEvent>.Failure(Error.NotFound("Reservation not found"));
        }

        if (reservation.Status == "CAPTURED")
        {
            return Result<RewardReservationCancelledEvent>.Failure(Error.Conflict("Reservation already captured"));
        }

        if (reservation.Status == "CANCELLED")
        {
            return Result<RewardReservationCancelledEvent>.Success(new RewardReservationCancelledEvent(
                reservation.Id,
                reservation.RewardId,
                reservation.MemberId,
                reservation.RedeemedAt ?? DateTimeOffset.UtcNow,
                request.Reason));
        }

        var ledgerResult = await _ledgerClient.ReleaseReservationAsync(reservation.LedgerReservationId, request.IdempotencyKey, cancellationToken);
        if (!ledgerResult.IsSuccess)
        {
            return Result<RewardReservationCancelledEvent>.Failure(ledgerResult.Error ?? Error.Validation("Ledger release failed"));
        }

        var reward = await _dbContext.Rewards.FirstAsync(x => x.Id == reservation.RewardId, cancellationToken);
        reward.Inventory += reservation.Quantity;

        reservation.Status = "CANCELLED";
        reservation.RedeemedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var cancelled = new RewardReservationCancelledEvent(
            reservation.Id,
            reservation.RewardId,
            reservation.MemberId,
            reservation.RedeemedAt.Value,
            request.Reason);

        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "rewards_cancel_reservation", cancellationToken);

        idempotencyRecord.CompletedAt = DateTimeOffset.UtcNow;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(cancelled);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "rewards.reservations.cancelled",
            EventType = nameof(RewardReservationCancelledEvent),
            Payload = JsonSerializer.Serialize(cancelled),
            OccurredAt = cancelled.CancelledAt,
            SchemaVersion = cancelled.SchemaVersion
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<RewardReservationCancelledEvent>.Success(cancelled);
    }
}


