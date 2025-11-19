using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Application.Ledger;

public sealed record PostJournalEntryCommand(
    string Reference,
    string Currency,
    string Description,
    string IdempotencyKey,
    string TransactionType,
    IReadOnlyCollection<PostJournalEntryLine> Lines,
    string? CorrelationId,
    string? CausationId,
    IDictionary<string, string>? Metadata) : IRequest<Result<JournalEntryPostedEvent>>;

public sealed record PostJournalEntryLine(Guid AccountId, string Direction, decimal Amount, string? Memo = null);

public sealed class PostJournalEntryHandler : IRequestHandler<PostJournalEntryCommand, Result<JournalEntryPostedEvent>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IHasher _hasher;

    public PostJournalEntryHandler(LedgerDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<JournalEntryPostedEvent>> Handle(PostJournalEntryCommand request, CancellationToken cancellationToken)
    {
        if (request.Lines is null || request.Lines.Count < 2)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("At least two postings are required"));
        }

        var normalizedCurrency = request.Currency.ToUpperInvariant();
        var normalizedLines = request.Lines
            .Select(line => line with { Direction = line.Direction.ToUpperInvariant() })
            .ToList();

        if (normalizedLines.Any(line => line.Amount <= 0))
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Posting amounts must be positive"));
        }

        if (normalizedLines.Any(line => line.Direction is not ("DEBIT" or "CREDIT")))
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Posting direction must be DEBIT or CREDIT"));
        }

        var debitTotal = normalizedLines.Where(x => x.Direction == "DEBIT").Sum(x => x.Amount);
        var creditTotal = normalizedLines.Where(x => x.Direction == "CREDIT").Sum(x => x.Amount);
        if (debitTotal != creditTotal)
        {
            return Result<JournalEntryPostedEvent>.Failure(new Error("ERR_LEDGER_NOT_BALANCED", "Journal entry is not balanced", 422));
        }

        var accountIds = normalizedLines.Select(x => x.AccountId).Distinct().ToList();
        var accounts = await _dbContext.Accounts
            .Where(x => accountIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        if (accounts.Count != accountIds.Count)
        {
            return Result<JournalEntryPostedEvent>.Failure(new Error("ERR_ACCOUNT_NOT_FOUND", "One or more accounts were not found", 404));
        }

        if (accounts.Values.Any(x => x.Currency != normalizedCurrency))
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("All postings must use accounts with the same currency"));
        }

        var payloadSignature = string.Join(
            '|',
            normalizedLines
                .OrderBy(x => x.AccountId)
                .ThenBy(x => x.Direction)
                .Select(x => $"{x.AccountId}:{x.Direction}:{x.Amount}"));
        var hash = _hasher.ComputeHash($"{request.IdempotencyKey}:{request.Reference}:{payloadSignature}");

        var existing = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_post_journal", cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<JournalEntryPostedEvent>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<JournalEntryPostedEvent>(existing.ResponsePayload);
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
                Service = "ledger_post_journal",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var metadataJson = request.Metadata is null or { Count: 0 }
            ? "{}"
            : JsonSerializer.Serialize(request.Metadata);

        var journal = new JournalEntryModel
        {
            Id = Guid.NewGuid(),
            Reference = request.Reference,
            Currency = normalizedCurrency,
            Description = request.Description,
            OccurredAt = DateTimeOffset.UtcNow,
            IdempotencyKey = request.IdempotencyKey,
            CorrelationId = request.CorrelationId,
            CausationId = request.CausationId,
            Metadata = metadataJson,
            Postings = normalizedLines.Select(line => new LedgerPostingModel
            {
                Id = Guid.NewGuid(),
                AccountId = line.AccountId,
                Amount = line.Amount,
                Direction = line.Direction,
                Memo = line.Memo
            }).ToList()
        };

        var transaction = new LedgerTransactionModel
        {
            Id = Guid.NewGuid(),
            Type = request.TransactionType.ToUpperInvariant(),
            Status = "POSTED",
            Currency = normalizedCurrency,
            Amount = debitTotal,
            Reference = request.Reference,
            Description = request.Description,
            IdempotencyKey = request.IdempotencyKey,
            CorrelationId = request.CorrelationId,
            CausationId = request.CausationId,
            JournalEntryId = journal.Id,
            CreatedAt = DateTimeOffset.UtcNow,
            CompletedAt = DateTimeOffset.UtcNow
        };

        await _dbContext.Journals.AddAsync(journal, cancellationToken);
        await _dbContext.Transactions.AddAsync(transaction, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new JournalEntryPostedEvent(
            journal.Id,
            journal.Reference,
            journal.Currency,
            debitTotal,
            journal.Postings.Select(p => new LedgerPostingDto(p.Id, p.AccountId, p.Amount, p.Direction)).ToList().AsReadOnly(),
            journal.OccurredAt);

        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_post_journal", cancellationToken);
        idempotencyRecord.CompletedAt = DateTimeOffset.UtcNow;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "ledger.journal.posted",
            EventType = nameof(JournalEntryPostedEvent),
            Payload = JsonSerializer.Serialize(dtoResult),
            OccurredAt = dtoResult.PostedAt,
            SchemaVersion = dtoResult.SchemaVersion
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<JournalEntryPostedEvent>.Success(dtoResult);
    }
}


