using Charisma.Common;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;

namespace Charisma.TokenLedgerService.Application.Ledger;

public sealed record GetAccountBalanceQuery(Guid MemberId, string Currency) : IRequest<Result<AccountBalanceDto>>;

public sealed record AccountBalanceDto(
    Guid AccountId,
    string Currency,
    decimal Balance,
    decimal Reserved,
    decimal Available);

public sealed class GetAccountBalanceHandler : IRequestHandler<GetAccountBalanceQuery, Result<AccountBalanceDto>>
{
    private readonly LedgerDbContext _dbContext;

    public GetAccountBalanceHandler(LedgerDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<AccountBalanceDto>> Handle(GetAccountBalanceQuery request, CancellationToken cancellationToken)
    {
        var snapshot = await WalletBalanceCalculator.CreateAsync(_dbContext, request.MemberId, request.Currency, cancellationToken);
        var dto = new AccountBalanceDto(snapshot.AccountId, request.Currency, snapshot.Balance, snapshot.Reserved, snapshot.Available);
        return Result<AccountBalanceDto>.Success(dto);
    }
}

