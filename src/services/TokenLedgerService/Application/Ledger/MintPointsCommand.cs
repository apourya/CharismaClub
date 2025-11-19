using System.Text.Json;
using System.Linq;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Application.Ledger;

public sealed record MintPointsCommand(
    Guid MemberId,
    decimal Amount,
    string Currency,
    string Reason,
    string IdempotencyKey,
    CorrelationContext Context) : IRequest<Result<JournalEntryPostedEvent>>;

public sealed class MintPointsHandler : IRequestHandler<MintPointsCommand, Result<JournalEntryPostedEvent>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IHasher _hasher;

    public MintPointsHandler(LedgerDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<JournalEntryPostedEvent>> Handle(MintPointsCommand request, CancellationToken cancellationToken)
    {
        if (request.Amount <= 0)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Amount must be positive"));
        }

        var payloadHash = _hasher.ComputeHash($"{request.MemberId}:{request.Amount}:{request.Currency}:{request.IdempotencyKey}");

        var existing = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger", cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != payloadHash)
            {
                return Result<JournalEntryPostedEvent>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrEmpty(existing.ResponsePayload))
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
                Service = "ledger",
                Hash = payloadHash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var memberWallet = await _dbContext.Accounts.FirstOrDefaultAsync(x =>
            x.OwnerId == request.MemberId &&
            x.Currency == request.Currency &&
            x.Kind == "WALLET", cancellationToken);

        if (memberWallet is null)
        {
            memberWallet = new LedgerAccountModel
            {
                Id = Guid.NewGuid(),
                OwnerId = request.MemberId,
                Currency = request.Currency,
                Kind = "WALLET",
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _dbContext.Accounts.AddAsync(memberWallet, cancellationToken);
        }

        var treasury = await _dbContext.Accounts.FirstOrDefaultAsync(x =>
            x.OwnerId == Guid.Empty &&
            x.Currency == request.Currency &&
            x.Kind == "TREASURY", cancellationToken);

        if (treasury is null)
        {
            treasury = new LedgerAccountModel
            {
                Id = Guid.NewGuid(),
                OwnerId = Guid.Empty,
                Currency = request.Currency,
                Kind = "TREASURY",
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _dbContext.Accounts.AddAsync(treasury, cancellationToken);
        }

        var journal = new JournalEntryModel
        {
            Id = Guid.NewGuid(),
            Reference = $"MINT-{request.IdempotencyKey}",
            Currency = request.Currency,
            Description = request.Reason,
            OccurredAt = DateTimeOffset.UtcNow,
            Postings = new List<LedgerPostingModel>()
        };

        journal.Postings.Add(new LedgerPostingModel
        {
            Id = Guid.NewGuid(),
            AccountId = treasury.Id,
            Amount = request.Amount,
            Direction = "DEBIT"
        });
        journal.Postings.Add(new LedgerPostingModel
        {
            Id = Guid.NewGuid(),
            AccountId = memberWallet.Id,
            Amount = request.Amount,
            Direction = "CREDIT"
        });

        var debit = journal.Postings.Where(x => x.Direction == "DEBIT").Sum(x => x.Amount);
        var credit = journal.Postings.Where(x => x.Direction == "CREDIT").Sum(x => x.Amount);
        if (debit != credit)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Journal entry is not balanced"));
        }

        await _dbContext.Journals.AddAsync(journal, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var postings = journal.Postings
            .Select(p => new LedgerPostingDto(p.Id, p.AccountId, p.Amount, p.Direction))
            .ToList()
            .AsReadOnly();
        var dtoResult = new JournalEntryPostedEvent(
            journal.Id,
            journal.Reference,
            journal.Currency,
            request.Amount,
            postings,
            journal.OccurredAt);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(x => x.Key == request.IdempotencyKey, cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<JournalEntryPostedEvent>.Success(dtoResult);
    }
}

