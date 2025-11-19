using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record GetReferralTreeQuery(Guid MemberId) : IRequest<Result<ReferralTreeDto>>;

public sealed record ReferralTreeDto(Guid MemberId, string ReferralCode, IEnumerable<ReferralNodeDto> Children);

public sealed record ReferralNodeDto(Guid MemberId, string Email, string Tier, DateTimeOffset CreatedAt, IEnumerable<ReferralNodeDto> Referrals);

public sealed class GetReferralTreeHandler : IRequestHandler<GetReferralTreeQuery, Result<ReferralTreeDto>>
{
    private readonly MemberDbContext _dbContext;

    public GetReferralTreeHandler(MemberDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<ReferralTreeDto>> Handle(GetReferralTreeQuery request, CancellationToken cancellationToken)
    {
        var root = await _dbContext.Members.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (root is null)
        {
            return Result<ReferralTreeDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        var descendants = await _dbContext.Members.AsNoTracking()
            .Where(x => x.ReferredByMemberId == root.Id)
            .ToListAsync(cancellationToken);

        var nodes = descendants.Select(child => BuildNode(child, cancellationToken)).ToList();
        var children = await Task.WhenAll(nodes);
        var dto = new ReferralTreeDto(root.Id, root.ReferralCode, children);
        return Result<ReferralTreeDto>.Success(dto);
    }

    private async Task<ReferralNodeDto> BuildNode(MemberModel member, CancellationToken cancellationToken)
    {
        var direct = await _dbContext.Members.AsNoTracking()
            .Where(x => x.ReferredByMemberId == member.Id)
            .ToListAsync(cancellationToken);
        var childrenTasks = direct.Select(child => BuildNode(child, cancellationToken));
        var children = await Task.WhenAll(childrenTasks);
        return new ReferralNodeDto(member.Id, member.Email, member.Tier, member.CreatedAt, children);
    }
}


