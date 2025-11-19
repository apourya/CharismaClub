using System.Linq;
using Charisma.TokenLedgerService.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Application.Ledger;

internal sealed record WalletBalanceSnapshot(Guid AccountId, decimal Balance, decimal Reserved, decimal Available);

internal static class WalletBalanceCalculator
{
    public static async Task<WalletBalanceSnapshot> CreateAsync(LedgerDbContext dbContext, Guid memberId, string currency, CancellationToken cancellationToken)
    {
        var wallet = await dbContext.Accounts.FirstOrDefaultAsync(x =>
            x.OwnerId == memberId &&
            x.Currency == currency &&
            x.Kind == "WALLET", cancellationToken);

        if (wallet is null)
        {
            return new WalletBalanceSnapshot(Guid.Empty, 0, 0, 0);
        }

        var credited = await dbContext.Postings
            .Where(x => x.AccountId == wallet.Id && x.Direction == "CREDIT")
            .SumAsync(x => x.Amount, cancellationToken);
        var debited = await dbContext.Postings
            .Where(x => x.AccountId == wallet.Id && x.Direction == "DEBIT")
            .SumAsync(x => x.Amount, cancellationToken);
        var activeReservations = await dbContext.Reservations
            .Where(x => x.MemberId == memberId && x.Currency == currency && x.Status == "ACTIVE")
            .SumAsync(x => x.Amount, cancellationToken);

        var balance = credited - debited;
        var available = balance - activeReservations;
        return new WalletBalanceSnapshot(wallet.Id, balance, activeReservations, available);
    }
}

