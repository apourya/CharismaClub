using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Charisma.Common.Messaging;

public static class OutboxServiceCollectionExtensions
{
    public static IServiceCollection AddKafkaOutbox<TContext, TMessage>(
        this IServiceCollection services,
        IConfiguration configuration)
        where TContext : DbContext
        where TMessage : class, IOutboxMessage
    {
        var kafkaSection = configuration.GetSection("Kafka");
        services.Configure<KafkaPublisherOptions>(kafkaSection);
        services.Configure<OutboxDispatcherOptions>(configuration.GetSection("Outbox"));
        services.AddSingleton<IEventPublisher, KafkaEventPublisher>();
        services.AddHostedService<OutboxDispatcher<TContext, TMessage>>();
        return services;
    }
}


