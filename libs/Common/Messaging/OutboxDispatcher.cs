using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Charisma.Common.Messaging;

public sealed class OutboxDispatcherOptions
{
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);
    public int BatchSize { get; set; } = 50;
}

internal sealed class OutboxDispatcher<TContext, TMessage> : BackgroundService
    where TContext : DbContext
    where TMessage : class, IOutboxMessage
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventPublisher _publisher;
    private readonly ILogger<OutboxDispatcher<TContext, TMessage>> _logger;
    private readonly OutboxDispatcherOptions _options;

    public OutboxDispatcher(
        IServiceScopeFactory scopeFactory,
        IEventPublisher publisher,
        IOptions<OutboxDispatcherOptions> options,
        ILogger<OutboxDispatcher<TContext, TMessage>> logger)
    {
        _scopeFactory = scopeFactory;
        _publisher = publisher;
        _logger = logger;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<TContext>();
                var messages = await context.Set<TMessage>()
                    .Where(x => x.PublishedAt == null)
                    .OrderBy(x => x.OccurredAt)
                    .Take(_options.BatchSize)
                    .ToListAsync(stoppingToken);

                if (messages.Count == 0)
                {
                    await Task.Delay(_options.PollInterval, stoppingToken);
                    continue;
                }

                foreach (var message in messages)
                {
                    try
                    {
                        await _publisher.PublishAsync(message.Topic, message.Payload, new Dictionary<string, string>
                        {
                            ["eventType"] = message.EventType,
                            ["schemaVersion"] = message.SchemaVersion
                        }, stoppingToken);
                        message.PublishedAt = DateTimeOffset.UtcNow;
                    }
                    catch (Exception ex)
                    {
                        message.RetryCount += 1;
                        _logger.LogError(ex, "Failed to publish outbox message {MessageId} for topic {Topic}", message.Id, message.Topic);
                    }
                }

                await context.SaveChangesAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Outbox dispatcher encountered an error");
                await Task.Delay(_options.PollInterval, stoppingToken);
            }
        }
    }
}


