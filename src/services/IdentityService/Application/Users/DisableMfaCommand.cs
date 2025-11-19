using MediatR;
using Charisma.Common;

public sealed record DisableMfaCommand(Guid UserId) : IRequest<Result>;

public sealed class DisableMfaHandler : IRequestHandler<DisableMfaCommand, Result>
{
    public async Task<Result> Handle(DisableMfaCommand request, CancellationToken cancellationToken)
    {
        // TODO: Update user MFA status, persist audit log
        // Return success or error code
        return Result.Success();
    }
}
