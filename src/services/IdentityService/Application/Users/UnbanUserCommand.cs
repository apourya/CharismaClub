using MediatR;
using Charisma.Common;
using Charisma.IdentityService.Domain.Events;
using Charisma.IdentityService.Infrastructure;

public sealed record UnbanUserCommand(Guid UserId) : IRequest<Result>;

public sealed class UnbanUserHandler : IRequestHandler<UnbanUserCommand, Result>
{
    private readonly IdentityServiceDbContext _dbContext;
    private readonly AuditLogWriter _auditLogWriter;
    private readonly IEventPublisher _eventPublisher;

    public UnbanUserHandler(IdentityServiceDbContext dbContext, AuditLogWriter auditLogWriter, IEventPublisher eventPublisher)
    {
        _dbContext = dbContext;
        _auditLogWriter = auditLogWriter;
        _eventPublisher = eventPublisher;
    }

    public async Task<Result> Handle(UnbanUserCommand request, CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users.FindAsync(request.UserId);
        if (user == null)
            return Result.Failure(Error.NotFound(ErrorCodes.UserNotFound));

        user.Unban();
        await _dbContext.SaveChangesAsync(cancellationToken);

        var audit = new AuditLogEntry
        {
            Actor = "admin", // TODO: get from context
            Action = "UnbanUserCommand",
            TargetId = user.Id.ToString(),
            Details = "User unbanned"
        };
        await _auditLogWriter.WriteAsync(audit);

        var evt = new UserBannedEvent
        {
            UserId = user.Id,
            Reason = "Unbanned",
            ExpiresAt = null,
            BannedAt = DateTime.UtcNow
        };
        await _eventPublisher.PublishAsync(evt);

        return Result.Success();
    }
}
