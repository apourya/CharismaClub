using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Charisma.Common;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Application.Ledger;

public sealed record CreateVestingScheduleCommand(
    Guid AccountId,
    Guid? HoldingAccountId,
    decimal TotalAmount,
    DateTimeOffset StartAt,
    DateTimeOffset? CliffAt,
    int IntervalDays,
    int TotalPeriods,
    string IdempotencyKey,
    string? CorrelationId,
    string? CausationId,
    IDictionary<string, string>? Metadata) : IRequest<Result<VestingScheduleDto>>;

public sealed record ProcessVestingTickCommand(DateTimeOffset? AsOfUtc) : IRequest<Result<VestingTickResultDto>>;

public sealed record VestingScheduleDto(Guid ScheduleId, Guid AccountId, Guid HoldingAccountId, decimal TotalAmount, int TotalPeriods, string Status);

public sealed record VestingTickResultDto(int ReleasedCount, decimal ReleasedAmount, DateTimeOffset ProcessedAt);

public sealed class CreateVestingScheduleHandler : IRequestHandler<CreateVestingScheduleCommand, Result<VestingScheduleDto>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IHasher _hasher;

    public CreateVestingScheduleHandler(LedgerDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<VestingScheduleDto>> Handle(CreateVestingScheduleCommand request, CancellationToken cancellationToken)
    {
        if (request.TotalAmount <= 0)
        {
            return Result<VestingScheduleDto>.Failure(Error.Validation("TotalAmount must be positive"));
        }

        if (request.IntervalDays <= 0 || request.TotalPeriods <= 0)
        {
            return Result<VestingScheduleDto>.Failure(Error.Validation("IntervalDays and TotalPeriods must be positive"));
        }

        var account = await _dbContext.Accounts.FirstOrDefaultAsync(x => x.Id == request.AccountId, cancellationToken);
        if (account is null)
        {
            return Result<VestingScheduleDto>.Failure(new Error("ERR_ACCOUNT_NOT_FOUND", "Account not found", 404));
        }

        LedgerAccountModel holdingAccount;
        var holdingIsNew = false;
        if (request.HoldingAccountId.HasValue)
        {
            holdingAccount = await _dbContext.Accounts.FirstOrDefaultAsync(x => x.Id == request.HoldingAccountId.Value, cancellationToken)
                ?? throw new InvalidOperationException("Holding account not found");
            if (holdingAccount.Currency != account.Currency)
            {
                return Result<VestingScheduleDto>.Failure(Error.Validation("Holding account currency mismatch"));
            }
        }
        else
        {
            var existingHold = await _dbContext.Accounts.FirstOrDefaultAsync(x =>
                x.OwnerId == account.OwnerId &&
                x.Currency == account.Currency &&
                x.Kind == "VESTING_HOLD", cancellationToken);

            if (existingHold is null)
            {
                holdingAccount = new LedgerAccountModel
                {
                    Id = Guid.NewGuid(),
                    OwnerId = account.OwnerId,
                    Currency = account.Currency,
                    Kind = "VESTING_HOLD",
                    CreatedAt = DateTimeOffset.UtcNow
                };
                holdingIsNew = true;
            }
            else
            {
                holdingAccount = existingHold;
            }
        }

        if (holdingIsNew)
        {
            await _dbContext.Accounts.AddAsync(holdingAccount, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var payloadHash = _hasher.ComputeHash($"{request.IdempotencyKey}:{request.AccountId}:{request.TotalAmount}:{request.StartAt:o}");
        var existing = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_vesting_create", cancellationToken);
        if (existing is not null)
        {
            if (existing.Hash != payloadHash)
            {
                return Result<VestingScheduleDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<VestingScheduleDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<VestingScheduleDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "ledger_vesting_create",
                Hash = payloadHash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var metadataJson = request.Metadata is null or { Count: 0 }
            ? "{}"
            : JsonSerializer.Serialize(request.Metadata);

        var schedule = new VestingScheduleModel
        {
            Id = Guid.NewGuid(),
            AccountId = account.Id,
            HoldingAccountId = holdingAccount.Id,
            TotalAmount = request.TotalAmount,
            ReleasedAmount = 0,
            StartAt = request.StartAt,
            CliffAt = request.CliffAt,
            IntervalDays = request.IntervalDays,
            TotalPeriods = request.TotalPeriods,
            Status = "ACTIVE",
            Metadata = metadataJson,
            CreatedAt = DateTimeOffset.UtcNow
        };

        await _dbContext.VestingSchedules.AddAsync(schedule, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new VestingScheduleDto(schedule.Id, schedule.AccountId, schedule.HoldingAccountId, schedule.TotalAmount, schedule.TotalPeriods, schedule.Status);

        var idempotencyRecord = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "ledger_vesting_create", cancellationToken);
        idempotencyRecord.CompletedAt = DateTimeOffset.UtcNow;
        idempotencyRecord.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<VestingScheduleDto>.Success(dtoResult);
    }
}

public sealed class ProcessVestingTickHandler : IRequestHandler<ProcessVestingTickCommand, Result<VestingTickResultDto>>
{
    private readonly LedgerDbContext _dbContext;
    private readonly IMediator _mediator;

    public ProcessVestingTickHandler(LedgerDbContext dbContext, IMediator mediator)
    {
        _dbContext = dbContext;
        _mediator = mediator;
    }

    public async Task<Result<VestingTickResultDto>> Handle(ProcessVestingTickCommand request, CancellationToken cancellationToken)
    {
        var asOf = request.AsOfUtc ?? DateTimeOffset.UtcNow;
        var schedules = await _dbContext.VestingSchedules
            .Where(x => x.Status == "ACTIVE")
            .ToListAsync(cancellationToken);

        var releasedCount = 0;
        var releasedAmount = 0m;

        foreach (var schedule in schedules)
        {
            var effectiveStart = schedule.CliffAt ?? schedule.StartAt;
            if (asOf < effectiveStart)
            {
                continue;
            }

            var elapsed = (asOf - effectiveStart).TotalDays;
            if (elapsed < 0)
            {
                continue;
            }

            var periodsElapsed = (int)Math.Floor(elapsed / schedule.IntervalDays) + 1;
            var vestedPeriods = Math.Min(schedule.TotalPeriods, periodsElapsed);
            var vestedAmount = Math.Round(schedule.TotalAmount * vestedPeriods / schedule.TotalPeriods, 2, MidpointRounding.AwayFromZero);
            var amountToRelease = vestedAmount - schedule.ReleasedAmount;
            if (amountToRelease <= 0)
            {
                continue;
            }

            var metadata = new Dictionary<string, string>
            {
                ["type"] = "vesting_release",
                ["scheduleId"] = schedule.Id.ToString()
            };

            var journalResult = await _mediator.Send(new PostJournalEntryCommand(
                $"VEST-{schedule.Id}",
                (await _dbContext.Accounts.FirstAsync(x => x.Id == schedule.AccountId, cancellationToken)).Currency,
                "Vesting release",
                $"{schedule.Id}-tick-{asOf:O}",
                "VESTING_RELEASE",
                new[]
                {
                    new PostJournalEntryLine(schedule.HoldingAccountId, "DEBIT", amountToRelease, "vesting-hold"),
                    new PostJournalEntryLine(schedule.AccountId, "CREDIT", amountToRelease, "vesting-release")
                },
                null,
                null,
                metadata), cancellationToken);

            if (!journalResult.IsSuccess)
            {
                continue;
            }

            schedule.ReleasedAmount += amountToRelease;
            if (schedule.ReleasedAmount >= schedule.TotalAmount)
            {
                schedule.Status = "COMPLETED";
            }

            releasedCount++;
            releasedAmount += amountToRelease;

            _dbContext.VestingReleases.Add(new VestingReleaseModel
            {
                Id = Guid.NewGuid(),
                ScheduleId = schedule.Id,
                JournalEntryId = journalResult.Value!.JournalId,
                Amount = amountToRelease,
                ReleasedAt = asOf
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dto = new VestingTickResultDto(releasedCount, releasedAmount, asOf);
        return Result<VestingTickResultDto>.Success(dto);
    }
}


