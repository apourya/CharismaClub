using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.IdentityService.Domain;
using Charisma.IdentityService.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Charisma.IdentityService.Application.Users;

using Charisma.Contracts;
public sealed record CreateUserCommand(
    string Email,
    string Password,
    string DisplayName,
    string Locale,
    string IdempotencyKey,
    string? CorrelationId = null,
    string? Actor = null) : IRequest<Result<UserDto>>;
// ...existing code...

public sealed class CreateUserHandler : IRequestHandler<CreateUserCommand, Result<UserDto>>
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IdentityServiceDbContext _dbContext;
    private readonly IHasher _hasher;

    public CreateUserHandler(
        UserManager<ApplicationUser> userManager,
        IdentityServiceDbContext dbContext,
        IHasher hasher)
    {
        _userManager = userManager;
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<UserDto>> Handle(CreateUserCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var payloadHash = _hasher.ComputeHash($"{normalizedEmail}:{request.DisplayName}:{request.IdempotencyKey}");

        var existingRecord = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "identity_create_user", cancellationToken);

        if (existingRecord is not null)
        {
            if (existingRecord.Hash != payloadHash)
            {
                return Result<UserDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existingRecord.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<UserDto>(existingRecord.ResponsePayload);
                if (dto is not null)
                {
                    return Result<UserDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "identity_create_user",
                Hash = payloadHash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var existingUser = await _userManager.FindByEmailAsync(normalizedEmail);
        if (existingUser is not null)
        {
            return Result<UserDto>.Failure(Error.Conflict("ERR_USER_EXISTS"));
        }

        var user = ApplicationUser.Create(normalizedEmail, request.DisplayName, request.Locale);
        var createResult = await _userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            var errorMessage = string.Join(", ", createResult.Errors.Select(x => x.Description));
            return Result<UserDto>.Failure(Error.Validation(errorMessage));
        }

        await _userManager.AddToRoleAsync(user, "ROLE_USER");

        var dtoResult = new UserDto(
            user.Id,
            user.Email!,
            user.DisplayName,
            user.Locale,
            user.EmailConfirmed,
            user.MfaEnabled,
            user.PhotoUrl,
            new[] { "ROLE_USER" },
            user.CreatedAt);

        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "identity_create_user", cancellationToken);

        idempotencyRecord.CompletedAt = DateTimeOffset.UtcNow;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.AuditLogs.Add(new AuditLogModel
        {
            Action = "CreateUserCommand",
            Actor = request.Actor ?? "system",
            UserId = user.Id,
            Payload = JsonSerializer.Serialize(new { user.Email, user.DisplayName }),
            CorrelationId = request.CorrelationId ?? Guid.NewGuid().ToString("N")
        });

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            EventType = nameof(UserCreatedEvent),
            Payload = JsonSerializer.Serialize(new UserCreatedEvent(
                user.Id,
                user.Email!,
                user.DisplayName,
                user.Locale,
                user.CreatedAt)),
            OccurredAt = DateTimeOffset.UtcNow,
            Topic = "identity.user.created"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<UserDto>.Success(dtoResult);
    }
}


