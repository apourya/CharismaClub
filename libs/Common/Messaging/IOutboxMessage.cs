namespace Charisma.Common.Messaging;

public interface IOutboxMessage
{
    Guid Id { get; }
    string Topic { get; }
    string EventType { get; }
    string Payload { get; }
    string SchemaVersion { get; }
    DateTimeOffset OccurredAt { get; }
    DateTimeOffset? PublishedAt { get; set; }
    int RetryCount { get; set; }
}


