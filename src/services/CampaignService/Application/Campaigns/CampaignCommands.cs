using System.Text.Json;
using Charisma.CampaignService.Infrastructure;
using Charisma.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.CampaignService.Application.Campaigns;

public sealed record CreateCampaignCommand(
    string Name,
    string Description,
    decimal Budget,
    string Currency,
    string Segment,
    decimal RewardAmount,
    string IdempotencyKey) : IRequest<Result<CampaignDto>>;

public sealed record StartCampaignCommand(
    Guid CampaignId,
    string IdempotencyKey) : IRequest<Result<CampaignDto>>;

public sealed record StopCampaignCommand(
    Guid CampaignId,
    string IdempotencyKey) : IRequest<Result<CampaignDto>>;

public sealed record UpdateCampaignCommand(
    Guid CampaignId,
    string Name,
    string Description,
    decimal Budget,
    string Segment,
    decimal RewardAmount,
    string IdempotencyKey) : IRequest<Result<CampaignDto>>;

public sealed record SetCampaignBudgetCommand(
    Guid CampaignId,
    decimal Budget,
    string IdempotencyKey) : IRequest<Result<CampaignDto>>;

public sealed record TriggerCampaignCommand(
    Guid CampaignId,
    Guid MemberId,
    string IdempotencyKey) : IRequest<Result<CampaignTriggerDto>>;

public sealed record SimulateCampaignCommand(
    Guid CampaignId,
    int SampleSize,
    string IdempotencyKey) : IRequest<Result<CampaignSimulationDto>>;

public sealed record CampaignDto(
    Guid CampaignId,
    string Name,
    string Description,
    string Status,
    decimal Budget,
    string Currency,
    string Segment,
    decimal RewardAmount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt);

public sealed record CampaignTriggerDto(
    Guid TriggerId,
    Guid CampaignId,
    Guid MemberId,
    string ResultStatus,
    DateTimeOffset TriggeredAt);

