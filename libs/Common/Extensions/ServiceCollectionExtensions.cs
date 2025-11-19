using Microsoft.Extensions.DependencyInjection;

namespace Charisma.Common.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCoreCommon(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IHasher, Sha256Hasher>();
        services.AddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>();
        return services;
    }
}

