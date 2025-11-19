using System.Threading;
using System.Threading.Tasks;
using Charisma.IdentityService.Application.External;

namespace Charisma.IdentityService.Infrastructure.External;

internal sealed class NullExternalIdentityProviderClient : IExternalIdentityProviderClient
{
    public Task<ExternalIdentityProfile?> GetProfileAsync(string accessToken, CancellationToken cancellationToken)
    {
        return Task.FromResult<ExternalIdentityProfile?>(null);
    }

    public Task<MachineTokenResponse?> RequestMachineTokenAsync(string? scope, CancellationToken cancellationToken)
    {
        return Task.FromResult<MachineTokenResponse?>(null);
    }
}


