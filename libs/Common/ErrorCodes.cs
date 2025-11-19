namespace Charisma.Common;

public static class ErrorCodes
{
    // HTTP status codes
    public const string BadRequest = "400_BAD_REQUEST";
    public const string Unauthorized = "401_UNAUTHORIZED";
    public const string Forbidden = "403_FORBIDDEN";
    public const string NotFound = "404_NOT_FOUND";
    public const string Conflict = "409_CONFLICT";
    public const string UnprocessableEntity = "422_UNPROCESSABLE_ENTITY";
    public const string TooManyRequests = "429_TOO_MANY_REQUESTS";
    public const string InternalError = "500_INTERNAL_ERROR";

    // Domain error codes
    public const string IdempotencyDuplicate = "ERR_IDEMPOTENCY_DUPLICATE";
    public const string InvalidIdpToken = "ERR_INVALID_IDP_TOKEN";
    public const string UserExists = "ERR_USER_EXISTS";
    public const string UserNotFound = "ERR_USER_NOT_FOUND";
    public const string InvalidPassword = "ERR_INVALID_PASSWORD";
    public const string MfaNotSetup = "ERR_MFA_NOT_SETUP";
    public const string EmailNotVerified = "ERR_EMAIL_NOT_VERIFIED";
    public const string ForbiddenAdminAction = "ERR_FORBIDDEN_ADMIN_ACTION";
    public const string ProfilePhotoTooLarge = "ERR_PROFILE_PHOTO_TOO_LARGE";
    public const string ExternalIdentityConflict = "ERR_EXTERNAL_IDENTITY_CONFLICT";
    public const string MemberExists = "ERR_MEMBER_EXISTS";
    public const string MemberNotFound = "ERR_MEMBER_NOT_FOUND";
    public const string KycRequired = "ERR_KYC_REQUIRED";
    public const string InvalidDocumentType = "ERR_INVALID_DOCUMENT_TYPE";
    public const string ReferralInvalid = "ERR_REFERRAL_INVALID";
    public const string GdprForbiddenOperation = "ERR_GDPR_FORBIDDEN_OPERATION";
    public const string ClubNotFound = "ERR_CLUB_NOT_FOUND";
    public const string NotClubOwner = "ERR_NOT_CLUB_OWNER";
    public const string ClubMemberAlreadyExists = "ERR_CLUB_MEMBER_ALREADY_EXISTS";
    public const string InviteExpired = "ERR_INVITE_EXPIRED";
    public const string LedgerNotBalanced = "ERR_LEDGER_NOT_BALANCED";
    public const string AccountNotFound = "ERR_ACCOUNT_NOT_FOUND";
    public const string InsufficientFunds = "ERR_INSUFFICIENT_FUNDS";
    public const string ReservationNotFound = "ERR_RESERVATION_NOT_FOUND";
    public const string UnauthorizedMint = "ERR_UNAUTHORIZED_MINT";
    public const string VestingInvalid = "ERR_VESTING_INVALID";
    public const string InventoryInsufficient = "ERR_INVENTORY_INSUFFICIENT";
    public const string RewardNotFound = "ERR_REWARD_NOT_FOUND";
    public const string FulfillmentFailed = "ERR_FULFILLMENT_FAILED";
    public const string VoucherNotFound = "ERR_VOUCHER_NOT_FOUND";
    public const string VoucherExpired = "ERR_VOUCHER_EXPIRED";
    public const string VoucherAlreadyRedeemed = "ERR_VOUCHER_ALREADY_REDEEMED";
    public const string VoucherRevoked = "ERR_VOUCHER_REVOKED";
    public const string CampaignInvalidRule = "ERR_CAMPAIGN_INVALID_RULE";
    public const string CampaignBudgetExceeded = "ERR_CAMPAIGN_BUDGET_EXCEEDED";
    public const string ApprovalRequired = "ERR_APPROVAL_REQUIRED";
    public const string DisputeNotFound = "ERR_DISPUTE_NOT_FOUND";
    public const string SagaTimeout = "ERR_SAGA_TIMEOUT";
    public const string SagaCompensationFailed = "ERR_SAGA_COMPENSATION_FAILED";
    public const string DlqReplayFailed = "ERR_DLQ_REPLAY_FAILED";
}
