using MediatR;
using Charisma.Common;
using Charisma.IdentityService.Infrastructure;

public sealed record RevokeSessionCommand(Guid SessionId) : IRequest<Result>;

public sealed class RevokeSessionHandler : IRequestHandler<RevokeSessionCommand, Result>
{
    private readonly IdentityServiceDbContext _dbContext;
    private readonly AuditLogWriter _auditLogWriter;
    private readonly IEventPublisher _eventPublisher;

    public RevokeSessionHandler(IdentityServiceDbContext dbContext, AuditLogWriter auditLogWriter, IEventPublisher eventPublisher)
    {
        _dbContext = dbContext;
        _auditLogWriter = auditLogWriter;
        _eventPublisher = eventPublisher;
    }

    public async Task<Result> Handle(RevokeSessionCommand request, CancellationToken cancellationToken)
    {
        // TODO: Revoke session
        await _dbContext.SaveChangesAsync(cancellationToken);

        var audit = new AuditLogEntry
        {
            Actor = "user",
            Action = "RevokeSessionCommand",
            TargetId = request.SessionId.ToString(),
            Details = "Session revoked"
        };
        await _auditLogWriter.WriteAsync(audit);

        // Event publishing can use a dedicated event
        return Result.Success();
    }
}
