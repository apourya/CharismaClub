using Charisma.Common;
using Charisma.Common.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Charisma.TokenLedgerService.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddLedgerModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddCoreCommon();

        var connectionString = configuration.GetConnectionString("LedgerDb");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContext<LedgerDbContext>(options =>
                options.UseInMemoryDatabase("ledger-db"));
        }
        else
        {
            services.AddDbContext<LedgerDbContext>(options =>
                options.UseNpgsql(connectionString));
        }

        services.AddScoped<ILedgerRepository, LedgerRepository>();
        return services;
    }
}

public interface ILedgerRepository
{
    Task<LedgerAccountModel> GetOrCreateWalletAsync(Guid ownerId, string currency, CancellationToken cancellationToken);
    Task<LedgerAccountModel> GetTreasuryAsync(string currency, CancellationToken cancellationToken);
    Task<JournalEntryModel> AddJournalAsync(JournalEntryModel journal, IEnumerable<LedgerPostingModel> postings, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed class LedgerRepository : ILedgerRepository
{
    private readonly LedgerDbContext _dbContext;
    private readonly IClock _clock;

    public LedgerRepository(LedgerDbContext dbContext, IClock clock)
    {
        _dbContext = dbContext;
        _clock = clock;
    }

    public async Task<LedgerAccountModel> GetOrCreateWalletAsync(Guid ownerId, string currency, CancellationToken cancellationToken)
    {
        var wallet = await _dbContext.Accounts
            .FirstOrDefaultAsync(a => a.OwnerId == ownerId && a.Currency == currency && a.Kind == "WALLET", cancellationToken);

        if (wallet is not null) return wallet;

        wallet = new LedgerAccountModel
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Currency = currency,
            Kind = "WALLET",
            CreatedAt = _clock.UtcNow
        };

        await _dbContext.Accounts.AddAsync(wallet, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return wallet;
    }

    public async Task<LedgerAccountModel> GetTreasuryAsync(string currency, CancellationToken cancellationToken)
    {
        var treasury = await _dbContext.Accounts
            .FirstOrDefaultAsync(a => a.OwnerId == Guid.Empty && a.Currency == currency && a.Kind == "TREASURY", cancellationToken);

        if (treasury is not null) return treasury;

        treasury = new LedgerAccountModel
        {
            Id = Guid.NewGuid(),
            OwnerId = Guid.Empty,
            Currency = currency,
            Kind = "TREASURY",
            CreatedAt = _clock.UtcNow
        };

        await _dbContext.Accounts.AddAsync(treasury, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return treasury;
    }

    public async Task<JournalEntryModel> AddJournalAsync(JournalEntryModel journal, IEnumerable<LedgerPostingModel> postings, CancellationToken cancellationToken)
    {
        journal.OccurredAt = _clock.UtcNow;
        journal.Postings = postings.ToList();
        await _dbContext.Journals.AddAsync(journal, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return journal;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _dbContext.SaveChangesAsync(cancellationToken);
}

