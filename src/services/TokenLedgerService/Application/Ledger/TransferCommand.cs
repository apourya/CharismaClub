using System.Linq;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Application.Ledger;

public sealed record TransferCommand(
    Guid SourceAccountId,
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    string Reference,
    string? Description,
    string IdempotencyKey,
    string? CorrelationId,
    string? CausationId) : IRequest<Result<JournalEntryPostedEvent>>;

public sealed class TransferHandler : IRequestHandler<TransferCommand, Result<JournalEntryPostedEvent>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IMediator _mediator;

    public TransferHandler(LedgerDbContext dbContext, IMediator mediator)
    {
        _dbContext = dbContext;
        _mediator = mediator;
    }

    public async Task<Result<JournalEntryPostedEvent>> Handle(TransferCommand request, CancellationToken cancellationToken)
    {
        if (request.Amount <= 0)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Amount must be positive"));
        }

        if (request.SourceAccountId == request.DestinationAccountId)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Source and destination accounts must differ"));
        }

        var accounts = await _dbContext.Accounts
            .Where(x => x.Id == request.SourceAccountId || x.Id == request.DestinationAccountId)
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        if (!accounts.ContainsKey(request.SourceAccountId) || !accounts.ContainsKey(request.DestinationAccountId))
        {
            return Result<JournalEntryPostedEvent>.Failure(new Error("ERR_ACCOUNT_NOT_FOUND", "One or more accounts were not found", 404));
        }

        var normalizedCurrency = request.Currency.ToUpperInvariant();
        if (accounts[request.SourceAccountId].Currency != normalizedCurrency ||
            accounts[request.DestinationAccountId].Currency != normalizedCurrency)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation("Account currency mismatch"));
        }

        var metadata = new Dictionary<string, string>
        {
            ["type"] = "transfer",
            ["sourceAccount"] = request.SourceAccountId.ToString(),
            ["destinationAccount"] = request.DestinationAccountId.ToString()
        };

        var postCommand = new PostJournalEntryCommand(
            request.Reference,
            normalizedCurrency,
            request.Description ?? "Transfer",
            request.IdempotencyKey,
            "TRANSFER",
            new[]
            {
                new PostJournalEntryLine(request.SourceAccountId, "DEBIT", request.Amount, "transfer-source"),
                new PostJournalEntryLine(request.DestinationAccountId, "CREDIT", request.Amount, "transfer-destination")
            },
            request.CorrelationId,
            request.CausationId,
            metadata);

        return await _mediator.Send(postCommand, cancellationToken);
    }
}


