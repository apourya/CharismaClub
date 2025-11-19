using System;
using System.Linq;
using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record CreateReferralCommand(Guid MemberId, string ReferralCode, string Actor) : IRequest<Result<MemberReferralDto>>;

public sealed record MemberReferralDto(Guid MemberId, Guid ReferrerId, string ReferralCode);

public sealed class CreateReferralHandler : IRequestHandler<CreateReferralCommand, Result<MemberReferralDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IMemberProjectionWriter _projectionWriter;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public CreateReferralHandler(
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

    public async Task<Result<MemberReferralDto>> Handle(CreateReferralCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberReferralDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        if (member.ReferralCode.Equals(request.ReferralCode, StringComparison.OrdinalIgnoreCase))
        {
            return Result<MemberReferralDto>.Failure(Error.Validation("ERR_REFERRAL_INVALID"));
        }

        if (member.ReferredByMemberId is not null)
        {
            return Result<MemberReferralDto>.Failure(Error.Conflict("ERR_REFERRAL_ALREADY_LINKED"));
        }

        var referrer = await _dbContext.Members.FirstOrDefaultAsync(x => x.ReferralCode == request.ReferralCode, cancellationToken);
        if (referrer is null)
        {
            return Result<MemberReferralDto>.Failure(Error.NotFound("ERR_REFERRAL_INVALID"));
        }

        member.ReferredByMemberId = referrer.Id;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Actor,
            Action = "CreateReferral",
            TargetId = member.Id.ToString(),
            Reason = "Referral created",
            Details = $"ReferrerId: {referrer.Id}, ReferralCode: {request.ReferralCode}",
            OriginalCommand = $"{nameof(CreateReferralCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = member.Id,
            ReferrerId = referrer.Id,
            ReferralCode = request.ReferralCode,
            Actor = request.Actor,
            OccurredAt = DateTimeOffset.UtcNow
        };
        await _eventPublisher.PublishAsync(eventPayload);

        return Result<MemberReferralDto>.Success(new MemberReferralDto(member.Id, referrer.Id, referrer.ReferralCode));
    }
}


