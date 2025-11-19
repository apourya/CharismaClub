using System.Net.Http.Json;
using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.SagaHostService.Application;

namespace Charisma.SagaHostService.Infrastructure;

public sealed class RewardsHttpClient : IRewardsGateway
{
    private readonly HttpClient _httpClient;

    public RewardsHttpClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<Result<RewardReservationDto>> ReserveAsync(ReserveRewardPayload payload, string idempotencyKey, CancellationToken cancellationToken)
    {
        var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, $"/rewards/{payload.RewardId}/reservations")
        {
            Content = JsonContent.Create(new
            {
                MemberId = payload.MemberId,
                Quantity = payload.Quantity,
                Reason = payload.Reason,
                ExpiresAt = payload.ExpiresAt
            })
        }, idempotencyKey, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return Result<RewardReservationDto>.Failure(Error.Validation($"Reserve failed: {response.StatusCode}"));
        }

        var dto = await response.Content.ReadFromJsonAsync<RewardReservationDto>(cancellationToken: cancellationToken);
        return dto is null
            ? Result<RewardReservationDto>.Failure(Error.Validation("Empty reserve payload"))
            : Result<RewardReservationDto>.Success(dto);
    }

    public async Task<Result<RewardRedemptionDto>> RedeemAsync(Guid reservationId, string idempotencyKey, CancellationToken cancellationToken)
    {
        var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, $"/reservations/{reservationId}/redeem"), idempotencyKey, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Result<RewardRedemptionDto>.Failure(Error.Validation($"Redeem failed: {response.StatusCode}"));
        }

        var dto = await response.Content.ReadFromJsonAsync<RewardRedemptionDto>(cancellationToken: cancellationToken);
        return dto is null
            ? Result<RewardRedemptionDto>.Failure(Error.Validation("Empty redeem payload"))
            : Result<RewardRedemptionDto>.Success(dto);
    }

    public async Task<Result<RewardReservationCancelledEvent>> CancelAsync(Guid reservationId, string reason, string idempotencyKey, CancellationToken cancellationToken)
    {
        var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, $"/reservations/{reservationId}/cancel")
        {
            Content = JsonContent.Create(new { Reason = reason })
        }, idempotencyKey, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return Result<RewardReservationCancelledEvent>.Failure(Error.Validation($"Cancel failed: {response.StatusCode}"));
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var dto = JsonSerializer.Deserialize<RewardReservationCancelledEvent>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return dto is null
            ? Result<RewardReservationCancelledEvent>.Failure(Error.Validation("Empty cancel payload"))
            : Result<RewardReservationCancelledEvent>.Success(dto);
    }

    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> factory, string idempotencyKey, CancellationToken cancellationToken)
    {
        using var request = factory();
        request.Headers.TryAddWithoutValidation(Headers.IdempotencyKey, idempotencyKey);
        return await _httpClient.SendAsync(request, cancellationToken);
    }
}


