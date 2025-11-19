using MediatR;
using Charisma.Common;
using Charisma.IdentityService.Infrastructure;

public sealed record LockUserAccountCommand(Guid UserId, string Reason) : IRequest<Result>;

public sealed class LockUserAccountHandler : IRequestHandler<LockUserAccountCommand, Result>
{
    private readonly IdentityServiceDbContext _dbContext;
    private readonly AuditLogWriter _auditLogWriter;
    private readonly IEventPublisher _eventPublisher;

    public LockUserAccountHandler(IdentityServiceDbContext dbContext, AuditLogWriter auditLogWriter, IEventPublisher eventPublisher)
    {
        _dbContext = dbContext;
        _auditLogWriter = auditLogWriter;
        _eventPublisher = eventPublisher;
    }

    public async Task<Result> Handle(LockUserAccountCommand request, CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users.FindAsync(request.UserId);
        if (user == null)
            return Result.Failure(Error.NotFound(ErrorCodes.UserNotFound));

        user.Ban(request.Reason, DateTimeOffset.UtcNow.AddHours(1)); // Example: lock for 1 hour
        await _dbContext.SaveChangesAsync(cancellationToken);

        var audit = new AuditLogEntry
        {
            Actor = "admin",
            Action = "LockUserAccountCommand",
            TargetId = user.Id.ToString(),
            Reason = request.Reason,
            Details = "Account locked"
        };
        await _auditLogWriter.WriteAsync(audit);

        // Event publishing can use UserBannedEvent or a dedicated event
        return Result.Success();
    }
}
