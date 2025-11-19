using System.Net.Http.Json;
using Charisma.Common;

namespace Charisma.MemberService.Infrastructure.Clients;

public interface IMemberWalletClient
{
    Task<Result<MemberBalanceDto>> GetBalancesAsync(Guid memberId, CancellationToken cancellationToken);
}

using Charisma.Contracts;
// Removed: now using shared MemberBalanceDto from Charisma.Contracts.SharedDtosAndEvents

internal sealed class MemberWalletClient : IMemberWalletClient
{
    private readonly HttpClient _httpClient;

    public MemberWalletClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<Result<MemberBalanceDto>> GetBalancesAsync(Guid memberId, CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync($"/v1/ledger/accounts/{memberId}/balance", cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Result<MemberBalanceDto>.Failure(Error.Validation($"Failed to fetch balances: {response.StatusCode}"));
        }

        var payload = await response.Content.ReadFromJsonAsync<MemberBalanceDto>(cancellationToken: cancellationToken);
        return payload is null
            ? Result<MemberBalanceDto>.Failure(Error.Validation("Empty ledger payload"))
            : Result<MemberBalanceDto>.Success(payload);
    }
}


