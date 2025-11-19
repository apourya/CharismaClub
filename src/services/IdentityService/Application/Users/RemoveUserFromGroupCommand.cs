using MediatR;
using Charisma.Common;

public sealed record RemoveUserFromGroupCommand(Guid GroupId, Guid UserId) : IRequest<Result>;

public sealed class RemoveUserFromGroupHandler : IRequestHandler<RemoveUserFromGroupCommand, Result>
{
    public async Task<Result> Handle(RemoveUserFromGroupCommand request, CancellationToken cancellationToken)
    {
        // TODO: Remove user from group, persist audit log
        return Result.Success();
    }
}
