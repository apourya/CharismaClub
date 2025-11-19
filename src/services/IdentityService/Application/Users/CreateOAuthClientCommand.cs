using MediatR;
using Charisma.Common;

public sealed record CreateOAuthClientCommand(string Name, string[] RedirectUris, string[] Scopes) : IRequest<Result>;

public sealed class CreateOAuthClientHandler : IRequestHandler<CreateOAuthClientCommand, Result>
{
    public async Task<Result> Handle(CreateOAuthClientCommand request, CancellationToken cancellationToken)
    {
        // TODO: Validate, create OAuth client, persist audit log
        // Return success or error code
        return Result.Success();
    }
}
