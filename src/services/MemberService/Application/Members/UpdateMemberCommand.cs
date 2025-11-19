using System.Text.Json;
using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record UpdateMemberCommand(
    Guid MemberId,
    string? Email,
    string? FirstName,
    string? LastName,
    string? Locale,
    string? MarketingOptInStatus,
    string Actor) : IRequest<Result<MemberDetailsDto>>;

public sealed class UpdateMemberHandler : IRequestHandler<UpdateMemberCommand, Result<MemberDetailsDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IMemberProjectionWriter _projectionWriter;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public UpdateMemberHandler(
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

    public async Task<Result<MemberDetailsDto>> Handle(UpdateMemberCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members
            .FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);

        if (member is null)
        {
            return Result<MemberDetailsDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            member.Email = request.Email.Trim().ToLowerInvariant();
        }

        if (!string.IsNullOrWhiteSpace(request.FirstName))
        {
            member.FirstName = request.FirstName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(request.LastName))
        {
            member.LastName = request.LastName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(request.Locale))
        {
            member.Locale = request.Locale;
        }

        if (!string.IsNullOrWhiteSpace(request.MarketingOptInStatus))
        {
            member.MarketingOptInStatus = request.MarketingOptInStatus;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Actor,
            Action = "UpdateMember",
            TargetId = member.Id.ToString(),
            Reason = "Member updated",
            Details = $"Email: {member.Email}, FirstName: {member.FirstName}, LastName: {member.LastName}",
            OriginalCommand = $"{nameof(UpdateMemberCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = member.Id,
            Email = member.Email,
            FirstName = member.FirstName,
            LastName = member.LastName,
            Locale = member.Locale,
            MarketingOptInStatus = member.MarketingOptInStatus,
            Actor = request.Actor,
            OccurredAt = DateTimeOffset.UtcNow
        };
        await _eventPublisher.PublishAsync(eventPayload);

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


