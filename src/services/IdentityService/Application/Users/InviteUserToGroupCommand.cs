using MediatR;
using Charisma.Common;

public sealed record InviteUserToGroupCommand(Guid GroupId, Guid UserId) : IRequest<Result>;

public sealed class InviteUserToGroupHandler : IRequestHandler<InviteUserToGroupCommand, Result>
{
    public async Task<Result> Handle(InviteUserToGroupCommand request, CancellationToken cancellationToken)
    {
        // TODO: Invite user to group, persist audit log
        return Result.Success();
    }
}
