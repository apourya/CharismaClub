using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Charisma.Common;
using Charisma.VoucherService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.VoucherService.Application.Vouchers;

public sealed record GenerateVoucherBatchCommand(
    string CodePattern,
    int Size,
    Guid? CampaignId,
    DateTimeOffset? ExpiresAt,
    int MaxRedemptions,
    string IdempotencyKey) : IRequest<Result<VoucherBatchDto>>;

public sealed record VoucherBatchDto(
    Guid BatchId,
    string CodePattern,
    int Size,
    Guid? CampaignId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt);

public sealed record IssueVoucherToMemberCommand(
    Guid BatchId,
    Guid MemberId,
    string IdempotencyKey) : IRequest<Result<VoucherDto>>;

public sealed record RedeemVoucherCommand(
    string Code,
    Guid MemberId,
    string IdempotencyKey) : IRequest<Result<VoucherRedeemedDto>>;

public sealed record RevokeVoucherCommand(
    string Code,
    string Reason,
    string IdempotencyKey) : IRequest<Result<VoucherRevokedDto>>;

public sealed record ExtendVoucherExpiryCommand(
    string Code,
    DateTimeOffset ExpiresAt,
    string IdempotencyKey) : IRequest<Result<VoucherDto>>;

public sealed record VoucherDto(
    Guid VoucherId,
    Guid BatchId,
    Guid? MemberId,
    string Code,
    string Status,
    int RedemptionCount,
    int MaxRedemptions,
    DateTimeOffset? ExpiresAt);

public sealed record VoucherRedeemedDto(
// Removed: now using shared VoucherBatchGeneratedEvent and VoucherIssuedEvent from Charisma.Contracts.SharedDtosAndEvents
    string Code,
    Guid MemberId,
    DateTimeOffset RedeemedAt);

public sealed record VoucherRevokedDto(
    Guid VoucherId,
    string Code,
    string Reason,
    DateTimeOffset RevokedAt);

