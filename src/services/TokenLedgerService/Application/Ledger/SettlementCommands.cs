using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Charisma.Common;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Application.Ledger;

public sealed record StartSettlementRunCommand(
    string Provider,
    string Currency,
    DateTimeOffset? From,
    DateTimeOffset? To,
    string IdempotencyKey,
    IDictionary<string, string>? Metadata) : IRequest<Result<SettlementRunDto>>;

public sealed record SettlementRunDto(Guid SettlementId, string Provider, decimal TotalAmount, int TransactionCount, string Status);

public sealed record SnapshotLedgerCommand(
    string Scope,
    string Currency,
    string Notes) : IRequest<Result<ReconciliationSnapshotDto>>;

public sealed record ReconciliationSnapshotDto(Guid SnapshotId, decimal TotalDebits, decimal TotalCredits, decimal Delta, DateTimeOffset SnapshotAt);

public sealed class StartSettlementRunHandler : IRequestHandler<StartSettlementRunCommand, Result<SettlementRunDto>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IHasher _hasher;

    public StartSettlementRunHandler(LedgerDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<SettlementRunDto>> Handle(StartSettlementRunCommand request, CancellationToken cancellationToken)
    {
        var from = request.From ?? DateTimeOffset.UtcNow.AddDays(-1);
        var to = request.To ?? DateTimeOffset.UtcNow;

        if (to <= from)
        {
            return Result<SettlementRunDto>.Failure(Error.Validation("To must be greater than From"));
        }

        var hash = _hasher.ComputeHash($"{request.IdempotencyKey}:{request.Provider}:{from:o}:{to:o}:{request.Currency}");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(x =>
            x.Key == request.IdempotencyKey &&
            x.Service == "ledger_settlement", cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<SettlementRunDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<SettlementRunDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<SettlementRunDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "ledger_settlement",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var transactions = await _dbContext.Transactions
            .Where(x =>
                x.Currency == request.Currency.ToUpperInvariant() &&
                x.CreatedAt >= from &&
                x.CreatedAt <= to &&
                x.Status == "POSTED")
            .ToListAsync(cancellationToken);

        var totalAmount = transactions.Sum(x => x.Amount);
        var metadataJson = request.Metadata is null or { Count: 0 }
            ? "{}"
            : JsonSerializer.Serialize(request.Metadata);

        var settlement = new SettlementRunModel
        {
            Id = Guid.NewGuid(),
            Provider = request.Provider,
            Currency = request.Currency.ToUpperInvariant(),
            Status = "COMPLETED",
            TransactionCount = transactions.Count,
            TotalAmount = totalAmount,
            Reference = $"{request.Provider}-{from:yyyyMMddHHmm}",
            Metadata = metadataJson,
            ScheduledAt = from,
            CompletedAt = DateTimeOffset.UtcNow
        };

        await _dbContext.SettlementRuns.AddAsync(settlement, cancellationToken);

        var dtoResult = new SettlementRunDto(settlement.Id, settlement.Provider, settlement.TotalAmount, settlement.TransactionCount, settlement.Status);

        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_settlement", cancellationToken);
        idempotencyRecord.CompletedAt = settlement.CompletedAt;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<SettlementRunDto>.Success(dtoResult);
    }
}

public sealed class SnapshotLedgerHandler : IRequestHandler<SnapshotLedgerCommand, Result<ReconciliationSnapshotDto>>
{
    private readonly LedgerDbContext _dbContext;

    public SnapshotLedgerHandler(LedgerDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<ReconciliationSnapshotDto>> Handle(SnapshotLedgerCommand request, CancellationToken cancellationToken)
    {
        var currency = request.Currency.ToUpperInvariant();
        var debit = await _dbContext.Postings
            .Where(x => x.Direction == "DEBIT")
            .Join(_dbContext.Journals,
                posting => posting.JournalEntryId,
                journal => journal.Id,
                (posting, journal) => new { posting, journal })
            .Where(joined => joined.journal.Currency == currency)
            .SumAsync(x => x.posting.Amount, cancellationToken);

        var credit = await _dbContext.Postings
            .Where(x => x.Direction == "CREDIT")
            .Join(_dbContext.Journals,
                posting => posting.JournalEntryId,
                journal => journal.Id,
                (posting, journal) => new { posting, journal })
            .Where(joined => joined.journal.Currency == currency)
            .SumAsync(x => x.posting.Amount, cancellationToken);

        var snapshot = new ReconciliationSnapshotModel
        {
            Id = Guid.NewGuid(),
            Scope = request.Scope,
            Currency = currency,
            TotalDebits = debit,
            TotalCredits = credit,
            Notes = request.Notes,
            SnapshotAt = DateTimeOffset.UtcNow
        };

        await _dbContext.ReconciliationSnapshots.AddAsync(snapshot, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dto = new ReconciliationSnapshotDto(snapshot.Id, snapshot.TotalDebits, snapshot.TotalCredits, snapshot.Delta, snapshot.SnapshotAt);
        return Result<ReconciliationSnapshotDto>.Success(dto);
    }
}


