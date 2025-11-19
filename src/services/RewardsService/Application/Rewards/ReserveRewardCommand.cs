using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.RewardsService.Application.Ledger;
using Charisma.RewardsService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.RewardsService.Application.Rewards;

public sealed record ReserveRewardCommand(
    Guid RewardId,
    Guid MemberId,
    int Quantity,
    string Reason,
    DateTimeOffset ExpiresAt,
    string IdempotencyKey) : IRequest<Result<RewardReservationDto>>;

public sealed record RewardReservationDto(
    Guid ReservationId,
    Guid RewardId,
    Guid MemberId,
    int Quantity,
    decimal TotalCost,
    string Currency,
    Guid LedgerReservationId,
    string Status);

public sealed class ReserveRewardHandler : IRequestHandler<ReserveRewardCommand, Result<RewardReservationDto>>
{
    private readonly RewardsDbContext _dbContext;
    private readonly IHasher _hasher;
    private readonly ILedgerClient _ledgerClient;

    public ReserveRewardHandler(RewardsDbContext dbContext, IHasher hasher, ILedgerClient ledgerClient)
    {
        _dbContext = dbContext;
        _hasher = hasher;
        _ledgerClient = ledgerClient;
    }

    public async Task<Result<RewardReservationDto>> Handle(ReserveRewardCommand request, CancellationToken cancellationToken)
    {
        if (request.Quantity <= 0)
        {
            return Result<RewardReservationDto>.Failure(Error.Validation("Quantity must be positive"));
        }

        var hash = _hasher.ComputeHash($"{request.RewardId}:{request.MemberId}:{request.Quantity}:{request.IdempotencyKey}:reserve");
        var existing = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "rewards_reserve", cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<RewardReservationDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardReservationDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<RewardReservationDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "rewards_reserve",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var reward = await _dbContext.Rewards.FirstOrDefaultAsync(x => x.Id == request.RewardId, cancellationToken);
        if (reward is null)
        {
            return Result<RewardReservationDto>.Failure(Error.NotFound("Reward not found"));
        }

        if (reward.Inventory < request.Quantity)
        {
            return Result<RewardReservationDto>.Failure(Error.Validation("Insufficient inventory for reward"));
        }

        var totalCost = reward.Cost * request.Quantity;
        var ledgerResult = await _ledgerClient.ReservePointsAsync(
            request.MemberId,
            totalCost,
            reward.Currency,
            request.Reason,
            request.ExpiresAt,
            request.IdempotencyKey,
            cancellationToken);

        if (!ledgerResult.IsSuccess || ledgerResult.Value is null)
        {
            return Result<RewardReservationDto>.Failure(ledgerResult.Error ?? Error.Validation("Ledger reservation failed"));
        }

        reward.Inventory -= request.Quantity;
        var reservation = new RewardReservationModel
        {
            Id = Guid.NewGuid(),
            RewardId = reward.Id,
            MemberId = request.MemberId,
            LedgerReservationId = ledgerResult.Value.ReservationId,
            Quantity = request.Quantity,
            ReservedAt = DateTimeOffset.UtcNow,
            Currency = reward.Currency,
            TotalCost = totalCost,
            Status = "ACTIVE"
        };

        await _dbContext.Reservations.AddAsync(reservation, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new RewardReservationDto(
            reservation.Id,
            reservation.RewardId,
            reservation.MemberId,
            reservation.Quantity,
            reservation.TotalCost,
            reservation.Currency,
            reservation.LedgerReservationId,
            reservation.Status);

        var record = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "rewards_reserve", cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "rewards.reserved",
            EventType = nameof(RewardReservedEvent),
            OccurredAt = DateTimeOffset.UtcNow,
            Payload = JsonSerializer.Serialize(new RewardReservedEvent(
                reservation.Id,
                reservation.RewardId,
                reservation.MemberId,
                reservation.Quantity,
                reservation.ReservedAt)),
            SchemaVersion = "1.0.0"
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<RewardReservationDto>.Success(dtoResult);
    }
}


