using System.Linq;
using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record LinkWalletAccountCommand(Guid MemberId, Guid WalletAccountId, string Actor) : IRequest<Result<MemberLinkDto>>;

public sealed class LinkWalletAccountHandler : IRequestHandler<LinkWalletAccountCommand, Result<MemberLinkDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IMemberProjectionWriter _projectionWriter;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public LinkWalletAccountHandler(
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

    public async Task<Result<MemberLinkDto>> Handle(LinkWalletAccountCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberLinkDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        member.WalletAccountId = request.WalletAccountId;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.Actor,
            Action = "LinkWalletAccount",
            TargetId = member.Id.ToString(),
            Reason = "Wallet account linked",
            Details = $"WalletAccountId: {request.WalletAccountId}",
            OriginalCommand = $"{nameof(LinkWalletAccountCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = member.Id,
            WalletAccountId = request.WalletAccountId,
            Actor = request.Actor,
            OccurredAt = DateTimeOffset.UtcNow
        };
        await _eventPublisher.PublishAsync(eventPayload);

        return Result<MemberLinkDto>.Success(new MemberLinkDto(member.Id, member.IdentityUserId, member.WalletAccountId));
    }
}


