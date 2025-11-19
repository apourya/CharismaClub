using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Charisma.Common;
using Charisma.IdentityService.Application.External;
using Charisma.IdentityService.Domain;
using Charisma.IdentityService.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Charisma.IdentityService.Application.Users;

public sealed record LinkExternalIdentityCommand(
    Guid UserId,
    string AccessToken,
    string Provider,
    string Actor,
    string? CorrelationId = null) : IRequest<Result<ExternalIdentityLinkDto>>;

public sealed record ExternalIdentityLinkDto(
    Guid UserId,
    string Subject,
    string Provider,
    string? Email,
    string? PhoneNumber,
    string? DisplayName,
    IReadOnlyDictionary<string, string> Claims);

public sealed class LinkExternalIdentityHandler : IRequestHandler<LinkExternalIdentityCommand, Result<ExternalIdentityLinkDto>>
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IdentityServiceDbContext _dbContext;
    private readonly IExternalIdentityProviderClient _externalIdentityClient;

    public LinkExternalIdentityHandler(
        UserManager<ApplicationUser> userManager,
        IdentityServiceDbContext dbContext,
        IExternalIdentityProviderClient externalIdentityClient)
    {
        _userManager = userManager;
        _dbContext = dbContext;
        _externalIdentityClient = externalIdentityClient;
    }

    public async Task<Result<ExternalIdentityLinkDto>> Handle(LinkExternalIdentityCommand request, CancellationToken cancellationToken)
    {
        var user = await _userManager.Users
            .FirstOrDefaultAsync(x => x.Id == request.UserId, cancellationToken);
        if (user is null)
        {
            return Result<ExternalIdentityLinkDto>.Failure(Error.NotFound("ERR_USER_NOT_FOUND"));
        }

        var profile = await _externalIdentityClient.GetProfileAsync(request.AccessToken, cancellationToken);
        if (profile is null)
        {
            return Result<ExternalIdentityLinkDto>.Failure(Error.Validation("ERR_INVALID_IDP_TOKEN"));
        }

        if (!string.Equals(profile.Provider, request.Provider, StringComparison.OrdinalIgnoreCase))
        {
            return Result<ExternalIdentityLinkDto>.Failure(Error.Validation("ERR_IDP_PROVIDER_MISMATCH"));
        }

        var existingLink = await _userManager.Users
            .Where(x => x.ExternalSubjectId == profile.Subject && x.Id != request.UserId)
            .AnyAsync(cancellationToken);
        if (existingLink)
        {
            return Result<ExternalIdentityLinkDto>.Failure(Error.Conflict("ERR_EXTERNAL_IDENTITY_CONFLICT"));
        }

        user.LinkExternalIdentity(profile.Subject, profile.Provider);
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var errorMessage = string.Join(", ", updateResult.Errors.Select(x => x.Description));
            return Result<ExternalIdentityLinkDto>.Failure(Error.Validation(errorMessage));
        }

        _dbContext.AuditLogs.Add(new AuditLogModel
        {
            Id = Guid.NewGuid(),
            Actor = request.Actor,
            UserId = user.Id,
            Action = "LinkExternalIdentity",
            CorrelationId = request.CorrelationId ?? Guid.NewGuid().ToString("N"),
            Payload = JsonSerializer.Serialize(new { profile.Subject, profile.Provider })
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<ExternalIdentityLinkDto>.Success(new ExternalIdentityLinkDto(
            user.Id,
            profile.Subject,
            profile.Provider,
            profile.Email,
            profile.PhoneNumber,
            profile.DisplayName,
            profile.Claims));
    }
}

public sealed record UnlinkExternalIdentityCommand(
    Guid UserId,
    string Actor,
    string? CorrelationId = null) : IRequest<Result>;

public sealed class UnlinkExternalIdentityHandler : IRequestHandler<UnlinkExternalIdentityCommand, Result>
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IdentityServiceDbContext _dbContext;

    public UnlinkExternalIdentityHandler(
        UserManager<ApplicationUser> userManager,
        IdentityServiceDbContext dbContext)
    {
        _userManager = userManager;
        _dbContext = dbContext;
    }

    public async Task<Result> Handle(UnlinkExternalIdentityCommand request, CancellationToken cancellationToken)
    {
        var user = await _userManager.Users
            .FirstOrDefaultAsync(x => x.Id == request.UserId, cancellationToken);
        if (user is null)
        {
            return Result.Failure(Error.NotFound("ERR_USER_NOT_FOUND"));
        }

        user.UnlinkExternalIdentity();
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var errorMessage = string.Join(", ", updateResult.Errors.Select(x => x.Description));
            return Result.Failure(Error.Validation(errorMessage));
        }

        _dbContext.AuditLogs.Add(new AuditLogModel
        {
            Id = Guid.NewGuid(),
            Actor = request.Actor,
            UserId = user.Id,
            Action = "UnlinkExternalIdentity",
            CorrelationId = request.CorrelationId ?? Guid.NewGuid().ToString("N"),
            Payload = "{}"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}


