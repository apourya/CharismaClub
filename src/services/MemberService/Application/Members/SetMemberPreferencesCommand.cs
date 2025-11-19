using System;
using System.Collections.Generic;
using System.Linq;
using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record SetMemberPreferencesCommand(Guid MemberId, IDictionary<string, string> Preferences, string Actor) : IRequest<Result<MemberPreferenceSnapshot>>;

public sealed record MemberPreferenceSnapshot(Guid MemberId, IDictionary<string, string> Preferences);

public sealed class SetMemberPreferencesHandler : IRequestHandler<SetMemberPreferencesCommand, Result<MemberPreferenceSnapshot>>
{
    private static readonly HashSet<string> AllowedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "email_notifications",
        "sms_notifications",
        "push_notifications",
        "language",
        "marketing_opt_in"
    };

    private readonly MemberDbContext _dbContext;
    private readonly IMemberProjectionWriter _projectionWriter;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public SetMemberPreferencesHandler(
        MemberDbContext dbContext,
        IMemberProjectionWriter projectionWriter,
        IEventPublisher eventPublisher,
        IAuditLogger auditLogWriter)
    {
        _dbContext = dbContext;
        _projectionWriter = projectionWriter;
        _eventPublisher = eventPublisher;
        _auditLogWriter = auditLogWriter;
    }

    public async Task<Result<MemberPreferenceSnapshot>> Handle(SetMemberPreferencesCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberPreferenceSnapshot>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        foreach (var (key, value) in request.Preferences)
        {
            if (!AllowedKeys.Contains(key))
            {
                return Result<MemberPreferenceSnapshot>.Failure(Error.Validation($"Unknown preference key {key}"));
            }

            var normalizedValue = value?.Trim() ?? string.Empty;
            var existing = await _dbContext.Preferences.FirstOrDefaultAsync(x => x.MemberId == request.MemberId && x.Key == key, cancellationToken);
            if (existing is null)
            {
                _dbContext.Preferences.Add(new MemberPreferenceModel
                {
                    Id = Guid.NewGuid(),
                    MemberId = request.MemberId,
                    Key = key,
                    Value = normalizedValue,
                    ValueType = "string",
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            }
            else
            {
                existing.Value = normalizedValue;
                existing.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var preferences = await _dbContext.Preferences
            .Where(x => x.MemberId == request.MemberId)
            .ToListAsync(cancellationToken);
        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == request.MemberId).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Actor,
            Action = "SetMemberPreferences",
            TargetId = member.Id.ToString(),
            Reason = "Preferences updated",
            Details = $"Preferences: {System.Text.Json.JsonSerializer.Serialize(request.Preferences)}",
            OriginalCommand = $"{nameof(SetMemberPreferencesCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = member.Id,
            Preferences = request.Preferences,
            Actor = request.Actor,
            OccurredAt = DateTimeOffset.UtcNow
        };
        await _eventPublisher.PublishAsync(eventPayload);

        return Result<MemberPreferenceSnapshot>.Success(new MemberPreferenceSnapshot(
            request.MemberId,
            preferences.ToDictionary(x => x.Key, x => x.Value)));
    }
}


