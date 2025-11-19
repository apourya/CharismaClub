namespace Charisma.MemberService.Domain;

public sealed class Member
{
    private Member(Guid id, string email, string firstName, string lastName)
    {
        Id = id;
        Email = email.ToLowerInvariant();
        FirstName = firstName;
        LastName = lastName;
        ReferralCode = $"REF-{id.ToString()[..8]}";
        Tier = "BRONZE";
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; }
    public string Email { get; private set; }
    public string FirstName { get; private set; }
    public string LastName { get; private set; }
    public bool IsKycVerified { get; private set; }
    public string Tier { get; private set; }
    public string ReferralCode { get; }
    public DateTimeOffset CreatedAt { get; }
    public bool IsSuspended { get; private set; }
    public string? SuspensionReason { get; private set; }
    public DateTimeOffset? SuspendedUntil { get; private set; }

    public static Member Register(string email, string firstName, string lastName)
        => new(Guid.NewGuid(), email, firstName, lastName);

    public void VerifyKyc() => IsKycVerified = true;

    public void PromoteTier(string tier)
    {
        Tier = tier;
    }

    public void Suspend(string reason, DateTimeOffset? until)
    {
        IsSuspended = true;
        SuspensionReason = reason;
        SuspendedUntil = until;
    }

    public void Unsuspend()
    {
        IsSuspended = false;
        SuspensionReason = null;
        SuspendedUntil = null;
    }
}

