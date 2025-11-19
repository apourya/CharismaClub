using System.Text.Json;
using Charisma.Common;
using Charisma.RewardsService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.RewardsService.Application.Rewards;

public sealed record CreateRewardBundleCommand(
    string Name,
    string Description,
    string Currency,
    decimal TotalCost,
    IDictionary<Guid, int> Items,
    IDictionary<string, string>? Metadata,
    string IdempotencyKey) : IRequest<Result<RewardBundleDto>>;

public sealed record UpdateRewardBundleCommand(
    Guid BundleId,
    string? Name,
    string? Description,
    string? Status,
    IDictionary<Guid, int>? Items,
    IDictionary<string, string>? Metadata,
    string IdempotencyKey) : IRequest<Result<RewardBundleDto>>;

public sealed record RewardBundleDto(
    Guid BundleId,
    string Name,
    string Description,
    string Status,
    decimal TotalCost,
    string Currency,
    DateTimeOffset CreatedAt,
    IDictionary<Guid, int> Items,
    IDictionary<string, string> Metadata);

public sealed class RewardBundleHandler :
    IRequestHandler<CreateRewardBundleCommand, Result<RewardBundleDto>>,
    IRequestHandler<UpdateRewardBundleCommand, Result<RewardBundleDto>>
{
    private readonly RewardsDbContext _dbContext;
    private readonly IHasher _hasher;

    public RewardBundleHandler(RewardsDbContext dbContext, IHasher hasher)
    {
        _dbContext = dbContext;
        _hasher = hasher;
    }

    public async Task<Result<RewardBundleDto>> Handle(CreateRewardBundleCommand request, CancellationToken cancellationToken)
    {
        if (request.TotalCost <= 0)
        {
            return Result<RewardBundleDto>.Failure(Error.Validation("Bundle cost must be positive"));
        }

        if (request.Items is null || request.Items.Count == 0)
        {
            return Result<RewardBundleDto>.Failure(Error.Validation("At least one reward item is required"));
        }

        var hash = _hasher.ComputeHash($"{request.Name}:{request.TotalCost}:{request.Currency}:{request.IdempotencyKey}:bundle:create");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_bundle_create",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<RewardBundleDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardBundleDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<RewardBundleDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "rewards_bundle_create",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var rewardIds = request.Items.Keys.ToList();
        var rewards = await _dbContext.Rewards
            .Where(x => rewardIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        if (rewards.Count != rewardIds.Count)
        {
            return Result<RewardBundleDto>.Failure(Error.NotFound("One or more rewards not found"));
        }

        if (rewards.Values.Any(r => r.Currency != request.Currency))
        {
            return Result<RewardBundleDto>.Failure(Error.Validation("All rewards in a bundle must share the same currency"));
        }

        var bundle = new RewardBundleModel
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            Description = request.Description,
            TotalCost = request.TotalCost,
            Currency = request.Currency.ToUpperInvariant(),
            Metadata = SerializeOrDefault(request.Metadata, "{}"),
            Status = "ACTIVE"
        };

        await _dbContext.Bundles.AddAsync(bundle, cancellationToken);

        foreach (var (rewardId, quantity) in request.Items)
        {
            await _dbContext.BundleItems.AddAsync(new RewardBundleItemModel
            {
                Id = Guid.NewGuid(),
                BundleId = bundle.Id,
                RewardId = rewardId,
                Quantity = quantity <= 0 ? 1 : quantity
            }, cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = await MapBundleDto(bundle.Id, cancellationToken);
        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_bundle_create",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<RewardBundleDto>.Success(dtoResult);
    }

    public async Task<Result<RewardBundleDto>> Handle(UpdateRewardBundleCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.BundleId}:{request.IdempotencyKey}:bundle:update");
        var idempotency = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_bundle_update",
            cancellationToken);

        if (idempotency is not null)
        {
            if (idempotency.Hash != hash)
            {
                return Result<RewardBundleDto>.Failure(Error.Conflict("Idempotency hash mismatch"));
            }

            if (!string.IsNullOrWhiteSpace(idempotency.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<RewardBundleDto>(idempotency.ResponsePayload);
                if (dto is not null)
                {
                    return Result<RewardBundleDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "rewards_bundle_update",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var bundle = await _dbContext.Bundles.FirstOrDefaultAsync(x => x.Id == request.BundleId, cancellationToken);
        if (bundle is null)
        {
            return Result<RewardBundleDto>.Failure(Error.NotFound("Bundle not found"));
        }

        if (!string.IsNullOrWhiteSpace(request.Name))
        {
            bundle.Name = request.Name.Trim();
        }

        if (request.Description is not null)
        {
            bundle.Description = request.Description;
        }

        if (request.Status is not null)
        {
            bundle.Status = request.Status;
        }

        if (request.Metadata is not null)
        {
            bundle.Metadata = SerializeOrDefault(request.Metadata, bundle.Metadata);
        }

        if (request.Items is not null && request.Items.Count > 0)
        {
            var rewardIds = request.Items.Keys.ToList();
            var rewards = await _dbContext.Rewards
                .Where(x => rewardIds.Contains(x.Id))
                .ToListAsync(cancellationToken);
            if (rewards.Count != rewardIds.Count)
            {
                return Result<RewardBundleDto>.Failure(Error.NotFound("One or more rewards not found"));
            }

            _dbContext.BundleItems.RemoveRange(_dbContext.BundleItems.Where(x => x.BundleId == bundle.Id));
            foreach (var (rewardId, quantity) in request.Items)
            {
                _dbContext.BundleItems.Add(new RewardBundleItemModel
                {
                    Id = Guid.NewGuid(),
                    BundleId = bundle.Id,
                    RewardId = rewardId,
                    Quantity = quantity <= 0 ? 1 : quantity
                });
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        var dtoResult = await MapBundleDto(bundle.Id, cancellationToken);

        var record = await _dbContext.IdempotencyRecords.FirstAsync(
            x => x.Key == request.IdempotencyKey && x.Service == "rewards_bundle_update",
            cancellationToken);
        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<RewardBundleDto>.Success(dtoResult);
    }

    private async Task<RewardBundleDto> MapBundleDto(Guid bundleId, CancellationToken cancellationToken)
    {
        var bundle = await _dbContext.Bundles.AsNoTracking().FirstAsync(x => x.Id == bundleId, cancellationToken);
        var items = await _dbContext.BundleItems.AsNoTracking()
            .Where(x => x.BundleId == bundle.Id)
            .ToDictionaryAsync(x => x.RewardId, x => x.Quantity, cancellationToken);
        var metadata = JsonSerializer.Deserialize<Dictionary<string, string>>(bundle.Metadata) ?? new Dictionary<string, string>();

        return new RewardBundleDto(
            bundle.Id,
            bundle.Name,
            bundle.Description,
            bundle.Status,
            bundle.TotalCost,
            bundle.Currency,
            bundle.CreatedAt,
            items,
            metadata);
    }

    private static string SerializeOrDefault(IDictionary<string, string>? value, string fallback)
        => value is null ? fallback : JsonSerializer.Serialize(value);
}


