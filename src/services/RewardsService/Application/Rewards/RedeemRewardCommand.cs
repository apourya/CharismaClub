using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.RewardsService.Application.Ledger;
using Charisma.RewardsService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.RewardsService.Application.Rewards;

public sealed record RedeemRewardCommand(
    Guid ReservationId,
    string IdempotencyKey) : IRequest<Result<RewardRedemptionDto>>;

public sealed record RewardRedemptionDto(
    Guid ReservationId,
    Guid RewardId,
    Guid MemberId,
    Guid LedgerReservationId,
    Guid CaptureJournalId,
    DateTimeOffset RedeemedAt);

public sealed class RedeemRewardHandler : IRequestHandler<RedeemRewardCommand, Result<RewardRedemptionDto>>
{
    private readonly RewardsDbContext _dbContext;
    private readonly IHasher _hasher;
    private readonly ILedgerClient _ledgerClient;

    public RedeemRewardHandler(RewardsDbContext dbContext, IHasher hasher, ILedgerClient ledgerClient)
    {
        _dbContext = dbContext;
        _hasher = hasher;
        _ledgerClient = ledgerClient;
    }

    public async Task<Result<RewardRedemptionDto>> Handle(RedeemRewardCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.ReservationId}:{request.IdempotencyKey}:redeem");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(x =>
            x.Service == "rewards_redeem" && x.Key == request.IdempotencyKey, cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<RewardRedemptionDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardRedemptionDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<RewardRedemptionDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "rewards_redeem",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var reservation = await _dbContext.Reservations.FirstOrDefaultAsync(x => x.Id == request.ReservationId, cancellationToken);
        if (reservation is null)
        {
            return Result<RewardRedemptionDto>.Failure(Error.NotFound("Reservation not found"));
        }

        if (reservation.Status == "CAPTURED")
        {
            var dto = new RewardRedemptionDto(
                reservation.Id,
                reservation.RewardId,
                reservation.MemberId,
                reservation.LedgerReservationId,
                reservation.CaptureJournalId ?? Guid.Empty,
                reservation.RedeemedAt ?? reservation.ReservedAt);
            return Result<RewardRedemptionDto>.Success(dto);
        }

        var captureResult = await _ledgerClient.CaptureReservationAsync(
            reservation.LedgerReservationId,
            request.IdempotencyKey,
            cancellationToken);

        if (!captureResult.IsSuccess || captureResult.Value is null)
        {
            return Result<RewardRedemptionDto>.Failure(captureResult.Error ?? Error.Validation("Ledger capture failed"));
        }

        reservation.Status = "CAPTURED";
        reservation.CaptureJournalId = captureResult.Value.JournalId;
        reservation.RedeemedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new RewardRedemptionDto(
            reservation.Id,
            reservation.RewardId,
            reservation.MemberId,
            reservation.LedgerReservationId,
            reservation.CaptureJournalId ?? Guid.Empty,
            reservation.RedeemedAt!.Value);

        var record = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "rewards_redeem", cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "rewards.redeemed",
            EventType = nameof(RewardRedeemedEvent),
            OccurredAt = dtoResult.RedeemedAt,
            Payload = JsonSerializer.Serialize(new RewardRedeemedEvent(
                reservation.Id,
                reservation.RewardId,
                reservation.MemberId,
                dtoResult.RedeemedAt)),
            SchemaVersion = "1.0.0"
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<RewardRedemptionDto>.Success(dtoResult);
    }
}

public sealed record RewardRedeemedEvent(
    Guid ReservationId,
    Guid RewardId,
    Guid MemberId,
    DateTimeOffset RedeemedAt);


