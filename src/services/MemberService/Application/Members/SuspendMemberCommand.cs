using System;
using System.Linq;
using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record SuspendMemberCommand(Guid MemberId, string Reason, DateTimeOffset? ExpiresAt, string Actor) : IRequest<Result<MemberSuspensionDto>>;
public sealed record MemberSuspensionDto(Guid MemberId, string Status, DateTimeOffset? SuspendedUntil, string Reason);

public sealed class SuspendMemberHandler : IRequestHandler<SuspendMemberCommand, Result<MemberSuspensionDto>>
{

    private readonly MemberDbContext _dbContext;
    private readonly IMemberProjectionWriter _projectionWriter;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public SuspendMemberHandler(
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

    public async Task<Result<MemberSuspensionDto>> Handle(SuspendMemberCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberSuspensionDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        if (member.Status == "SUSPENDED")
        {
            return Result<MemberSuspensionDto>.Failure(Error.Conflict("ERR_MEMBER_ALREADY_SUSPENDED"));
        }

        member.Status = "SUSPENDED";
        member.SuspendedUntil = request.ExpiresAt;

        var suspensionModel = new MemberSuspensionModel
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Reason = request.Reason,
            SuspendedAt = DateTimeOffset.UtcNow,
            ExpiresAt = request.ExpiresAt,
            Actor = request.Actor,
            Status = "SUSPENDED"
        };
        _dbContext.Suspensions.Add(suspensionModel);

        await _dbContext.SaveChangesAsync(cancellationToken);

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Actor,
            Action = "SuspendMember",
            TargetId = member.Id.ToString(),
            Reason = request.Reason,
            Details = $"Suspended until: {request.ExpiresAt}",
            OriginalCommand = $"{nameof(SuspendMemberCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var suspensionEvent = new
        {
            MemberId = member.Id,
            Status = member.Status,
            SuspendedUntil = member.SuspendedUntil,
            Reason = request.Reason,
            Actor = request.Actor,
            OccurredAt = DateTimeOffset.UtcNow
        };
        await _eventPublisher.PublishAsync(suspensionEvent);

        return Result<MemberSuspensionDto>.Success(new MemberSuspensionDto(member.Id, member.Status, member.SuspendedUntil, request.Reason));
    }
}

public sealed record UnsuspendMemberCommand(Guid MemberId, string Actor) : IRequest<Result<MemberSuspensionDto>>;

public sealed class UnsuspendMemberHandler : IRequestHandler<UnsuspendMemberCommand, Result<MemberSuspensionDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IMemberProjectionWriter _projectionWriter;

    public UnsuspendMemberHandler(MemberDbContext dbContext, IMemberProjectionWriter projectionWriter)
    {
        _dbContext = dbContext;
        _projectionWriter = projectionWriter;
    }

    public async Task<Result<MemberSuspensionDto>> Handle(UnsuspendMemberCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberSuspensionDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        member.Status = "ACTIVE";
        member.SuspendedUntil = null;

        var latestSuspension = await _dbContext.Suspensions
            .Where(x => x.MemberId == member.Id && x.Status == "SUSPENDED")
            .OrderByDescending(x => x.SuspendedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (latestSuspension is not null)
        {
            latestSuspension.Status = "RELEASED";
            latestSuspension.ReleasedAt = DateTimeOffset.UtcNow;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        return Result<MemberSuspensionDto>.Success(new MemberSuspensionDto(member.Id, member.Status, member.SuspendedUntil, latestSuspension?.Reason ?? "unsuspended"));
    }
}


