using Charisma.Common;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Application.Wallets;

public sealed record CreateWalletCommand(Guid OwnerId, string Currency, string Kind = "WALLET")
    : IRequest<Result<WalletDto>>;

public sealed class WalletDto
{
    public Guid WalletId { get; init; }
    public Guid OwnerId { get; init; }
    public string Currency { get; init; } = "POINT";
    public string Kind { get; init; } = "WALLET";
}

public sealed class CreateWalletHandler : IRequestHandler<CreateWalletCommand, Result<WalletDto>>
{
    private readonly LedgerDbContext _dbContext;

    public CreateWalletHandler(LedgerDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<WalletDto>> Handle(CreateWalletCommand request, CancellationToken cancellationToken)
    {
        var normalizedCurrency = request.Currency.ToUpperInvariant();
        var existing = await _dbContext.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.OwnerId == request.OwnerId &&
                x.Currency == normalizedCurrency &&
                x.Kind == request.Kind,
                cancellationToken);

        if (existing is not null)
        {
            return Result<WalletDto>.Success(new WalletDto
            {
                WalletId = existing.Id,
                OwnerId = existing.OwnerId,
                Currency = existing.Currency,
                Kind = existing.Kind
            });
        }

        var wallet = new LedgerAccountModel
        {
            Id = Guid.NewGuid(),
            OwnerId = request.OwnerId,
            Currency = normalizedCurrency,
            Kind = request.Kind,
            CreatedAt = DateTimeOffset.UtcNow
        };

        await _dbContext.Accounts.AddAsync(wallet, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<WalletDto>.Success(new WalletDto
        {
            WalletId = wallet.Id,
            OwnerId = wallet.OwnerId,
            Currency = wallet.Currency,
            Kind = wallet.Kind
        });
    }
}

