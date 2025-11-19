using System.Text.Json;
using Charisma.Common;
using Charisma.RewardsService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.RewardsService.Application.Rewards;

public sealed record UpdateRewardCommand(
    Guid RewardId,
    string Name,
    string? Description,
    string? Category,
    string? ImageUrl,
    string? Status,
    IDictionary<string, string>? EligibilityRules,
    IDictionary<string, string>? Metadata,
    string IdempotencyKey) : IRequest<Result<RewardDto>>;

public sealed record AdjustRewardInventoryCommand(
    Guid RewardId,
    int Delta,
    string Reason,
    string IdempotencyKey) : IRequest<Result<RewardDto>>;

public sealed class UpdateRewardHandler :
    IRequestHandler<UpdateRewardCommand, Result<RewardDto>>,
    IRequestHandler<AdjustRewardInventoryCommand, Result<RewardDto>>
{
    private readonly RewardsDbContext _dbContext;
    private readonly IHasher _hasher;

    public UpdateRewardHandler(RewardsDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<RewardDto>> Handle(UpdateRewardCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.RewardId}:{request.Name}:{request.Status}:{request.IdempotencyKey}:update");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_update",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<RewardDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardDto>(idempotency.ResponsePayload);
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
                Service = "rewards_update",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var reward = await _dbContext.Rewards.FirstOrDefaultAsync(x => x.Id == request.RewardId, cancellationToken);
        if (reward is null)
        {
            return Result<RewardDto>.Failure(Error.NotFound("Reward not found"));
        }

        reward.Name = request.Name.Trim();
        reward.Description = request.Description ?? reward.Description;
        reward.Category = request.Category ?? reward.Category;
        reward.ImageUrl = request.ImageUrl ?? reward.ImageUrl;
        reward.Status = request.Status ?? reward.Status;
        reward.EligibilityRules = SerializeOrDefault(request.EligibilityRules, reward.EligibilityRules);
        reward.Metadata = SerializeOrDefault(request.Metadata, reward.Metadata);
        reward.UpdatedAt = DateTimeOffset.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        var dtoResult = MapReward(reward);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_update",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<RewardDto>.Success(dtoResult);
    }

    public async Task<Result<RewardDto>> Handle(AdjustRewardInventoryCommand request, CancellationToken cancellationToken)
    {
        if (request.Delta == 0)
        {
            return Result<RewardDto>.Failure(Error.Validation("Inventory delta cannot be zero"));
        }

        var hash = _hasher.ComputeHash($"{request.RewardId}:{request.Delta}:{request.IdempotencyKey}:inventory");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_inventory",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<RewardDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardDto>(idempotency.ResponsePayload);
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
                Service = "rewards_inventory",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var reward = await _dbContext.Rewards.FirstOrDefaultAsync(x => x.Id == request.RewardId, cancellationToken);
        if (reward is null)
        {
            return Result<RewardDto>.Failure(Error.NotFound("Reward not found"));
        }

        var newInventory = reward.Inventory + request.Delta;
        if (newInventory < 0)
        {
            return Result<RewardDto>.Failure(Error.Validation("Inventory cannot be negative"));
        }

        reward.Inventory = newInventory;
        reward.UpdatedAt = DateTimeOffset.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        var dtoResult = MapReward(reward);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_inventory",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<RewardDto>.Success(dtoResult);
    }

    private static string SerializeOrDefault(IDictionary<string, string>? source, string fallback)
        => source is null ? fallback : JsonSerializer.Serialize(source);

    internal static RewardDto MapReward(RewardModel model) =>
        new(model.Id, model.Name, model.Inventory, model.Cost, model.Currency, model.CreatedAt);
}


