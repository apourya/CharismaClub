using System.Threading;
using System.Threading.Tasks;
using Charisma.Common;
using Charisma.IdentityService.Application.External;
using MediatR;

namespace Charisma.IdentityService.Application.Users;

public sealed record GenerateServiceTokenCommand(
    string? Scope,
    string Actor) : IRequest<Result<ServiceTokenDto>>;

public sealed record ServiceTokenDto(string AccessToken, string TokenType, int ExpiresIn, string Scope);

public sealed class GenerateServiceTokenHandler : IRequestHandler<GenerateServiceTokenCommand, Result<ServiceTokenDto>>
{
    private readonly IExternalIdentityProviderClient _externalIdentityClient;

    public GenerateServiceTokenHandler(IExternalIdentityProviderClient externalIdentityClient)
    {
        _externalIdentityClient = externalIdentityClient;
    }

    public async Task<Result<ServiceTokenDto>> Handle(GenerateServiceTokenCommand request, CancellationToken cancellationToken)
    {
        var response = await _externalIdentityClient.RequestMachineTokenAsync(request.Scope, cancellationToken);
        if (response is null)
        {
            return Result<ServiceTokenDto>.Failure(Error.Validation("ERR_INVALID_IDP_TOKEN"));
        }

        return Result<ServiceTokenDto>.Success(new ServiceTokenDto(
            response.AccessToken,
            response.TokenType,
            response.ExpiresIn,
            response.Scope));
    }
}


