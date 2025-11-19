using MediatR;
using Charisma.Common;

public sealed record CreateGroupCommand(string Name) : IRequest<Result>;

public sealed class CreateGroupHandler : IRequestHandler<CreateGroupCommand, Result>
{
    public async Task<Result> Handle(CreateGroupCommand request, CancellationToken cancellationToken)
    {
        // TODO: Create group, persist audit log
        return Result.Success();
    }
}
