using System.Collections.Generic;
using Charisma.Common;
using Charisma.Contracts.Events;
using MediatR;

namespace Charisma.TokenLedgerService.Application.Ledger;

public sealed record ApplyFeeCommand(
    Guid SourceAccountId,
    Guid FeeAccountId,
    decimal Amount,
    string Currency,
    string Reason,
    string IdempotencyKey,
    string? CorrelationId,
    string? CausationId) : IRequest<Result<JournalEntryPostedEvent>>;

public sealed class ApplyFeeHandler : IRequestHandler<ApplyFeeCommand, Result<JournalEntryPostedEvent>>
{
    private readonly IMediator _mediator;

    public ApplyFeeHandler(IMediator mediator)
    {
        _mediator = mediator;
    }

    public Task<Result<JournalEntryPostedEvent>> Handle(ApplyFeeCommand request, CancellationToken cancellationToken)
    {
        if (request.Amount <= 0)
        {
            return Task.FromResult(Result<JournalEntryPostedEvent>.Failure(Error.Validation("Amount must be positive")));
        }

        var metadata = new Dictionary<string, string>
        {
            ["type"] = "fee",
            ["sourceAccount"] = request.SourceAccountId.ToString(),
            ["feeAccount"] = request.FeeAccountId.ToString()
        };

        var command = new PostJournalEntryCommand(
            $"FEE-{request.IdempotencyKey}",
            request.Currency,
            request.Reason,
            request.IdempotencyKey,
            "FEE",
            new[]
            {
                new PostJournalEntryLine(request.SourceAccountId, "DEBIT", request.Amount, "fee-source"),
                new PostJournalEntryLine(request.FeeAccountId, "CREDIT", request.Amount, "fee-ledger")
            },
            request.CorrelationId,
            request.CausationId,
            metadata);

        return _mediator.Send(command, cancellationToken);
    }
}


