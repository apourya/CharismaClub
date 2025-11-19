using Charisma.Common;
using Charisma.IdentityService.Domain;
using Charisma.IdentityService.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Identity;

namespace Charisma.IdentityService.Application.Users;

public sealed record UploadUserProfilePhotoCommand(
    Guid UserId,
    Stream Content,
    string ContentType,
    long Length,
    string Actor) : IRequest<Result<UserDto>>;

public sealed class UploadUserProfilePhotoHandler : IRequestHandler<UploadUserProfilePhotoCommand, Result<UserDto>>
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IProfilePhotoStorage _storage;
    private readonly IContentTypeValidator _validator;
    private readonly IdentityServiceDbContext _dbContext;

    public UploadUserProfilePhotoHandler(
        UserManager<ApplicationUser> userManager,
        IProfilePhotoStorage storage,
        IContentTypeValidator validator,
        IdentityServiceDbContext dbContext)
    {
        _userManager = userManager;
        _storage = storage;
        _validator = validator;
        _dbContext = dbContext;
    }

    public async Task<Result<UserDto>> Handle(UploadUserProfilePhotoCommand request, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(request.UserId.ToString());
        if (user is null)
        {
            return Result<UserDto>.Failure(Error.NotFound("ERR_USER_NOT_FOUND"));
        }

        if (!_validator.IsAllowed(request.ContentType, request.Length))
        {
            return Result<UserDto>.Failure(Error.Validation("ERR_PROFILE_PHOTO_TOO_LARGE"));
        }

        if (!string.IsNullOrEmpty(user.PhotoUrl))
        {
            await _storage.DeleteAsync(user.PhotoUrl, cancellationToken);
        }

        var url = await _storage.SaveAsync(user.Id, request.Content, request.ContentType, cancellationToken);
        user.SetPhotoUrl(url);
        var update = await _userManager.UpdateAsync(user);
        if (!update.Succeeded)
        {
            return Result<UserDto>.Failure(Error.Validation(string.Join(", ", update.Errors.Select(x => x.Description))));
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
            Action = "UploadUserProfilePhoto",
            Actor = request.Actor,
            UserId = user.Id,
            Payload = $"{{\"photoUrl\":\"{url}\"}}",
            CorrelationId = Guid.NewGuid().ToString("N")
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<UserDto>.Success(dto);
    }
}


