using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.MemberService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record KycVerificationResultCommand(
    Guid MemberId,
    bool Approved,
    string? Reason,
    string Actor,
    string IdempotencyKey) : IRequest<Result<MemberKycResultDto>>;

public sealed record MemberKycResultDto(
    Guid MemberId,
    string KycStatus,
    DateTimeOffset? CompletedAt,
    string? Reason);

public sealed class KycVerificationResultHandler : IRequestHandler<KycVerificationResultCommand, Result<MemberKycResultDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IHasher _hasher;

    public KycVerificationResultHandler(MemberDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<MemberKycResultDto>> Handle(KycVerificationResultCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.MemberId}:{request.Approved}:{request.IdempotencyKey}:kyc:result");
        var existingRecord = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "member_kyc_result", cancellationToken);

        if (existingRecord is not null)
        {
            if (existingRecord.Hash != hash)
            {
                return Result<MemberKycResultDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existingRecord.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<MemberKycResultDto>(existingRecord.ResponsePayload);
                if (dto is not null)
                {
                    return Result<MemberKycResultDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "member_kyc_result",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var member = await _dbContext.Members.FirstOrDefaultAsync(x => x.Id == request.MemberId, cancellationToken);
        if (member is null)
        {
            return Result<MemberKycResultDto>.Failure(Error.NotFound("ERR_MEMBER_NOT_FOUND"));
        }

        var newStatus = request.Approved ? "VERIFIED" : "REJECTED";
        if (member.KycStatus == newStatus && member.KycCompletedAt is not null)
        {
            var existingDto = new MemberKycResultDto(member.Id, member.KycStatus, member.KycCompletedAt, request.Reason);
            return Result<MemberKycResultDto>.Success(existingDto);
        }

        var completedAt = DateTimeOffset.UtcNow;
        member.KycStatus = newStatus;
        member.KycCompletedAt = completedAt;

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new MemberKycResultDto(member.Id, member.KycStatus, member.KycCompletedAt, request.Reason);
        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "member_kyc_result", cancellationToken);
        idempotencyRecord.CompletedAt = completedAt;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "members.kyc.completed",
            EventType = nameof(MemberKycVerifiedEvent),
            OccurredAt = completedAt,
            Payload = JsonSerializer.Serialize(new MemberKycVerifiedEvent(member.Id, request.Approved, request.Reason, completedAt))
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<MemberKycResultDto>.Success(dtoResult);
    }
}

