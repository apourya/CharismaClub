namespace Charisma.Contracts.Events;
public sealed record PointsAwardedEvent(
    Guid MemberId,
    decimal Amount,
    string Currency,
    Guid CampaignId,
    string Reason,
    DateTimeOffset OccurredAt,
    string SchemaVersion = "1.0.0");

public sealed record JournalEntryPostedEvent(
    Guid JournalId,
    string Reference,
    string Currency,
    decimal TotalAmount,
    IReadOnlyCollection<LedgerPostingDto> Postings,
    DateTimeOffset PostedAt,
    string SchemaVersion = "1.0.0");

public sealed record LedgerPostingDto(
    Guid PostingId,
    Guid AccountId,
    decimal Amount,
    string Direction);

public sealed record ReservationCreatedEvent(
    Guid ReservationId,
    Guid MemberId,
    decimal Amount,
    string Currency,
    string Reason,
    DateTimeOffset ExpiresAt,
    string SchemaVersion = "1.0.0");

public sealed record ReservationReleasedEvent(
    Guid ReservationId,
    Guid MemberId,
    decimal Amount,
    string Currency,
    string Reason,
    DateTimeOffset ReleasedAt,
    string SchemaVersion = "1.0.0");

public sealed record RewardReservedEvent(
    Guid ReservationId,
    Guid RewardId,
    Guid MemberId,
    int Quantity,
    DateTimeOffset ReservedAt,
    string SchemaVersion = "1.0.0");

public sealed record RewardReservationCancelledEvent(
    Guid ReservationId,
    Guid RewardId,
    Guid MemberId,
    DateTimeOffset CancelledAt,
    string Reason,
    string SchemaVersion = "1.0.0");

public sealed record VoucherRedeemedEvent(
    Guid VoucherId,
    Guid MemberId,
    Guid RewardId,
    DateTimeOffset RedeemedAt,
    string SchemaVersion = "1.0.0");

public sealed record ChtMintedEvent(
    Guid WalletId,
    Guid JournalId,
    decimal Amount,
    DateTimeOffset MintedAt,
    string SchemaVersion = "1.0.0");

public sealed record ChtBurnedEvent(
    Guid WalletId,
    Guid JournalId,
    decimal Amount,
    DateTimeOffset BurnedAt,
    string SchemaVersion = "1.0.0");

public sealed record RedeemRewardCommand(
    Guid MemberId,
    Guid RewardId,
    int Quantity,
    string IdempotencyKey,
    DateTimeOffset RequestedAt);

public sealed record MemberRegisteredEvent(
    Guid MemberId,
    string Email,
    DateTimeOffset RegisteredAt,
    string SchemaVersion = "1.0.0");

public sealed record MemberKycSubmittedEvent(
    Guid MemberId,
    Guid DocumentId,
    string DocumentType,
    DateTimeOffset SubmittedAt,
    string SchemaVersion = "1.0.0");

public sealed record MemberKycVerifiedEvent(
    Guid MemberId,
    bool Approved,
    string? Reason,
    DateTimeOffset CompletedAt,
    string SchemaVersion = "1.0.0");

public sealed record TierAssignedEvent(
    Guid MemberId,
    string Tier,
    decimal TierPoints,
    DateTimeOffset AssignedAt,
    string Actor,
    string SchemaVersion = "1.0.0");

public sealed record UserCreatedEvent(
    Guid UserId,
    string Email,
    string DisplayName,
    string Locale,
    DateTimeOffset CreatedAt,
    string SchemaVersion = "1.0.0");