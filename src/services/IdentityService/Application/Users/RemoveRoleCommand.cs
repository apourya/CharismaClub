using MediatR;
using Charisma.Common;
using Charisma.IdentityService.Infrastructure;

public sealed record RemoveRoleCommand(Guid UserId, string Role) : IRequest<Result>;

public sealed class RemoveRoleHandler : IRequestHandler<RemoveRoleCommand, Result>
{
    private readonly IdentityServiceDbContext _dbContext;
    private readonly AuditLogWriter _auditLogWriter;
    private readonly IEventPublisher _eventPublisher;

    public RemoveRoleHandler(IdentityServiceDbContext dbContext, AuditLogWriter auditLogWriter, IEventPublisher eventPublisher)
    {
        _dbContext = dbContext;
        _auditLogWriter = auditLogWriter;
        _eventPublisher = eventPublisher;
    }

    public async Task<Result> Handle(RemoveRoleCommand request, CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users.FindAsync(request.UserId);
        if (user == null)
            return Result.Failure(Error.NotFound(ErrorCodes.UserNotFound));

        // TODO: Remove role from user
        await _dbContext.SaveChangesAsync(cancellationToken);

        var audit = new AuditLogEntry
        {
            Actor = "admin",
            Action = "RemoveRoleCommand",
            TargetId = user.Id.ToString(),
            Details = $"Role removed: {request.Role}"
        };
        await _auditLogWriter.WriteAsync(audit);

        // Event publishing can use a dedicated event
        return Result.Success();
    }
}
