using Charisma.Common;
using Charisma.IdentityService.Domain;
using MediatR;
using Microsoft.AspNetCore.Identity;

namespace Charisma.IdentityService.Application.Users;

public sealed record GetUserByIdQuery(Guid UserId) : IRequest<Result<UserDto>>;

public sealed class GetUserByIdHandler : IRequestHandler<GetUserByIdQuery, Result<UserDto>>
{
    private readonly UserManager<ApplicationUser> _userManager;

    public GetUserByIdHandler(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task<Result<UserDto>> Handle(GetUserByIdQuery request, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(request.UserId.ToString());
        if (user is null)
        {
            return Result<UserDto>.Failure(Error.NotFound("ERR_USER_NOT_FOUND"));
        }

        var roles = await _userManager.GetRolesAsync(user);
        var dto = new UserDto(
            user.Id,
            user.Email!,
            user.DisplayName,
            user.Locale,
            user.EmailConfirmed,
            user.MfaEnabled,
            user.PhotoUrl,
            roles,
            user.CreatedAt);

        return Result<UserDto>.Success(dto);
    }
}


