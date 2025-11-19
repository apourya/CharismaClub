using MediatR;
using Charisma.Common;
using Charisma.IdentityService.Domain.Events;
using Charisma.IdentityService.Infrastructure;

public sealed record BanUserCommand(Guid UserId, string Reason, DateTime? ExpiresAt) : IRequest<Result>;

public sealed class BanUserHandler : IRequestHandler<BanUserCommand, Result>
{
    private readonly IdentityServiceDbContext _dbContext;
    private readonly AuditLogWriter _auditLogWriter;
    private readonly IEventPublisher _eventPublisher;

    public BanUserHandler(IdentityServiceDbContext dbContext, AuditLogWriter auditLogWriter, IEventPublisher eventPublisher)
    {
        _dbContext = dbContext;
        _auditLogWriter = auditLogWriter;
        _eventPublisher = eventPublisher;
    }

    public async Task<Result> Handle(BanUserCommand request, CancellationToken cancellationToken)
    {
        var user = await _dbContext.Users.FindAsync(request.UserId);
        if (user == null)
            return Result.Failure(Error.NotFound(ErrorCodes.UserNotFound));

        user.Ban(request.Reason, request.ExpiresAt);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var audit = new AuditLogEntry
        {
            Actor = "admin", // TODO: get from context
            Action = "BanUserCommand",
            TargetId = user.Id.ToString(),
            Reason = request.Reason,
            Details = $"ExpiresAt: {request.ExpiresAt}"
        };
        await _auditLogWriter.WriteAsync(audit);

        var evt = new UserBannedEvent
        {
            UserId = user.Id,
            Reason = request.Reason,
            ExpiresAt = request.ExpiresAt,
            BannedAt = DateTime.UtcNow
        };
        await _eventPublisher.PublishAsync(evt);

        return Result.Success();
    }
}
