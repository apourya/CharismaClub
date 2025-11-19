using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Charisma.Common.Messaging;

public interface IEventPublisher
{
    Task PublishAsync(string topic, string payload, IReadOnlyDictionary<string, string>? headers, CancellationToken cancellationToken);
}

internal sealed class KafkaEventPublisher : IEventPublisher, IDisposable
{
    private readonly IProducer<string, string> _producer;
    private readonly KafkaPublisherOptions _options;
    private readonly ILogger<KafkaEventPublisher> _logger;
    private bool _disposed;

    public KafkaEventPublisher(IOptions<KafkaPublisherOptions> options, ILogger<KafkaEventPublisher> logger)
    {
        _options = options.Value;
        _logger = logger;
        var config = new ProducerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            ClientId = _options.ClientId,
            EnableIdempotence = true,
            Acks = Acks.All
        };

        _producer = new ProducerBuilder<string, string>(config).Build();
    }

    public async Task PublishAsync(string topic, string payload, IReadOnlyDictionary<string, string>? headers, CancellationToken cancellationToken)
    {
        var message = new Message<string, string>
        {
            Key = Guid.NewGuid().ToString("N"),
            Value = payload
        };

        if (headers is not null)
        {
            message.Headers = new Confluent.Kafka.Headers();
            foreach (var kvp in headers)
            {
                message.Headers.Add(kvp.Key, System.Text.Encoding.UTF8.GetBytes(kvp.Value));
            }
        }

        var retryCount = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await _producer.ProduceAsync(topic, message, cancellationToken);
                _logger.LogDebug("Published message to topic {Topic}", topic);
                return;
            }
            catch (Exception ex) when (retryCount < _options.MaxRetries)
            {
                retryCount++;
                _logger.LogWarning(ex, "Failed to publish to {Topic}, retry {Retry}/{Max}", topic, retryCount, _options.MaxRetries);
                await Task.Delay(_options.RetryBackoff, cancellationToken);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _producer.Flush();
        _producer.Dispose();
        _disposed = true;
    }
}


