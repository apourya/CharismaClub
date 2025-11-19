using System;
using System.Collections.Generic;
using System.Linq;
using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record SetMemberAttributesCommand(Guid MemberId, IDictionary<string, string> Attributes, string Source, string Actor) : IRequest<Result<MemberAttributeSnapshot>>;

public sealed record MemberAttributeSnapshot(Guid MemberId, IDictionary<string, string> Attributes);

public sealed class SetMemberAttributesHandler : IRequestHandler<SetMemberAttributesCommand, Result<MemberAttributeSnapshot>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IMemberProjectionWriter _projectionWriter;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public SetMemberAttributesHandler(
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

    public async Task<Result<MemberAttributeSnapshot>> Handle(SetMemberAttributesCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberAttributeSnapshot>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        foreach (var (key, value) in request.Attributes)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return Result<MemberAttributeSnapshot>.Failure(Error.Validation("Attribute key cannot be empty"));
            }

            var normalizedKey = key.Trim().ToLowerInvariant();
            var normalizedValue = value?.Trim() ?? string.Empty;
            var existing = await _dbContext.Attributes.FirstOrDefaultAsync(x => x.MemberId == request.MemberId && x.Key == normalizedKey, cancellationToken);
            if (existing is null)
            {
                _dbContext.Attributes.Add(new MemberAttributeModel
                {
                    Id = Guid.NewGuid(),
                    MemberId = request.MemberId,
                    Key = normalizedKey,
                    Value = normalizedValue,
                    Source = request.Source,
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            }
            else
            {
                existing.Value = normalizedValue;
                existing.Source = request.Source;
                existing.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == request.MemberId).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == request.MemberId).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Actor,
            Action = "SetMemberAttributes",
            TargetId = member.Id.ToString(),
            Reason = "Attributes updated",
            Details = $"Attributes: {System.Text.Json.JsonSerializer.Serialize(request.Attributes)}",
            OriginalCommand = $"{nameof(SetMemberAttributesCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = member.Id,
            Attributes = request.Attributes,
            Actor = request.Actor,
            OccurredAt = DateTimeOffset.UtcNow
        };
        await _eventPublisher.PublishAsync(eventPayload);

        return Result<MemberAttributeSnapshot>.Success(new MemberAttributeSnapshot(
            request.MemberId,
            attributes.ToDictionary(x => x.Key, x => x.Value)));
    }
}


