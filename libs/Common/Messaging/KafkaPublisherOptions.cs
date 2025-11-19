namespace Charisma.Common.Messaging;

public sealed class KafkaPublisherOptions
{
    public string BootstrapServers { get; set; } = "localhost:9092";
    public string ClientId { get; set; } = $"charisma-{Environment.MachineName}";
    public TimeSpan RetryBackoff { get; set; } = TimeSpan.FromSeconds(2);
    public int MaxRetries { get; set; } = 5;
}


