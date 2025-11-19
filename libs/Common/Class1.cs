using System.Collections.Concurrent;

namespace Charisma.Common;

public static class Headers
{
    public const string CorrelationId = "x-correlation-id";
    public const string CausationId = "x-causation-id";
    public const string IdempotencyKey = "idempotency-key";
}

public sealed record CorrelationContext(Guid CorrelationId, Guid CausationId, string? UserId = null, string? Scope = null);

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public sealed record Error(string Code, string Message, int StatusCode = 400)
{
    public static Error Validation(string message) => new("validation_error", message, 400);
    public static Error Conflict(string message) => new("conflict", message, 409);
    public static Error NotFound(string message) => new("not_found", message, 404);
    public static Error Unauthorized(string message) => new("unauthorized", message, 401);
}

public class Result
{
    public bool IsSuccess { get; }
    public Error? Error { get; }

    protected Result(bool isSuccess, Error? error)
    {
        IsSuccess = isSuccess;
        Error = error;
    }

    public static Result Success() => new(true, null);
    public static Result Failure(Error error) => new(false, error);
}

public sealed class Result<T> : Result
{
    public T? Value { get; }

    private Result(bool isSuccess, T? value, Error? error)
        : base(isSuccess, error)
    {
        Value = value;
    }

    public static Result<T> Success(T value) => new(true, value, null);
    public static new Result<T> Failure(Error error) => new(false, default, error);
}

public abstract class DomainEvent
{
    protected DomainEvent(CorrelationContext context)
    {
        Context = context;
        OccurredAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public CorrelationContext Context { get; }
    public DateTimeOffset OccurredAt { get; }
}

public sealed record OutboxMessage(
    Guid Id,
    string Topic,
    string EventType,
    string Payload,
    DateTimeOffset OccurredAt,
    CorrelationContext Context,
    string SchemaVersion,
    string? HeadersJson = null,
    DateTimeOffset? PublishedAt = null,
    int RetryCount = 0);

public sealed record IdempotencyRecord(
    string Service,
    string Key,
    string Hash,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt = null,
    string? ResponsePayload = null);

public interface IIdempotencyStore
{
    Task<bool> TryReserveAsync(string service, string key, string hash, CancellationToken cancellationToken = default);
    Task CompleteAsync(string service, string key, string responsePayload, CancellationToken cancellationToken = default);
    Task<bool> HasProcessedAsync(string service, string key, CancellationToken cancellationToken = default);
}

public sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    private readonly ConcurrentDictionary<string, IdempotencyRecord> _records = new();

    public Task<bool> TryReserveAsync(string service, string key, string hash, CancellationToken cancellationToken = default)
    {
        var record = new IdempotencyRecord(service, key, hash, DateTimeOffset.UtcNow);
        var added = _records.TryAdd($"{service}:{key}", record);
        return Task.FromResult(added);
    }

    public Task CompleteAsync(string service, string key, string responsePayload, CancellationToken cancellationToken = default)
    {
        if (_records.TryGetValue($"{service}:{key}", out var record))
        {
            _records[$"{service}:{key}"] = record with
            {
                CompletedAt = DateTimeOffset.UtcNow,
                ResponsePayload = responsePayload
            };
        }

        return Task.CompletedTask;
    }

    public Task<bool> HasProcessedAsync(string service, string key, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_records.ContainsKey($"{service}:{key}"));
    }
}

public interface IHasher
{
    string ComputeHash(string payload);
}

public sealed class Sha256Hasher : IHasher
{
    public string ComputeHash(string payload)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash);
    }
}

