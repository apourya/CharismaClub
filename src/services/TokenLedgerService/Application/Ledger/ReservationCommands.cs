using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Application.Ledger;

public sealed record ReservePointsCommand(
    Guid MemberId,
    decimal Amount,
    string Currency,
    string Reason,
    DateTimeOffset ExpiresAt,
    string Reference,
    IDictionary<string, string>? Metadata,
    string IdempotencyKey,
    CorrelationContext Context) : IRequest<Result<ReservationCreatedEvent>>;

public sealed record ConfirmReservationCommand(
    Guid ReservationId,
    string IdempotencyKey,
    CorrelationContext Context) : IRequest<Result<JournalEntryPostedEvent>>;

public sealed record ReleaseReservationCommand(
    Guid ReservationId,
    string IdempotencyKey,
    CorrelationContext Context) : IRequest<Result<ReservationReleasedEvent>>;

public sealed class ReservePointsHandler : IRequestHandler<ReservePointsCommand, Result<ReservationCreatedEvent>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IHasher _hasher;

    public ReservePointsHandler(LedgerDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<ReservationCreatedEvent>> Handle(ReservePointsCommand request, CancellationToken cancellationToken)
    {
        var metadataSignature = request.Metadata is null or { Count: 0 }
            ? string.Empty
            : string.Join("|", request.Metadata.OrderBy(x => x.Key).Select(x => $"{x.Key}:{x.Value}"));
        var hash = _hasher.ComputeHash($"{request.MemberId}:{request.Amount}:{request.Currency}:{request.Reference}:{metadataSignature}:{request.IdempotencyKey}:reserve");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(x =>
            x.Key == request.IdempotencyKey &&
            x.Service == "ledger_reserve", cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
                return Result<ReservationCreatedEvent>.Failure(Error.Conflict("Idempotency hash mismatch"));

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<ReservationCreatedEvent>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<ReservationCreatedEvent>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "ledger_reserve",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var wallet = await _dbContext.Accounts.FirstOrDefaultAsync(x =>
            x.OwnerId == request.MemberId &&
            x.Currency == request.Currency &&
            x.Kind == "WALLET", cancellationToken);

        if (wallet is null)
        {
            return Result<ReservationCreatedEvent>.Failure(Error.NotFound("Wallet not found"));
        }

        var snapshot = await WalletBalanceCalculator.CreateAsync(_dbContext, request.MemberId, request.Currency, cancellationToken);
        if (snapshot.Available < request.Amount)
        {
            return Result<ReservationCreatedEvent>.Failure(new Error("ERR_INSUFFICIENT_FUNDS", "Insufficient available balance", 409));
        }

        var metadataJson = request.Metadata is null or { Count: 0 }
            ? "{}"
            : JsonSerializer.Serialize(request.Metadata);

        var reservation = new ReservationModel
        {
            Id = Guid.NewGuid(),
            MemberId = request.MemberId,
            Amount = request.Amount,
            Currency = request.Currency,
            Reason = request.Reason,
            ExpiresAt = request.ExpiresAt,
            Status = "ACTIVE",
            Reference = request.Reference,
            IdempotencyKey = request.IdempotencyKey,
            CorrelationId = request.Context.CorrelationId.ToString(),
            Metadata = metadataJson,
            JournalEntryId = Guid.Empty,
            CreatedAt = DateTimeOffset.UtcNow
        };

        await _dbContext.Reservations.AddAsync(reservation, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new ReservationCreatedEvent(
            reservation.Id,
            reservation.MemberId,
            reservation.Amount,
            reservation.Currency,
            reservation.Reason,
            reservation.ExpiresAt);

        var record = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_reserve", cancellationToken);

        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<ReservationCreatedEvent>.Success(dtoResult);
    }
}

public sealed class ConfirmReservationHandler : IRequestHandler<ConfirmReservationCommand, Result<JournalEntryPostedEvent>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IHasher _hasher;

    public ConfirmReservationHandler(LedgerDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<JournalEntryPostedEvent>> Handle(ConfirmReservationCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.ReservationId}:{request.IdempotencyKey}:capture");
        var existingRecord = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_capture", cancellationToken);

        if (existingRecord is not null)
        {
            if (existingRecord.Hash != hash)
            {
                return Result<JournalEntryPostedEvent>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existingRecord.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<JournalEntryPostedEvent>(existingRecord.ResponsePayload);
                if (dto is not null)
                {
                    return Result<JournalEntryPostedEvent>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "ledger_capture",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var reservation = await _dbContext.Reservations.FirstOrDefaultAsync(x => x.Id == request.ReservationId, cancellationToken);
        if (reservation is null)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.NotFound("Reservation not found"));
        }

        if (reservation.Status == "CAPTURED" || reservation.Status == "CONFIRMED")
        {
            var existingJournal = await _dbContext.Journals
                .Include(x => x.Postings)
                .FirstAsync(x => x.Id == reservation.JournalEntryId, cancellationToken);
            var postings = existingJournal.Postings
                .Select(p => new LedgerPostingDto(p.Id, p.AccountId, p.Amount, p.Direction))
                .ToList()
                .AsReadOnly();
            return Result<JournalEntryPostedEvent>.Success(new JournalEntryPostedEvent(
                existingJournal.Id,
                existingJournal.Reference,
                existingJournal.Currency,
                reservation.Amount,
                postings,
                existingJournal.OccurredAt));
        }

        if (reservation.Status == "RELEASED")
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Conflict("Reservation already released"));
        }

        if (reservation.ExpiresAt < DateTimeOffset.UtcNow && reservation.Status == "ACTIVE")
        {
            reservation.Status = "EXPIRED";
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Reservation expired"));
        }

        var wallet = await _dbContext.Accounts.FirstAsync(x => x.OwnerId == reservation.MemberId && x.Currency == reservation.Currency && x.Kind == "WALLET", cancellationToken);
        var rewardsClearing = await _dbContext.Accounts.FirstOrDefaultAsync(x => x.OwnerId == Guid.Parse("00000000-0000-0000-0000-000000000001") && x.Currency == reservation.Currency && x.Kind == "REWARD_CLEARING", cancellationToken);

        if (rewardsClearing is null)
        {
            rewardsClearing = new LedgerAccountModel
            {
                Id = Guid.NewGuid(),
                OwnerId = Guid.Parse("00000000-0000-0000-0000-000000000001"),
                Currency = reservation.Currency,
                Kind = "REWARD_CLEARING",
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _dbContext.Accounts.AddAsync(rewardsClearing, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var journal = new JournalEntryModel
        {
            Id = Guid.NewGuid(),
            Reference = reservation.Reference ?? $"CAP-{reservation.Id}",
            Currency = reservation.Currency,
            Description = reservation.Reason,
            OccurredAt = DateTimeOffset.UtcNow,
            IdempotencyKey = request.IdempotencyKey,
            CorrelationId = request.Context.CorrelationId.ToString(),
            CausationId = request.Context.CausationId.ToString(),
            Metadata = reservation.Metadata,
            Postings = new List<LedgerPostingModel>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    AccountId = wallet.Id,
                    Amount = reservation.Amount,
                    Direction = "DEBIT"
                },
                new()
                {
                    Id = Guid.NewGuid(),
                    AccountId = rewardsClearing.Id,
                    Amount = reservation.Amount,
                    Direction = "CREDIT"
                }
            }
        };

        await _dbContext.Journals.AddAsync(journal, cancellationToken);
        reservation.Status = "CONFIRMED";
        reservation.JournalEntryId = journal.Id;
        reservation.RedeemedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var captureDto = new JournalEntryPostedEvent(
            journal.Id,
            journal.Reference,
            journal.Currency,
            reservation.Amount,
            journal.Postings.Select(p => new LedgerPostingDto(p.Id, p.AccountId, p.Amount, p.Direction)).ToList().AsReadOnly(),
            journal.OccurredAt);

        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_capture", cancellationToken);
        idempotencyRecord.CompletedAt = DateTimeOffset.UtcNow;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(captureDto);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<JournalEntryPostedEvent>.Success(captureDto);
    }
}

public sealed class ReleaseReservationHandler : IRequestHandler<ReleaseReservationCommand, Result<ReservationReleasedEvent>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IHasher _hasher;

    public ReleaseReservationHandler(LedgerDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<ReservationReleasedEvent>> Handle(ReleaseReservationCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.ReservationId}:{request.IdempotencyKey}:release");
        var existingRecord = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_release", cancellationToken);

        if (existingRecord is not null)
        {
            if (existingRecord.Hash != hash)
            {
                return Result<ReservationReleasedEvent>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existingRecord.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<ReservationReleasedEvent>(existingRecord.ResponsePayload);
                if (dto is not null)
                {
                    return Result<ReservationReleasedEvent>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "ledger_release",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var reservation = await _dbContext.Reservations.FirstOrDefaultAsync(x => x.Id == request.ReservationId, cancellationToken);
        if (reservation is null)
        {
            return Result<ReservationReleasedEvent>.Failure(Error.NotFound("Reservation not found"));
        }

        if (reservation.Status == "RELEASED")
        {
            return Result<ReservationReleasedEvent>.Success(new ReservationReleasedEvent(
                reservation.Id,
                reservation.MemberId,
                reservation.Amount,
                reservation.Currency,
                reservation.Reason,
                reservation.RedeemedAt ?? reservation.ExpiresAt));
        }

        if (reservation.Status == "CONFIRMED")
        {
            return Result<ReservationReleasedEvent>.Failure(Error.Conflict("Reservation already captured"));
        }

        reservation.Status = "RELEASED";
        reservation.RedeemedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var released = new ReservationReleasedEvent(
            reservation.Id,
            reservation.MemberId,
            reservation.Amount,
            reservation.Currency,
            reservation.Reason,
            reservation.RedeemedAt.Value);

        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_release", cancellationToken);
        idempotencyRecord.CompletedAt = reservation.RedeemedAt;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(released);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "ledger.reservations.released",
            EventType = nameof(ReservationReleasedEvent),
            Payload = JsonSerializer.Serialize(released),
            OccurredAt = released.ReleasedAt,
            SchemaVersion = released.SchemaVersion
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<ReservationReleasedEvent>.Success(released);
    }
}

