using System.Text.Json;
using Charisma.Common;
using Charisma.RewardsService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.RewardsService.Application.Rewards;

public sealed record CreateRewardCommand(
    string Name,
    int Inventory,
    decimal Cost,
    string Currency,
    string IdempotencyKey) : IRequest<Result<RewardDto>>;

public sealed record RewardDto(
    Guid RewardId,
    string Name,
    int Inventory,
    decimal Cost,
    string Currency,
    DateTimeOffset CreatedAt);

public sealed class CreateRewardHandler : IRequestHandler<CreateRewardCommand, Result<RewardDto>>
{
    private readonly RewardsDbContext _dbContext;
    private readonly IHasher _hasher;

    public CreateRewardHandler(RewardsDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<RewardDto>> Handle(CreateRewardCommand request, CancellationToken cancellationToken)
    {
        if (request.Inventory <= 0)
        {
            return Result<RewardDto>.Failure(Error.Validation("Inventory must be greater than zero"));
        }

        if (request.Cost <= 0)
        {
            return Result<RewardDto>.Failure(Error.Validation("Cost must be positive"));
        }

        var hash = _hasher.ComputeHash($"{request.Name}:{request.Cost}:{request.Currency}:{request.IdempotencyKey}");
        var existing = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(x =>
                x.Service == "rewards_create" && x.Key == request.IdempotencyKey,
            cancellationToken);

        if (existing is not null)
        {
            if (existing.Hash != hash)
            {
                return Result<RewardDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(existing.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardDto>(existing.ResponsePayload);
                if (dto is not null)
                {
                    return Result<RewardDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "rewards_create",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var normalizedName = request.Name.Trim();
        var alreadyExists = await _dbContext.Rewards.AnyAsync(x => x.Name == normalizedName, cancellationToken);
        if (alreadyExists)
        {
            return Result<RewardDto>.Failure(Error.Conflict("Reward name already exists"));
        }

        var now = DateTimeOffset.UtcNow;
        var model = new RewardModel
        {
            Id = Guid.NewGuid(),
            Name = normalizedName,
            Inventory = request.Inventory,
            Cost = request.Cost,
            Currency = request.Currency,
            CreatedAt = now
        };

        await _dbContext.Rewards.AddAsync(model, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new RewardDto(model.Id, model.Name, model.Inventory, model.Cost, model.Currency, model.CreatedAt);
        var record = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "rewards_create", cancellationToken);

        record.CompletedAt = now;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            Topic = "rewards.created",
            EventType = nameof(RewardRegisteredEvent),
            OccurredAt = now,
            Payload = JsonSerializer.Serialize(new RewardRegisteredEvent(model.Id, model.Name, model.Currency, now)),
            SchemaVersion = "1.0.0"
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<RewardDto>.Success(dtoResult);
    }
}

public sealed record RewardRegisteredEvent(Guid RewardId, string Name, string Currency, DateTimeOffset CreatedAt);


