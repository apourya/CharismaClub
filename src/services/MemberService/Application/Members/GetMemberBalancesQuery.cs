using Charisma.Common;
using Charisma.MemberService.Infrastructure.Clients;
using MediatR;

namespace Charisma.MemberService.Application.Members;

public sealed record GetMemberBalancesQuery(Guid MemberId) : IRequest<Result<MemberBalanceDto>>;

public sealed class GetMemberBalancesHandler : IRequestHandler<GetMemberBalancesQuery, Result<MemberBalanceDto>>
{
    private readonly IMemberWalletClient _walletClient;

    public GetMemberBalancesHandler(IMemberWalletClient walletClient)
    {
        _walletClient = walletClient;
    }

    public async Task<Result<MemberBalanceDto>> Handle(GetMemberBalancesQuery request, CancellationToken cancellationToken)
    {
        return await _walletClient.GetBalancesAsync(request.MemberId, cancellationToken);
    }
}


