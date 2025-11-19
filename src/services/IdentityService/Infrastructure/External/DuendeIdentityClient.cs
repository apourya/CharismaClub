using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Charisma.IdentityService.Application.External;
using IdentityModel.Client;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Charisma.IdentityService.Infrastructure.External;

internal sealed class DuendeIdentityClient : IExternalIdentityProviderClient, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly ExternalIdentityOptions _options;
    private readonly ILogger<DuendeIdentityClient> _logger;
    private readonly SemaphoreSlim _discoveryLock = new(1, 1);

    private DiscoveryDocumentResponse? _discoveryDocument;
    private DateTimeOffset _discoveryExpiry = DateTimeOffset.MinValue;
    private bool _disposed;

    public DuendeIdentityClient(
        HttpClient httpClient,
        IOptions<ExternalIdentityOptions> options,
        ILogger<DuendeIdentityClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ExternalIdentityProfile?> GetProfileAsync(string accessToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new ArgumentException("Access token is required", nameof(accessToken));
        }

        var discovery = await EnsureDiscoveryDocumentAsync(cancellationToken);
        if (discovery.UserInfoEndpoint is null)
        {
            _logger.LogError("Discovery document missing user info endpoint");
            return null;
        }

        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, discovery.UserInfoEndpoint);
        httpRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

        using var httpResponse = await _httpClient.SendAsync(httpRequest, cancellationToken);
        if (!httpResponse.IsSuccessStatusCode)
        {
            _logger.LogWarning("Failed to fetch user info from Duende: {statusCode}", httpResponse.StatusCode);
            return null;
        }

        var content = await httpResponse.Content.ReadAsStringAsync(cancellationToken);
        Dictionary<string, System.Text.Json.JsonElement>? payload = null;
        try
        {
            payload = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(content);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed parsing user info payload");
            return null;
        }

        if (payload is null)
        {
            _logger.LogWarning("User info payload empty");
            return null;
        }

        var claims = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in payload)
        {
            claims[entry.Key] = ConvertJsonElement(entry.Value);
        }

        try
        {
            return ExternalIdentityProfile.FromClaims(_options.Provider ?? "duende", claims);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse external identity claims.");
            return null;
        }
    }

    public async Task<MachineTokenResponse?> RequestMachineTokenAsync(string? scope, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.ClientId))
        {
            throw new InvalidOperationException("ExternalIdentity:ClientId is not configured");
        }

        if (string.IsNullOrWhiteSpace(_options.ClientSecret))
        {
            throw new InvalidOperationException("ExternalIdentity:ClientSecret is not configured");
        }

        var discovery = await EnsureDiscoveryDocumentAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(discovery.TokenEndpoint))
        {
            _logger.LogError("Discovery document missing token endpoint");
            return null;
        }

        var tokenRequest = new ClientCredentialsTokenRequest
        {
            Address = discovery.TokenEndpoint,
            ClientId = _options.ClientId,
            ClientSecret = _options.ClientSecret,
            Scope = string.IsNullOrWhiteSpace(scope) ? _options.MachineScope : scope
        };

        var response = await _httpClient.RequestClientCredentialsTokenAsync(tokenRequest, cancellationToken);
        if (response.IsError)
        {
            _logger.LogError("Failed requesting machine token from Duende: {error}", response.Error);
            return null;
        }

        if (string.IsNullOrWhiteSpace(response.AccessToken) || string.IsNullOrWhiteSpace(response.TokenType))
        {
            _logger.LogError("Received empty token response from Duende");
            return null;
        }

        return new MachineTokenResponse(
            response.AccessToken,
            response.TokenType,
            response.ExpiresIn,
            response.Scope ?? tokenRequest.Scope ?? string.Empty);
    }

    private async Task<DiscoveryDocumentResponse> EnsureDiscoveryDocumentAsync(CancellationToken cancellationToken)
    {
        if (_discoveryDocument is not null && _discoveryExpiry > DateTimeOffset.UtcNow)
        {
            return _discoveryDocument;
        }

        await _discoveryLock.WaitAsync(cancellationToken);
        try
        {
            if (_discoveryDocument is not null && _discoveryExpiry > DateTimeOffset.UtcNow)
            {
                return _discoveryDocument;
            }

            var discovery = await _httpClient.GetDiscoveryDocumentAsync(new DiscoveryDocumentRequest
            {
                Address = _options.Authority,
                Policy =
                {
                    RequireHttps = _options.RequireHttpsMetadata,
                    ValidateIssuerName = true
                }
            }, cancellationToken);

            if (discovery.IsError)
            {
                _logger.LogError("Failed to retrieve discovery document from {authority}: {error}", _options.Authority, discovery.Error);
                throw new InvalidOperationException($"Duende discovery failed: {discovery.Error}");
            }

            _discoveryDocument = discovery;
            _discoveryExpiry = DateTimeOffset.UtcNow.Add(_options.DiscoveryCacheDuration);
            return discovery;
        }
        finally
        {
            _discoveryLock.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _discoveryLock.Dispose();
        _disposed = true;
    }

    private static string ConvertJsonElement(System.Text.Json.JsonElement element)
        => element.ValueKind switch
        {
            System.Text.Json.JsonValueKind.Array => string.Join(",", element.EnumerateArray().Select(ConvertJsonElement)),
            System.Text.Json.JsonValueKind.String => element.GetString() ?? string.Empty,
            System.Text.Json.JsonValueKind.Number => element.GetRawText(),
            System.Text.Json.JsonValueKind.True => "true",
            System.Text.Json.JsonValueKind.False => "false",
            System.Text.Json.JsonValueKind.Null => string.Empty,
            _ => element.GetRawText()
        };
}

public sealed record ExternalIdentityOptions
{
    public bool Enabled { get; init; }
    public string Authority { get; init; } = "https://auth.charisma.ir";
    public string Audience { get; init; } = "charisma.api";
    public string? ClientId { get; init; }
    public string? ClientSecret { get; init; }
    public string Provider { get; init; } = "duende";
    public string MachineScope { get; init; } = "api.full";
    public bool RequireHttpsMetadata { get; init; } = true;
    public TimeSpan DiscoveryCacheDuration { get; init; } = TimeSpan.FromMinutes(30);
    public int HttpTimeoutSeconds { get; init; } = 15;
}


