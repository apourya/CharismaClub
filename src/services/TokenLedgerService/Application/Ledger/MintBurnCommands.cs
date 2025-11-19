using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Application.Ledger;

public sealed record MintAssetCommand(
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    string Reason,
    string IdempotencyKey,
    string? CorrelationId,
    string? CausationId) : IRequest<Result<JournalEntryPostedEvent>>;

public sealed record BurnAssetCommand(
    Guid SourceAccountId,
    decimal Amount,
    string Currency,
    string Reason,
    string IdempotencyKey,
    string? CorrelationId,
    string? CausationId) : IRequest<Result<JournalEntryPostedEvent>>;

public sealed class MintAssetHandler : IRequestHandler<MintAssetCommand, Result<JournalEntryPostedEvent>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IMediator _mediator;

    public MintAssetHandler(LedgerDbContext dbContext, IMediator mediator)
    {
        _dbContext = dbContext;
        _mediator = mediator;
    }

    public async Task<Result<JournalEntryPostedEvent>> Handle(MintAssetCommand request, CancellationToken cancellationToken)
    {
        if (request.Amount <= 0)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Amount must be positive"));
        }

        var destination = await _dbContext.Accounts.FirstOrDefaultAsync(x => x.Id == request.DestinationAccountId, cancellationToken);
        if (destination is null)
        {
            return Result<JournalEntryPostedEvent>.Failure(new Error("ERR_ACCOUNT_NOT_FOUND", "Destination account not found", 404));
        }

        if (!string.Equals(destination.Currency, request.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Account currency mismatch"));
        }

        var treasury = await GetOrCreateSystemAccountAsync(Guid.Empty, destination.Currency, "TREASURY", cancellationToken);

        var metadata = new Dictionary<string, string>
        {
            ["type"] = "mint",
            ["destinationAccount"] = destination.Id.ToString()
        };

        var journalResult = await _mediator.Send(new PostJournalEntryCommand(
            $"MINT-{request.IdempotencyKey}",
            destination.Currency,
            request.Reason,
            request.IdempotencyKey,
            "MINT",
            new[]
            {
                new PostJournalEntryLine(treasury.Id, "DEBIT", request.Amount, "treasury"),
                new PostJournalEntryLine(destination.Id, "CREDIT", request.Amount, "mint")
            },
            request.CorrelationId,
            request.CausationId,
            metadata), cancellationToken);

        if (!journalResult.IsSuccess)
        {
            return journalResult;
        }

        var mintedEvent = new ChtMintedEvent(destination.Id, journalResult.Value!.JournalId, request.Amount, DateTimeOffset.UtcNow);
        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "ledger.chttoken.minted",
            EventType = nameof(ChtMintedEvent),
            Payload = JsonSerializer.Serialize(mintedEvent),
            OccurredAt = mintedEvent.MintedAt,
            SchemaVersion = mintedEvent.SchemaVersion
        });
        await _dbContext.SaveChangesAsync(cancellationToken);
        return journalResult;
    }

    private async Task<LedgerAccountModel> GetOrCreateSystemAccountAsync(Guid ownerId, string currency, string kind, CancellationToken cancellationToken)
    {
        var existing = await _dbContext.Accounts.FirstOrDefaultAsync(
            x => x.OwnerId == ownerId && x.Currency == currency && x.Kind == kind,
            cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var account = new LedgerAccountModel
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Currency = currency,
            Kind = kind,
            CreatedAt = DateTimeOffset.UtcNow
        };
        await _dbContext.Accounts.AddAsync(account, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return account;
    }
}

public sealed class BurnAssetHandler : IRequestHandler<BurnAssetCommand, Result<JournalEntryPostedEvent>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IMediator _mediator;

    public BurnAssetHandler(LedgerDbContext dbContext, IMediator mediator)
    {
        _dbContext = dbContext;
        _mediator = mediator;
    }

    public async Task<Result<JournalEntryPostedEvent>> Handle(BurnAssetCommand request, CancellationToken cancellationToken)
    {
        if (request.Amount <= 0)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Amount must be positive"));
        }

        var source = await _dbContext.Accounts.FirstOrDefaultAsync(x => x.Id == request.SourceAccountId, cancellationToken);
        if (source is null)
        {
            return Result<JournalEntryPostedEvent>.Failure(new Error("ERR_ACCOUNT_NOT_FOUND", "Source account not found", 404));
        }

        if (!string.Equals(source.Currency, request.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Account currency mismatch"));
        }

        var sink = await GetOrCreateSystemAccountAsync(Guid.Parse("00000000-0000-0000-0000-00000000000B"), source.Currency, "BURN", cancellationToken);

        var metadata = new Dictionary<string, string>
        {
            ["type"] = "burn",
            ["sourceAccount"] = source.Id.ToString()
        };

        var journalResult = await _mediator.Send(new PostJournalEntryCommand(
            $"BURN-{request.IdempotencyKey}",
            source.Currency,
            request.Reason,
            request.IdempotencyKey,
            "BURN",
            new[]
            {
                new PostJournalEntryLine(source.Id, "DEBIT", request.Amount, "burn"),
                new PostJournalEntryLine(sink.Id, "CREDIT", request.Amount, "burn-sink")
            },
            request.CorrelationId,
            request.CausationId,
            metadata), cancellationToken);

        if (!journalResult.IsSuccess)
        {
            return journalResult;
        }

        var burnedEvent = new ChtBurnedEvent(source.Id, journalResult.Value!.JournalId, request.Amount, DateTimeOffset.UtcNow);
        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "ledger.chttoken.burned",
            EventType = nameof(ChtBurnedEvent),
            Payload = JsonSerializer.Serialize(burnedEvent),
            OccurredAt = burnedEvent.BurnedAt,
            SchemaVersion = burnedEvent.SchemaVersion
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return journalResult;
    }

    private async Task<LedgerAccountModel> GetOrCreateSystemAccountAsync(Guid ownerId, string currency, string kind, CancellationToken cancellationToken)
    {
        var existing = await _dbContext.Accounts.FirstOrDefaultAsync(
            x => x.OwnerId == ownerId && x.Currency == currency && x.Kind == kind,
            cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var account = new LedgerAccountModel
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Currency = currency,
            Kind = kind,
            CreatedAt = DateTimeOffset.UtcNow
        };
        await _dbContext.Accounts.AddAsync(account, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return account;
    }
}


