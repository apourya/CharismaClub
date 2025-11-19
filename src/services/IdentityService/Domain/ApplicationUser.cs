using Microsoft.AspNetCore.Identity;

namespace Charisma.IdentityService.Domain;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; private set; } = string.Empty;
    public string Locale { get; private set; } = "en-US";
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; private set; }
    public bool IsBanned { get; private set; }
    public DateTimeOffset? BannedUntil { get; private set; }
    public string? BanReason { get; private set; }
    public bool IsSoftDeleted { get; private set; }
    public string? PhotoUrl { get; private set; }
    public bool MfaEnabled { get; private set; }
    public string? ExternalSubjectId { get; private set; }
    public string? ExternalIdentityProvider { get; private set; }

    public static ApplicationUser Create(string email, string displayName, string locale)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email.ToLowerInvariant(),
            Email = email.ToLowerInvariant(),
            DisplayName = displayName.Trim(),
            Locale = locale,
            CreatedAt = DateTimeOffset.UtcNow,
            SecurityStamp = Guid.NewGuid().ToString("N")
        };
        return user;
    }

    public void UpdateProfile(string displayName, string locale)
    {
        DisplayName = displayName.Trim();
        Locale = locale;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Ban(string reason, DateTimeOffset? until)
    {
        IsBanned = true;
        BanReason = reason;
        BannedUntil = until;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Unban()
    {
        IsBanned = false;
        BanReason = null;
        BannedUntil = null;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SoftDelete()
    {
        IsSoftDeleted = true;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Restore()
    {
        IsSoftDeleted = false;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetPhotoUrl(string? url)
    {
        PhotoUrl = url;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetMfaState(bool enabled)
    {
        MfaEnabled = enabled;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void LinkExternalIdentity(string subjectId, string provider)
    {
        ExternalSubjectId = subjectId;
        ExternalIdentityProvider = provider;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void UnlinkExternalIdentity()
    {
        ExternalSubjectId = null;
        ExternalIdentityProvider = null;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}