public sealed record CampaignCreatedEvent(
    Guid CampaignId,
    string Name,
    string Segment,
    decimal RewardAmount,
    string Currency,
    DateTimeOffset CreatedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record CampaignStartedEvent(
    Guid CampaignId,
    DateTimeOffset StartedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record CampaignTriggeredEvent(
    Guid CampaignId,
    Guid MemberId,
    decimal RewardAmount,
    string Currency,
    Guid TriggerId,
    DateTimeOffset TriggeredAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record CampaignStoppedEvent(Guid CampaignId, DateTimeOffset StoppedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record CampaignBudgetUpdatedEvent(Guid CampaignId, decimal Budget, DateTimeOffset UpdatedAt)
{
    public string SchemaVersion { get; init; } = "1.0.0";
}

public sealed record CampaignSimulationDto(Guid CampaignId, int SampleSize, int EstimatedWinners, decimal EstimatedCost);

public sealed class CreateCampaignHandler : IRequestHandler<CreateCampaignCommand, Result<CampaignDto>>
{
    private readonly CampaignDbContext _dbContext;
    private readonly IHasher _hasher;

    public CreateCampaignHandler(CampaignDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<CampaignDto>> Handle(CreateCampaignCommand request, CancellationToken cancellationToken)
    {
        if (request.Budget <= 0 || request.RewardAmount <= 0)
        {
            return Result<CampaignDto>.Failure(Error.Validation("Budget and reward amount must be positive."));
        }

        var hash = _hasher.ComputeHash($"{request.Name}:{request.Budget}:{request.Currency}:{request.IdempotencyKey}:campaign");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_create",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<CampaignDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<CampaignDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<CampaignDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "campaigns_create",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var entity = new CampaignModel
        {
            Id = Guid.NewGuid(),
            Name = request.Name,
            Description = request.Description,
            Budget = request.Budget,
            CostCurrency = request.Currency,
            Segment = request.Segment,
            RewardAmount = request.RewardAmount,
            Status = "DRAFT"
        };
        await _dbContext.Campaigns.AddAsync(entity, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = MapDto(entity);
        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_create",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "campaigns.created",
            EventType = nameof(CampaignCreatedEvent),
            Payload = JsonSerializer.Serialize(new CampaignCreatedEvent(
                entity.Id,
                entity.Name,
                entity.Segment,
                entity.RewardAmount,
                entity.CostCurrency,
                entity.CreatedAt)),
            OccurredAt = entity.CreatedAt,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<CampaignDto>.Success(dtoResult);
    }

    internal static CampaignDto MapDto(CampaignModel model) =>
        new(model.Id, model.Name, model.Description, model.Status, model.Budget, model.CostCurrency, model.Segment,
            model.RewardAmount, model.CreatedAt, model.StartedAt, model.EndedAt);
}

public sealed class StartCampaignHandler : IRequestHandler<StartCampaignCommand, Result<CampaignDto>>
{
    private readonly CampaignDbContext _dbContext;
    private readonly IHasher _hasher;

    public StartCampaignHandler(CampaignDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<CampaignDto>> Handle(StartCampaignCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.CampaignId}:{request.IdempotencyKey}:start");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_start",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<CampaignDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<CampaignDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<CampaignDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "campaigns_start",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var campaign = await _dbContext.Campaigns.FirstOrDefaultAsync(x => x.Id == request.CampaignId, cancellationToken);
        if (campaign is null)
        {
            return Result<CampaignDto>.Failure(Error.NotFound("Campaign not found"));
        }

        if (campaign.Status == "ACTIVE")
        {
            return Result<CampaignDto>.Success(CreateCampaignHandler.MapDto(campaign));
        }

        campaign.Status = "ACTIVE";
        campaign.StartedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = CreateCampaignHandler.MapDto(campaign);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_start",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "campaigns.started",
            EventType = nameof(CampaignStartedEvent),
            Payload = JsonSerializer.Serialize(new CampaignStartedEvent(
                campaign.Id,
                campaign.StartedAt!.Value)),
            OccurredAt = campaign.StartedAt!.Value,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<CampaignDto>.Success(dtoResult);
    }
}

public sealed class StopCampaignHandler : IRequestHandler<StopCampaignCommand, Result<CampaignDto>>
{
    private readonly CampaignDbContext _dbContext;
    private readonly IHasher _hasher;

    public StopCampaignHandler(CampaignDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<CampaignDto>> Handle(StopCampaignCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.CampaignId}:{request.IdempotencyKey}:stop");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_stop", cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<CampaignDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<CampaignDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<CampaignDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "campaigns_stop",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var campaign = await _dbContext.Campaigns.FirstOrDefaultAsync(x => x.Id == request.CampaignId, cancellationToken);
        if (campaign is null)
        {
            return Result<CampaignDto>.Failure(Error.NotFound("Campaign not found"));
        }

        campaign.Status = "STOPPED";
        campaign.EndedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = CreateCampaignHandler.MapDto(campaign);
        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_stop", cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "campaigns.stopped",
            EventType = nameof(CampaignStoppedEvent),
            Payload = JsonSerializer.Serialize(new CampaignStoppedEvent(campaign.Id, campaign.EndedAt!.Value)),
            OccurredAt = campaign.EndedAt!.Value,
            SchemaVersion = "1.0.0"
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<CampaignDto>.Success(dtoResult);
    }
}

public sealed class UpdateCampaignHandler : IRequestHandler<UpdateCampaignCommand, Result<CampaignDto>>
{
    private readonly CampaignDbContext _dbContext;
    private readonly IHasher _hasher;

    public UpdateCampaignHandler(CampaignDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<CampaignDto>> Handle(UpdateCampaignCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.CampaignId}:{request.Name}:{request.IdempotencyKey}:update");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_update", cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<CampaignDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<CampaignDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<CampaignDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "campaigns_update",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var campaign = await _dbContext.Campaigns.FirstOrDefaultAsync(x => x.Id == request.CampaignId, cancellationToken);
        if (campaign is null)
        {
            return Result<CampaignDto>.Failure(Error.NotFound("Campaign not found"));
        }

        campaign.Name = request.Name;
        campaign.Description = request.Description;
        campaign.Budget = request.Budget;
        campaign.Segment = request.Segment;
        campaign.RewardAmount = request.RewardAmount;
        campaign.UpdatedAt = DateTimeOffset.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = CreateCampaignHandler.MapDto(campaign);
        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_update", cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<CampaignDto>.Success(dtoResult);
    }
}

public sealed class SetCampaignBudgetHandler : IRequestHandler<SetCampaignBudgetCommand, Result<CampaignDto>>
{
    private readonly CampaignDbContext _dbContext;
    private readonly IHasher _hasher;

    public SetCampaignBudgetHandler(CampaignDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<CampaignDto>> Handle(SetCampaignBudgetCommand request, CancellationToken cancellationToken)
    {
        if (request.Budget <= 0)
        {
            return Result<CampaignDto>.Failure(Error.Validation("Budget must be positive"));
        }

        var hash = _hasher.ComputeHash($"{request.CampaignId}:{request.Budget}:{request.IdempotencyKey}:budget");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_budget", cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<CampaignDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<CampaignDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<CampaignDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "campaigns_budget",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var campaign = await _dbContext.Campaigns.FirstOrDefaultAsync(x => x.Id == request.CampaignId, cancellationToken);
        if (campaign is null)
        {
            return Result<CampaignDto>.Failure(Error.NotFound("Campaign not found"));
        }

        campaign.Budget = request.Budget;
        campaign.UpdatedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = CreateCampaignHandler.MapDto(campaign);
        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_budget",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "campaigns.budget.updated",
            EventType = nameof(CampaignBudgetUpdatedEvent),
            Payload = JsonSerializer.Serialize(new CampaignBudgetUpdatedEvent(
                campaign.Id,
                campaign.Budget,
                campaign.UpdatedAt ?? DateTimeOffset.UtcNow)),
            OccurredAt = campaign.UpdatedAt ?? DateTimeOffset.UtcNow,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<CampaignDto>.Success(dtoResult);
    }
}

public sealed class SimulateCampaignHandler : IRequestHandler<SimulateCampaignCommand, Result<CampaignSimulationDto>>
{
    private readonly CampaignDbContext _dbContext;
    private readonly IHasher _hasher;

    public SimulateCampaignHandler(CampaignDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<CampaignSimulationDto>> Handle(SimulateCampaignCommand request, CancellationToken cancellationToken)
    {
        if (request.SampleSize <= 0 || request.SampleSize > 100_000)
        {
            return Result<CampaignSimulationDto>.Failure(Error.Validation("Sample size out of range"));
        }

        var hash = _hasher.ComputeHash($"{request.CampaignId}:{request.SampleSize}:{request.IdempotencyKey}:simulate");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_simulate", cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<CampaignSimulationDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var cached = JsonSerializer.Deserialize<CampaignSimulationDto>(idempotency.ResponsePayload);
                if (cached is not null)
                {
                    return Result<CampaignSimulationDto>.Success(cached);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "campaigns_simulate",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var campaign = await _dbContext.Campaigns.FirstOrDefaultAsync(x => x.Id == request.CampaignId, cancellationToken);
        if (campaign is null)
        {
            return Result<CampaignSimulationDto>.Failure(Error.NotFound("Campaign not found"));
        }

        var random = new Random();
        var estimatedWinners = (int)Math.Ceiling(request.SampleSize * random.NextDouble() * 0.25);
        var estimatedCost = Math.Round(campaign.RewardAmount * estimatedWinners, 2);

        if (estimatedCost > campaign.Budget)
        {
            estimatedCost = campaign.Budget;
            estimatedWinners = (int)Math.Floor(estimatedCost / campaign.RewardAmount);
        }

        var dto = new CampaignSimulationDto(campaign.Id, request.SampleSize, estimatedWinners, estimatedCost);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_simulate", cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dto);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<CampaignSimulationDto>.Success(dto);
    }
}

public sealed class TriggerCampaignHandler : IRequestHandler<TriggerCampaignCommand, Result<CampaignTriggerDto>>
{
    private readonly CampaignDbContext _dbContext;
    private readonly IHasher _hasher;

    public TriggerCampaignHandler(CampaignDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<CampaignTriggerDto>> Handle(TriggerCampaignCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.CampaignId}:{request.MemberId}:{request.IdempotencyKey}:trigger");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_trigger",
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<CampaignTriggerDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<CampaignTriggerDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<CampaignTriggerDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "campaigns_trigger",
                Hash = hash
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var campaign = await _dbContext.Campaigns.FirstOrDefaultAsync(x => x.Id == request.CampaignId, cancellationToken);
        if (campaign is null)
        {
            return Result<CampaignTriggerDto>.Failure(Error.NotFound("Campaign not found"));
        }

        if (campaign.Status != "ACTIVE")
        {
            return Result<CampaignTriggerDto>.Failure(Error.Validation("Campaign must be active to trigger"));
        }

        var trigger = new CampaignTriggerModel
        {
            Id = Guid.NewGuid(),
            CampaignId = campaign.Id,
            MemberId = request.MemberId,
            ResultStatus = "QUEUED"
        };
        await _dbContext.Triggers.AddAsync(trigger, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new CampaignTriggerDto(trigger.Id, trigger.CampaignId, trigger.MemberId, trigger.ResultStatus, trigger.TriggeredAt);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "campaigns_trigger",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "campaigns.triggered",
            EventType = nameof(CampaignTriggeredEvent),
            Payload = JsonSerializer.Serialize(new CampaignTriggeredEvent(
                campaign.Id,
                request.MemberId,
                campaign.RewardAmount,
                campaign.CostCurrency,
                trigger.Id,
                trigger.TriggeredAt)),
            OccurredAt = trigger.TriggeredAt,
            SchemaVersion = "1.0.0"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Result<CampaignTriggerDto>.Success(dtoResult);
    }
}


