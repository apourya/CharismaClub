using Charisma.Common;
using Charisma.Contracts.Events;
using MediatR;

namespace Charisma.MemberService.Application.Members;

public sealed record AwardPointsCommand(
    Guid MemberId,
    decimal Amount,
    string Currency,
    Guid CampaignId,
    string Reason,
    string IdempotencyKey) : IRequest<Result<JournalEntryPostedEvent>>;

public sealed class AwardPointsHandler : IRequestHandler<AwardPointsCommand, Result<JournalEntryPostedEvent>>
{
    private readonly ILedgerClient _ledgerClient;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public AwardPointsHandler(
        ILedgerClient ledgerClient,
        IEventPublisher eventPublisher,
        IAuditLogger auditLogWriter)
    {
        _ledgerClient = ledgerClient;
        _eventPublisher = eventPublisher;
        _auditLogWriter = auditLogWriter;
    }

    public async Task<Result<JournalEntryPostedEvent>> Handle(AwardPointsCommand request, CancellationToken cancellationToken)
    {
        var result = await _ledgerClient.MintAsync(
            request.MemberId,
            request.Amount,
            request.Currency,
            request.Reason,
            request.IdempotencyKey,
            cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Reason,
            Action = "AwardPoints",
            TargetId = request.MemberId.ToString(),
            Reason = request.Reason,
            Details = $"Amount: {request.Amount} {request.Currency}, CampaignId: {request.CampaignId}",
            OriginalCommand = $"{nameof(AwardPointsCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = request.MemberId,
            Amount = request.Amount,
            Currency = request.Currency,
            CampaignId = request.CampaignId,
            Reason = request.Reason,
            IdempotencyKey = request.IdempotencyKey,
            OccurredAt = DateTimeOffset.UtcNow
        };
        await _eventPublisher.PublishAsync(eventPayload);

        return result;
    }
}