public sealed record VoucherBatchGeneratedEvent(
    Guid BatchId,
    string CodePattern,
    int Size,
    Guid? CampaignId,
    DateTimeOffset CreatedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record VoucherIssuedEvent(
    Guid VoucherId,
    Guid BatchId,
    Guid MemberId,
    string Code,
    DateTimeOffset IssuedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record VoucherRedeemedEvent(
    Guid VoucherId,
    Guid BatchId,
    Guid MemberId,
    string Code,
    DateTimeOffset RedeemedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record VoucherRevokedEvent(
    Guid VoucherId,
    Guid BatchId,
    string Code,
    string Reason,
    DateTimeOffset RevokedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed class GenerateVoucherBatchHandler : IRequestHandler<GenerateVoucherBatchCommand, Result<VoucherBatchDto>>
{
    private const int MaxBatchSize = 10_000;
    private readonly VoucherDbContext _dbContext;
    private readonly IHasher _hasher;

    public GenerateVoucherBatchHandler(VoucherDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<VoucherBatchDto>> Handle(GenerateVoucherBatchCommand request, CancellationToken cancellationToken)
    {
        if (request.Size <= 0 || request.Size > MaxBatchSize)
        {
            return Result<VoucherBatchDto>.Failure(Error.Validation($"Batch size must be between 1 and {MaxBatchSize}."));
        }

        if (string.IsNullOrWhiteSpace(request.CodePattern) || request.CodePattern.Length > 32)
        {
            return Result<VoucherBatchDto>.Failure(Error.Validation("Code pattern must be 1-32 characters."));
        }

        var hash = _hasher.ComputeHash($"{request.CodePattern}:{request.Size}:{request.CampaignId}:{request.ExpiresAt}:{request.IdempotencyKey}:generate");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_generate",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<VoucherBatchDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<VoucherBatchDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<VoucherBatchDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "vouchers_generate",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;
        var batch = new VoucherBatchModel
        {
            Id = Guid.NewGuid(),
            CampaignId = request.CampaignId,
            CodePattern = request.CodePattern,
            Size = request.Size,
            ExpiresAt = request.ExpiresAt,
            Status = "ACTIVE",
            CreatedAt = now
        };

        await _dbContext.Batches.AddAsync(batch, cancellationToken);

        // Generate codes deterministically but with good randomness; pattern prefix + random suffix
        var vouchers = new List<VoucherModel>(request.Size);
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var rng = RandomNumberGenerator.Create();

        for (var i = 0; i < request.Size; i++)
        {
            string code;
            do
            {
                var bytes = new byte[6];
                rng.GetBytes(bytes);
                var suffix = Convert.ToHexString(bytes);
                code = $"{request.CodePattern}{suffix}";
            } while (!codes.Add(code));

            vouchers.Add(new VoucherModel
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                Code = code,
                MaxRedemptions = request.MaxRedemptions <= 0 ? 1 : request.MaxRedemptions,
                RedemptionCount = 0,
                CreatedAt = now,
                ExpiresAt = request.ExpiresAt,
                Status = "ISSUED"
            });
        }

        await _dbContext.Vouchers.AddRangeAsync(vouchers, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new VoucherBatchDto(batch.Id, batch.CodePattern, batch.Size, batch.CampaignId, batch.CreatedAt, batch.ExpiresAt);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_generate",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "vouchers.batch.generated",
            EventType = nameof(VoucherBatchGeneratedEvent),
            Payload = JsonSerializer.Serialize(new VoucherBatchGeneratedEvent(
                batch.Id,
                batch.CodePattern,
                batch.Size,
                batch.CampaignId,
                batch.CreatedAt)),
            OccurredAt = now,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<VoucherBatchDto>.Success(dtoResult);
    }
}

public sealed class IssueVoucherToMemberHandler : IRequestHandler<IssueVoucherToMemberCommand, Result<VoucherDto>>
{
    private readonly VoucherDbContext _dbContext;
    private readonly IHasher _hasher;

    public IssueVoucherToMemberHandler(VoucherDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<VoucherDto>> Handle(IssueVoucherToMemberCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.BatchId}:{request.MemberId}:{request.IdempotencyKey}:issue");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_issue",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<VoucherDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<VoucherDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<VoucherDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "vouchers_issue",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var voucher = await _dbContext.Vouchers
            .Where(v => v.BatchId == request.BatchId && v.MemberId == null && v.Status == "ISSUED")
            .OrderBy(v => v.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (voucher is null)
        {
            return Result<VoucherDto>.Failure(Error.Validation("No unassigned vouchers available in batch"));
        }

        voucher.MemberId = request.MemberId;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new VoucherDto(
            voucher.Id,
            voucher.BatchId,
            voucher.MemberId,
            voucher.Code,
            voucher.Status,
            voucher.RedemptionCount,
            voucher.MaxRedemptions,
            voucher.ExpiresAt);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_issue",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "vouchers.issued",
            EventType = nameof(VoucherIssuedEvent),
            Payload = JsonSerializer.Serialize(new VoucherIssuedEvent(
                voucher.Id,
                voucher.BatchId,
                voucher.MemberId ?? Guid.Empty,
                voucher.Code,
                DateTimeOffset.UtcNow)),
            OccurredAt = DateTimeOffset.UtcNow,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<VoucherDto>.Success(dtoResult);
    }
}

public sealed class RedeemVoucherHandler : IRequestHandler<RedeemVoucherCommand, Result<VoucherRedeemedDto>>
{
    private readonly VoucherDbContext _dbContext;
    private readonly IHasher _hasher;

    public RedeemVoucherHandler(VoucherDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<VoucherRedeemedDto>> Handle(RedeemVoucherCommand request, CancellationToken cancellationToken)
    {
        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        var hash = _hasher.ComputeHash($"{normalizedCode}:{request.MemberId}:{request.IdempotencyKey}:redeem");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_redeem",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<VoucherRedeemedDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<VoucherRedeemedDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<VoucherRedeemedDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "vouchers_redeem",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var voucher = await _dbContext.Vouchers.FirstOrDefaultAsync(
            x => x.Code == normalizedCode,
            cancellationToken);

        if (voucher is null)
        {
            return Result<VoucherRedeemedDto>.Failure(Error.NotFound("Voucher not found"));
        }

        if (voucher.ExpiresAt is { } expires && expires < DateTimeOffset.UtcNow)
        {
            voucher.Status = "EXPIRED";
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Result<VoucherRedeemedDto>.Failure(Error.Validation("Voucher expired"));
        }

        if (voucher.Status == "REVOKED")
        {
            return Result<VoucherRedeemedDto>.Failure(Error.Validation("Voucher revoked"));
        }

        if (voucher.RedemptionCount >= voucher.MaxRedemptions)
        {
            return Result<VoucherRedeemedDto>.Failure(Error.Validation("Voucher already fully redeemed"));
        }

        if (voucher.MemberId is not null && voucher.MemberId != request.MemberId)
        {
            return Result<VoucherRedeemedDto>.Failure(Error.Validation("Voucher assigned to a different member"));
        }

        voucher.MemberId ??= request.MemberId;
        voucher.RedemptionCount += 1;
        voucher.RedeemedAt = DateTimeOffset.UtcNow;
        if (voucher.RedemptionCount >= voucher.MaxRedemptions)
        {
            voucher.Status = "REDEEMED";
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new VoucherRedeemedDto(
            voucher.Id,
            voucher.Code,
            voucher.MemberId ?? request.MemberId,
            voucher.RedeemedAt!.Value);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_redeem",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "vouchers.redeemed",
            EventType = nameof(VoucherRedeemedEvent),
            Payload = JsonSerializer.Serialize(new VoucherRedeemedEvent(
                voucher.Id,
                voucher.BatchId,
                voucher.MemberId ?? request.MemberId,
                voucher.Code,
                voucher.RedeemedAt!.Value)),
            OccurredAt = voucher.RedeemedAt!.Value,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<VoucherRedeemedDto>.Success(dtoResult);
    }
}

public sealed class RevokeVoucherHandler : IRequestHandler<RevokeVoucherCommand, Result<VoucherRevokedDto>>
{
    private readonly VoucherDbContext _dbContext;
    private readonly IHasher _hasher;

    public RevokeVoucherHandler(VoucherDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<VoucherRevokedDto>> Handle(RevokeVoucherCommand request, CancellationToken cancellationToken)
    {
        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        var hash = _hasher.ComputeHash($"{normalizedCode}:{request.Reason}:{request.IdempotencyKey}:revoke");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_revoke",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<VoucherRevokedDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<VoucherRevokedDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<VoucherRevokedDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "vouchers_revoke",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var voucher = await _dbContext.Vouchers.FirstOrDefaultAsync(
            x => x.Code == normalizedCode,
            cancellationToken);

        if (voucher is null)
        {
            return Result<VoucherRevokedDto>.Failure(Error.NotFound("Voucher not found"));
        }

        if (voucher.Status == "REVOKED")
        {
            var dto = new VoucherRevokedDto(voucher.Id, voucher.Code, request.Reason, voucher.RedeemedAt ?? DateTimeOffset.UtcNow);
            return Result<VoucherRevokedDto>.Success(dto);
        }

        voucher.Status = "REVOKED";
        voucher.RedeemedAt ??= DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var result = new VoucherRevokedDto(voucher.Id, voucher.Code, request.Reason, voucher.RedeemedAt!.Value);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_revoke",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(result);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "vouchers.revoked",
            EventType = nameof(VoucherRevokedEvent),
            Payload = JsonSerializer.Serialize(new VoucherRevokedEvent(
                voucher.Id,
                voucher.BatchId,
                voucher.Code,
                request.Reason,
                voucher.RedeemedAt!.Value)),
            OccurredAt = voucher.RedeemedAt!.Value,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<VoucherRevokedDto>.Success(result);
    }
}

public sealed class ExtendVoucherExpiryHandler : IRequestHandler<ExtendVoucherExpiryCommand, Result<VoucherDto>>
{
    private readonly VoucherDbContext _dbContext;
    private readonly IHasher _hasher;

    public ExtendVoucherExpiryHandler(VoucherDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<VoucherDto>> Handle(ExtendVoucherExpiryCommand request, CancellationToken cancellationToken)
    {
        var normalized = request.Code.Trim().ToUpperInvariant();
        var hash = _hasher.ComputeHash($"{normalized}:{request.ExpiresAt:o}:{request.IdempotencyKey}:extend");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_extend",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<VoucherDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<VoucherDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<VoucherDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "vouchers_extend",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var voucher = await _dbContext.Vouchers.FirstOrDefaultAsync(x => x.Code == normalized, cancellationToken);
        if (voucher is null)
        {
            return Result<VoucherDto>.Failure(Error.NotFound("Voucher not found"));
        }

        if (request.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return Result<VoucherDto>.Failure(Error.Validation("Expiry must be in the future"));
        }

        voucher.ExpiresAt = request.ExpiresAt;
        voucher.Status = voucher.Status == "EXPIRED" ? "ISSUED" : voucher.Status;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new VoucherDto(
            voucher.Id,
            voucher.BatchId,
            voucher.MemberId,
            voucher.Code,
            voucher.Status,
            voucher.RedemptionCount,
            voucher.MaxRedemptions,
            voucher.ExpiresAt);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "vouchers_extend",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<VoucherDto>.Success(dtoResult);
    }
}


