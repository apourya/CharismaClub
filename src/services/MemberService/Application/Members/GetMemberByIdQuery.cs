using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record GetMemberByIdQuery(Guid MemberId) : IRequest<Result<MemberDetailsDto>>;

public sealed record MemberDetailsDto(
    Guid MemberId,
    string Email,
    string FirstName,
    string LastName,
    string Status,
    string KycStatus,
    string Tier,
    decimal TierPoints,
    DateTimeOffset CreatedAt,
    DateTimeOffset? TierExpiresAt,
    DateTimeOffset? KycSubmittedAt,
    DateTimeOffset? KycCompletedAt,
    string Locale,
    string MarketingOptInStatus,
    Guid? IdentityUserId,
    Guid? WalletAccountId);

public sealed class GetMemberByIdHandler : IRequestHandler<GetMemberByIdQuery, Result<MemberDetailsDto>>
{
    private readonly MemberDbContext _dbContext;

    public GetMemberByIdHandler(MemberDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<MemberDetailsDto>> Handle(GetMemberByIdQuery request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);

        if (member is null)
        {
            return Result<MemberDetailsDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        var dto = new MemberDetailsDto(
            member.Id,
            member.Email,
            member.FirstName,
            member.LastName,
            member.Status,
            member.KycStatus,
            member.Tier,
            member.TierPoints,
            member.CreatedAt,
            member.TierExpiresAt,
            member.KycSubmittedAt,
            member.KycCompletedAt,
            member.Locale,
            member.MarketingOptInStatus,
            member.IdentityUserId,
            member.WalletAccountId);

        return Result<MemberDetailsDto>.Success(dto);
    }
}

