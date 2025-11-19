namespace Charisma.IdentityService.Domain.Events;

public class UserProfilePhotoUploadedEvent
{
    public Guid UserId { get; set; }
    public string BlobUrl { get; set; } = string.Empty;
    public string Hash { get; set; } = string.Empty;
    public DateTime UploadedAt { get; set; }
}
