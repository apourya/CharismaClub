using MediatR;
using Charisma.Common;
using Charisma.IdentityService.Infrastructure;

public sealed record UnlockUserAccountCommand(Guid UserId) : IRequest<Result>;

public sealed class UnlockUserAccountHandler : IRequestHandler<UnlockUserAccountCommand, Result>
{
    private readonly IdentityServiceDbContext _dbContext;
    private readonly AuditLogWriter _auditLogWriter;
    private readonly IEventPublisher _eventPublisher;

    public UnlockUserAccountHandler(IdentityServiceDbContext dbContext, AuditLogWriter auditLogWriter, IEventPublisher eventPublisher)
    {
        _dbContext = dbContext;
        _auditLogWriter = auditLogWriter;
        _eventPublisher = eventPublisher;
    }

    public async Task<Result> Handle(UnlockUserAccountCommand request, CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users.FindAsync(request.UserId);
        if (user == null)
            return Result.Failure(Error.NotFound(ErrorCodes.UserNotFound));

        user.Unban();
        await _dbContext.SaveChangesAsync(cancellationToken);

        var audit = new AuditLogEntry
        {
            Actor = "admin",
            Action = "UnlockUserAccountCommand",
            TargetId = user.Id.ToString(),
            Details = "Account unlocked"
        };
        await _auditLogWriter.WriteAsync(audit);

        // Event publishing can use UserBannedEvent or a dedicated event
        return Result.Success();
    }
}
