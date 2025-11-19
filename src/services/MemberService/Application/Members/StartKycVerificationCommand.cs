using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.MemberService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record StartKycVerificationCommand(
    Guid MemberId,
    string DocumentType,
    string FileName,
    Stream Content,
    string ContentType,
    string Actor,
    string IdempotencyKey) : IRequest<Result<MemberKycDocumentDto>>;

public sealed record MemberKycDocumentDto(
    Guid DocumentId,
    Guid MemberId,
    string DocumentType,
    string Status,
    DateTimeOffset UploadedAt);

public sealed class StartKycVerificationHandler : IRequestHandler<StartKycVerificationCommand, Result<MemberKycDocumentDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IMemberDocumentStorage _storage;
    private readonly IHasher _hasher;

    public StartKycVerificationHandler(MemberDbContext dbContext, IMemberDocumentStorage storage, IHasher hasher)
    {
        _dbContext = dbContext;
        _storage = storage;
        _hasher = hasher;
    }

    public async Task<Result<MemberKycDocumentDto>> Handle(StartKycVerificationCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.MemberId}:{request.DocumentType}:{request.IdempotencyKey}:kyc:start");
        var existingRecord = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "member_kyc_start", cancellationToken);

        if (existingRecord is not null)
        {
            if (existingRecord.Hash != hash)
            {
                return Result<MemberKycDocumentDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existingRecord.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<MemberKycDocumentDto>(existingRecord.ResponsePayload);
                if (dto is not null)
                {
                    return Result<MemberKycDocumentDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "member_kyc_start",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberKycDocumentDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        var now = DateTimeOffset.UtcNow;
        var storagePath = await _storage.SaveAsync(member.Id, request.FileName, request.Content, request.ContentType, cancellationToken);

        var document = new MemberDocumentModel
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            DocumentType = request.DocumentType,
            FileName = request.FileName,
            ContentType = request.ContentType,
            StoragePath = storagePath,
            UploadedAt = now,
            Status = "RECEIVED"
        };

        member.KycStatus = "PENDING";
        member.KycSubmittedAt = now;

        await _dbContext.Documents.AddAsync(document, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new MemberKycDocumentDto(document.Id, document.MemberId, document.DocumentType, document.Status, document.UploadedAt);

        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "member_kyc_start", cancellationToken);
        idempotencyRecord.CompletedAt = now;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            EventType = nameof(MemberKycSubmittedEvent),
            Topic = "members.kyc.submitted",
            OccurredAt = now,
            Payload = JsonSerializer.Serialize(new MemberKycSubmittedEvent(member.Id, document.Id, document.DocumentType, now))
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<MemberKycDocumentDto>.Success(dtoResult);
    }
}

