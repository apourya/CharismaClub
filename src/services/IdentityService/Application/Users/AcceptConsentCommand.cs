using MediatR;
using Charisma.Common;
using Charisma.IdentityService.Infrastructure;

public sealed record AcceptConsentCommand(Guid UserId, string ConsentType) : IRequest<Result>;

public sealed class AcceptConsentHandler : IRequestHandler<AcceptConsentCommand, Result>
{
    private readonly IdentityServiceDbContext _dbContext;
    private readonly AuditLogWriter _auditLogWriter;
    private readonly IEventPublisher _eventPublisher;

    public AcceptConsentHandler(IdentityServiceDbContext dbContext, AuditLogWriter auditLogWriter, IEventPublisher eventPublisher)
    {
        _dbContext = dbContext;
        _auditLogWriter = auditLogWriter;
        _eventPublisher = eventPublisher;
    }

    public async Task<Result> Handle(AcceptConsentCommand request, CancellationToken cancellationToken)
    {
        // TODO: Store consent
        await _dbContext.SaveChangesAsync(cancellationToken);

        var audit = new AuditLogEntry
        {
            Actor = "user",
            Action = "AcceptConsentCommand",
            TargetId = request.UserId.ToString(),
            Details = $"Consent accepted: {request.ConsentType}"
        };
        await _auditLogWriter.WriteAsync(audit);

        // Event publishing can use a dedicated event
        return Result.Success();
    }
}
