using Charisma.Common.Extensions;
using Charisma.RewardsService.Application.Ledger;
using Microsoft.EntityFrameworkCore;

namespace Charisma.RewardsService.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRewardsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddCoreCommon();
        var connectionString = configuration.GetConnectionString("RewardsDb");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContext<RewardsDbContext>(options => options.UseInMemoryDatabase($"rewards-db-{Guid.NewGuid()}"));
        }
        else
        {
            services.AddDbContext<RewardsDbContext>(options => options.UseNpgsql(connectionString));
        }

        services.AddHttpClient<ILedgerClient, LedgerHttpClient>(client =>
        {
            var ledgerBaseUrl = configuration["LedgerService:BaseUrl"] ?? "http://localhost:5088";
            client.BaseAddress = new Uri(ledgerBaseUrl);
        });

        return services;
    }
}

