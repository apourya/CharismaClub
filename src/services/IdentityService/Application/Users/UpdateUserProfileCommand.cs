using Charisma.Common;
using Charisma.IdentityService.Domain;
using Charisma.IdentityService.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Charisma.IdentityService.Application.Users;

public sealed record UpdateUserProfileCommand(
    Guid UserId,
    string DisplayName,
    string Locale,
    string Actor) : IRequest<Result<UserDto>>;

public sealed class UpdateUserProfileHandler : IRequestHandler<UpdateUserProfileCommand, Result<UserDto>>
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IdentityServiceDbContext _dbContext;

    public UpdateUserProfileHandler(UserManager<ApplicationUser> userManager, IdentityServiceDbContext dbContext)
    {
        _userManager = userManager;
        _dbContext = dbContext;
    }

    public async Task<Result<UserDto>> Handle(UpdateUserProfileCommand request, CancellationToken cancellationToken)
    {
        var user = await _userManager.Users.FirstOrDefaultAsync(x => x.Id == request.UserId, cancellationToken);
        if (user is null)
        {
            return Result<UserDto>.Failure(Error.NotFound("ERR_USER_NOT_FOUND"));
        }

        if (request.DisplayName.Length is < 2 or > 120)
        {
            return Result<UserDto>.Failure(Error.Validation("Display name must be 2-120 characters"));
        }

        user.UpdateProfile(request.DisplayName, request.Locale);
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return Result<UserDto>.Failure(Error.Validation(string.Join(", ", updateResult.Errors.Select(x => x.Description))));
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

        _dbContext.AuditLogs.Add(new AuditLogModel
        {
            Action = "UpdateUserProfileCommand",
            Actor = request.Actor,
            UserId = user.Id,
            Payload = $"{{\"displayName\":\"{user.DisplayName}\",\"locale\":\"{user.Locale}\"}}",
            CorrelationId = Guid.NewGuid().ToString("N")
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<UserDto>.Success(dto);
    }
}


