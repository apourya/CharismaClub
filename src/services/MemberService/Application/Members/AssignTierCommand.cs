using System.Linq;
using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.MemberService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record AssignTierCommand(
    Guid MemberId,
    string Tier,
    decimal TierPoints,
    DateTimeOffset? TierExpiresAt,
    string Reason,
    string Actor,
    string IdempotencyKey) : IRequest<Result<MemberTierAssignmentDto>>;

public sealed record MemberTierAssignmentDto(
    Guid MemberId,
    string Tier,
    decimal TierPoints,
    DateTimeOffset AssignedAt,
    DateTimeOffset? TierExpiresAt);

public sealed class AssignTierHandler : IRequestHandler<AssignTierCommand, Result<MemberTierAssignmentDto>>
{
    private static readonly string[] AllowedTiers = ["BRONZE", "SILVER", "GOLD", "PLATINUM", "DIAMOND"];

    private readonly MemberDbContext _dbContext;
    private readonly IHasher _hasher;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public AssignTierHandler(
        MemberDbContext dbContext,
        IHasher hasher,
        IEventPublisher eventPublisher,
        IAuditLogger auditLogWriter)
    {
        _dbContext = dbContext;
        _hasher = hasher;
        _eventPublisher = eventPublisher;
        _auditLogWriter = auditLogWriter;
    }

    public async Task<Result<MemberTierAssignmentDto>> Handle(AssignTierCommand request, CancellationToken cancellationToken)
    {
        if (!AllowedTiers.Contains(request.Tier, StringComparer.OrdinalIgnoreCase))
        {
            return Result<MemberTierAssignmentDto>.Failure(Error.Validation("Invalid tier value"));
        }

        if (request.TierPoints < 0)
        {
            return Result<MemberTierAssignmentDto>.Failure(Error.Validation("Tier points cannot be negative"));
        }

        var normalizedTier = request.Tier.ToUpperInvariant();
        var hash = _hasher.ComputeHash($"{request.MemberId}:{normalizedTier}:{request.IdempotencyKey}:tier");
        var existingRecord = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "member_tier_assign", cancellationToken);

        if (existingRecord is not null)
        {
            if (existingRecord.Hash != hash)
            {
                return Result<MemberTierAssignmentDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existingRecord.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<MemberTierAssignmentDto>(existingRecord.ResponsePayload);
                if (dto is not null)
                {
                    return Result<MemberTierAssignmentDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "member_tier_assign",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberTierAssignmentDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        var latestAssignment = await _dbContext.TierHistory
            .Where(x => x.MemberId == member.Id)
            .OrderByDescending(x => x.AssignedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (member.Tier.Equals(normalizedTier, StringComparison.OrdinalIgnoreCase)
            && member.TierPoints == request.TierPoints
            && member.TierExpiresAt == request.TierExpiresAt)
        {
            var assignedAtExisting = latestAssignment?.AssignedAt ?? member.CreatedAt;
            var dto = new MemberTierAssignmentDto(member.Id, member.Tier, member.TierPoints, assignedAtExisting, member.TierExpiresAt);
            return Result<MemberTierAssignmentDto>.Success(dto);
        }

        var assignedAt = DateTimeOffset.UtcNow;
        member.Tier = normalizedTier;
        member.TierPoints = request.TierPoints;
        member.TierExpiresAt = request.TierExpiresAt;

        var history = new TierHistoryModel
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Tier = normalizedTier,
            Reason = request.Reason,
            Actor = request.Actor,
            AssignedAt = assignedAt
        };

        await _dbContext.TierHistory.AddAsync(history, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new MemberTierAssignmentDto(member.Id, member.Tier, member.TierPoints, assignedAt, member.TierExpiresAt);
        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "member_tier_assign", cancellationToken);
        idempotencyRecord.CompletedAt = assignedAt;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "members.tiers.assigned",
            EventType = nameof(TierAssignedEvent),
            OccurredAt = assignedAt,
            Payload = JsonSerializer.Serialize(new TierAssignedEvent(member.Id, member.Tier, member.TierPoints, assignedAt, request.Actor))
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Actor,
            Action = "AssignTier",
            TargetId = member.Id.ToString(),
            Reason = request.Reason,
            Details = $"Tier: {member.Tier}, Points: {member.TierPoints}, ExpiresAt: {member.TierExpiresAt}",
            OriginalCommand = $"{nameof(AssignTierCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = member.Id,
            Tier = member.Tier,
            TierPoints = member.TierPoints,
            TierExpiresAt = member.TierExpiresAt,
            Actor = request.Actor,
            Reason = request.Reason,
            OccurredAt = assignedAt
        };
        await _eventPublisher.PublishAsync(eventPayload);

        return Result<MemberTierAssignmentDto>.Success(dtoResult);
    }
}

