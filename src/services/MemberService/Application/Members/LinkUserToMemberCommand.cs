using System.Linq;
using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record LinkUserToMemberCommand(Guid MemberId, Guid IdentityUserId, string Actor) : IRequest<Result<MemberLinkDto>>;
public sealed record MemberLinkDto(Guid MemberId, Guid? IdentityUserId, Guid? WalletAccountId);

public sealed class LinkUserToMemberHandler : IRequestHandler<LinkUserToMemberCommand, Result<MemberLinkDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IMemberProjectionWriter _projectionWriter;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public LinkUserToMemberHandler(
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

    public async Task<Result<MemberLinkDto>> Handle(LinkUserToMemberCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberLinkDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        var linkExists = await _dbContext.Members.AnyAsync(x => x.IdentityUserId == request.IdentityUserId && x.Id != request.MemberId, cancellationToken);
        if (linkExists)
        {
            return Result<MemberLinkDto>.Failure(Error.Conflict("ERR_MEMBER_IDENTITY_CONFLICT"));
        }

        member.IdentityUserId = request.IdentityUserId;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Actor,
            Action = "LinkUserToMember",
            TargetId = member.Id.ToString(),
            Reason = "User linked to member",
            Details = $"IdentityUserId: {request.IdentityUserId}",
            OriginalCommand = $"{nameof(LinkUserToMemberCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = member.Id,
            IdentityUserId = request.IdentityUserId,
            Actor = request.Actor,
            OccurredAt = DateTimeOffset.UtcNow
        };
        await _eventPublisher.PublishAsync(eventPayload);

        return Result<MemberLinkDto>.Success(new MemberLinkDto(member.Id, member.IdentityUserId!.Value, member.WalletAccountId));
    }
}

public sealed record UnlinkUserFromMemberCommand(Guid MemberId, string Actor) : IRequest<Result>;

public sealed class UnlinkUserFromMemberHandler : IRequestHandler<UnlinkUserFromMemberCommand, Result>
{
    private readonly MemberDbContext _dbContext;
    private readonly IMemberProjectionWriter _projectionWriter;

    public UnlinkUserFromMemberHandler(MemberDbContext dbContext, IMemberProjectionWriter projectionWriter)
    {
        _dbContext = dbContext;
        _projectionWriter = projectionWriter;
    }

    public async Task<Result> Handle(UnlinkUserFromMemberCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        member.IdentityUserId = null;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        return Result.Success();
    }
}


