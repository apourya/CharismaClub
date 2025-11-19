using MediatR;
using Charisma.Common;

public sealed record RevokeOAuthClientCommand(Guid ClientId) : IRequest<Result>;

public sealed class RevokeOAuthClientHandler : IRequestHandler<RevokeOAuthClientCommand, Result>
{
    public async Task<Result> Handle(RevokeOAuthClientCommand request, CancellationToken cancellationToken)
    {
        // TODO: Revoke OAuth client, persist audit log
        // Return success or error code
        return Result.Success();
    }
}
