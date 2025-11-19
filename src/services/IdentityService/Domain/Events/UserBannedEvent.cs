namespace Charisma.IdentityService.Domain.Events;

public class UserBannedEvent
{
    public Guid UserId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime? ExpiresAt { get; set; }
    public DateTime BannedAt { get; set; }
}
