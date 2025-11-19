using MediatR;
using Charisma.Common;
using Charisma.IdentityService.Infrastructure;

public sealed record RevokeConsentCommand(Guid UserId, string ConsentType) : IRequest<Result>;

public sealed class RevokeConsentHandler : IRequestHandler<RevokeConsentCommand, Result>
{
    private readonly IdentityServiceDbContext _dbContext;
    private readonly AuditLogWriter _auditLogWriter;
    private readonly IEventPublisher _eventPublisher;

    public RevokeConsentHandler(IdentityServiceDbContext dbContext, AuditLogWriter auditLogWriter, IEventPublisher eventPublisher)
    {
        _dbContext = dbContext;
        _auditLogWriter = auditLogWriter;
        _eventPublisher = eventPublisher;
    }

    public async Task<Result> Handle(RevokeConsentCommand request, CancellationToken cancellationToken)
    {
        // TODO: Revoke consent
        await _dbContext.SaveChangesAsync(cancellationToken);

        var audit = new AuditLogEntry
        {
            Actor = "user",
            Action = "RevokeConsentCommand",
            TargetId = request.UserId.ToString(),
            Details = $"Consent revoked: {request.ConsentType}"
        };
        await _auditLogWriter.WriteAsync(audit);

        // Event publishing can use a dedicated event
        return Result.Success();
    }
}
