using System.Text.Json;
using Charisma.AdminService.Infrastructure;
using Charisma.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.AdminService.Application.Admin;

public sealed record FreezeLedgerCommand(
    bool Freeze,
    string Reason,
    Guid ActorId,
    string IdempotencyKey) : IRequest<Result<LedgerFreezeDto>>;

public sealed record LedgerFreezeDto(
    bool IsFrozen,
    string Reason,
    Guid ActorId,
    DateTimeOffset UpdatedAt);

public sealed class FreezeLedgerHandler : IRequestHandler<FreezeLedgerCommand, Result<LedgerFreezeDto>>
{
    private readonly AdminDbContext _dbContext;
    private readonly IHasher _hasher;

    public FreezeLedgerHandler(AdminDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<LedgerFreezeDto>> Handle(FreezeLedgerCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.Freeze}:{request.Reason}:{request.IdempotencyKey}:freeze");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "admin_ledger_freeze",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<LedgerFreezeDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var cached = JsonSerializer.Deserialize<LedgerFreezeDto>(existing.ResponsePayload);
                if (cached is not null)
                {
                    return Result<LedgerFreezeDto>.Success(cached);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "admin_ledger_freeze",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var freeze = await _dbContext.LedgerFreezeStates.FirstOrDefaultAsync(cancellationToken);
        if (freeze is null)
        {
            freeze = new LedgerFreezeStateModel
            {
                Id = Guid.NewGuid(),
                IsFrozen = request.Freeze,
                Reason = request.Reason,
                ActorId = request.ActorId,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            _dbContext.LedgerFreezeStates.Add(freeze);
        }
        else
        {
            freeze.IsFrozen = request.Freeze;
            freeze.Reason = request.Reason;
            freeze.ActorId = request.ActorId;
            freeze.UpdatedAt = DateTimeOffset.UtcNow;
        }

        _dbContext.AuditLogs.Add(new AuditLogModel
        {
            Action = $"LedgerFreeze_{(request.Freeze ? "ENABLED" : "DISABLED")}",
            Actor = request.ActorId.ToString(),
            Payload = JsonSerializer.Serialize(new { request.Freeze, request.Reason }),
            CreatedAt = DateTimeOffset.UtcNow
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dto = new LedgerFreezeDto(freeze.IsFrozen, freeze.Reason, freeze.ActorId, freeze.UpdatedAt);
        var record = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "admin_ledger_freeze", cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dto);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<LedgerFreezeDto>.Success(dto);
    }
}

