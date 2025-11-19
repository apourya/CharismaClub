using MediatR;
using Charisma.Common;
using Charisma.IdentityService.Infrastructure;

public sealed record StartDeviceSessionCommand(Guid UserId, string DeviceInfo) : IRequest<Result>;

public sealed class StartDeviceSessionHandler : IRequestHandler<StartDeviceSessionCommand, Result>
{
    private readonly IdentityServiceDbContext _dbContext;
    private readonly AuditLogWriter _auditLogWriter;
    private readonly IEventPublisher _eventPublisher;

    public StartDeviceSessionHandler(IdentityServiceDbContext dbContext, AuditLogWriter auditLogWriter, IEventPublisher eventPublisher)
    {
        _dbContext = dbContext;
        _auditLogWriter = auditLogWriter;
        _eventPublisher = eventPublisher;
    }

    public async Task<Result> Handle(StartDeviceSessionCommand request, CancellationToken cancellationToken)
    {
        // TODO: Register device session
        await _dbContext.SaveChangesAsync(cancellationToken);

        var audit = new AuditLogEntry
        {
            Actor = "user",
            Action = "StartDeviceSessionCommand",
            TargetId = request.UserId.ToString(),
            Details = $"Device session started: {request.DeviceInfo}"
        };
        await _auditLogWriter.WriteAsync(audit);

        // Event publishing can use a dedicated event
        return Result.Success();
    }
}
