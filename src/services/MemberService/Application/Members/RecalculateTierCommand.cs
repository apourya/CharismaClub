using System;
using System.Linq;
using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record RecalculateTierCommand(Guid MemberId, string Actor) : IRequest<Result<MemberTierDto>>;

public sealed record MemberTierDto(Guid MemberId, string Tier, decimal TierPoints, DateTimeOffset? TierExpiresAt);

public interface ITierEngine
{
    MemberTierDto Calculate(MemberModel member);
}

public sealed class DefaultTierEngine : ITierEngine
{
    public MemberTierDto Calculate(MemberModel member)
    {
        var points = member.TierPoints;
        var tier = points switch
        {
            >= 100_000m => "DIAMOND",
            >= 50_000m => "PLATINUM",
            >= 25_000m => "GOLD",
            >= 10_000m => "SILVER",
            _ => "BRONZE"
        };

        return new MemberTierDto(member.Id, tier, points, DateTimeOffset.UtcNow.AddMonths(12));
    }
}

public sealed class RecalculateTierHandler : IRequestHandler<RecalculateTierCommand, Result<MemberTierDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly ITierEngine _tierEngine;
    private readonly IMemberProjectionWriter _projectionWriter;
    private readonly IEventPublisher _eventPublisher;
    private readonly AuditLogWriter _auditLogWriter;

    public RecalculateTierHandler(
        MemberDbContext dbContext,
        ITierEngine tierEngine,
        IMemberProjectionWriter projectionWriter,
        IEventPublisher eventPublisher,
        AuditLogWriter auditLogWriter)
    {
        _dbContext = dbContext;
        _tierEngine = tierEngine;
        _projectionWriter = projectionWriter;
        _eventPublisher = eventPublisher;
        _auditLogWriter = auditLogWriter;
    }

    public async Task<Result<MemberTierDto>> Handle(RecalculateTierCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberTierDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        var tierResult = _tierEngine.Calculate(member);
        member.Tier = tierResult.Tier;
        member.TierExpiresAt = tierResult.TierExpiresAt;

        _dbContext.TierHistory.Add(new TierHistoryModel
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Tier = member.Tier,
            Reason = "RECALCULATED",
            Actor = request.Actor,
            AssignedAt = DateTimeOffset.UtcNow
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Actor,
            Action = "RecalculateTier",
            TargetId = member.Id.ToString(),
            Reason = "Tier recalculated",
            Details = $"NewTier: {tierResult.Tier}, Points: {tierResult.TierPoints}",
            OriginalCommand = $"{nameof(RecalculateTierCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = member.Id,
            Tier = tierResult.Tier,
            TierPoints = tierResult.TierPoints,
            TierExpiresAt = tierResult.TierExpiresAt,
            Actor = request.Actor,
            OccurredAt = DateTimeOffset.UtcNow
        };
        await _eventPublisher.PublishAsync(eventPayload);

        return Result<MemberTierDto>.Success(tierResult);
    }
}


