namespace Charisma.Contracts
{
    // Example shared DTOs
    public sealed record UserDto(
        Guid UserId,
        string Email,
        string DisplayName,
        string Locale,
        bool EmailConfirmed,
        bool MfaEnabled,
        string? PhotoUrl,
        IEnumerable<string> Roles,
        DateTimeOffset CreatedAt);

    public sealed record MemberBalanceDto(Guid MemberId, decimal Available, decimal Reserved, string Currency);
    public sealed record RewardSummary(Guid RewardId, string Name, int Inventory, decimal Cost, string Currency);
    public sealed record CampaignSummary(Guid CampaignId, string Name, decimal Budget, string Segment, decimal RewardAmount);

    // Example shared events
    public sealed record UserCreatedEvent(
        Guid UserId,
        string Email,
        string DisplayName,
        string Locale,
        DateTimeOffset CreatedAt);

    public sealed record MemberRegisteredEvent(Guid MemberId, Guid? UserId, DateTimeOffset RegisteredAt);
    public sealed record RewardCreatedEvent(Guid RewardId, string Name, DateTimeOffset CreatedAt);
    public sealed record CampaignCreatedEvent(Guid CampaignId, string Name, DateTimeOffset CreatedAt);
    public sealed record VoucherBatchGeneratedEvent(Guid BatchId, int Count, DateTimeOffset GeneratedAt);
}
