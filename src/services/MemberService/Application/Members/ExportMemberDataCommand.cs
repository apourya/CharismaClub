using System;
using System.Linq;
using System.Text.Json;
using Charisma.Common;
using Charisma.MemberService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record ExportMemberDataCommand(Guid MemberId, string RequestedBy, string ExportType) : IRequest<Result<MemberExportDto>>;

public sealed record MemberExportDto(Guid ExportId, Guid MemberId, string ExportType, string Payload, DateTimeOffset ExportedAt);

public sealed class ExportMemberDataHandler : IRequestHandler<ExportMemberDataCommand, Result<MemberExportDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IEventPublisher _eventPublisher;
    private readonly IAuditLogger _auditLogWriter;

    public ExportMemberDataHandler(
        MemberDbContext dbContext,
        IEventPublisher eventPublisher,
        IAuditLogger auditLogWriter)
    {
        _dbContext = dbContext;
        _eventPublisher = eventPublisher;
        _auditLogWriter = auditLogWriter;
    }

    public async Task<Result<MemberExportDto>> Handle(ExportMemberDataCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberExportDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var documents = await _dbContext.Documents.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);

        var payload = JsonSerializer.Serialize(new
        {
            Member = member,
            Attributes = attributes,
            Preferences = preferences,
            Documents = documents.Select(x => new { x.DocumentType, x.Status, x.UploadedAt }),
            ExportedAt = DateTimeOffset.UtcNow
        });

        var export = new MemberExportModel
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            ExportType = request.ExportType,
            Payload = payload,
            RequestedBy = request.RequestedBy,
            ExportedAt = DateTimeOffset.UtcNow
        };

        _dbContext.Exports.Add(export);
        await _dbContext.SaveChangesAsync(cancellationToken);

        // Audit log entry
        var auditEntry = new AuditLogEntry
        {
            Actor = request.RequestedBy,
            Action = "ExportMemberData",
            TargetId = member.Id.ToString(),
            Reason = $"ExportType: {request.ExportType}",
            Details = $"ExportId: {export.Id}",
            OriginalCommand = $"{nameof(ExportMemberDataCommand)}: {System.Text.Json.JsonSerializer.Serialize(request)}"
        };
        await _auditLogWriter.WriteAsync(auditEntry);

        // Event publishing
        var eventPayload = new
        {
            MemberId = member.Id,
            ExportId = export.Id,
            ExportType = request.ExportType,
            Actor = request.RequestedBy,
            OccurredAt = export.ExportedAt
        };
        await _eventPublisher.PublishAsync(eventPayload);

        return Result<MemberExportDto>.Success(new MemberExportDto(export.Id, member.Id, export.ExportType, export.Payload, export.ExportedAt));
    }
}

public sealed record AnonymizeMemberDataCommand(Guid MemberId, string Actor) : IRequest<Result>;

public sealed class AnonymizeMemberDataHandler : IRequestHandler<AnonymizeMemberDataCommand, Result>
{
    private readonly MemberDbContext _dbContext;

    public AnonymizeMemberDataHandler(MemberDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result> Handle(AnonymizeMemberDataCommand request, CancellationToken cancellationToken)
    {
        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        member.Email = $"anon-{member.Id}@charisma.local";
        member.FirstName = "Anonymized";
        member.LastName = "Member";
        member.Status = "ANONYMIZED";
        member.DeletedAt = DateTimeOffset.UtcNow;

        _dbContext.Attributes.RemoveRange(_dbContext.Attributes.Where(x => x.MemberId == member.Id));
        _dbContext.Preferences.RemoveRange(_dbContext.Preferences.Where(x => x.MemberId == member.Id));

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}


