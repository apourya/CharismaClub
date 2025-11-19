using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Charisma.IdentityService.Application.External;

public interface IExternalIdentityProviderClient
{
    Task<ExternalIdentityProfile?> GetProfileAsync(string accessToken, CancellationToken cancellationToken);
    Task<MachineTokenResponse?> RequestMachineTokenAsync(string? scope, CancellationToken cancellationToken);
}

public sealed record ExternalIdentityProfile(
    string Subject,
    string Provider,
    string? Email,
    string? PhoneNumber,
    string? DisplayName,
    IReadOnlyDictionary<string, string> Claims)
{
    public static ExternalIdentityProfile FromClaims(
        string provider,
        IEnumerable<KeyValuePair<string, string>> claims)
    {
        var dict = new ReadOnlyDictionary<string, string>(claims.ToDictionary(x => x.Key, x => x.Value));
        dict.TryGetValue("sub", out var subject);
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new InvalidOperationException("External identity profile must include 'sub' claim.");
        }

        dict.TryGetValue("email", out var email);
        dict.TryGetValue("phone_number", out var phone);
        dict.TryGetValue("name", out var name);

        return new ExternalIdentityProfile(subject, provider, email, phone, name, dict);
    }
}

public sealed record MachineTokenResponse(string AccessToken, string TokenType, int ExpiresIn, string Scope);


