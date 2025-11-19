using System.Text;
using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.RewardsService.Application.Ledger;

namespace Charisma.RewardsService.Infrastructure;

public sealed class LedgerHttpClient : ILedgerClient
{
    private readonly HttpClient _httpClient;

    public LedgerHttpClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<Result<ReservationCreatedEvent>> ReservePointsAsync(
        Guid memberId,
        decimal amount,
        string currency,
        string reason,
        DateTimeOffset expiresAt,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/ledger/reservations")
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                MemberId = memberId,
                Amount = amount,
                Currency = currency,
                Reason = reason,
                ExpiresAt = expiresAt
            }), Encoding.UTF8, "application/json")
        };

        request.Headers.TryAddWithoutValidation(Headers.IdempotencyKey, idempotencyKey);

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Result<ReservationCreatedEvent>.Failure(Error.Validation($"Ledger reservation failed: {response.StatusCode}"));
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        var dto = JsonSerializer.Deserialize<ReservationCreatedEvent>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return dto is null
            ? Result<ReservationCreatedEvent>.Failure(Error.Validation("Ledger reservation payload missing"))
            : Result<ReservationCreatedEvent>.Success(dto);
    }

    public async Task<Result<JournalEntryPostedEvent>> CaptureReservationAsync(Guid reservationId, string idempotencyKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/ledger/reservations/{reservationId}/capture");
        request.Headers.TryAddWithoutValidation(Headers.IdempotencyKey, idempotencyKey);

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation($"Ledger capture failed: {response.StatusCode}"));
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        var dto = JsonSerializer.Deserialize<JournalEntryPostedEvent>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return dto is null
            ? Result<JournalEntryPostedEvent>.Failure(Error.Validation("Ledger capture payload missing"))
            : Result<JournalEntryPostedEvent>.Success(dto);
    }

    public async Task<Result<ReservationReleasedEvent>> ReleaseReservationAsync(Guid reservationId, string idempotencyKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/ledger/reservations/{reservationId}/release");
        request.Headers.TryAddWithoutValidation(Headers.IdempotencyKey, idempotencyKey);

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Result<ReservationReleasedEvent>.Failure(Error.Validation($"Ledger release failed: {response.StatusCode}"));
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        var dto = JsonSerializer.Deserialize<ReservationReleasedEvent>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return dto is null
            ? Result<ReservationReleasedEvent>.Failure(Error.Validation("Ledger release payload missing"))
            : Result<ReservationReleasedEvent>.Success(dto);
    }
}

