using MediatR;
using Charisma.Common;

public sealed record EnableMfaTotpCommand(Guid UserId, string TotpSecret) : IRequest<Result>;

public sealed class EnableMfaTotpHandler : IRequestHandler<EnableMfaTotpCommand, Result>
{
    public async Task<Result> Handle(EnableMfaTotpCommand request, CancellationToken cancellationToken)
    {
        // TODO: Validate TOTP secret, update user MFA status, persist audit log
        // Return success or error code
        return Result.Success();
    }
}
